# BUG-008 — Input Penyesuaian gagal disimpan dan daftar WO dapat tidak lengkap

| Atribut | Nilai |
|---|---|
| Modul | Produksi (Input Penyesuaian) |
| Tingkat | Tinggi (penyesuaian periode tertutup tidak dapat disimpan lewat layar) |
| Pemilik | Frontend |
| Ditemukan | SA, 2026-12-30 |

## Langkah reproduksi
1. Di `/production/adjustments`, pilih WO terbuka yang punya output di periode gaji tertutup.
2. Isi qty penyesuaian lalu simpan.

## Hasil
1. Ditolak: "cells[0].woLineId: Sel tidak termasuk WO ini."
2. Bila WO lebih dari 200, WO Released/In Progress di luar 200 pertama tidak muncul di pilihan.

## Akar masalah
1. `AdjustmentPage.razor` mengirim `PoLineId` sebagai `WoLineId`. Mock menyamakan kedua id sehingga tidak terlihat.
2. Halaman mengambil 200 WO pertama lintas status, baru menyaring di klien.

## Perbaikan (Frontend, 2026-12-30)
Kunci sel memakai id baris WO; daftar WO dimuat per status (Released, In Progress) sampai halaman terakhir. Menunggu verifikasi QA.

## Tes
- `AdjustmentE2ETests.Penyesuaian_periode_tertutup_tersimpan_lewat_UI` (API nyata).
- `AdjustmentPageTests.Daftar_WO_memuat_seluruh_WO_terbuka_walau_lebih_dari_200_WO` (bUnit).
