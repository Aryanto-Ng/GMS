# BUG-009 — Pilihan WO di layar produksi terpotong pada 200 baris

| Atribut | Nilai |
|---|---|
| Modul | Produksi (Input Output, Pergerakan Vendor, Riwayat) |
| Tingkat | Sedang |
| Pemilik | Frontend |
| Ditemukan | SA, 2026-12-30 |

## Langkah reproduksi
1. Siapkan lebih dari 200 WO Released atau In Progress (Riwayat: lebih dari 200 WO status apa pun).
2. Buka `/production/output`, `/production/vendor`, atau `/production/history` dan cari WO berkode terlama.

## Hasil
WO tidak ada di pilihan, tanpa tanda bahwa daftar terpotong.

## Akar masalah
Halaman hanya membaca halaman pertama API (maksimum 200 baris).

## Perbaikan (Frontend, 2026-12-30)
`IWorkOrdersApi.ListAllAsync` membaca sampai halaman terakhir; dipakai keempat layar produksi, termasuk Input Penyesuaian (BUG-008). Menunggu verifikasi QA.

## Tes
`ProductionWoListTests` (bUnit, satu tes per layar).
