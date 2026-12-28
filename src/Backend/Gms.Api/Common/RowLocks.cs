using System.Data.Common;
using Gms.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Gms.Api.Common;

/// <summary>
/// Penguncian baris eksplisit sesuai URUTAN KUNCI BAKU (ADR-004):
/// (1) payroll_periods → (2) work_orders → (3) po_lines (urut id) → (4) stock_balances (urut fg, color, size).
/// Semua use case yang menyentuh lebih dari satu jenis baris WAJIB mengunci dengan urutan ini agar tidak terjadi deadlock.
/// Pemanggil harus sudah membuka transaksi, dan HARUS mengunci SEBELUM memuat entitas yang akan diubah
/// (agar pembacaan sesudah kunci melihat nilai terbaru, bukan nilai usang dari change tracker).
/// </summary>
public static class RowLocks
{
    private static DbCommand Command(GmsDbContext db, string sql)
    {
        var transaction = db.Database.CurrentTransaction
                          ?? throw new InvalidOperationException("Penguncian baris harus dipanggil di dalam transaksi.");
        var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        command.CommandText = sql;
        return command;
    }

    private static async Task RunAsync(DbCommand command, CancellationToken ct)
    {
        await using (command)
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            while (await reader.ReadAsync(ct))
            {
                // hanya untuk memperoleh kunci
            }
        }
    }

    /// <summary>
    /// Mengunci bersama (<c>FOR SHARE</c>) periode gaji yang memuat tanggal-tanggal tersebut (urutan kunci ke-1). Input output boleh
    /// berjalan paralel, tetapi penutupan periode (FOR UPDATE) menunggu dan sebaliknya (ADR-004).
    /// </summary>
    public static async Task LockPayrollPeriodsSharedAsync(GmsDbContext db, IEnumerable<DateOnly> dates, CancellationToken ct)
    {
        var distinct = dates.Distinct().ToArray();
        if (distinct.Length == 0)
        {
            return;
        }

        var command = Command(db, """
            SELECT id FROM payroll_periods
            WHERE EXISTS (SELECT 1 FROM unnest(@dates) AS d(v) WHERE d.v BETWEEN start_date AND end_date)
            ORDER BY id FOR SHARE
            """);
        command.Parameters.Add(new NpgsqlParameter("dates", distinct));
        await RunAsync(command, ct);
    }

    /// <summary>
    /// Mengunci EKSKLUSIF (<c>FOR UPDATE</c>) satu periode gaji (urutan kunci ke-1). Penutupan/ubah periode menunggu semua input output
    /// yang memegang kunci bersama pada periode itu, dan input baru menunggu sampai penutupan selesai (AC-PY-22).
    /// </summary>
    public static async Task LockPayrollPeriodAsync(GmsDbContext db, Guid periodId, CancellationToken ct)
    {
        var command = Command(db, "SELECT id FROM payroll_periods WHERE id = @id FOR UPDATE");
        command.Parameters.Add(new NpgsqlParameter("id", periodId));
        await RunAsync(command, ct);
    }

    /// <summary>Serialisasi pembuatan periode (tidak ada periode untuk dikunci pada pembuatan pertama): kunci penasihat transaksi.</summary>
    public static async Task LockPeriodCreationAsync(GmsDbContext db, CancellationToken ct)
    {
        var command = Command(db, "SELECT pg_advisory_xact_lock(727001)");
        await RunAsync(command, ct);
    }

    /// <summary>
    /// Mencegah penyisipan output selama pemeriksaan "periode pertama tidak boleh lebih akhir dari output tertua" (AC-PY-04, AC-PR-10a).
    /// Hanya dipakai pada pembuatan/ubah periode PERTAMA (operasi sekali pakai).
    /// </summary>
    public static async Task LockOutputsAgainstInsertAsync(GmsDbContext db, CancellationToken ct)
    {
        var command = Command(db, "LOCK TABLE output_entries IN SHARE ROW EXCLUSIVE MODE");
        await RunAsync(command, ct);
    }

    /// <summary>
    /// Mengunci baris fgs <c>FOR UPDATE</c> berurutan menurut id (ADR-017: semua perubahan status costing diserialkan per FG).
    /// Alur costing tidak mengunci WO/PO/stok sehingga tidak bersilangan dengan urutan kunci ADR-004.
    /// </summary>
    public static async Task LockFgsAsync(GmsDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var command = Command(db, "SELECT id FROM fgs WHERE id = ANY(@ids) ORDER BY id FOR UPDATE");
        command.Parameters.Add(new NpgsqlParameter("ids", ids.ToArray()));
        await RunAsync(command, ct);
    }

    /// <summary>Mengunci satu baris work_orders <c>FOR UPDATE</c> (urutan kunci ke-2, sebelum po_lines).</summary>
    public static async Task LockWorkOrderAsync(GmsDbContext db, Guid woId, CancellationToken ct)
    {
        var command = Command(db, "SELECT id FROM work_orders WHERE id = @id FOR UPDATE");
        command.Parameters.Add(new NpgsqlParameter("id", woId));
        await RunAsync(command, ct);
    }

    /// <summary>Mengunci baris po_lines <c>FOR UPDATE</c> berurutan menurut id.</summary>
    public static async Task LockPoLinesAsync(GmsDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var command = Command(db, "SELECT id FROM po_lines WHERE id = ANY(@ids) ORDER BY id FOR UPDATE");
        command.Parameters.Add(new NpgsqlParameter("ids", ids.ToArray()));
        await RunAsync(command, ct);
    }

    /// <summary>Mengunci satu baris stock_balances (bila ada) <c>FOR UPDATE</c>.</summary>
    public static async Task LockStockAsync(GmsDbContext db, Guid fgId, Guid colorId, Guid sizeId, CancellationToken ct)
    {
        var command = Command(db,
            "SELECT 1 FROM stock_balances WHERE fg_id = @fg AND color_id = @color AND size_id = @size FOR UPDATE");
        command.Parameters.Add(new NpgsqlParameter("fg", fgId));
        command.Parameters.Add(new NpgsqlParameter("color", colorId));
        command.Parameters.Add(new NpgsqlParameter("size", sizeId));
        await RunAsync(command, ct);
    }

    /// <summary>
    /// Memastikan baris stock_balances ada (INSERT ... ON CONFLICT DO NOTHING) lalu mengunci semuanya urut (fg, color, size).
    /// Wajib untuk operasi yang boleh membuat saldo baru: mengunci baris yang belum ada tidak menyerialkan dua pembuat bersamaan.
    /// </summary>
    public static async Task EnsureAndLockStockAsync(
        GmsDbContext db, IEnumerable<(Guid FgId, Guid ColorId, Guid SizeId)> keys, CancellationToken ct)
    {
        var ordered = keys.Distinct().OrderBy(k => k.FgId).ThenBy(k => k.ColorId).ThenBy(k => k.SizeId).ToList();
        foreach (var key in ordered)
        {
            var insert = Command(db, """
                INSERT INTO stock_balances (fg_id, color_id, size_id, on_hand, allocated)
                VALUES (@fg, @color, @size, 0, 0) ON CONFLICT DO NOTHING
                """);
            insert.Parameters.Add(new NpgsqlParameter("fg", key.FgId));
            insert.Parameters.Add(new NpgsqlParameter("color", key.ColorId));
            insert.Parameters.Add(new NpgsqlParameter("size", key.SizeId));
            await using (insert)
            {
                await insert.ExecuteNonQueryAsync(ct);
            }

            await LockStockAsync(db, key.FgId, key.ColorId, key.SizeId, ct);
        }
    }

    /// <summary>Mengunci banyak baris stok dalam urutan kunci (fg, color, size) yang konsisten.</summary>
    public static async Task LockStockAsync(
        GmsDbContext db, IEnumerable<(Guid FgId, Guid ColorId, Guid SizeId)> keys, CancellationToken ct)
    {
        foreach (var key in keys.Distinct().OrderBy(k => k.FgId).ThenBy(k => k.ColorId).ThenBy(k => k.SizeId))
        {
            await LockStockAsync(db, key.FgId, key.ColorId, key.SizeId, ct);
        }
    }
}
