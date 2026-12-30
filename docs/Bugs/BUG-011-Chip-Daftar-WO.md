# BUG-011 — Chip filter Daftar WO tidak menyala lagi dari tautan Beranda

| Atribut | Nilai |
|---|---|
| Modul | Work Order (daftar) |
| Tingkat | Rendah |
| Pemilik | Frontend |
| Ditemukan | SA, 2026-12-30 |

## Langkah reproduksi
1. Di Beranda, klik "WO Terlambat". Chip Terlambat menyala.
2. Matikan chip, kembali ke tab Beranda, klik "WO Terlambat" lagi.

## Hasil
Chip tetap mati; daftar tidak terfilter.

## Akar masalah
Status chip tidak ditulis ke query tab, sehingga parameter `terlambat` tidak berubah dan Blazor tidak mengirimnya ulang.
(Dugaan awal bahwa chip menyala sendiri saat berpindah tab tidak terbukti.)

## Perbaikan (Frontend, 2026-12-30)
Chip `Terlambat` dan `Menunggu Close` menulis statusnya ke query tab. Menunggu verifikasi QA.

## Tes
`WoListChipE2ETests` (API nyata).

## Belum diperbaiki
`PoListPage` memakai pola yang sama untuk empat chip (dari membaca kode, belum direproduksi).
