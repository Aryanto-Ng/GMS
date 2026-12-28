using Gms.Api.Tests.Infrastructure;
using Gms.Shared.Costings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Gms.Api.Tests.Costings;

/// <summary>Migrasi CostingCutover pada data tarif lama (AC-CS-21): nilai tidak berubah, naik-turun-naik bersih.</summary>
[Collection(ApiCollection.Name)]
public sealed class CostingCutoverMigrationTests(ApiFixture fixture)
{
    [Fact]
    public async Task Tarif_lama_menjadi_costing_versi_1_tanpa_mengubah_nilai()
    {
        var name = "cut_" + Guid.NewGuid().ToString("N")[..12];
        await using (var admin = new NpgsqlConnection(fixture.ServerConnectionString))
        {
            await admin.OpenAsync();
            await using var cmd = admin.CreateCommand();
            cmd.CommandText = $"CREATE DATABASE {name}";
            await cmd.ExecuteNonQueryAsync();
        }

        var connection = new NpgsqlConnectionStringBuilder(fixture.ServerConnectionString) { Database = name }.ConnectionString;
        await using var db = TestHost.CreateDbContext(connection);
        var migrator = db.GetService<IMigrator>();
        var all = db.Database.GetMigrations().ToList();
        var cutover = all.Single(m => m.EndsWith("_CostingCutover", StringComparison.Ordinal));
        var before = all[all.IndexOf(cutover) - 1];
        await migrator.MigrateAsync(before);

        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO fgs (id, code, name, is_active, created_at) VALUES
             ('00000000-0000-0000-0000-0000000000f1','KMJ-001','Kemeja',true,now()),
             ('00000000-0000-0000-0000-0000000000f2','CLN-001','Celana tanpa tarif',true,now());
            INSERT INTO sizes (id, code, name, sort_order, is_active, created_at) VALUES
             ('00000000-0000-0000-0000-0000000000a1','S','S',1,true,now()),
             ('00000000-0000-0000-0000-0000000000a2','M','M',2,true,now());
            INSERT INTO processes (id, code, name, type, is_active, created_at) VALUES
             ('00000000-0000-0000-0000-0000000000b1','SEW','Jahit','Internal',true,now());
            INSERT INTO fg_sizes (fg_id, size_id) VALUES
             ('00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000a1'),
             ('00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000a2');
            INSERT INTO fg_routing_steps (id, fg_id, process_id, seq) VALUES
             (gen_random_uuid(),'00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000b1',1);
            INSERT INTO fg_tariffs (fg_id, process_id, size_id, rate) VALUES
             ('00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000b1','00000000-0000-0000-0000-0000000000a1',550.00001),
             ('00000000-0000-0000-0000-0000000000f1','00000000-0000-0000-0000-0000000000b1','00000000-0000-0000-0000-0000000000a2',600);
            """);

        await migrator.MigrateAsync();

        var costing = await db.Costings.AsNoTracking().Include(c => c.Lines).ThenInclude(l => l.Cells).SingleAsync();
        Assert.Equal("CST-KMJ-001-v1", costing.Code);
        Assert.Equal((CostingStatus.Approved, CostingOrigin.Migration), (costing.Status, costing.Origin));
        var line = Assert.Single(costing.Lines);
        Assert.Null(line.RatePerSecond);
        Assert.Equal(1150.00001m, line.Cells.Sum(c => c.Tariff));
        Assert.All(line.Cells, c => Assert.Null(c.StandardSeconds));
        Assert.Equal(2, await CountAsync(db, "SELECT count(*)::int AS \"Value\" FROM fg_tariffs_legacy"));

        await migrator.MigrateAsync(before);
        Assert.Equal(2, await CountAsync(db, "SELECT count(*)::int AS \"Value\" FROM fg_tariffs"));
        await migrator.MigrateAsync();
        Assert.Equal(1, await db.Costings.CountAsync());
    }

    private static Task<int> CountAsync(Gms.Infrastructure.Persistence.GmsDbContext db, string sql) =>
        db.Database.SqlQueryRaw<int>(sql).SingleAsync();
}
