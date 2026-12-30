# 5. Penjualan: Customer PO dan Pengiriman

## Membuat PO

Menu: **Penjualan → Buat PO**

1. Isi **Customer**, **Tanggal PO**, No. PO Customer (boleh menyusul), keterangan.
2. Di bagian Kebutuhan, pilih **FG**, **Color**, **Tanggal Kirim**, klik **Tambah blok FG**.
3. Isi qty per size. Ulangi untuk FG, warna, atau tanggal lain.
4. **Simpan sebagai Draft**, atau **Simpan dan Konfirmasi**.

Kombinasi FG, Color, Size, dan Tanggal Kirim tidak boleh ganda. Qty di atas 100.000 meminta konfirmasi; maksimum 1.000.000 per sel.

## Status dan ubah PO

**Draft → Confirmed → In Progress → Completed**, atau **Cancelled**. Perpindahan ke In Progress dan Completed terjadi otomatis.

- **No. PO Customer** dapat diisi atau diubah dari halaman detail (ikon ✎).
- Setelah Confirmed: customer dan tanggal PO terkunci, qty tidak boleh di bawah yang sudah terpakai, dan baris terpakai tidak dapat dihapus.
- PO Completed atau Cancelled tidak dapat diubah; tambahan pesanan dibuat di PO baru.
- **Batalkan** meminta alasan dan melepas alokasi. Bisa ditolak bila masih ada WO atau pengiriman aktif.

## Membaca angka PO

| Angka | Arti |
|---|---|
| Terkirim | Sudah ada surat jalan |
| Dialokasikan | Stok sudah dipesan untuk PO ini |
| Dalam Produksi | Sudah dibuatkan WO dan belum jadi stok |
| Sisa Rencana | Masih perlu dibuatkan WO atau dialokasikan dari stok |

Filter cepat: **Terlambat**, **Jatuh tempo 7 hari**, **PO Customer belum ada**, **Sisa rencana > 0**.

## Alokasi stok

Di detail PO, pada baris yang dimaksud klik **Alokasi**, isi qty, klik **Alokasikan**. Batasnya adalah yang lebih kecil dari stok tersedia dan Sisa Rencana. **Lepas** mengembalikan stok menjadi bebas. Riwayat ada di tab **Alokasi**.

Barang hasil serah terima WO dialokasikan otomatis ke PO asalnya.

## Membuat Surat Jalan

Menu: **Penjualan → Buat Surat Jalan** (atau **Buat Pengiriman** dari detail PO)

1. Pilih **PO**. Hanya PO yang masih punya kebutuhan tersisa yang muncul.
2. Isi Tanggal Kirim, Penerima, Kendaraan, Sopir, Catatan.
3. Isi **Qty kirim** per baris, tidak melebihi **Maks kirim**.
4. **Simpan Surat Jalan**. Stok berkurang dan angka Terkirim bertambah saat itu juga.

Yang bisa dikirim hanya yang sudah **dialokasikan**. Bila Maks kirim 0 tetapi stok ada, klik **Alokasikan stok** (atau minta yang berizin).

## Setelah surat jalan tersimpan

| Tombol | Fungsi |
|---|---|
| Cetak PDF | Cetakan berikutnya ditandai CETAK ULANG |
| Edit Info | Tanggal kirim, penerima, kendaraan, sopir, catatan (qty tidak berubah) |
| Koreksi | Ubah qty: **Periksa dampak**, lalu **Simpan koreksi**. Terbit surat jalan pengganti |
| Void | Membatalkan; stok dan alokasi dikembalikan. Alasan wajib |

Void ditolak bila PO sudah Cancelled.
