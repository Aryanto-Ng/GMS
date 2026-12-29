# Desain UI — Costing FG

| Atribut | Nilai |
|---|---|
| FSD | `docs/FSD/Costing.md` v1.0 |
| Fondasi | `docs/Design/_Foundation-UI.md`; acuan visual `docs/Design.md` v2.1 |
| Render Mode | Semua **Interactive Server** |
| Mock-up | `docs/Design/mockup/index.html` (skrip `costing.js`); buka `index.html#cost-list`, `#cost-draft`, `#cost-appr`, `#cost-mass`, `#fg-tarif`, `#wo-release` |

---

## 1. Halaman dan Rute

| Layar | Rute | ID tab | Izin |
|---|---|---|---|
| Daftar Costing | `/costing` | `costing:list` | `Costing.View` |
| Costing baru | `/costing/baru` | `costing:baru` | `Costing.Create` |
| Detail / ubah / approval | `/costing/{kode}` | `costing:{kode}` | `Costing.View` (aksi sesuai izin) |
| Daftar Perubahan Biaya Massal | `/costing/massal` | `cost-mass:list` | `Costing.GlobalChange.View` |
| Perubahan massal (buat / detail) | `/costing/massal/{kode atau baru}` | `cost-mass:{kode}` | `.View` / `.Create` / `.Apply` |

Menu: **Master Data → grup Costing** (ikon `Calculator`): item **Daftar Costing**, **Perubahan Biaya Massal**; aksi **Buat Costing**.

---

## 2. Status

| Status | Label | Badge |
|---|---|---|
| Draft | Draft | biru `t-proc` |
| PendingApproval | Pending Approval | kuning `t-prog` |
| Approved, belum berlaku | Terjadwal | biru `t-proc` |
| Approved, berlaku hari ini | Active | hijau `t-ok` |
| Approved, sudah diganti | Superseded | abu `t-obs` |
| Rejected | Rejected | oranye `t-warn` |
| Cancelled / Discarded | Cancelled / Discarded | abu `t-obs` |

`Stepper`: **Draft → Pending Approval → Approved**. Pada Rejected, Cancelled, dan Discarded stepper disembunyikan; badge di PageHeader cukup.

Badge selalu disertai tanggal bila relevan: "Terjadwal · mulai 1 Feb 2027".

---

## 3. Daftar Costing (`costing:list`)

```
Master Data / Costing
Daftar Costing                                    [⤓ Ekspor Excel] [⊕ Buat Costing]
┌ DataList ─────────────────────────────────────────────────────────────────────┐
│ [🔍 Cari FG atau kode costing]  [Customer▾]  [Reset]                           │
│ (Semua) (Draft 3) (Pending Approval 2) (Terjadwal 1) (Active 40) (Rejected 1)  │
│ (Tanpa tarif berlaku 4)                                                        │
│ Kode             FG                 Versi  Status      Mulai berlaku  Diajukan │
│ CST-KMJ-001-v3   KMJ-001 Kemeja     3      Terjadwal   1 Feb 2027     Siti     │
│ Menampilkan 25 dari 51                                             ‹ 1 2 3 ›   │
└────────────────────────────────────────────────────────────────────────────────┘
```
- Primary: **Buat Costing**.
- Chip **Tanpa tarif berlaku** menampilkan baris per FG (belum ada versi berlaku) dengan tautan **Buat costing**.
- Kosong: "Belum ada costing" + **Buat costing pertama** (bila berhak).

---

## 4. Costing Baru

`Dialog` 480px: `LookupSelect` FG (hanya FG aktif yang punya Size Berlaku dan langkah Internal), keterangan sumber salinan ("Disalin dari versi 3"), tombol [Batal] [Buat Draft]. Bila FG sudah punya versi terbuka: `MessageBar` info + tautan **Buka versi tersebut**, tombol Buat nonaktif.

---

## 5. Detail Costing (`costing:{kode}`)

### 5.1 Tata letak

```
Master Data / Costing / CST-KMJ-001-v3
CST-KMJ-001-v3 · Kemeja  [Draft]                          [Buang] [➤ Ajukan Approval]
(Stepper) ● Draft ── ○ Pending Approval ── ○ Approved
[MessageBar sesuai kondisi]
┌ Informasi ───────────────────────────────────────────────────────────────────┐
│ FG KMJ-001 · Versi 3 · Tanggal mulai berlaku* [01/02/2027]  Catatan [______]  │
└───────────────────────────────────────────────────────────────────────────────┘
┌ Waktu standar (detik) ────────────────────────────────────────────────────────┐
│ Proses        Rate/detik  Adj %   S          M          L          Isi semua  │
│ Jahit         [5     ]    [0  ]   [110   ]   [120   ]   [130   ]   [↦]        │
│                                   Rp 550     Rp 600     Rp 650                │
│ Pasang kerah  [5     ]    [0  ]   [ 90   ]   [ 90   ]   [ 95   ]   [↦]        │
│                                   Rp 450     Rp 450     Rp 475                │
│ Total per pcs                     Rp 1.000   Rp 1.050   Rp 1.125              │
└───────────────────────────────────────────────────────────────────────────────┘
Belum ada perubahan                                          [Batal] [Simpan Draft]
```

- Grid memakai pola **Grid input** (`QtyGrid` mode desimal): baris = proses internal (urut routing), kolom = Size. Baris kedua tiap sel = **tarif hasil** (hanya baca). Kolom Proses, Rate, Adj, dan header lengket; gulir horizontal di dalam kartu.
- **Isi semua size** (tombol ikon per baris) membuka isian kecil: nilai detik → diterapkan ke semua size baris itu.
- Tarif dan total dihitung ulang saat mengetik sebagai pratinjau; nilai resmi dihitung server saat simpan.
- Tanpa izin `Costing.Edit` atau status bukan Draft: semua sel teks biasa, footer disembunyikan.

### 5.2 Aksi per status (satu primary)

| Status | Aksi header | Primary |
|---|---|---|
| Draft | Buang (bahaya) · Ajukan Approval | **Ajukan Approval** |
| Pending Approval, pengguna berhak memutuskan | Tolak (bahaya) · Setujui | **Setujui** |
| Pending Approval, submitter tanpa hak memutuskan | Tarik Kembali | – |
| Rejected | Revisi | **Revisi** |
| Terjadwal | Batalkan Jadwal (bahaya) | – |
| Active | Buat Versi Baru | **Buat Versi Baru** |
| Superseded, Cancelled, Discarded | – | – |

- Tombol footer **Simpan Draft** bergaya default (primary sudah dipakai header).
- **Ajukan Approval** nonaktif dengan tooltip bila ada perubahan belum disimpan atau sel belum lengkap.
- Submitter yang bukan Administrator tidak melihat Setujui dan Tolak pada ajuannya sendiri; `MessageBar` info: "Ajuan Anda harus disetujui pengguna lain."
- Administrator pada ajuannya sendiri melihat Tarik Kembali (default), Tolak, dan Setujui.
- Bila versi terbuka lain sudah ada, **Buat Versi Baru** nonaktif dengan tooltip.

### 5.3 Mode approval (status Pending Approval)

- `MessageBar` info: "Diajukan oleh Siti pada 28 Des 2026 14:10. Berlaku mulai 1 Feb 2027."
- `StatTile` per ringkasan: **Perubahan rata-rata per pcs**, **Sel berubah**, **Dibandingkan dengan** (versi n).
- Grid dengan chip **Perbandingan** (bawaan) / **Nilai baru**. Sel perbandingan:
  ```
  120 → 130 dtk
  Rp 600 → Rp 650
  ▲ +50 (+8,3%)
  ```
  Sel berubah berlatar `--brand-t`; arah ditunjukkan dengan ▲▼ dan tanda +/−, bukan warna status. Baris Total dibandingkan dengan cara yang sama.
- Belum ada versi pembanding: kolom lama "—" dan `MessageBar` info "Versi pertama untuk FG ini".
- Susunan tidak cocok dengan routing atau size (AC-CS-09): `MessageBar` error berisi selisihnya; **Setujui** nonaktif.

---

## 6. Dialog

| Dialog | Lebar | Isi |
|---|---|---|
| Ajukan Approval | 480px | FG, versi, tanggal mulai, total per size. [Batal] [Ajukan Approval] |
| Setujui | **720px** (pratinjau dampak) | Total per size lama → baru, tanggal mulai, catatan "WO yang dirilis mulai tanggal ini memakai tarif baru". Bila tanggal sudah lewat: `MessageBar` peringatan "Tarif akan berlaku mulai hari ini". [Batal] [Setujui Costing] |
| Tolak | 480px | Alasan wajib. [Batal] [Tolak Costing] (bahaya) |
| Batalkan Jadwal | 480px | Alasan wajib, keterangan tarif yang tetap berlaku. Tombol bahaya |
| Buang | 480px | "Draft tidak dapat dikembalikan". Tombol bahaya |

---

## 7. Perubahan Biaya Massal

`Stepper`: **Pilih → Pratinjau → Terapkan**.

```
Perubahan Biaya Massal  [Draft]                              [Batalkan] [✓ Terapkan]
┌ Kriteria ─────────────────────────────────────────────────────────────────────┐
│ Persentase*  [ +10 ] %     Tanggal mulai berlaku* [01/03/2027]                 │
│ Alasan*      [______________________________________________]                   │
│ Customer [Semua▾]  Jenis FG [Semua▾]  Proses [Semua▾]                          │
│                                              [Simpan Draft] [↻ Buat Pratinjau] │
└────────────────────────────────────────────────────────────────────────────────┘
┌ Pratinjau ────────────────────────────────────────────────────────────────────┐
│ (Terdampak 34) (Dilewati 6)                                  [🔍 Cari FG]      │
│ ☑ FG        Proses   Rate lama → baru   Total per pcs (rentang size)           │
│ Menampilkan 25 dari 34                                                         │
└────────────────────────────────────────────────────────────────────────────────┘
```
- Chip **Dilewati** menampilkan FG beserta alasan (AC-CS-15), badge oranye.
- **Terapkan** nonaktif sampai pratinjau sesuai kriteria terbaru. Kriteria diubah: `MessageBar` peringatan "Buat ulang pratinjau".
- Tanpa izin `Costing.View`: tombol **Buat Pratinjau** tidak tampil dan `MessageBar` peringatan menjelaskan alasannya (kriteria tetap dapat disimpan sebagai draft).
- Konfirmasi (`Dialog` 480px): "34 draft costing akan dibuat. Setiap draft tetap harus diajukan dan disetujui."
- Setelah Applied: hanya baca, daftar draft hasil dengan status dan tautan (dibuka di tab).
- Daftar: pencarian, chip Draft/Applied/Cancelled, Ekspor Excel.

---

## 8. Riwayat per FG

Pada detail FG (`master:fg:{kode}`), tab **Tarif** menjadi hanya-baca. Lihat bagian "Revisi Costing" di `MasterData-UI.md`.

---

## 9. State UI

| Layar | Loading | Kosong | Error |
|---|---|---|---|
| Daftar | Skeleton 8 baris | "Belum ada costing" / filter kosong + Reset | `MessageBar` error + Coba lagi |
| Detail | Skeleton header + grid | – | 404 "Data tidak ditemukan"; 409 konkurensi = `MessageBar` peringatan + Muat ulang, isian dipertahankan |
| Simpan Draft | Spinner pada tombol | – | Ringkasan `MessageBar` + sel bermasalah ditandai |
| Pratinjau massal | Skeleton tabel | "Tidak ada FG yang cocok" | `MessageBar` error + Coba lagi |
| Terapkan | Spinner pada tombol dialog | – | Tidak ada draft dibuat; pesan penyebab |

Galat sel: "Waktu harus lebih dari 0", "Maksimal 2 desimal", "Rate maksimal 5 desimal". Sel kosong: oranye + ikon.

Titik **belum disimpan** pada tab: form costing dan kriteria perubahan massal.

Alert tab: **oranye** pada costing Rejected.

---

## 10. Aksesibilitas

- Grid `role="grid"`; nama sel "Jahit, size M, waktu standar detik"; tarif hasil terhubung lewat `aria-describedby`.
- Perbandingan dibacakan sebagai "naik 50 rupiah, 8,3 persen" (teks tersembunyi), tidak bergantung pada ▲▼.
- Perubahan total saat mengetik diumumkan `aria-live="polite"` setelah jeda, bukan tiap ketukan.
- Kontras, fokus, dan keyboard mengikuti Fondasi bagian 11.

---

## 11. Catatan untuk Architect/Frontend

- Perlu dari server: perbandingan per sel terhadap versi Approved terbaru, daftar ketidakcocokan routing/size, pratinjau massal berpaging beserta alasan dilewati, hitungan chip.
- Penentuan boleh tidaknya Setujui/Tolak (termasuk pengecualian Administrator) dikirim server sebagai daftar aksi yang diizinkan; UI tidak menebak dari nama role.
- Format input memakai `id-ID`; nilai dikirim Invariant.
- Kunci resource ID/EN untuk chrome; teks modul ID dahulu.

---

## Komponen dan Token (Design.md)

- **Komponen:** `PageHeader`, `MessageBar`, `StatusBadge`, `Stepper`, `StatTile`, `DataList`, `Dialog` (480px, 720px), `ToastHost`, `LookupSelect`, `TextField`, `QtyGrid` (mode desimal dengan baris tarif hasil).
- **Token:** `--brand`, `--brand-t`, `--fg1`/`--fg2`/`--fg3`, `--s1`/`--s2`/`--s3`, `--bg2`/`--bg3`, kelas badge `t-proc`/`t-prog`/`t-ok`/`t-obs`/`t-warn`.
- **Komponen baru:** tidak ada. Sel dua atau tiga baris adalah varian `QtyGrid`.
- **Deviasi:** tidak ada.
