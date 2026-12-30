# BUG-010 — Tautan Beranda "Output Hari Ini" tidak memfilter Riwayat Produksi

| Atribut | Nilai |
|---|---|
| Modul | Beranda, Produksi (Riwayat) |
| Tingkat | Rendah |
| Pemilik | Frontend |
| Ditemukan | SA, 2026-12-30 |

## Langkah reproduksi
Di Beranda, klik bar proses pada widget Output Hari Ini.

## Hasil
Seluruh riwayat tampil. Tautan judul kartu juga tidak membawa filter.

## Seharusnya
FSD Beranda W-07: Riwayat Output dengan filter hari ini.

## Akar masalah
Halaman Riwayat tidak membaca query `hariIni`.

## Perbaikan (Frontend, 2026-12-30)
Halaman membaca `hariIni` (`TabQuery`) dan menampilkan kotak "Hari ini saja"; tautan judul kartu ikut membawa `?hariIni=true`. Menunggu verifikasi QA.

## Tes
- `ProductionHistoryE2ETests.Tautan_Beranda_membuka_Riwayat_dengan_filter_hari_ini`.
- `DashboardPageTests` (tautan judul kartu).
