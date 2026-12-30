# 8. Penggajian Borongan

Menu: **Penggajian → Periode Gaji**

Upah = qty output × tarif WO (per proses dan size), ditambah atau dikurangi penyesuaian. Pembulatan ke rupiah dilakukan sekali per pekerja.

## Membuat periode

1. Klik **Buat Periode**.
2. Isi Tanggal Mulai dan Selesai (ada pilihan cepat **7 hari**, **14 hari**, **Akhir bulan**).

Aturan:
- Hanya satu periode **Open** pada satu waktu.
- Periode berurutan tanpa celah; tanggal mulai berikutnya terisi otomatis.
- Periode pertama harus mencakup output paling lama yang sudah dicatat.

## Memeriksa

Selama Open, angka bertanda **BELUM FINAL** dan mengikuti input produksi.

| Tab | Isi |
|---|---|
| Ringkasan | Total per pekerja; klik nama untuk rinciannya |
| Rincian | Per WO, proses, size, atau per hari |
| Rincian Harian | Semua entri dengan tarif dan subtotal |
| Matriks Harian | Pekerja × tanggal (qty, rupiah, atau keduanya) |
| Penyesuaian | Koreksi yang masuk periode ini |

## Menutup periode

**Penutupan bersifat permanen.** Sebelum menutup, pastikan semua output sudah diinput dan diperiksa.

1. Klik **Tutup Periode**.
2. Periksa jumlah pekerja, total, pekerja bertotal negatif, dan peringatan tanggal.
3. Ketik **kode periode** untuk konfirmasi, lalu **Tutup Periode**.

Setelah ditutup, output pada tanggal tersebut terkunci. Koreksi lewat [Input Penyesuaian](06-Produksi.md#input-penyesuaian).

## Slip dan ekspor

- **Slip Gaji:** semua pekerja (satu berkas) atau satu pekerja, dengan atau tanpa rincian harian. Slip dari periode Open ditandai BELUM FINAL.
- **Excel (.xlsx)**, **CSV Ringkasan**, **CSV Harian**.
