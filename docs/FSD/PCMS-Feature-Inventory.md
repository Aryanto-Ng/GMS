# Synapse PCMS: Inventaris Fitur Utama

Bahan comparison dan merge ke main project. Disusun dari pembacaan kode (commit `e5ed3ac`); aplikasi dan test tidak dijalankan.

## 1. Ringkasan

PCMS mengelola **biaya per part berbasis durasi**, **approval perubahan biaya**, dan **BOM per SKU** yang ikut ter-update saat biaya berubah.

Alur inti: `Part (durasi) → Part Cost (rate/detik) → Approval → BOM per SKU → Total material cost`

**Stack:** .NET 10 (Clean Architecture, vertical slice, CQRS manual), EF Core + SQL Server, React 19 + TypeScript + Fluent UI v9, TanStack Query, SignalR, JWT, ClosedXML, Docker Compose.

## 2. Daftar fitur

Isi kolom **Main project** dengan: Ada / Sebagian / Tidak ada.

| ID | Modul | Fitur utama | Main project |
|----|-------|-------------|--------------|
| F01 | Auth | Login JWT, logout, API ganti password | |
| F02 | User | CRUD user, aktif/nonaktif, reset password, satu role per user | |
| F03 | Role & Permission | Role sebagai template + permission efektif per user (override, reset ke default role) | |
| F04 | Part Master | CRUD part (kode, nama, durasi detik), aktif/nonaktif | |
| F05 | Customer Master | CRUD customer, aktif/nonaktif | |
| F06 | Product / SKU | CRUD SKU, relasi opsional ke customer, aktif/nonaktif | |
| F07 | Part Cost | Biaya per part: rate/detik × durasi, currency, effective date, riwayat | |
| F08 | Approval Part Cost | Submit, approve, reject, recall, revise; approver tidak boleh sama dengan submitter | |
| F09 | BOM | BOM berversi per SKU: line part, adjustment %, activate, discard, copy | |
| F10 | BOM cascade | Approval biaya baru otomatis membuat/memperbarui draft BOM yang terdampak | |
| F11 | Global Cost Change | Naik/turun biaya massal (%) untuk banyak part, hasilnya draft Part Cost | |
| F12 | Dashboard Approval | Ringkasan status, antrian pending, aktivitas terbaru, aktivitas saya | |
| F13 | Notifikasi | Notifikasi in-app real-time dan auto-refresh daftar (SignalR) | |
| F14 | Export Excel | Part, Customer, SKU, Part Cost, BOM, Global Change (mengikuti filter) | |

## 3. Aturan bisnis per fitur

**F03 Permission**
- 8 modul: PartMaster, PartCost, CustomerMaster, ProductSku, Bom, UserMgmt, RoleMgmt, GlobalChange.
- 9 action: View, Create, Edit, Deactivate, Submit, Approve, Reject, Activate, Discard.
- Permission disalin dari role saat user dibuat atau role-nya diganti. Perubahan permission role tidak otomatis turun ke user.
- Permission user Admin dan system role tidak bisa diubah. Admin aktif terakhir tidak bisa dinonaktifkan.

**F04–F06 Master data**
- Deaktivasi diblokir jika masih dipakai: Part (ada di BOM Active), Customer (punya SKU Active), SKU (punya BOM Active).

**F07–F08 Part Cost**
- Status: `Draft → PendingApproval → Active → Superseded`; `PendingApproval → Rejected → Draft`.
- `UnitCost = round(UnitCostPerSecond × DurationSeconds, 4)`, tidak diinput manual.
- Hanya satu cost Active per part; approve cost baru men-supersede yang lama.
- Hanya Draft yang bisa diedit; recall hanya oleh submitter.
- Mengubah durasi part tidak menghitung ulang cost yang sudah ada.

**F09 BOM**
- Status: `Draft → Active → Superseded`; hanya satu Active per SKU.
- Line menunjuk ke record Part Cost tertentu (bukan ke Part), sehingga harga terkunci sejak line ditambahkan.
- Part hanya bisa ditambahkan jika punya cost Active, dan tidak boleh duplikat dalam satu BOM.
- `Total = Σ UnitCost × (1 + Adjustment% / 100)`, adjustment ≥ 0.
- Tidak ada quantity per line: setiap part dihitung satu kali.

**F10 BOM cascade**
- Dipicu saat approve. Untuk tiap BOM Active yang memuat part tersebut: draft SKU yang sudah ada di-update, jika belum ada dibuatkan draft versi baru.
- BOM Active tidak berubah sampai draft diaktifkan manual.

**F11 Global Cost Change**
- Status: `Draft → Applied / Cancelled`.
- Apply hanya membuat Part Cost **Draft**; tiap draft tetap harus submit dan approve.

## 4. Model data

| Entitas | Relasi utama |
|---------|--------------|
| Part | 1–N PartCost |
| PartCost | 1–N BomLine |
| Customer | 1–N Sku |
| Sku | 1–N Bom |
| Bom | 1–N BomLine |
| GlobalChange | 1–N GlobalChangeItem (merujuk Part dan PartCost sumber) |
| User | N–1 Role, 1–N UserPermission, 1–N Notification |
| Role | 1–N RolePermission |
| Permission | dipakai RolePermission dan UserPermission |

## 5. Celah yang perlu diketahui sebelum merge

| # | Temuan | Dampak |
|---|--------|--------|
| G1 | Wajib ganti password (`MustChangePassword`) tidak ditegakkan, dan UI ganti password tidak ada | Password sementara bisa dipakai terus |
| G2 | Cache permission (sliding 5 menit) tidak di-invalidate saat permission diubah | Hak yang dicabut tetap berlaku selama user aktif memakai aplikasi |
| G3 | Endpoint dashboard hanya butuh login, tanpa cek permission | User tanpa `PartCost.View` tetap bisa melihat data biaya |
| G4 | FluentValidation didaftarkan tetapi tidak pernah dipanggil | Validasi format dan panjang input (mis. Part Code) tidak jalan |
| G5 | Cascade tidak meng-update draft BOM milik SKU yang belum punya BOM Active berisi part itu | Draft memakai harga lama; berbeda dari CR-BOM-004 |
| G6 | Global Change memakai modul permission sendiri, bukan PartCost seperti di PRD | Role non-admin perlu diberi permission GlobalChange; keputusan owner masih terbuka |
| G7 | Test hanya unit test untuk Create Part, Activate BOM, Approve Part Cost; project integration test kosong | Regresi saat merge sulit terdeteksi |

## 6. Saran urutan merge

Urutan mengikuti dependensi data:

1. **Fondasi:** F01–F03. Kalau main project sudah punya auth/RBAC, pakai milik main project dan cukup petakan modul + action PCMS.
2. **Master data:** F04–F06. Cek bentrok dengan entitas Part, Customer, atau Product yang sudah ada (kode unik, field tambahan).
3. **Inti costing:** F07, F08.
4. **BOM:** F09, lalu F10.
5. **Tambahan:** F11–F14, bisa diambil satu per satu.

Yang paling khas dari PCMS dan layak dibawa: F07–F11.
