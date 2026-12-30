# 4. Costing (Tarif Upah)

Menu: **Master Data → Costing**

Tarif upah borongan dihitung dari waktu standar:

**Tarif = Rate per detik × Waktu standar (detik) × (1 + Adjustment% / 100)**

Contoh: rate Rp 5, jahit 120 detik, adjustment 0 = **Rp 600** per pcs.

## Membuat dan mengajukan

1. **Daftar Costing → Buat Costing**, pilih FG, klik **Buat Draft**. FG harus aktif, punya Size Berlaku, dan minimal satu proses Internal.
2. Draft disalin dari versi yang sudah disetujui. Untuk versi pertama, rate diisi dari rate bawaan Process dan waktu masih kosong.
3. Isi **Rate/detik**, **Adj %**, dan **waktu standar** tiap size. Gunakan **Isi semua size** untuk nilai yang sama.
4. Isi **Tanggal mulai berlaku** dan catatan, klik **Simpan Draft**.
5. Klik **Ajukan Approval**. Semua sel harus lengkap.

| Isian | Aturan |
|---|---|
| Waktu standar | Lebih dari 0, maksimal 2 desimal |
| Rate per detik | Lebih dari 0, maksimal 5 desimal |
| Adjustment % | 0 atau lebih, maksimal 2 desimal |
| Tanggal mulai berlaku | Tidak boleh sebelum hari ini dan harus setelah versi Approved terbaru |

Satu FG hanya boleh punya satu versi terbuka (Draft, Pending Approval, atau Rejected).

## Menyetujui atau menolak

Buka costing berstatus **Pending Approval**. Tampilan **Perbandingan** menunjukkan nilai lama dan baru per sel. Klik **Setujui** atau **Tolak** (alasan wajib).

- Penyetuju harus **berbeda** dari pengaju, kecuali Administrator.
- Bila routing atau Size FG berubah setelah diajukan, tombol Setujui nonaktif. Tarik kembali atau tolak, lalu perbarui.
- Bila disetujui setelah tanggal mulai berlaku lewat, tarif berlaku mulai hari persetujuan.

## Status

| Status | Arti | Tindakan |
|---|---|---|
| Draft | Sedang disusun | Simpan, Ajukan, Buang |
| Pending Approval | Menunggu keputusan | Tarik Kembali (pengaju), Setujui, Tolak |
| Rejected | Ditolak | **Revisi** kembali menjadi Draft |
| Terjadwal | Disetujui, belum berlaku | **Batalkan Jadwal** (alasan wajib) |
| Active | Berlaku hari ini | **Buat Versi Baru** |
| Superseded | Sudah digantikan | Riwayat saja |

WO memakai tarif yang berlaku **pada tanggal WO dirilis**. WO yang sudah dirilis tidak berubah.

## Perubahan Biaya Massal

Menu: **Master Data → Costing → Perubahan Biaya Massal**. Menaikkan atau menurunkan rate banyak FG sekaligus. Pratinjau menampilkan tarif, sehingga perlu juga izin melihat costing.

1. **Buat Perubahan**: isi Persentase (misalnya `10` atau `-5`), Tanggal mulai berlaku, Alasan, dan filter Customer, Jenis FG, atau Proses (kosong = semua).
2. **Simpan Draft**, lalu **Buat Pratinjau**.
3. Periksa daftar **Terdampak** (hapus centang untuk mengecualikan FG) dan **Dilewati** beserta alasannya.
4. **Terapkan**. Sistem hanya membuat **Draft Costing**; setiap draft tetap harus diajukan dan disetujui.

Bila kriteria berubah, buat ulang pratinjau sebelum menerapkan.

## Ekspor
Tombol **Ekspor Excel** pada daftar costing dan perubahan massal mengikuti filter yang aktif. Filter **Tanpa tarif berlaku** menampilkan FG yang masih perlu costing.
