using Gms.Api.Common;
using Gms.Api.Security;
using Gms.Shared.Common;
using Gms.Shared.Master;
using Gms.Shared.Security;

namespace Gms.Api.Features.Master;

/// <summary>Ekspor Excel FG, Customer, dan Process mengikuti filter daftar (ENH-MD-01, AC-MD-E06).</summary>
public sealed class MasterExportHandler(
    FgHandler fgs, CustomerHandler customers, ProcessHandler processes, ICurrentUser user, AppTimeZone zone, TimeProvider time)
{
    public async Task<FileContent> ExportAsync(MasterExportEntity entity, MasterListQuery query, CancellationToken ct)
    {
        var stamp = zone.Today(time).ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        static string Status(bool active) => active ? "Aktif" : "Nonaktif";

        switch (entity)
        {
            case MasterExportEntity.Fgs:
                var fgRows = await AllAsync(fgs, query, ct);
                return ExcelTable.Build($"fg-{stamp}.xlsx", new ExcelTable.Sheet("FG",
                    ["Kode", "Nama", "Jenis", "Customer", "Siap Produksi", "Status"],
                    fgRows.Select(f => new object?[] { f.Code, f.Name, f.Kind, f.CustomerName, f.IsReady ? "Ya" : "Tidak", Status(f.IsActive) })));

            case MasterExportEntity.Customers:
                var customerRows = await AllAsync(customers, query, ct);
                return ExcelTable.Build($"customer-{stamp}.xlsx", new ExcelTable.Sheet("Customer",
                    ["Kode", "Nama", "Kontak", "Telepon", "Alamat", "Catatan", "Status"],
                    customerRows.Select(c => new object?[] { c.Code, c.Name, c.ContactPerson, c.Phone, c.Address, c.Notes, Status(c.IsActive) })));

            default:
                var processRows = await AllAsync(processes, query, ct);
                var showRate = user.HasPermission(Permissions.Costing.View);
                List<string> headers = ["Kode", "Nama", "Tipe", "Dipakai di routing", "Status"];
                if (showRate)
                {
                    headers.Add("Rate per detik bawaan");
                }

                return ExcelTable.Build($"proses-{stamp}.xlsx", new ExcelTable.Sheet("Proses", headers,
                    processRows.Select(p =>
                    {
                        List<object?> row = [p.Code, p.Name, p.Type.ToString(), p.IsUsedInRouting ? "Ya" : "Tidak", Status(p.IsActive)];
                        if (showRate)
                        {
                            row.Add(p.DefaultRatePerSecond);
                        }

                        return row.ToArray();
                    })));
        }
    }

    private static async Task<List<TList>> AllAsync<TList, TDetail, TSave>(
        MasterCrudHandler<Gms.Domain.Master.Process, TList, TDetail, TSave> handler, MasterListQuery query, CancellationToken ct) =>
        await AllAsync<TList>(page => handler.ListAsync(query with { Page = page, PageSize = Paging.MaxPageSize }, ct));

    private static Task<List<FgListItem>> AllAsync(FgHandler handler, MasterListQuery query, CancellationToken ct)
    {
        var fgQuery = query as FgListQuery ?? new FgListQuery
        {
            Q = query.Q, Sort = query.Sort, Status = query.Status,
        };
        return AllAsync<FgListItem>(page => handler.ListAsync(fgQuery with { Page = page, PageSize = Paging.MaxPageSize }, ct));
    }

    private static Task<List<CustomerDto>> AllAsync(CustomerHandler handler, MasterListQuery query, CancellationToken ct) =>
        AllAsync<CustomerDto>(page => handler.ListAsync(query with { Page = page, PageSize = Paging.MaxPageSize }, ct));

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
