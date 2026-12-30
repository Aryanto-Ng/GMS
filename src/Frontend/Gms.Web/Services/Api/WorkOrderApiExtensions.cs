using Gms.Shared.Enums;
using Gms.Shared.WorkOrders;

namespace Gms.Web.Services.Api;

public static class WorkOrderApiExtensions
{
    /// <summary>
    /// Seluruh WO untuk pilihan di layar: dibaca sampai halaman terakhir karena API membatasi 200 baris per halaman.
    /// Tanpa status berarti semua status; beberapa status dimuat berurutan dan disaring server.
    /// </summary>
    public static async Task<IReadOnlyList<WoListItem>> ListAllAsync(this IWorkOrdersApi api, params WoStatus[] statuses)
    {
        var items = new List<WoListItem>();
        foreach (var status in statuses.Length == 0 ? [null] : statuses.Select(s => (WoStatus?)s).ToArray())
        {
            for (var page = 1; ; page++)
            {
                var result = await api.ListAsync(new WoListQuery { Status = status, Page = page, PageSize = 200 });
                items.AddRange(result.Items);
                if (result.Items.Count == 0 || page * result.PageSize >= result.TotalCount) { break; }
            }
        }

        return items;
    }
}
