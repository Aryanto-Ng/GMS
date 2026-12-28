# BUG-006 — Pencarian yang memuat `_`, `%`, atau `\` selalu kosong

| Atribut | Nilai |
|---|---|
| Modul | Lintas modul (semua pencarian server yang memakai `Paging.LikePattern`) |
| Tingkat | Tinggi (data yang ada tampak tidak ada; `_` diizinkan pada kode) |
| Pemilik | Backend |
| Ditemukan | QA, 2026-12-28 |

## Langkah reproduksi
1. Buat FG berkode `ABC_X`.
2. Cari `ABC_X` di daftar FG atau daftar costing.

## Hasil
0 baris. Mencari `ABC` tetap menemukan FG tersebut.

## Seharusnya
FG ditemukan; `_` dan `%` dicari sebagai karakter biasa.

## Akar masalah (dugaan kuat)
`Paging.LikePattern` meng-escape dengan backslash, tetapi `EF.Functions.ILike(kolom, pola)` tanpa argumen ketiga pada provider Npgsql menghasilkan `ESCAPE ''`, sehingga backslash dicari secara harfiah.

## Saran perbaikan
Berikan karakter escape pada setiap pemakaian: `EF.Functions.ILike(kolom, pola, "\\")` (22 baris di `Gms.Api`), sebaiknya lewat satu helper agar tidak terlewat lagi. Tambahkan tes untuk `_` dan `%`.

## Tes
`SearchSpecialCharTests.Cari_kode_bergaris_bawah_menemukan_FG_dan_costingnya` (diberi `Skip`; hapus `Skip` setelah diperbaiki).
E2E costing sementara memakai kode tanpa `_`.

## Perbaikan (Backend, 2026-12-29)
Diperbaiki; `Skip` pada tes reproduksi dihapus. Konstanta `Paging.LikeEscape` wajib dipakai pada setiap `ILike`. Menunggu verifikasi QA.
