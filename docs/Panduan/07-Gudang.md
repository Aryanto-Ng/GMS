# 7. Gudang: Serah Terima dan Stok

## Serah Terima FG

Menu: **Gudang → Serah Terima FG** (atau tombol pada detail WO)

1. Pilih WO berstatus **In Progress** atau **Completed**.
2. Isi Tanggal, No. Dokumen, Diterima oleh, catatan.
3. Isi qty per warna dan size. Batasnya adalah hasil proses terakhir yang belum diserahterimakan.
4. **Perkiraan alokasi** menunjukkan berapa yang masuk ke PO asal dan berapa menjadi stok bebas.
5. **Simpan**.

**Salah input:** buka dokumen, klik **Void**, lalu buat serah terima baru. Void ditolak bila barangnya sudah dikirim (batalkan pengiriman dulu) atau sudah dialokasikan ke PO lain (lepas alokasi dulu).

## Serah Terima Material

Menu: **Gudang → Serah Terima Material Baru**. Pilih WO dan tanggal, tambah baris material dengan qty (maksimal 3 desimal). Ini hanya catatan penyerahan bahan; **tidak ada stok material**. Salah input diperbaiki dengan **Void**.

## Stok FG

Menu: **Gudang → Stok FG**

| Kolom | Arti |
|---|---|
| Fisik | Barang di gudang |
| Teralokasi | Sudah dipesan PO |
| Tersedia | Bebas dipakai |

**Kartu Stok** pada tiap baris menampilkan riwayat mutasi dan saldo.

### Penyesuaian stok
Untuk selisih hasil hitung fisik: klik **Penyesuaian**, pilih FG, Color, Size, isi qty (`+` atau `-`) dan tanggal, **Periksa hasil**, isi alasan, **Simpan**. Stok Tersedia tidak boleh menjadi negatif.

### Impor saldo awal
Menu: **Gudang → Impor Saldo Awal**. Unduh template, isi, unggah, periksa, konfirmasi. Impor **menambah** stok, jadi mengimpor berkas yang sama dua kali menggandakan saldo. Perhatikan peringatan saldo awal ganda.
