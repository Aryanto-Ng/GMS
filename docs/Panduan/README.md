# Panduan Pengguna GMS (Garment Management System)

Panduan ini untuk pengguna aplikasi: admin, staf, dan manajer di Comfi dan Konveksi. Panduan teknis dan pemasangan server ada di [Deployment.md](../Deployment.md).

## Daftar isi

| No | Panduan | Isi |
|---|---|---|
| 1 | [Memulai](01-Memulai.md) | Masuk, navigasi, tab, pencarian, pola yang sama di semua layar |
| 2 | [Administrasi](02-Administrasi.md) | Pengguna, Role, Audit Log, Pengaturan Notifikasi |
| 3 | [Master Data](03-Master-Data.md) | Data dasar, Finished Goods (FG), impor CSV |
| 4 | [Costing](04-Costing.md) | Waktu standar, tarif upah, approval, perubahan massal |
| 5 | [Penjualan](05-Penjualan.md) | Customer PO, alokasi stok, Surat Jalan |
| 6 | [Produksi](06-Produksi.md) | Work Order, input output, vendor, koreksi |
| 7 | [Gudang](07-Gudang.md) | Serah terima FG dan material, stok |
| 8 | [Penggajian](08-Penggajian.md) | Periode gaji borongan, slip, ekspor |
| 9 | [Beranda dan Notifikasi](09-Beranda-Notifikasi.md) | Ringkasan harian dan lonceng |
| 10 | [Pemecahan Masalah](10-Pemecahan-Masalah.md) | Pesan yang sering muncul dan jalan keluarnya |

## Alur kerja dari awal sampai akhir

| Langkah | Kegiatan | Menu | Biasanya dikerjakan |
|---|---|---|---|
| 1 | Siapkan master data dan FG (Size, routing) | Master Data | Comfi |
| 2 | Buat Costing FG, ajukan, setujui | Master Data → Costing | Comfi |
| 3 | Buat dan konfirmasi Customer PO | Penjualan | Comfi |
| 4 | Buat Work Order (WO), lalu Rilis | Produksi → Work Order | Comfi |
| 5 | Catat output pekerja dan gerakan vendor | Produksi | Konveksi |
| 6 | Serah terima barang jadi ke gudang | Gudang | Konveksi / Gudang |
| 7 | Buat Surat Jalan ke customer | Penjualan → Pengiriman | Comfi |
| 8 | Close WO | Produksi → Work Order | Comfi |
| 9 | Tutup periode gaji dan cetak slip | Penggajian | Konveksi |

Pembagian "Comfi/Konveksi" mengikuti kesepakatan proyek. Yang menentukan siapa boleh melakukan apa adalah **Role** pengguna.

## Aturan penting

1. **Tidak ada hapus.** Master dinonaktifkan; dokumen transaksi dibatalkan (Cancel) atau di-**void**. Jejaknya tetap tersimpan.
2. **Tarif dibekukan saat WO dirilis.** Perubahan routing atau tarif setelahnya tidak memengaruhi WO tersebut.
3. **Periode gaji yang ditutup tidak bisa dibuka lagi.** Koreksi dilakukan lewat **Penyesuaian** di periode berikutnya.
4. **Angka batas dihitung sistem.** Bila isian melebihi batas, data tidak tersimpan sebagian pun.

## Istilah

| Istilah | Arti |
|---|---|
| FG | Finished Goods, barang jadi |
| PO | Purchase Order dari customer |
| WO | Work Order, perintah produksi untuk satu FG dari satu PO |
| Routing | Urutan proses produksi sebuah FG |
| Internal / Vendor | Proses dikerjakan Konveksi (bertarif) / dikirim ke pihak luar |
| Sisa Rencana | Kebutuhan PO yang belum terkirim, belum dialokasikan, dan belum masuk produksi |
| Alokasi | Stok yang dipesan untuk satu baris PO |
| Stok bebas (Tersedia) | Stok fisik dikurangi yang teralokasi |
| Void | Membatalkan dokumen yang sudah tersimpan, dampaknya dibalik |
