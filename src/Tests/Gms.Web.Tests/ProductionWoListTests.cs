using System.Reflection;
using Bunit;
using Gms.Shared.Common;
using Gms.Shared.Enums;
using Gms.Shared.Master;
using Gms.Shared.Production;
using Gms.Shared.Security;
using Gms.Shared.WorkOrders;
using Gms.Web.Components.Pages.Production;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Gms.Web.Tests;

/// <summary>Pilihan WO pada layar produksi tidak boleh terpotong oleh batas 200 baris per halaman API.</summary>
public sealed class ProductionWoListTests : WebTestBase
{
    [Fact]
    public void Penyesuaian_memuat_seluruh_WO_terbuka() => AssertOpenOnly<AdjustmentPage>(Permissions.ProductionOutput.Adjust);

    [Fact]
    public void Input_output_memuat_seluruh_WO_terbuka() => AssertOpenOnly<InputOutputPage>(Permissions.ProductionOutput.Create);

    [Fact]
    public void Pergerakan_vendor_memuat_seluruh_WO_terbuka() => AssertOpenOnly<VendorMovementPage>(Permissions.VendorJob.Create);

    [Fact]
    public void Riwayat_memuat_seluruh_WO_dari_semua_status() =>
        AssertOptions<ProductionHistoryPage>(Permissions.ProductionOutput.View, options =>
        {
            Assert.Contains(options, o => o.Contains("WO-TUTUP-200"));
            Assert.Contains(options, o => o.Contains("WO-REL-201"));
            Assert.Contains(options, o => o.Contains("WO-JALAN-201"));
        });

    private void AssertOpenOnly<TPage>(string permission) where TPage : IComponent =>
        AssertOptions<TPage>(permission, options =>
        {
            Assert.Contains(options, o => o.Contains("WO-REL-201"));
            Assert.Contains(options, o => o.Contains("WO-JALAN-201"));
            Assert.DoesNotContain(options, o => o.Contains("WO-TUTUP-"));
        });

    private void AssertOptions<TPage>(string permission, Action<List<string>> assert) where TPage : IComponent
    {
        var rig = new ProductionRig();
        // Tiap status melewati satu halaman, agar paginasi per status maupun lintas status teruji.
        var all = Enumerable.Range(1, 200).Select(i => Wo($"WO-TUTUP-{i:000}", WoStatus.Closed))
            .Concat(Enumerable.Range(1, 201).Select(i => Wo($"WO-REL-{i:000}", WoStatus.Released)))
            .Concat(Enumerable.Range(1, 201).Select(i => Wo($"WO-JALAN-{i:000}", WoStatus.InProgress)))
            .ToList();
        var wos = DispatchProxy.Create<IWorkOrdersApi, PagedWoList>();
        ((PagedWoList)(object)wos).Items = all;
        Services.AddSingleton(wos);
        Services.AddSingleton<IProductionApi>(rig.Production);
        Services.AddSingleton<IWorkerApi>(rig.Workers);
        Services.AddSingleton<IVendorApi>(rig.Vendors);
        SignIn(permission);

        var cut = Render<TPage>();

        // Pilihan WO adalah <select> pertama pada keempat layar.
        cut.WaitForAssertion(() => assert(cut.FindAll("select")[0].QuerySelectorAll("option").Select(o => o.TextContent).ToList()));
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
