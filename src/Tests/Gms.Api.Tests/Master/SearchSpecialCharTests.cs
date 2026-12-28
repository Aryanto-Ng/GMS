using Gms.Api.Tests.Infrastructure;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Master;

namespace Gms.Api.Tests.Master;

/// <summary>QA BUG-006: pencarian teks yang memuat karakter wildcard SQL (kode boleh berisi garis bawah).</summary>
[Collection(ApiCollection.Name)]
public sealed class SearchSpecialCharTests(ApiFixture fixture)
{
    private TestHost H => fixture.Main;

    [Fact]
    public async Task Cari_kode_bergaris_bawah_menemukan_FG_dan_costingnya()
    {
        var code = MasterHelpers.Code("QA") + "_X";
        var fg = await H.NewFgAsync(code);

        var fgs = (await H.Api.GetAsync($"/api/v1/master/fgs?q={Uri.EscapeDataString(code)}", H.AdminToken))
            .Ok().As<PagedResult<FgListItem>>();
        Assert.Equal(fg.Id, Assert.Single(fgs.Items).Id);

        var without = (await H.Api.GetAsync($"/api/v1/costings/without-tariff?q={Uri.EscapeDataString(code)}", H.AdminToken))
            .Ok().As<PagedResult<FgWithoutTariffItem>>();
        Assert.Single(without.Items);
    }

    [Theory]
    [InlineData("_")]
    [InlineData("%")]
    [InlineData("\\")]
    public async Task Karakter_khusus_dicari_secara_harfiah(string special)
    {
        var prefix = MasterHelpers.Code("QA");
        // Diuji lewat nama: kode master tidak boleh memuat '%' atau '\'.
        var target = await H.NewCustomerAsync(prefix + special + "X");
        await H.NewCustomerAsync(prefix + "ZX"); // cocok bila karakter khusus diperlakukan sebagai wildcard

        var found = (await H.Api.GetAsync($"/api/v1/master/customers?q={Uri.EscapeDataString(prefix + special)}", H.AdminToken))
            .Ok().As<PagedResult<CustomerDto>>();

        Assert.Equal(target.Id, Assert.Single(found.Items).Id);
    }
}

/// <summary>QA BUG-007: kotak cari daftar costing berlabel "Cari FG atau kode costing".</summary>
[Collection(ApiCollection.Name)]
public sealed class CostingCodeSearchTests(ApiFixture fixture)
{
    private TestHost H => fixture.Main;

    [Fact]
    public async Task Cari_kode_costing_menemukan_versinya()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var draft = await H.CreateCostingAsync(fg.Fg.Id, H.AdminToken);

        var list = (await H.Api.GetAsync($"/api/v1/costings?q={Uri.EscapeDataString(draft.Code)}", H.AdminToken))
            .Ok().As<PagedResult<CostingListItem>>();
        Assert.Equal(draft.Id, Assert.Single(list.Items).Id);
    }
}
