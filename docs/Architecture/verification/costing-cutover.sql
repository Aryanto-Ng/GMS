-- Peralihan tarif FG -> Costing (FSD Costing AC-CS-21, ADR-017).
-- Disalin Backend ke migrasi "CostingCutover", DIRILIS BERSAMA kode yang membaca tarif dari costing.
-- Jangan dijalankan lebih dulu: tarif yang diubah sesudahnya lewat kode lama tidak ikut pindah.
-- Zona waktu 'Asia/Jakarta' = bawaan App:TimeZone.

-- 1. Versi 1 (Approved, Migration) untuk setiap FG yang punya tarif. Berlaku sejak hari migrasi.
INSERT INTO costings (id, fg_id, version, code, status, origin, effective_date, decided_at, created_at)
SELECT gen_random_uuid(), f.id, 1, 'CST-' || f.code::text || '-v1', 'Approved', 'Migration',
       (now() AT TIME ZONE 'Asia/Jakarta')::date, now(), now()
FROM fgs f
WHERE EXISTS (SELECT 1 FROM fg_tariffs t WHERE t.fg_id = f.id)
  AND NOT EXISTS (SELECT 1 FROM costings c WHERE c.fg_id = f.id);

-- 2. Baris per proses bertarif (tanpa rate).
INSERT INTO costing_lines (costing_id, process_id, seq, rate_per_second, adjustment_percent)
SELECT c.id, s.process_id, s.seq, NULL, 0
FROM costings c
JOIN fg_routing_steps s ON s.fg_id = c.fg_id
WHERE c.origin = 'Migration'
  AND EXISTS (SELECT 1 FROM fg_tariffs t WHERE t.fg_id = s.fg_id AND t.process_id = s.process_id);

-- 3. Sel: nilai tarif tidak berubah, waktu standar kosong.
INSERT INTO costing_cells (costing_id, process_id, size_id, standard_seconds, tariff)
SELECT c.id, t.process_id, t.size_id, NULL, t.rate
FROM costings c
JOIN fg_tariffs t ON t.fg_id = c.fg_id
WHERE c.origin = 'Migration';

-- 4. Tabel lama disimpan sebagai cadangan, dilepas dari FK agar tidak ikut terhapus saat routing/size berubah.
--    Dihapus lewat migrasi terpisah setelah UAT lulus.
DO $$
DECLARE r record;
BEGIN
    FOR r IN SELECT conname FROM pg_constraint WHERE conrelid = 'fg_tariffs'::regclass AND contype = 'f' LOOP
        EXECUTE format('ALTER TABLE fg_tariffs DROP CONSTRAINT %I', r.conname);
    END LOOP;
END $$;
ALTER TABLE fg_tariffs RENAME TO fg_tariffs_legacy;

-- 5. Permission yang dihapus (ENH-MD-01, ENH-AM-01).
DELETE FROM role_permissions WHERE permission_key = 'MasterData.Tarif.Edit';
DELETE FROM permissions WHERE key = 'MasterData.Tarif.Edit';
