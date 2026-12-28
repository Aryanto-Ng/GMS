# BUG-007 — Daftar costing tidak dapat dicari dengan kode costing

| Atribut | Nilai |
|---|---|
| Modul | Costing |
| Tingkat | Rendah (pencarian dengan kode/nama FG berfungsi) |
| Pemilik | Backend (dan mock Frontend bila perilakunya sama) |
| Ditemukan | QA, 2026-12-28 |

## Langkah reproduksi
Di `/costing`, ketik `CST-{KodeFG}-v1` pada kotak "Cari FG atau kode costing".

## Hasil
0 baris.

## Seharusnya
`docs/Design/Costing-UI.md` (daftar) dan label kotak cari: versi dengan kode tersebut tampil.

## Akar masalah
`CostingQueries.FilteredFgs` hanya mencocokkan kode dan nama FG; `Costing.Code` tidak diperiksa (daftar, hitungan chip, dan ekspor memakai filter yang sama).

## Saran perbaikan
Pada `Filtered`, cocokkan juga `Costing.Code`. Perhatikan BUG-006 (karakter escape).

## Tes
`CostingCodeSearchTests.Cari_kode_costing_menemukan_versinya` (diberi `Skip`; hapus `Skip` setelah diperbaiki).

## Perbaikan (Backend, 2026-12-29)
Diperbaiki; `Skip` pada tes reproduksi dihapus. Menunggu verifikasi QA.
