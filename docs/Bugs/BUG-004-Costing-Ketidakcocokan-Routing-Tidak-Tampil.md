# BUG-004 — Layar approval tidak menampilkan ketidakcocokan routing/size

| Atribut | Nilai |
|---|---|
| Modul | Costing |
| Tingkat | Sedang (tidak ada data salah: server tetap menolak saat approve) |
| Pemilik | Backend |
| Ditemukan | QA, 2026-12-28 |

## Langkah reproduksi
1. Ajukan costing sebuah FG (status Pending Approval).
2. Tambah satu langkah Internal pada routing FG (atau ubah Size Berlaku).
3. Buka detail costing sebagai approver.

## Hasil
`GET /api/v1/costings/{id}` mengirim `structureIssues` kosong. Akibatnya tidak ada `MessageBar` error, tombol **Setujui** aktif, dan approver baru tahu setelah membuka dialog dan menekan setuju (`costing.structure-mismatch`).

## Seharusnya
`docs/Design/Costing-UI.md` 5.3 (terkait AC-CS-09): `MessageBar` error berisi selisihnya dan **Setujui** nonaktif.

## Akar masalah
`CostingQueries.GetAsync` hanya menghitung `issues` bila status Draft atau Rejected (`editable`).

## Saran perbaikan
Hitung `issues` juga untuk Pending Approval, tanpa menyesuaikan grid (sel tersimpan tetap ditampilkan). `CostingDetailPage.razor` sudah menangani daftar tersebut, jadi UI tidak perlu diubah.

## Tes
`CostingAcceptanceTests.Detail_PendingApproval_memuat_ketidakcocokan_routing` (diberi `Skip`; hapus `Skip` setelah diperbaiki).

## Perbaikan (Backend, 2026-12-29)
Diperbaiki; `Skip` pada tes reproduksi dihapus. Menunggu verifikasi QA.
