using Bunit;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Problems;
using Gms.Shared.Security;
using Gms.Web.Components.Pages.Costings;
using Gms.Web.Infrastructure.Http;
using Gms.Web.Services.Api;
using Microsoft.Extensions.DependencyInjection;

namespace Gms.Web.Tests;

public sealed class CostingPageTests : WebTestBase
{
    private static readonly string[] Staff =
        [Permissions.Costing.View, Permissions.Costing.Create, Permissions.Costing.Edit, Permissions.Costing.Submit, Permissions.Costing.Discard];

    private static readonly string[] Manager = [Permissions.Costing.View, Permissions.Costing.Approve, Permissions.Costing.Reject];

    public CostingPageTests() => Services.AddSingleton<Gms.Shared.Master.ICustomerApi>(new MockCustomerApi());

    private ICostingApi Api => Services.GetRequiredService<ICostingApi>();

    private MockCostingStore Store => Services.GetRequiredService<MockCostingStore>();

    private static DateOnly Tomorrow => MockCostingStore.Today.AddDays(1);

    private CostingDetailDto Draft(DateOnly? effective = null)
    {
        var draft = Sync(Api.CreateAsync(new CreateCostingRequest(MockFgApi.KemejaId)));
        var lines = draft.Lines.Select(l => new SaveCostingLine(l.ProcessId, l.RatePerSecond, l.AdjustmentPercent,
            l.Cells.Select(c => new SaveCostingCell(c.SizeId, c.StandardSeconds)).ToList())).ToList();
        return Sync(Api.SaveAsync(draft.Id, new SaveCostingRequest(effective ?? Tomorrow, null, lines, draft.RowVersion)));
    }

    private IRenderedComponent<CostingDetailPage> Detail(string code)
    {
        var cut = Render<CostingDetailPage>(p => p.Add(x => x.Kode, code));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".gms-costing")));
        return cut;
    }

    private static AngleSharp.Dom.IElement Button(IRenderedComponent<CostingDetailPage> cut, string text) =>
        cut.FindAll("button.gms-btn").First(b => b.TextContent.Trim() == text);

    [Fact]
    public void Daftar_menampilkan_versi_aktif_dan_chip_berjumlah()
    {
        SignIn(Staff);

        var cut = Render<CostingListPage>();

        cut.WaitForAssertion(() => Assert.Contains("CST-KMJ-001-v1", cut.Find("tbody").TextContent));
        Assert.Contains("Active", cut.Find("tbody .gms-tag").TextContent);
        Assert.Contains("Tanpa tarif berlaku", cut.Find(".gms-chips").TextContent);
        Assert.Contains("Buat Costing", cut.Markup);
    }

    [Fact]
    public void Draft_baru_disalin_dari_versi_aktif_dan_tarif_dihitung_saat_mengetik()
    {
        SignIn(Staff);
        var draft = Draft();
        var cut = Detail(draft.Code);

        Assert.Contains("Rp 350", cut.Find(".gms-costing").TextContent); // 5 × 70 detik
        cut.Find("input[aria-label^='Cutting, size'][aria-label$='waktu standar detik']").Input("100");

        Assert.Contains("Rp 500", cut.Find(".gms-costing").TextContent);
        Assert.Contains("Ada perubahan belum disimpan", cut.Markup);
        Assert.True(Button(cut, "Ajukan Approval").HasAttribute("disabled")); // simpan dulu
    }

    [Fact]
    public void Isian_tidak_sah_menahan_simpan_dengan_pesan_di_sel()
    {
        SignIn(Staff);
        var cut = Detail(Draft().Code);

        cut.Find("input[aria-label='Cutting, rate per detik']").Input("1.5");

        Assert.NotEmpty(cut.FindAll(".gms-cellmsg.error"));
        Assert.True(Button(cut, "Simpan Draft").HasAttribute("disabled"));
    }

    [Fact]
    public void Ajukan_lalu_pengaju_hanya_dapat_menarik_kembali()
    {
        SignIn([.. Staff, .. Manager]);
        var cut = Detail(Draft().Code);

        Button(cut, "Ajukan Approval").Click();
        cut.Find(".gms-dialog-footer button.gms-btn-primary").Click();

        cut.WaitForAssertion(() => Assert.Contains("Ajuan Anda harus disetujui pengguna lain.", cut.Markup));
        Assert.DoesNotContain(cut.FindAll("button.gms-btn"), b => b.TextContent.Trim() == "Setujui");
        Assert.Contains("Perbandingan", cut.Markup);
        Button(cut, "Tarik Kembali").Click();
        cut.WaitForAssertion(() => Assert.Contains("Simpan Draft", cut.Markup));
    }

    [Fact]
    public void Approver_lain_melihat_perbandingan_dan_menyetujui()
    {
        SignIn([.. Staff, .. Manager]);
        var draft = Draft();
        Sync(Api.SubmitAsync(draft.Id, new CostingActionRequest(draft.RowVersion)));
        Store.Versions.Single(v => v.Id == draft.Id).SubmittedBy = "Orang Lain";

        var cut = Detail(draft.Code);

        Assert.Contains("Dibandingkan dengan", cut.Markup);
        Button(cut, "Setujui").Click();
        cut.Find(".gms-dialog-footer button.gms-btn-primary").Click();
        cut.WaitForAssertion(() => Assert.Contains("mulai", cut.Find(".gms-pageheader-title").TextContent)); // Terjadwal
        Assert.Contains("Batalkan Jadwal", cut.Markup);
    }

    [Fact]
    public void Perubahan_massal_menampilkan_pratinjau_dan_membuat_draft()
    {
        SignIn(Permissions.Costing.View, Permissions.Costing.GlobalChange.View, Permissions.Costing.GlobalChange.Create, Permissions.Costing.GlobalChange.Apply);
        var changes = Services.GetRequiredService<ICostingGlobalChangeApi>();
        var change = Sync(changes.CreateAsync(new SaveGlobalChangeRequest(new GlobalChangeCriteria(10m, Tomorrow, "Kenaikan upah", null, null, [], []))));
        var cut = Render<GlobalChangePage>(p => p.Add(x => x.Kode, change.Code));
        cut.WaitForAssertion(() => Assert.Contains("Buat Pratinjau", cut.Markup));

        cut.FindAll("button.gms-btn").Single(b => b.TextContent.Trim() == "Buat Pratinjau").Click();

        cut.WaitForAssertion(() => Assert.Contains("Rp 5 → Rp 5,5", cut.Markup));
        cut.FindAll("button.gms-btn").Single(b => b.TextContent.Trim() == "Terapkan").Click();
        cut.Find(".gms-dialog-footer button.gms-btn-primary").Click();
        cut.WaitForAssertion(() => Assert.Contains("CST-KMJ-001-v2", cut.Markup));
    }

    [Fact]
    public void Perubahan_massal_tanpa_izin_melihat_costing_tidak_menawarkan_pratinjau()
    {
        SignIn(Permissions.Costing.GlobalChange.View, Permissions.Costing.GlobalChange.Create);
        var changes = Services.GetRequiredService<ICostingGlobalChangeApi>();
        var change = Sync(changes.CreateAsync(new SaveGlobalChangeRequest(new GlobalChangeCriteria(10m, Tomorrow, "Kenaikan upah", null, null, [], []))));
        var cut = Render<GlobalChangePage>(p => p.Add(x => x.Kode, change.Code));

        cut.WaitForAssertion(() => Assert.Contains("memerlukan izin melihat costing", cut.Markup));
        Assert.DoesNotContain("Buat Pratinjau", cut.Markup);
    }

    [Fact]
    public async Task Versi_terbuka_kedua_ditolak()
    {
        SignIn(Staff);
        await Api.CreateAsync(new CreateCostingRequest(MockFgApi.KemejaId));

        var error = await Assert.ThrowsAsync<ApiException>(() => Api.CreateAsync(new CreateCostingRequest(MockFgApi.KemejaId)));

        Assert.Equal("costing.open-version-exists", error.Problem.Code);
    }

    [Theory]
    [InlineData("CST-KMJ-001-v1", "/costing/CST-KMJ-001-v1")]
    [InlineData("CST-A/B #1-v1", "/costing/CST-A/B%20%231-v1")]
    public void Tautan_costing_meng_escape_kode_per_segmen(string code, string expected) => Assert.Equal(expected, CostingLinks.Detail(code));
}
