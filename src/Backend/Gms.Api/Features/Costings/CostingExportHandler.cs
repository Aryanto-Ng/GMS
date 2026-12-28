using Gms.Api.Common;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Costings;

/// <summary>Ekspor Excel daftar costing dan perubahan massal mengikuti filter (AC-CS-20).</summary>
public sealed class CostingExportHandler(
    GmsDbContext db, CostingQueries costings, GlobalChangeQueries changes, AppTimeZone zone, TimeProvider time)
{
    private DateTime? Local(DateTimeOffset? value) => value is { } v ? TimeZoneInfo.ConvertTime(v, zone.Zone).DateTime : null;

    private string Stamp => zone.Today(time).ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);

    public async Task<FileContent> ListAsync(CostingListQuery query, CancellationToken ct)
    {
        var items = await AllAsync(page => costings.ListAsync(query with { Page = page, PageSize = Paging.MaxPageSize }, ct));
        var ids = items.Select(i => i.Id).ToList();
        var order = ids.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        var cells = await (
            from cell in db.CostingCells.AsNoTracking()
            where ids.Contains(cell.CostingId)
            join line in db.CostingLines on new { cell.CostingId, cell.ProcessId } equals new { line.CostingId, line.ProcessId }
            join process in db.Processes on cell.ProcessId equals process.Id
            join size in db.Sizes on cell.SizeId equals size.Id
            join costing in db.Costings on cell.CostingId equals costing.Id
            select new
            {
                cell.CostingId, costing.Code, line.Seq, Process = process.Name, size.SortOrder, Size = size.Code,
                line.RatePerSecond, line.AdjustmentPercent, cell.StandardSeconds, cell.Tariff,
            }).ToListAsync(ct);

        return ExcelTable.Build($"costing-{Stamp}.xlsx",
            new ExcelTable.Sheet("Costing",
                ["Kode", "Kode FG", "Nama FG", "Versi", "Status", "Asal", "Tanggal Mulai Berlaku", "Diajukan oleh", "Diajukan pada"],
                items.Select(i => new object?[]
                {
                    i.Code, i.FgCode, i.FgName, i.Version, i.Status.ToString(), i.Origin.ToString(), i.EffectiveDate,
                    i.SubmittedByName, Local(i.SubmittedAt),
                })),
            new ExcelTable.Sheet("Rincian",
                ["Kode", "Proses", "Size", "Rate per detik", "Adjustment %", "Waktu standar (detik)", "Tarif"],
                cells.OrderBy(c => order[c.CostingId]).ThenBy(c => c.Seq).ThenBy(c => c.SortOrder).Select(c => new object?[]
                {
                    c.Code, c.Process, c.Size, c.RatePerSecond, c.AdjustmentPercent, c.StandardSeconds, c.Tariff,
                })));
    }

    public async Task<FileContent> GlobalChangesAsync(GlobalChangeListQuery query, CancellationToken ct)
    {
        var items = await AllAsync(page => changes.ListAsync(query with { Page = page, PageSize = Paging.MaxPageSize }, ct));
        return ExcelTable.Build($"perubahan-biaya-massal-{Stamp}.xlsx",
            new ExcelTable.Sheet("Perubahan Massal",
                ["Kode", "Status", "Persentase", "Tanggal Mulai Berlaku", "Alasan", "Draft dibuat", "Dibuat oleh", "Dibuat pada"],
                items.Select(i => new object?[]
                {
                    i.Code, i.Status.ToString(), i.Percent, i.EffectiveDate, i.Reason, i.DraftCount, i.CreatedByName, Local(i.CreatedAt),
                })));
    }

    private static async Task<List<T>> AllAsync<T>(Func<int, Task<PagedResult<T>>> page)
    {
        var all = new List<T>();
        for (var number = 1; ; number++)
        {
            var result = await page(number);
            all.AddRange(result.Items);
            if (result.Items.Count == 0 || all.Count >= result.TotalCount)
            {
                return all;
            }
        }
    }
}
