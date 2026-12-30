# 2. Administrasi

Pengelolaan pengguna, role, dan audit log hanya untuk **Administrator**.

## Role dan hak akses

Menu: **Administrasi → Role & Hak Akses**

1. Klik tambah role, isi **Nama** dan deskripsi.
2. Centang izin pada matriks (baris = data, kolom = aksi). Tersedia pencarian, centang **Semua** per baris, dan **Hanya baca** per kelompok.
3. Klik **Simpan**, periksa ringkasan perubahan, lalu konfirmasi.

Memilih aksi apa pun otomatis menyertakan izin **Melihat**. Izin pengguna, role, dan audit log tidak dapat diberikan ke role lain.

Usulan pembagian (sesuaikan dengan organisasi Anda):

| Role | Izin utama |
|---|---|
| Staf Comfi | Master Data, Costing (buat, ubah, ajukan, buang), PO, WO, Pengiriman |
| Manajer | Costing (lihat, setujui, tolak, ekspor), laporan |
| Admin Produksi | Output, Vendor, Serah Terima, Pekerja |
| Gudang | Serah Terima, Stok FG |
| Payroll | Penggajian |

## Pengguna

Menu: **Administrasi → Pengguna**

**Menambah:** klik **Tambah Pengguna**, isi Username, Nama lengkap, Role, dan Password awal (bisa **Buat otomatis** lalu **Salin**). Sampaikan password ke orangnya lewat jalur yang aman.

| Tindakan | Kapan dipakai |
|---|---|
| Reset Password | Pengguna lupa password; wajib ganti saat login berikutnya |
| Buka Kunci | Akun terkunci karena salah password |
| Akhiri Sesi | Perangkat hilang atau lupa keluar |
| Nonaktifkan / Aktifkan | Karyawan keluar atau kembali |

Administrator terakhir tidak dapat dinonaktifkan, dan Anda tidak dapat menonaktifkan akun sendiri.

## Audit Log

Menu: **Administrasi → Audit Log**. Pilih **Dari** dan **Sampai** tanggal (wajib), lalu peristiwa bila perlu, klik **Terapkan**. **Detail** menampilkan isi perubahan. Hanya baca.

## Pengaturan Notifikasi

Menu: **Administrasi → Notifikasi** (perlu izin pengaturan notifikasi).

| Isian | Rentang / arti |
|---|---|
| Ambang jatuh tempo (hari) | 1 sampai 14, bawaan 3 |
| Jam pemeriksaan harian | Waktu Indonesia Barat, bawaan 06:00 |
| Masa simpan (hari) | 30 sampai 365, bawaan 90 |
| Jenis notifikasi | Centang untuk mengaktifkan; kolom penerima menunjukkan izin yang dibutuhkan |
