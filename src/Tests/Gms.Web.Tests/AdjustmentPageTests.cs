using System.Reflection;
using Bunit;
using Gms.Shared.Common;
using Gms.Shared.Enums;
using Gms.Shared.Master;
using Gms.Shared.Production;
using Gms.Shared.Security;
using Gms.Shared.WorkOrders;
using Gms.Web.Components.Pages.Production;
using Microsoft.Extensions.DependencyInjection;

namespace Gms.Web.Tests;

/// <summary>Pilihan WO pada Input Penyesuaian tidak boleh terpotong oleh batas 200 baris per halaman API.</summary>
public sealed class AdjustmentPageTests : WebTestBase
{
    [Fact]
    public void Daftar_WO_memuat_seluruh_WO_terbuka_walau_lebih_dari_200_WO()
    {
        var rig = new ProductionRig();
        // Urutan bawaan server = kode menurun: WO lama yang masih terbuka berada di belakang ratusan WO yang lebih baru.
        var all = Enumerable.Range(1, 200).Select(i => Wo($"WO-BARU-{i:000}", WoStatus.Closed))
            .Concat(Enumerable.Range(1, 201).Select(i => Wo($"WO-REL-{i:000}", WoStatus.Released)))
            .Append(Wo("WO-LAMA-001", WoStatus.InProgress))
            .ToList();
        var wos = DispatchProxy.Create<IWorkOrdersApi, PagedWoList>();
        ((PagedWoList)(object)wos).Items = all;
        Services.AddSingleton(wos);
        Services.AddSingleton<IProductionApi>(rig.Production);
        Services.AddSingleton<IWorkerApi>(rig.Workers);
        SignIn(Permissions.ProductionOutput.Adjust);

        var cut = Render<AdjustmentPage>();

        cut.WaitForAssertion(() =>
        {
            var options = cut.FindAll("select")[0].QuerySelectorAll("option").Select(o => o.TextContent).ToList();
            Assert.Contains(options, o => o.Contains("WO-REL-201"));
            Assert.Contains(options, o => o.Contains("WO-LAMA-001"));
            Assert.DoesNotContain(options, o => o.Contains("WO-BARU-"));
        });
    }

    private static WoListItem Wo(string code, WoStatus status) =>
        new(Guid.NewGuid(), code, Guid.NewGuid(), "PO-1", "Customer", "FG-1", "Kemeja", status, 10, 0m, null, null, false);

    /// <summary>Meniru paginasi server (filter status, ukuran halaman maks. 200); hanya ListAsync yang dipakai halaman saat dibuka.</summary>
    public class PagedWoList : DispatchProxy
    {
        public IReadOnlyList<WoListItem> Items { get; set; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name != nameof(IWorkOrdersApi.ListAsync))
            {
                throw new NotSupportedException(targetMethod?.Name);
            }

            var query = (WoListQuery)args![0]!;
            var matched = Items.Where(w => query.Status is null || w.Status == query.Status).ToList();
            var size = Math.Clamp(query.PageSize, 1, 200);
            var page = Math.Max(query.Page, 1);
            return Task.FromResult(new PagedResult<WoListItem>(matched.Skip((page - 1) * size).Take(size).ToList(), page, size, matched.Count));
        }
    }
}
