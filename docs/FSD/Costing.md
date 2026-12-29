# FSD — Costing FG

| Atribut | Nilai |
|---|---|
| Modul | Costing |
| Versi | 1.0 (Disetujui user 2026-12-28) |
| Tipe | Modul Baru (merge fitur Synapse PCMS) |
| Penulis | System Analyst |
| Fase | 1 |
| Dependensi | Access Management, Master Data (FG, Routing, Size, Process) |
| Dipakai oleh | Work Order dan Payroll Borongan (lewat tarif FG), Beranda, Notifikasi |
| Sumber | `docs/FSD/PCMS-Feature-Inventory.md` (F07 s.d. F11, F14) |

---

## 1. Business Objective

Upah borongan per proses dihitung dari **waktu standar**, bukan angka yang diketik langsung, dan setiap perubahannya **disetujui** sebelum berlaku. Costing dapat disiapkan lebih awal dengan **tanggal mulai berlaku** beberapa hari, minggu, atau bulan ke depan.

`Tarif = Rate per detik × Waktu standar (detik) × (1 + Adjustment% / 100)`

Tarif yang disetujui menjadi **tarif resmi FG** dan dipakai Work Order serta Payroll seperti sekarang.

### Pemetaan dari PCMS

| PCMS | GMS |
|---|---|
| Part (dengan durasi) | Langkah routing FG (Process), waktu standar per size |
| SKU | FG (1 SKU = 1 FG) |
| Part Cost + BOM | Satu dokumen **Costing FG** berversi |
| BOM cascade | Tidak diperlukan (biaya dan daftar proses ada di dokumen yang sama) |
| Global Cost Change | Perubahan Biaya Massal |

### Di Luar Scope
- Biaya material, harga jual, margin, dan jasa vendor.
- Mata uang selain Rupiah.
- Tanggal mulai berlaku mundur (backdate).
- Approval bertingkat.
- Impor CSV costing.
- Override permission per user (PCMS F03).

---

## 2. Konsep Kunci

### 2.1 Costing FG
- Satu dokumen per FG per versi (versi 1, 2, 3, …). Kode otomatis `CST-{KodeFG}-v{n}`.
- Berisi satu baris per **langkah routing bertipe Internal**, dengan Rate per detik, Adjustment %, dan waktu standar untuk **setiap Size Berlaku**.
- Langkah bertipe Vendor tidak ikut.
- **Total per size** = jumlah tarif seluruh baris pada size itu.
- Setiap versi memiliki **Tanggal Mulai Berlaku**. Tarif FG pada suatu tanggal = versi Approved dengan tanggal mulai berlaku terbaru yang ≤ tanggal itu.
- Tarif dipilih menurut **tanggal rilis WO**, lalu di-snapshot. WO yang sudah dirilis tidak berubah walaupun versi baru mulai berlaku.

### 2.2 Perhitungan
- Waktu standar: detik, > 0, maksimal 2 desimal.
- Rate per detik: Rupiah, > 0, maksimal 5 desimal.
- Adjustment %: ≥ 0, bawaan 0, maksimal 2 desimal.
- Tarif dihitung sistem, tidak diketik, dibulatkan ke 5 desimal (setengah ke atas menjauhi nol).
- Contoh: rate Rp 5, jahit 120 detik, adjustment 0% = Rp 600. Pasang kerah 90 detik = Rp 450. Total per pcs = Rp 1.050.

### 2.3 Status

| Dari → Ke | Aksi | Permission | Catatan |
|---|---|---|---|
| (baru) → Draft | Buat | `Costing.Create` | |
| Draft → PendingApproval | Submit | `Costing.Submit` | Semua sel wajib lengkap |
| PendingApproval → Draft | Recall | `Costing.Submit` | Hanya oleh submitter |
| PendingApproval → Approved | Approve | `Costing.Approve` | Berlaku mulai Tanggal Mulai Berlaku |
| PendingApproval → Rejected | Reject | `Costing.Reject` | Alasan wajib |
| Rejected → Draft | Revisi | `Costing.Edit` | |
| Draft → Discarded | Buang | `Costing.Discard` | Permanen |
| Approved (Terjadwal) → Cancelled | Batalkan jadwal | `Costing.Approve` | Hanya sebelum mulai berlaku, alasan wajib |

Status Approved ditampilkan menurut tanggal (dihitung sistem, tanpa aksi pengguna):

| Tampilan | Arti |
|---|---|
| **Terjadwal** | Tanggal mulai berlaku masih di depan |
| **Active** | Versi yang berlaku hari ini |
| **Superseded** | Sudah digantikan versi yang lebih baru |

Per FG hanya boleh ada **satu versi terbuka** (Draft, PendingApproval, atau Rejected). Versi Terjadwal boleh lebih dari satu.

### 2.4 Perubahan Biaya Massal
Menaikkan atau menurunkan **Rate per detik** sekian persen untuk banyak FG sekaligus. Status: `Draft → Applied` atau `Cancelled`. Apply hanya membuat Costing **Draft**; setiap draft tetap harus di-submit dan disetujui.

---

## 3. User Stories

| ID | Sebagai | Saya ingin | Agar |
|---|---|---|---|
| US-CS-01 | Staf | mengisi waktu standar dan rate per proses untuk sebuah FG | tarif terhitung otomatis |
| US-CS-02 | Staf | mengajukan costing untuk disetujui | tarif baru diperiksa sebelum berlaku |
| US-CS-03 | Manajer | menyetujui atau menolak costing sambil melihat selisih dari versi aktif | upah yang berlaku terkendali |
| US-CS-04 | Staf | melihat riwayat versi costing sebuah FG | dapat menelusuri perubahan tarif |
| US-CS-05 | Staf | menaikkan rate banyak FG sekaligus | tidak mengubah satu per satu |
| US-CS-06 | Staf | mengekspor costing ke Excel | dipakai untuk analisis |

---

## 4. Acceptance Criteria

### 4.1 Penyusunan
- **AC-CS-01** Costing baru hanya dapat dibuat untuk FG aktif yang memiliki Size Berlaku dan minimal 1 langkah Internal.
- **AC-CS-02** Draft baru disalin dari versi Approved terbaru, termasuk yang Terjadwal (waktu, rate, adjustment). Bila belum ada, rate diisi dari rate bawaan Process dan waktu kosong.
- **AC-CS-03** Grid Proses × Size untuk waktu standar, dengan aksi "Isi semua size dengan nilai ini" per baris. Tarif per sel dan total per size tampil langsung.
- **AC-CS-04** Draft boleh belum lengkap saat disimpan. Submit ditolak bila ada sel kosong atau tidak valid, dengan daftar sel bermasalah.
- **AC-CS-05** Hanya versi Draft yang dapat diedit.
- **AC-CS-05a** Tanggal Mulai Berlaku wajib saat submit, tidak boleh sebelum hari ini, dan harus **setelah** tanggal mulai berlaku versi Approved terbaru. Untuk memajukan atau mengganti versi Terjadwal, batalkan jadwalnya lebih dulu. "Hari ini" memakai zona waktu aplikasi.
- **AC-CS-06** Bila routing atau Size Berlaku FG berubah, Draft disesuaikan saat dibuka (baris atau kolom ditambah kosong, atau dihapus) dengan pemberitahuan.

### 4.2 Approval
- **AC-CS-07** Approver **tidak boleh sama** dengan submitter. **Pengecualian: pengguna ber-role Administrator** boleh menyetujui atau menolak costing yang ia submit sendiri.
- **AC-CS-08** Halaman approval menampilkan perbandingan per sel dan per total terhadap versi Approved terbaru (nilai lama, nilai baru, selisih, persen), beserta Tanggal Mulai Berlaku.
- **AC-CS-09** Approve ditolak bila susunan baris dan size tidak lagi cocok dengan routing dan Size Berlaku FG saat ini. Costing harus di-recall atau ditolak lalu diperbarui.
- **AC-CS-10** Approve bersifat atomik: status, audit log, dan notifikasi tercatat bersamaan. Bila disetujui setelah Tanggal Mulai Berlaku lewat, tanggal tersebut digeser ke tanggal persetujuan (approver diberi tahu di dialog); tidak ada tarif yang berlaku mundur.
- **AC-CS-11** WO yang sudah dirilis tidak berubah. WO yang dirilis memakai versi yang berlaku **pada tanggal rilis** (snapshot, FSD Work Order AC-WO-10), termasuk bila versi baru sudah disetujui tetapi belum mulai berlaku. Perhitungan Payroll tidak berubah caranya.
- **AC-CS-12** Versi Approved, Cancelled, dan Discarded tidak dapat diubah. Tidak ada penghapusan.
- **AC-CS-13** Dua pengguna memproses versi yang sama bersamaan: hanya satu yang berhasil.

### 4.3 Perubahan Biaya Massal
- **AC-CS-14** Pengguna memilih FG (filter: customer, jenis) dan proses, lalu mengisi persentase (lebih besar dari −100, bukan 0), **Tanggal Mulai Berlaku**, dan alasan.
- **AC-CS-15** Pratinjau menampilkan rate dan tarif lama serta baru, dan daftar FG yang **dilewati** beserta alasannya: belum punya versi Approved, versi terbaru tanpa waktu standar (hasil migrasi), sudah punya versi terbuka, atau sudah punya jadwal pada atau setelah tanggal yang dipilih.
- **AC-CS-16** Apply membuat satu Costing Draft per FG terdampak, ditandai berasal dari perubahan massal. Atomik.
- **AC-CS-17** Perubahan massal berstatus Draft dapat diedit atau dibatalkan. Status Applied dan Cancelled permanen.

### 4.4 Daftar, Riwayat, dan Ekspor
- **AC-CS-18** Daftar costing: pencarian FG, filter status, penanda FG tanpa versi yang berlaku.
- **AC-CS-19** Riwayat per FG menampilkan semua versi beserta Tanggal Mulai Berlaku, submitter, approver, waktu, dan alasan tolak atau batal.
- **AC-CS-20** Ekspor Excel (ClosedXML) untuk daftar costing dan perubahan massal, mengikuti filter. Angka disimpan sebagai angka.

### 4.5 Migrasi Data Awal
- **AC-CS-21** Tarif FG yang sudah ada dibuat menjadi **versi 1 berstatus Approved**, berlaku sejak tanggal migrasi, berpenanda "Migrasi", tanpa waktu standar dan rate. Nilai tarif tidak berubah.
- **AC-CS-22** Draft yang disalin dari versi migrasi wajib diisi waktu standarnya sebelum di-submit.

---

## 5. Permission

| Resource | Action |
|---|---|
| Costing | View, Create, Edit, Submit, Approve, Reject, Discard, Export |
| Costing.GlobalChange | View, Create, Apply, Cancel, Export |

Usulan Role: **Staf** = View, Create, Edit, Submit, Discard. **Manajer** = View, Approve, Reject, Export. **Administrator** = semua. `Costing.View` berarti dapat melihat tarif. Pratinjau Perubahan Biaya Massal menampilkan rate dan tarif, sehingga mewajibkan `Costing.GlobalChange.Create` **dan** `Costing.View` (keputusan user 2026-12-29).

---

## 6. Data Dictionary (Konsep)

| Entitas | Atribut utama |
|---|---|
| **Costing** | FG, Versi, Kode, Status, Tanggal Mulai Berlaku, Asal (Manual, Massal, Migrasi), Catatan, SubmittedBy/At, DecidedBy/At, Alasan tolak, rowVersion |
| **CostingLine** | Costing, Process, Rate per detik, Adjustment % |
| **CostingCell** | CostingLine, Size, Waktu standar (detik), Tarif (5 desimal) |
| **GlobalChange** | Kode, Persentase, Tanggal Mulai Berlaku, Alasan, Filter, Status, AppliedBy/At |
| **GlobalChangeItem** | GlobalChange, FG, Costing sumber, Costing hasil, keterangan bila dilewati |
| **Process** (tambahan) | Rate per detik bawaan (opsional) |

---

## 7. Render Mode (Frontend)

| Halaman | Render Mode | Alasan |
|---|---|---|
| Daftar costing, riwayat FG | **Interactive Server** | Filter dan paging dinamis |
| Formulir costing (grid Proses × Size) | **Interactive Server** | Tarif dan total dihitung langsung |
| Halaman approval | **Interactive Server** | Perbandingan dan dialog alasan |
| Perubahan Biaya Massal | **Interactive Server** | Pratinjau sebelum apply |
| Ekspor Excel | **Interactive Server** (unduhan lewat endpoint) | Unduhan berkas |

---

## 8. Edge Cases & Error Handling

| # | Kasus | Perilaku |
|---|---|---|
| E1 | Langkah Internal atau Size baru ditambahkan ke FG setelah costing disetujui | Sel tarif kosong, FG Belum Siap sampai versi costing baru disetujui |
| E2 | Langkah atau Size dihapus dari FG | Tarif terkait dihapus (perilaku Master Data); versi costing lama tetap utuh sebagai riwayat |
| E3 | FG dinonaktifkan saat ada versi terbuka | Submit dan approve ditolak; versi dapat di-recall atau dibuang |
| E4 | Administrator satu-satunya submit lalu approve | Diizinkan (AC-CS-07), tercatat di audit log |
| E5 | Manajer mencoba menyetujui ajuannya sendiri | Ditolak server |
| E6 | Perubahan massal menghasilkan rate 0 setelah pembulatan | Baris ditolak pada pratinjau |
| E7 | Rate bawaan Process berubah | Hanya memengaruhi draft baru yang belum punya versi Approved |
| E8 | Koneksi terputus saat approve | Transaksi atomik; status diperiksa ulang setelah tersambung |
| E9 | FG baru, costing pertama masih Terjadwal | FG Belum Siap sampai tanggal mulai berlaku |
| E10 | Routing atau Size berubah saat ada versi Terjadwal | Sel yang tidak tercakup dianggap kosong saat versi itu berlaku (FG Belum Siap); batalkan jadwal lalu buat versi baru |

---

## 9. Non-Functional Requirements

- Perhitungan memakai tipe desimal, tanpa floating point.
- Permission dan aturan approver diperiksa di server. Rate dan tarif tidak dikirim ke pengguna tanpa izin.
- Semua perubahan status tercatat di audit log.

---

## 10. Asumsi & Pertanyaan Terbuka

| # | Asumsi / Pertanyaan | Status |
|---|---|---|
| Q1 | Part PCMS = proses per FG; hasil costing menjadi dasar upah | **Disetujui** |
| Q2 | Waktu standar per size; rate bawaan per Process, dapat diubah di costing | **Disetujui** |
| Q3 | Approval per FG; Adjustment % per proses | **Disetujui** |
| Q4 | Approver ≠ submitter, kecuali Administrator | **Disetujui** |
| Q5 | Upah dibayar per proses yang dikerjakan | **Disetujui** |
| Q6 | Tarif memakai effective date; costing dapat disiapkan untuk masa depan | **Disetujui** |
| Q7 | Perubahan massal menaikkan rate per detik, bukan tarif hasil | **Disetujui** |
| Q8 | Satu versi terbuka per FG; FG yang sudah punya versi terbuka dilewati oleh perubahan massal | **Disetujui** |
| Q9 | Waktu standar maksimal 2 desimal | **Disetujui** |
| Q10 | Versi tarif dipilih menurut **tanggal rilis WO**, bukan tanggal kerja output. Rilis WO adalah persetujuan WO; tidak ada langkah approve WO terpisah | **Disetujui** |
