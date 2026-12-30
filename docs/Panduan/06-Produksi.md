# 6. Produksi: Work Order, Output, Vendor

## Membuat Work Order

Menu: **Produksi → Buat WO** (atau **Buat WO** dari detail PO)

1. Pilih **PO** (Confirmed atau In Progress), lalu **FG**.
2. Isi qty per Color × Size, tidak melebihi Sisa Rencana.
3. Isi tanggal Mulai, Target selesai, keterangan.
4. **Simpan Draft**. FG yang belum siap tetap bisa disimpan sebagai Draft.

## Merilis

Buka WO, klik **Rilis**. Dialog memeriksa kesiapan; bila ada yang gagal, klik **Perbaiki**. Setelah dirilis, **routing dan tarif dibekukan**. Output hanya bisa diisi untuk WO yang sudah dirilis.

## Status WO

**Draft → Released → In Progress → Completed → Closed**, atau **Cancelled**.

| Tombol | Arti |
|---|---|
| Ubah / Ubah Qty | Ubah Draft / ubah qty setelah rilis (tidak di bawah output proses pertama; baris tidak bisa ditambah) |
| Tandai Selesai | Produksi selesai; input output diblokir |
| Buka Kembali | Completed kembali ke In Progress (alasan wajib) |
| Close | Menutup WO; sisa kebutuhan kembali ke Sisa Rencana PO |
| Reopen | Closed kembali ke Completed |
| Batalkan | Hanya bila belum ada aktivitas |

Tab detail: **Progres**, **Baris**, **Tarif** (bila berizin), **Riwayat**.

## Input Output

Menu: **Produksi → Input Output**

1. Pilih **WO**, **Proses**, dan **Tanggal Kerja**.
2. Tambah pekerja, isi qty per warna dan size.
3. Klik **Simpan**. Semua baris tersimpan atau tidak sama sekali.

Aturan:
- Proses kedua dan seterusnya tidak boleh melebihi hasil proses sebelumnya.
- Proses pertama boleh melebihi qty WO, dengan konfirmasi.
- Tanggal kerja tidak boleh di masa depan, tidak boleh di periode gaji yang sudah ditutup, dan tidak boleh sebelum periode gaji pertama.

## Kirim dan Terima Vendor

Menu: **Produksi → Kirim/Terima Vendor**

1. Pilih tab **Kirim** atau **Terima**.
2. Pilih WO, Proses vendor, Vendor, Tanggal, No. Dokumen.
3. Isi qty, **Simpan**.

Penerimaan boleh bertahap. **Ringkasan Vendor** menampilkan terkirim, diterima, dan sisa.

## Memperbaiki kesalahan

Menu: **Produksi → Riwayat Output**

| Keadaan | Tindakan |
|---|---|
| Salah input, periode masih terbuka | **Koreksi** (ganti pekerja, tanggal, atau qty; periksa dampak dulu) |
| Entri tidak seharusnya ada | **Void** (alasan wajib) |
| Periode gaji sudah ditutup | **Input Penyesuaian** |

Void atau koreksi ditolak bila membuat proses sesudahnya, atau serah terima, menjadi lebih besar daripada yang tersedia. Batalkan yang sesudahnya lebih dulu.

### Input Penyesuaian
Menu: **Produksi → Input Penyesuaian**. Isi WO, Proses, Pekerja, **Tanggal Asal** (di periode tertutup), **Tanggal Kerja penyesuaian** (periode terbuka), alasan, dan qty (boleh negatif). Upah dihitung dengan tarif WO dan masuk ke periode tanggal kerja penyesuaian. WO harus berstatus Released atau In Progress. Untuk WO **Completed**, klik **Buka Kembali** dulu. Untuk WO **Closed**, Comfi melakukan **Reopen**, lalu **Buka Kembali**. Setelah selesai, Tandai Selesai dan Close lagi. Hal yang sama berlaku untuk Void dan Koreksi.
