using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gms.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Peralihan tarif FG ke Costing (FSD Costing AC-CS-21, ADR-017). Isi Up = docs/Architecture/verification/costing-cutover.sql.
    /// Tabel lama disimpan sebagai fg_tariffs_legacy; dihapus lewat migrasi terpisah setelah UAT lulus.
    /// </summary>
    public partial class CostingCutover : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Zona waktu 'Asia/Jakarta' = bawaan App:TimeZone.
            migrationBuilder.Sql("""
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
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Baris permission MasterData.Tarif.Edit diisi ulang oleh seeder versi lama.
            migrationBuilder.Sql("""
                -- Costing hasil migrasi dibuang agar naik ulang memindahkan tarif terbaru (baris dan sel ikut lewat CASCADE).
                DELETE FROM costing_global_change_items WHERE source_costing_id IN (SELECT id FROM costings WHERE origin = 'Migration');
                DELETE FROM costings WHERE origin = 'Migration';
                DELETE FROM fg_tariffs_legacy t
                WHERE NOT EXISTS (SELECT 1 FROM fg_routing_steps s WHERE s.fg_id = t.fg_id AND s.process_id = t.process_id)
                   OR NOT EXISTS (SELECT 1 FROM fg_sizes z WHERE z.fg_id = t.fg_id AND z.size_id = t.size_id);
                ALTER TABLE fg_tariffs_legacy RENAME TO fg_tariffs;
                ALTER TABLE fg_tariffs
                    ADD CONSTRAINT "FK_fg_tariffs_fg_routing_steps_fg_id_process_id"
                        FOREIGN KEY (fg_id, process_id) REFERENCES fg_routing_steps (fg_id, process_id) ON DELETE CASCADE,
                    ADD CONSTRAINT "FK_fg_tariffs_fg_sizes_fg_id_size_id"
                        FOREIGN KEY (fg_id, size_id) REFERENCES fg_sizes (fg_id, size_id) ON DELETE CASCADE,
                    ADD CONSTRAINT "FK_fg_tariffs_fgs_fg_id" FOREIGN KEY (fg_id) REFERENCES fgs (id) ON DELETE CASCADE;
                """);
        }
    }
}
