# BUG-005 — Approver hilang dari riwayat saat jadwal dibatalkan

| Atribut | Nilai |
|---|---|
| Modul | Costing |
| Tingkat | Rendah (approval asli masih ada di audit log) |
| Pemilik | Backend (perlu kolom baru: libatkan Architect) |
| Ditemukan | QA, 2026-12-28 |

## Langkah reproduksi
1. Pengguna A menyetujui costing bertanggal di masa depan (Terjadwal).
2. Pengguna B membatalkan jadwalnya.
3. Buka riwayat versi FG.

## Hasil
Riwayat menampilkan B beserta waktu pembatalan pada kolom pemutus. A dan waktu persetujuan hilang.

## Seharusnya
AC-CS-19: riwayat menampilkan submitter, **approver**, waktu, dan alasan tolak atau batal.

## Akar masalah
`CostingWorkflowHandler.CancelScheduleAsync` menimpa `DecidedBy`, `DecidedAt`, dan `DecisionReason`.

## Saran perbaikan
Simpan pembatalan di kolom terpisah (mis. `CancelledBy`, `CancelledAt`; alasan boleh tetap di `DecisionReason`) dan biarkan `DecidedBy/At` milik approval. Pesan "Jadwal dibatalkan oleh …" di detail harus memakai pelaku pembatalan.

## Tes
`CostingAcceptanceTests.Riwayat_versi_dibatalkan_tetap_menyimpan_approver` (diberi `Skip`; hapus `Skip` setelah diperbaiki).

## Perbaikan (Backend, 2026-12-29)
Diperbaiki; `Skip` pada tes reproduksi dihapus. Kolom `cancelled_by/at` + migrasi `AddCostingCancellation`. Baris yang sudah dibatalkan sebelum migrasi: approver tidak dipulihkan (hanya ada di audit log). Menunggu verifikasi QA.
