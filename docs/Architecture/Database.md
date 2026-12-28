# Skema Database — GMS (PostgreSQL + EF Core Fluent API)

| Atribut | Nilai |
|---|---|
| Versi | 1.0 |
| Penulis | Software Architect |
| Sumber | `docs/FSD/*.md`, `docs/Architecture/ADR.md` |

## 0. Konvensi

- Tabel/kolom `snake_case`. PK `id uuid` (v7) kecuali dinyatakan lain. Jejak: `created_at timestamptz NOT NULL`, `created_by uuid`, `updated_at`, `updated_by` (pada tabel yang dapat diedit).
- `row_version` = `xmin` (konkurensi optimistis) pada tabel bertanda **[RV]**.
- Enum disimpan sebagai `text` + CHECK. Nilai enum ada di `Gms.Shared`.
- FK `RESTRICT` kecuali ditandai **CASCADE** (anak agregat).
- Tanggal bisnis `date`. Uang/tarif `numeric` (lihat ADR-003).
- Kode unik case-insensitive: kolom bertipe `citext` + indeks unik (implementasi aktual; tulisan "unik `lower(code)`" di tabel bawah bermakna sama).
- Semua tabel bertanda **[RV]** mewarisi kolom jejak `created_at/by`, `updated_at/by`.
- Pada kode: kolom `xmin` dipetakan lewat `IsRowVersion()`; Npgsql tidak membuatnya sebagai kolom (tidak ada di DDL).
- Seluruh tabel dikonfigurasi lewat Fluent API di `Gms.Infrastructure/Persistence/Configurations/<Modul>/`.

## 1. Gambaran Relasi (ringkas)

```mermaid
erDiagram
  app_roles ||--o{ users : "1 role"
  app_roles ||--o{ role_permissions : has
  permissions ||--o{ role_permissions : granted
  users ||--o{ user_sessions : sessions

  customers ||--o{ purchase_orders : orders
  purchase_orders ||--o{ po_lines : lines
  fgs ||--o{ po_lines : fg
  colors ||--o{ po_lines : color
  sizes ||--o{ po_lines : size

  fgs ||--o{ fg_sizes : applicable
  fgs ||--o{ fg_routing_steps : routing
  fgs ||--o{ fg_tariffs : tariff
  processes ||--o{ fg_routing_steps : step

  purchase_orders ||--o{ work_orders : "1 WO = 1 PO"
  work_orders ||--o{ wo_lines : lines
  po_lines ||--o{ wo_lines : source
  work_orders ||--o{ wo_routing_snapshot : snapshot
  work_orders ||--o{ wo_tariff_snapshot : snapshot
  wo_lines ||--o{ wo_step_balances : progress

  work_orders ||--o{ output_entries : output
  output_entries ||--o{ output_entry_lines : lines
  workers ||--o{ output_entries : worker
  work_orders ||--o{ vendor_movements : vendor
  vendors ||--o{ vendor_movements : vendor

  work_orders ||--o{ fg_handovers : handover
  work_orders ||--o{ material_handovers : material
  fgs ||--o{ stock_balances : stock
  po_lines ||--o{ po_allocations : allocation
  purchase_orders ||--o{ deliveries : deliveries
  deliveries ||--o{ delivery_lines : lines

  payroll_periods ||--o{ payroll_snapshot_lines : frozen
  payroll_periods ||--o{ payroll_snapshot_workers : frozen
```

---

## 2. Access Management

### users (Identity, `AppUser : IdentityUser<Guid>`) [RV]
| Kolom | Tipe | Catatan |
|---|---|---|
| id | uuid PK | |
| user_name, normalized_user_name | text | Unik pada normalized (Identity). Username tidak dapat diubah (aturan aplikasi). |
| password_hash | text | Hash Identity |
| full_name | text NOT NULL | |
| role_id | uuid NOT NULL | FK → app_roles |
| is_active | bool NOT NULL | |
| must_change_password | bool NOT NULL | |
| lockout_end, access_failed_count, lockout_enabled | Identity | Lockout 5× / 15 menit |
| last_login_at | timestamptz | |
| created_at/by, updated_at/by | | |

Kolom Identity lain (email, phone, security_stamp, dll.) tetap ada tetapi tidak dipakai. Tabel `user_claims`, `user_logins`, `user_tokens` dibuat oleh Identity dan tidak dipakai (diabaikan atau dibiarkan kosong).

### app_roles [RV]
`id`, `name text NOT NULL` (unik `lower(name)`), `description text`, `is_system bool NOT NULL` (true = Administrator, tidak dapat diubah/dihapus).

### permissions (katalog, hasil seed)
| Kolom | Tipe | Catatan |
|---|---|---|
| key | text PK | `Resource.Action`, contoh `WorkOrder.Release` |
| resource | text NOT NULL | |
| action | text NOT NULL | |
| module | text NOT NULL | Pengelompokan matriks UI |
| description | text | |
| sort_order | int NOT NULL | |
| is_assignable | bool NOT NULL | false untuk `AccessManagement.*` (hanya Administrator) |

### role_permissions
PK `(role_id, permission_key)`. FK role **CASCADE**; FK permission RESTRICT.

### user_sessions
| Kolom | Tipe | Catatan |
|---|---|---|
| id | uuid PK | |
| user_id | uuid NOT NULL | FK → users |
| token_hash | bytea NOT NULL | SHA-256 dari token opaque |
| created_at, last_activity_at | timestamptz NOT NULL | |
| revoked_at | timestamptz | NULL = aktif |
| revoked_reason | text | `Logout`, `Timeout`, `Replaced`, `AdminForced`, `Deactivated`, `PasswordReset` |
| ip_address | text(64) | (sebelumnya `inet`; disederhanakan karena alamat berasal dari header proxy) |
| user_agent | text | |

**Indeks:** unik `(token_hash)`; **unik parsial `(user_id) WHERE revoked_at IS NULL`** (satu sesi aktif per pengguna).

### audit_logs (append-only)
`id bigint identity PK`, `occurred_at timestamptz NOT NULL`, `actor_user_id uuid`, `actor_username text`, `event_type text NOT NULL`, `target_type text`, `target_id text`, `old_value jsonb`, `new_value jsonb`, `ip_address text(64)`.
Indeks `(occurred_at DESC)`, `(actor_user_id, occurred_at DESC)`, `(event_type, occurred_at DESC)`.
**Trigger** `audit_logs_immutable` menolak UPDATE dan DELETE.

---

## 3. Master Data

Semua tabel master: `id`, `is_active bool NOT NULL DEFAULT true`, jejak, **[RV]**.

| Tabel | Kolom bisnis | Unik / Catatan |
|---|---|---|
| uoms | code, name | unik `lower(code)` |
| material_categories | code, name | unik `lower(code)` |
| materials | code, name, category_id→, uom_id→, description | unik `lower(code)` |
| sizes | code, name, sort_order int | unik `lower(code)` |
| colors | code, name, hex char(7) NULL | unik `lower(code)`; CHECK hex `^#[0-9A-Fa-f]{6}$` |
| customers | code (otomatis `CUS-0001`), name, contact_person, phone, address, notes | unik `lower(code)`, unik `lower(name)` |
| processes | code, name, type text (`Internal`/`Vendor`) | unik `lower(code)` |
| vendors | code (otomatis `VND-0001`), name, service_type, contact_person, phone, address, notes | unik `lower(code)` |
| workers | code (otomatis `PKJ-0001`), name, join_date date NULL, main_process_id→processes NULL, notes | unik `lower(code)` |
| fgs | code, name, kind text, customer_id→customers NULL, notes | unik `lower(code)` |

### fg_sizes (CASCADE dari fgs)
PK `(fg_id, size_id)`.

### fg_routing_steps (CASCADE dari fgs)
| Kolom | Catatan |
|---|---|
| id uuid PK | |
| fg_id, process_id | FK |
| seq int NOT NULL | ≥ 1 |

**Unik:** `(fg_id, process_id)` (satu proses sekali) dan `(fg_id, seq)` **DEFERRABLE INITIALLY DEFERRED** (agar reorder dalam satu transaksi tidak bentrok).

### fg_tariffs (CASCADE dari fgs)
| Kolom | Tipe |
|---|---|
| fg_id, process_id, size_id | PK komposit |
| rate | numeric(18,5) NOT NULL, `CHECK (rate > 0)` |

**FK komposit:** `(fg_id, process_id)` → `fg_routing_steps(fg_id, process_id)` **CASCADE** (menghapus langkah menghapus tarif) dan `(fg_id, size_id)` → `fg_sizes` **CASCADE**. Dengan demikian tarif hanya mungkin untuk langkah dan size yang sah. Bahwa langkah bertipe `Internal` ditegakkan aplikasi.

### number_sequences
`key text PK`, `next_value bigint NOT NULL`. Contoh key: `PO-202611`, `WO-202611`, `SJ-202611`, `CUS`, `VND`, `PKJ`.

---

## 4. Customer PO

### purchase_orders [RV]
| Kolom | Tipe | Catatan |
|---|---|---|
| id | uuid PK | |
| code | text NOT NULL | `PO-YYYYMM-NNNN`, unik |
| customer_id | uuid NOT NULL | FK |
| customer_po_number | text NULL | |
| po_date | date NOT NULL | |
| status | text NOT NULL | `Draft`, `Confirmed`, `InProgress`, `Completed`, `Cancelled` |
| notes | text | |
| cancel_reason | text | wajib bila Cancelled |
| confirmed_at/by | | |
| created_at/by, updated_at/by | | |

**Indeks:** unik parsial `(customer_id, lower(customer_po_number)) WHERE customer_po_number IS NOT NULL AND status <> 'Cancelled'`; `(status)`; `(customer_id)`; `(po_date DESC)`.

### po_lines [RV] (CASCADE dari purchase_orders)
| Kolom | Tipe | Catatan |
|---|---|---|
| id | uuid PK | |
| po_id | uuid NOT NULL | |
| fg_id, color_id, size_id | uuid NOT NULL | FK; **tanpa** FK ke fg_sizes (snapshot, FSD PO E6) |
| delivery_date | date NOT NULL | |
| qty | int NOT NULL | `CHECK (qty > 0 AND qty <= 1000000)` |
| notes | text | |
| **delivered_qty** | int NOT NULL DEFAULT 0 | proyeksi |
| **allocated_qty** | int NOT NULL DEFAULT 0 | proyeksi (alokasi aktif, belum terkirim) |
| **in_production_qty** | int NOT NULL DEFAULT 0 | proyeksi (ADR-004) |

**CHECK:** `delivered_qty >= 0 AND allocated_qty >= 0 AND in_production_qty >= 0 AND delivered_qty + allocated_qty + in_production_qty <= qty`.
**Unik:** `(po_id, fg_id, color_id, size_id, delivery_date)`. Indeks `(po_id)`, `(fg_id, color_id, size_id)`, `(delivery_date) WHERE delivered_qty < qty`.
*Sisa Rencana* = `qty − delivered − allocated − in_production` (hasil hitung).

### po_allocations (append-only)
| Kolom | Catatan |
|---|---|
| id bigint identity PK | |
| po_line_id | FK |
| kind | `Allocate`, `Release`, `Consume`, `ReverseConsume` |
| qty int | `CHECK (qty > 0)` |
| source | `Manual`, `Handover`, `HandoverVoid`, `PoCancel`, `Delivery`, `DeliveryVoid` |
| source_id uuid NULL | dokumen sumber |
| reason text | |
| created_at, created_by | |

Indeks `(po_line_id, id)`.

---

## 5. Work Order

### work_orders [RV]
| Kolom | Tipe | Catatan |
|---|---|---|
| id | uuid PK | |
| code | text NOT NULL | `WO-YYYYMM-NNNN`, unik |
| po_id | uuid NOT NULL | FK (1 WO = 1 PO) |
| fg_id | uuid NOT NULL | FK (1 WO = 1 FG) |
| fg_code, fg_name | text | snapshot label (diisi saat dibuat, dikunci saat Release) |
| start_date, target_date | date NULL | CHECK `target_date >= start_date` |
| status | text NOT NULL | `Draft`, `Released`, `InProgress`, `Completed`, `Closed`, `Cancelled` |
| notes, cancel_reason | text | |
| released_at/by, completed_at/by, closed_at/by | | |
| created_at/by, updated_at/by | | |

Indeks `(po_id)`, `(status)`, `(fg_id)`, `(target_date) WHERE status IN ('Released','InProgress','Completed')`.

### wo_lines [RV] (CASCADE dari work_orders)
| Kolom | Catatan |
|---|---|
| id uuid PK, wo_id, po_line_id | FK |
| qty int | `CHECK (qty > 0)` |
| handed_over_qty int NOT NULL DEFAULT 0 | proyeksi: total serah terima FG aktif |
| color_code, color_name, size_code, size_name text | snapshot label |

Unik `(wo_id, po_line_id)`. Indeks `(po_line_id)`.

### wo_status_history (CASCADE)
`id`, `wo_id`, `from_status`, `to_status`, `reason`, `changed_at`, `changed_by`.

### wo_routing_snapshot (CASCADE; dibuat saat Release, tidak berubah)
PK `(wo_id, seq)`: `process_id`, `process_code`, `process_name`, `process_type`.

### wo_tariff_snapshot (CASCADE; dibuat saat Release, tidak berubah)
PK `(wo_id, seq, size_id)`: `size_code`, `rate numeric(18,5) NOT NULL CHECK (rate > 0)`. FK `(wo_id, seq)` → `wo_routing_snapshot`.
Hanya langkah bertipe `Internal` yang memiliki baris.

### wo_step_balances (proyeksi progres)
PK `(wo_line_id, seq)`:
| Kolom | Arti |
|---|---|
| qty int NOT NULL | Output kumulatif langkah Internal, atau **diterima** untuk langkah Vendor |
| sent_qty int NOT NULL DEFAULT 0 | **terkirim** (langkah Vendor saja) |

`CHECK (qty >= 0 AND sent_qty >= 0)`. Baris dibuat saat Release untuk setiap `wo_line × langkah`. Dipakai untuk validasi invariant dan matriks progres.

---

## 6. Production Output

### output_entries (ledger; metadata status saja yang berubah)
| Kolom | Tipe | Catatan |
|---|---|---|
| id | uuid PK | |
| wo_id | uuid NOT NULL | FK |
| seq | int NOT NULL | langkah routing (Internal) |
| worker_id | uuid NOT NULL | FK |
| work_date | date NOT NULL | |
| kind | text NOT NULL | `Output`, `Adjustment` |
| status | text NOT NULL | `Active`, `Voided` |
| original_date | date NULL | wajib bila `Adjustment` |
| replaces_entry_id | uuid NULL | hasil Koreksi |
| ref_entry_id | uuid NULL | rujukan entri asal (Penyesuaian) |
| reason | text | wajib: Adjustment, Koreksi |
| void_reason, voided_at, voided_by | | |
| created_at, created_by | | |

FK komposit `(wo_id, seq)` → `wo_routing_snapshot`. **CHECK:** `kind <> 'Adjustment' OR (original_date IS NOT NULL AND reason IS NOT NULL)`; `status <> 'Voided' OR void_reason IS NOT NULL`.
**Indeks:** `(wo_id, seq, status)`; **payroll:** `(work_date, worker_id) WHERE status = 'Active'`; `(worker_id, work_date)`.

### output_entry_lines (CASCADE)
PK `(entry_id, wo_line_id)`, `qty int NOT NULL CHECK (qty <> 0)`. Qty negatif hanya sah bila entri `Adjustment` (ditegakkan aplikasi).

### vendor_movements
Sama pola: `id`, `wo_id`, `seq` (langkah Vendor), `vendor_id`, `kind` (`Send`/`Receive`), `movement_date date`, `doc_no`, `notes`, `status`, `replaces_id`, `void_reason/at/by`, `created_*`. FK komposit `(wo_id, seq)` → `wo_routing_snapshot`.
### vendor_movement_lines (CASCADE)
PK `(movement_id, wo_line_id)`, `qty int CHECK (qty > 0)`.

> Per-vendor `Diterima ≤ Terkirim` divalidasi dari agregat entri aktif (`vendor_movement_lines` dijumlahkan per vendor × wo_line) di bawah kunci WO.

---

## 7. Serah Terima dan Stok FG

### fg_handovers
`id`, `wo_id`, `handover_date date`, `doc_no`, `received_by text`, `notes`, `status` (`Active`/`Voided`), `replaces_id`, `void_reason/at/by`, `created_*`. Indeks `(wo_id)`, `(handover_date DESC)`.
### fg_handover_lines (CASCADE)
PK `(handover_id, wo_line_id)`: `qty int CHECK (qty > 0)`, **`auto_allocated_qty int NOT NULL DEFAULT 0`** (bagian yang dialokasikan otomatis ke PO, untuk pembalikan).

### stock_balances (proyeksi)
PK `(fg_id, color_id, size_id)`: `on_hand int`, `allocated int`.
`CHECK (on_hand >= 0 AND allocated >= 0 AND allocated <= on_hand)`. *Tersedia* = `on_hand − allocated`.

### stock_ledger (append-only)
| Kolom | Catatan |
|---|---|
| id bigint identity PK | |
| fg_id, color_id, size_id | |
| kind | `HandoverReceipt`, `HandoverReversal`, `Delivery`, `DeliveryReversal`, `Adjustment`, `OpeningBalance` |
| qty int | bertanda (±), `CHECK (qty <> 0)` |
| source_type, source_id | dokumen sumber |
| entry_date date | |
| reason text | wajib untuk `Adjustment` |
| created_at, created_by | |

Indeks `(fg_id, color_id, size_id, id)` untuk kartu stok (saldo berjalan lewat window function).

### material_handovers
`id`, `wo_id`, `handover_date`, `doc_no`, `notes`, `status`, `void_reason/at/by`, `created_*`.
### material_handover_lines (CASCADE)
`id`, `handover_id`, `material_id`, `qty numeric(18,3) CHECK (qty > 0)`, `uom_code text` (snapshot), `notes`.

---

## 8. Pengiriman

### deliveries [RV]
| Kolom | Catatan |
|---|---|
| id, code (`SJ-YYYYMM-NNNN`, unik), po_id | |
| delivery_date date | |
| recipient_name, vehicle, driver, notes | opsional |
| status | `Active`/`Voided` |
| replaces_id, void_reason/at/by | |
| print_count int NOT NULL DEFAULT 0 | cetakan ke-2 dst. = "CETAK ULANG" |
| created_*, updated_* | |

Indeks `(po_id)`, `(delivery_date DESC)`.
### delivery_lines (CASCADE)
PK `(delivery_id, po_line_id)`, `qty int CHECK (qty > 0)`.

---

## 9. Payroll

### payroll_periods [RV]
| Kolom | Catatan |
|---|---|
| id, code (`GJ-YYYYMMDD-YYYYMMDD`, unik) | |
| start_date, end_date date | `CHECK (end_date >= start_date)` |
| status | `Open`/`Closed` |
| notes | |
| closed_at, closed_by | |
| total_paid numeric(18,0) NULL | terisi saat Closed |
| created_*, updated_* | |

**Constraint:** `EXCLUDE USING gist (daterange(start_date, end_date, '[]') WITH &&)` (tanpa tumpang tindih); **indeks unik parsial** `((true)) WHERE status = 'Open'` (hanya satu Open).
Kontiguitas (tanpa celah) divalidasi aplikasi saat pembuatan: `start_date = end_date periode terakhir + 1`.

### payroll_snapshot_lines (CASCADE; dibuat saat Closed)
`id bigint identity PK`, `period_id`, `worker_id`, `worker_code`, `worker_name`, `wo_id`, `wo_code`, `process_code`, `process_name`, `size_code`, `work_date`, `kind` (`Output`/`Adjustment`), `original_date NULL`, `reason NULL`, `qty int`, `rate numeric(18,5)`, `subtotal numeric(28,5)`, `source_entry_id uuid`.
Indeks `(period_id, worker_id, work_date)`.

### payroll_snapshot_workers (CASCADE; dibuat saat Closed)
PK `(period_id, worker_id)`: `worker_code`, `worker_name`, `total_qty int`, `sum_before_rounding numeric(28,5)`, `paid_amount numeric(18,0)`.

---

## 10. Seed Data (WAJIB, dijalankan idempoten)

| Seed | Isi |
|---|---|
| Katalog permission | Semua `Resource.Action` dari `Gms.Shared` (lihat ApiConventions.md bagian 6). Menambah, tidak menimpa. |
| Role Administrator | `is_system = true`, memiliki semua permission |
| Pengguna Administrator awal | username dari konfigurasi, password dari `Seed:AdminPassword`, `must_change_password = true`. Hanya bila belum ada Administrator. |
| Customer "STOK INTERNAL" | untuk PO produksi stok |
| Data demo (hanya Development/UAT) | Size (S–3XL), Color, Process (CUT, EMB(Vendor), SEW, QC, FIN, PCK), FG contoh dengan routing+tarif, Pekerja, Customer, PO, WO, output sehingga QA/Frontend dapat menguji tanpa input manual |

---

## 11. Pemetaan Invariant ke Mekanisme

| Invariant (FSD) | Penegak |
|---|---|
| Satu sesi aktif per pengguna (AC-AM-06a) | Indeks unik parsial `user_sessions` |
| Kode/username unik (AC-MD-02) | Indeks unik `lower(code)` |
| Satu proses sekali dalam routing (Q2) | Unik `(fg_id, process_id)` |
| Tarif > 0, presisi 5 desimal | `CHECK (rate > 0)`, `numeric(18,5)` |
| Tarif hanya untuk langkah+size yang sah | FK komposit CASCADE |
| Sisa Rencana ≥ 0 | CHECK pada `po_lines` + kunci |
| Stok tidak negatif; tersedia ≥ 0 | CHECK pada `stock_balances` |
| Nomor PO customer unik per customer | Indeks unik parsial |
| Hanya satu periode gaji Open; tanpa tumpang tindih | Indeks unik parsial + exclusion constraint |
| Aturan kumulatif output | Kunci WO + validasi kondisi akhir (aplikasi) + `wo_step_balances` |
| Tutup periode vs input | `FOR SHARE`/`FOR UPDATE` pada `payroll_periods` |
| Audit tidak dapat diubah | Trigger pada `audit_logs` |
| Snapshot WO tidak berubah | Tidak ada jalur update (aplikasi) |

---

## 12. Perkiraan Volume (untuk indeks)

5–6 pengguna, puluhan PO/bulan, puluhan WO aktif. `output_entries` adalah tabel paling besar: perkiraan puluhan ribu baris per bulan. Indeks pada bagian 6 cukup. Tidak ada partisi pada fase 1.

---

## 13. Migrasi (EF Core) dan Status Implementasi

| Migrasi | Isi |
|---|---|
| `Initial` | 47 tabel (termasuk tabel Identity `users`, `user_claims`, `user_logins`, `user_tokens`), 33 CHECK constraint, indeks unik parsial, FK (termasuk FK komposit), ekstensi `citext` dan `btree_gist` |
| `AdvancedConstraints` | SQL eksplisit: unik `(fg_id, seq)` DEFERRABLE pada `fg_routing_steps`; exclusion constraint `ex_payroll_periods_no_overlap`; trigger `audit_logs` anti UPDATE/DELETE/TRUNCATE |
| `AddNotifications` | 5 tabel notifikasi (`notifications`, `notification_episodes`, `notification_type_settings`, `notification_options`, `notification_job_runs`), indeks parsial lencana dan episode, 3 CHECK pada `notification_options`. **Diverifikasi di PostgreSQL 17 (2026-11-13):** terpasang bersih di atas migrasi lama; unik episode aktif dan CHECK terbukti menolak data salah |

Lokasi: `src/Backend/Gms.Infrastructure/Persistence/Migrations/`. Perintah: `dotnet tool restore` lalu
`dotnet tool run dotnet-ef migrations add <Nama> --project src/Backend/Gms.Infrastructure --startup-project src/Backend/Gms.Api --output-dir Persistence/Migrations`.
Untuk menjalankan ke database: set `GMS_DESIGN_CONNECTION` (tanpa menaruh kredensial di repository) lalu `dotnet tool run dotnet-ef database update ...`.

**Status verifikasi:** migrasi **sudah dijalankan dan diuji terhadap PostgreSQL 17 nyata** (2026-11-08): 64 uji constraint SQL lulus, 12 uji runtime EF Core lulus, rollback penuh dan naik ulang bersih, tidak ada drift model. Rincian, keterbatasan, dan cara mengulang: `docs/Architecture/MigrationVerification.md`. Yang belum diuji: logika bisnis dan penguncian paralel (menunggu use case Backend).

Catatan: tabel passkey Identity 10 tidak dibuat (fitur tidak dipakai). Nama PK/FK/indeks otomatis EF (mis. `PK_po_lines`) belum di-snake_case; kosmetik, dapat dirapikan Backend.

---

## 14. Notifikasi

Migrasi `AddNotifications` (aditif, 5 tabel). Konvensi dan alasan: ADR-016. DTO/enum/katalog: `src/Shared/Gms.Shared/Notifications/`.

### 14.1 Tabel

| Tabel | Kolom penting | Constraint dan indeks |
|---|---|---|
| `notifications` | `id` (GUID v7), `recipient_user_id` FK→`users` (CASCADE), `type_code` varchar(10), `category` text, `params` jsonb, `target_kind` text?, `target_id` varchar(120)?, `actor_user_id`?, `source_key` varchar(200), `created_at`, `read_at`? | Unik `(recipient_user_id, source_key)` (idempoten); `(recipient_user_id, created_at DESC)`; `(recipient_user_id, category, created_at DESC)`; **parsial** `ix_notifications_unread (recipient_user_id) WHERE read_at IS NULL`; `(created_at)` untuk retensi |
| `notification_episodes` | `id`, `type_code`, `object_key` varchar(100), `started_at`, `ended_at`? | **Unik parsial** `ux_notification_episodes_active (type_code, object_key) WHERE ended_at IS NULL`; `(ended_at)` |
| `notification_type_settings` | `type_code` PK, `enabled`, `xmin` | Satu baris per jenis katalog (di-seed) |
| `notification_options` | `id` (=1), `due_soon_days`, `schedule_time` (time), `retention_days`, `xmin` | CHECK `id = 1`, `due_soon_days` 1–14, `retention_days` 30–365 |
| `notification_job_runs` | `id` bigint, `started_at`, `trigger` (Scheduled/Startup), `result` jsonb, `duration_ms`, `error`? | `(started_at DESC)` |

### 14.2 Seed (idempoten)
`notification_options` satu baris dari konfigurasi `Notifications:{DueSoonDays=3, ScheduleTime=06:00, RetentionDays=90}` bila belum ada; `notification_type_settings` satu baris per `NotificationCatalog.All` (`enabled = DefaultEnabled`) bila belum ada; permission `Notifikasi.Pengaturan.View/Edit` (assignable) lewat `PermissionCatalog` dan diberikan ke Administrator.

### 14.3 Pemetaan invariant

| Invariant | Mekanisme |
|---|---|
| Satu notifikasi per (penerima, peristiwa) walau diulang | Unik `(recipient_user_id, source_key)`; tulis dengan `ON CONFLICT DO NOTHING` pada jalur pekerja |
| Satu episode aktif per (jenis, objek) walau dua instance | Unik parsial `ux_notification_episodes_active` |
| Hanya satu pemeriksaan latar bersamaan | `pg_try_advisory_lock` + catatan `notification_job_runs` |
| Pengaturan di luar batas ditolak | CHECK DB + validasi handler (400) |
| Pengguna hanya melihat miliknya dan yang berizin | Filter `recipient_user_id = :me` dan `type_code = ANY(:diizinkan)` pada semua query |

### 14.4 Titik panggil `INotificationPublisher` (Backend)

| Jenis | Handler pemanggil | `SourceKey` (contoh) |
|---|---|---|
| NE-01 | Rilis WO | `NE-01:{woId}:released` |
| NE-02 | Tandai WO Selesai (dan otomatis bila ada) | `NE-02:{woId}:completed:{statusHistoryId}` |
| NE-03 | Simpan Serah Terima FG | `NE-03:{handoverId}` |
| NE-04 | Tutup periode gaji | `NE-04:{periodId}` |
| NE-05 | Void/Koreksi Output & Vendor | `NE-05:{entryId}:{void\|correct}` |
| NE-06 | Void/Koreksi Serah Terima FG | `NE-06:{handoverId}:{void\|correct}` |
| NE-07 | Void/Koreksi Pengiriman | `NE-07:{deliveryId}:{void\|correct}` |
| NE-08 | Batalkan PO | `NE-08:{poId}` |
| NE-09 | Kunci akun (lockout) | `NE-09:{userId}:{lockoutEnd}` |
| NE-10 | Akhiri sesi paksa | `NE-10:{sessionId}` |
| NE-11 | Penulisan ledger stok bila `tersedia` turun dari > 0 ke 0 (dihitung pada kondisi akhir transaksi, sekali per kombinasi) | `NE-11:{fg}:{color}:{size}:{ledgerEntryId}` |
| NE-12 | Void serah terima / batalkan PO yang melepas alokasi | `NE-12:{poId}:{pemicuId}` |

---

## 15. Costing FG

Konvensi dan alasan: ADR-017. Entitas: `Gms.Domain/Costings`.

| Tabel | Kolom penting | Constraint dan indeks |
|---|---|---|
| `costings` [RV] | `id`, `fg_id` FK, `version`, `code` citext (`CST-{KodeFG}-v{n}`), `status`, `origin` (`Manual`/`Mass`/`Migration`), `effective_date`?, `notes`?, `submitted_by/at`?, `decided_by/at`? (approve/reject), `cancelled_by/at`? (batal jadwal), `decision_reason`?, `global_change_id`? | Unik `code`; unik `(fg_id, version)`; **unik parsial** `(fg_id)` untuk Draft/PendingApproval/Rejected; **unik parsial** `(fg_id, effective_date)` untuk Approved; CHECK: PendingApproval/Approved wajib `effective_date` |
| `costing_lines` (CASCADE) | PK `(costing_id, process_id)`; `seq`, `rate_per_second` numeric(18,5)?, `adjustment_percent` numeric(9,2) | rate > 0, adj >= 0 |
| `costing_cells` (CASCADE) | PK `(costing_id, process_id, size_id)`; `standard_seconds` numeric(12,2)?, `tariff` numeric(18,5)? | > 0 bila terisi |
| `costing_global_changes` [RV] | `code` (`CM-YYYYMM-NNNN`), `status`, `percent`, `effective_date`, `reason`, `customer_id`?, `fg_kind`?, `process_ids` uuid[], `excluded_fg_ids` uuid[], `applied_by/at`, `cancelled_by/at` | `percent > -100 AND percent <> 0` |
| `costing_global_change_items` (CASCADE) | PK `(global_change_id, fg_id)`; `source_costing_id`?, `result_costing_id`?, `skip_reason`? | Ditulis hanya saat Apply |
| `processes.default_rate_per_second` | numeric(18,5)? | > 0 dan hanya bila `type = 'Internal'` |

Penomoran memakai `number_sequences` (key `CM-yyyyMM`). Nomor versi costing = `max(version) + 1` di bawah kunci baris FG.

**Migrasi.** `AddCosting` (aditif, sudah dibuat) lalu `CostingCutover` (Backend; isi: `verification/costing-cutover.sql`). `Down` untuk cutover: kembalikan nama `fg_tariffs_legacy` dan buat ulang FK-nya; baris permission diisi ulang seeder versi lama. **Verifikasi 2026-12-28, PostgreSQL 17:** seluruh migrasi naik, `AddCosting` turun dan naik ulang, dan `costing-cutover-test.sql` lulus.

Bagian 3 (`fg_tariffs`) dan baris "Tarif" pada bagian 11 usang setelah cutover.
