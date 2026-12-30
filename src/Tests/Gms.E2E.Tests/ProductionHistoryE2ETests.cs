using Gms.Shared.Common;
using Gms.Shared.Production;
using Gms.Shared.WorkOrders;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Gms.E2E.Tests;

/// <summary>Tautan widget Output Hari Ini ke Riwayat Produksi (FSD Beranda W-07). Tumpukan sendiri agar jumlah catatan pasti.</summary>
public sealed class ProductionHistoryE2ETests(StackFixture stack) : IClassFixture<StackFixture>
{
    [Fact]
    public async Task Tautan_Beranda_membuka_Riwayat_dengan_filter_hari_ini()
    {
        var data = await stack.Seed.CreateBaseDataAsync();
        var po = await stack.Seed.CreateConfirmedPoAsync(data);
        var wo = await stack.Seed.CreateReleasedWoAsync(po);
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(7)).DateTime);
        foreach (var date in new[] { today.AddDays(-1), today })
        {
            await stack.Seed.PostAsync<SaveOutputsResult>("/api/v1/production/outputs", new SaveOutputsRequest(
                wo.Id, 1, date, [new OutputRow(data.WorkerId, [new WoLineQty(wo.Lines[0].Id, 5)])]));
        }

        var page = await stack.LoginAsAdminAsync();
        await StackFixture.GotoInteractiveAsync(page, "/");
        var bar = page.Locator("[aria-label='Output Hari Ini'] a[href='/production/history?hariIni=true']").First;
        var rows = page.Locator("table.gms-table:visible tbody tr");
        var onlyToday = page.GetByLabel("Hari ini saja");

        await bar.ClickAsync();
        await Expect(rows).ToHaveCountAsync(1);
        await Expect(onlyToday).ToBeCheckedAsync();

        await onlyToday.UncheckAsync();
        await Expect(rows).ToHaveCountAsync(2);

        // Tab Riwayat yang sama dipakai ulang: tautan harus menyalakan filter lagi.
        await page.GetByRole(AriaRole.Tab, new() { Name = "Beranda" }).ClickAsync();
        await bar.ClickAsync();
        await Expect(rows).ToHaveCountAsync(1);
        await Expect(onlyToday).ToBeCheckedAsync();
    }
}
