-- Uji costing-cutover.sql pada database KOSONG yang sudah dimigrasi:
--   psql -v ON_ERROR_STOP=1 -f costing-cutover-test.sql   (dari folder ini)
BEGIN;
INSERT INTO fgs (id, code, name, is_active, created_at) VALUES
 ('00000000-0000-0000-0000-0000000000f1','KMJ-001','Kemeja',true,now()),
 ('00000000-0000-0000-0000-0000000000f2','CLN-001','Celana tanpa tarif',true,now());
INSERT INTO sizes (id, code, name, sort_order, is_active, created_at) VALUES
 ('00000000-0000-0000-0000-0000000000a1','S','S',1,true,now()),
 ('00000000-0000-0000-0000-0000000000a2','M','M',2,true,now());
INSERT INTO processes (id, code, name, type, is_active, created_at) VALUES
 ('00000000-0000-0000-0000-0000000000b1','SEW','Jahit','Internal',true,now()),
 ('00000000-0000-0000-0000-0000000000b2','EMB','Bordir','Vendor',true,now());
INSERT INTO fg_sizes (fg_id, size_id) VALUES
 ('00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000a1'),
 ('00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000a2');
INSERT INTO fg_routing_steps (id, fg_id, process_id, seq) VALUES
 (gen_random_uuid(),'00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000b1',1),
 (gen_random_uuid(),'00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000b2',2);
INSERT INTO fg_tariffs (fg_id, process_id, size_id, rate) VALUES
 ('00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000b1','00000000-0000-0000-0000-0000000000a1',550.00001),
 ('00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000b1','00000000-0000-0000-0000-0000000000a2',600);

\i costing-cutover.sql

DO $$
BEGIN
    ASSERT (SELECT count(*) FROM costings) = 1, 'harus 1 costing (FG tanpa tarif dilewati)';
    ASSERT (SELECT code = 'CST-KMJ-001-v1' AND status = 'Approved' AND origin = 'Migration' FROM costings), 'header salah';
    ASSERT (SELECT count(*) FROM costing_lines) = 1, 'hanya proses bertarif';
    ASSERT (SELECT sum(tariff) FROM costing_cells) = 1150.00001, 'nilai tarif berubah';
    ASSERT (SELECT count(*) FROM fg_tariffs_legacy) = 2, 'cadangan hilang';
    DELETE FROM fg_routing_steps WHERE process_id = '00000000-0000-0000-0000-0000000000b1';
    ASSERT (SELECT count(*) FROM fg_tariffs_legacy) = 2, 'cadangan ikut terhapus';
    ASSERT (SELECT count(*) FROM costing_cells) = 2, 'riwayat costing ikut terhapus';

    BEGIN
        INSERT INTO costings (id, fg_id, version, code, status, origin, created_at)
        VALUES (gen_random_uuid(),'00000000-0000-0000-0000-0000000000f1',2,'x2','Draft','Manual',now()),
               (gen_random_uuid(),'00000000-0000-0000-0000-0000000000f1',3,'x3','Rejected','Manual',now());
        ASSERT false, 'dua versi terbuka diterima';
    EXCEPTION WHEN unique_violation THEN NULL;
    END;
    BEGIN
        INSERT INTO costings (id, fg_id, version, code, status, origin, effective_date, created_at)
        SELECT gen_random_uuid(), fg_id, 4, 'x4', 'Approved', 'Manual', effective_date, now() FROM costings;
        ASSERT false, 'dua versi Approved pada tanggal sama diterima';
    EXCEPTION WHEN unique_violation THEN NULL;
    END;
    BEGIN
        INSERT INTO costings (id, fg_id, version, code, status, origin, created_at)
        VALUES (gen_random_uuid(),'00000000-0000-0000-0000-0000000000f2',1,'y1','PendingApproval','Manual',now());
        ASSERT false, 'ajuan tanpa tanggal berlaku diterima';
    EXCEPTION WHEN check_violation THEN NULL;
    END;
    RAISE NOTICE 'SEMUA UJI CUTOVER LULUS';
END $$;
ROLLBACK;
