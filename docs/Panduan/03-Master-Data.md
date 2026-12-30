# 3. Master Data

## Urutan pengisian awal

1. **Satuan**, **Kategori Material**, lalu **Material**
2. **Size**, **Color**, **Process**
3. **Customer**, **Vendor**, **Pekerja**
4. **Finished Goods**: data umum → Size Berlaku → routing
5. **Costing** untuk tiap FG ([panduan 4](04-Costing.md))

## Cara kerja daftar master

- **Tambah** / **Ubah** membuka formulir; klik **Simpan**.
- **Nonaktifkan:** data tidak dihapus dan tetap muncul di dokumen lama, tetapi tidak bisa dipilih untuk dokumen baru. Penonaktifan bisa ditolak bila data masih dipakai.
- Kode harus unik (huruf besar dan kecil dianggap sama) dan terkunci setelah dipakai.
- Kode Customer, Vendor, dan Pekerja dibuat otomatis.
- **Ekspor Excel** tersedia pada Customer, Process, dan FG.

| Data | Isian penting | Catatan |
|---|---|---|
| Size | Kode, Nama, Urutan tampil | Urutan menentukan susunan kolom di semua grid |
| Color | Kode, Nama, warna hex | Hex opsional, format `#RRGGBB` |
| Process | Kode, Nama, Tipe | Tipe **Internal** atau **Vendor**, terkunci setelah dipakai di routing. Proses Internal dapat diberi **rate per detik bawaan** |
| Material | Kode, Nama, Kategori, Satuan, Spesifikasi | |
| Customer | Nama, Kontak, Telepon, Alamat | |
| Vendor | Nama, Jenis layanan, Kontak | |
| Pekerja | Nama, Tanggal masuk, Proses utama | |

Customer **STOK INTERNAL** sudah disediakan untuk produksi tanpa pesanan customer.

## Finished Goods (FG)

Menu: **Master Data → Finished Goods**

1. Klik **Tambah FG**. Isi Kode, Nama, Jenis, Customer (opsional), lalu simpan.
2. Tab **Size Berlaku:** centang size yang diproduksi (minimal satu), **Simpan Size**.
3. Tab **Routing:** tambahkan proses, atur urutan dengan **↑ ↓**, **Simpan routing**.
4. Tab **Tarif:** hanya baca. Tarif berasal dari Costing yang disetujui; dari sini Anda bisa **Buat Costing** atau membukanya.
5. Tab **Kesiapan:** periksa hal yang masih kurang. FG harus **Siap Produksi** agar WO-nya bisa dirilis.

**Salin dari FG lain** menyalin routing (ada pratinjau dan konfirmasi bila menimpa). Waktu dan rate menjadi **Draft Costing** yang tetap harus disetujui.

Kode FG terkunci setelah FG punya Size, routing, atau costing. Menghapus size atau proses yang bertarif meminta konfirmasi.

## Impor CSV

Menu: **Master Data → Impor** (FG, Material, Pekerja). Langkah: **Unduh template → Unggah → Periksa → Konfirmasi**.

- UTF-8, pemisah koma atau titik koma, maksimal 2.000 baris dan 2 MB.
- Judul kolom harus sama persis dengan template.
- Bila ada satu baris galat, tidak ada yang diimpor.
- Impor yang sudah dikonfirmasi tidak dapat dibatalkan.

| Jenis | Kolom |
|---|---|
| Material | `code,name,category_code,uom_code,description` |
| FG | `code,name,kind,customer_code,notes,sizes` (size dipisah `\|`, contoh `S\|M\|L\|XL`) |
| Pekerja | `name,join_date,main_process_code,notes` (tanggal `2026-01-15`) |
