using Gms.Shared.Common;
using Gms.Shared.Payroll;
using Gms.Shared.Production;
using Gms.Shared.WorkOrders;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Gms.E2E.Tests;

/// <summary>
/// Input Penyesuaian lewat UI terhadap API nyata. Memakai tumpukan sendiri (bukan koleksi bersama) karena tes ini menutup periode gaji,
/// sedangkan periode harus berurutan dan akan bertabrakan dengan alur payroll pada database bersama.
/// </summary>
public sealed class AdjustmentE2ETests(StackFixture stack) : IClassFixture<StackFixture>
{
    [Fact]
    public async Task Penyesuaian_periode_tertutup_tersimpan_lewat_UI()
    {
        var data = await stack.Seed.CreateBaseDataAsync();
        var po = await stack.Seed.CreateConfirmedPoAsync(data);
        var wo = await stack.Seed.CreateReleasedWoAsync(po);
        var line = wo.Lines[0];
        var workDate = new DateOnly(2020, 1, 2);
        await stack.Seed.PostAsync<SaveOutputsResult>("/api/v1/production/outputs", new SaveOutputsRequest(
            wo.Id, 1, workDate, [new OutputRow(data.WorkerId, [new WoLineQty(line.Id, 30)])]));
        var period = await stack.Seed.PostAsync<PayrollPeriodDto>("/api/v1/payroll/periods",
            new SavePeriodRequest(new DateOnly(2020, 1, 1), new DateOnly(2020, 1, 7), null));
        var preview = await stack.Seed.PostAsync<ClosePreviewDto>($"/api/v1/payroll/periods/{period.Id}/close/preview");
        await stack.Seed.PostAsync<PayrollPeriodDto>($"/api/v1/payroll/periods/{period.Id}/close",
            new ClosePeriodRequest(preview.ConfirmationCode, period.RowVersion));

        var page = await stack.LoginAsAdminAsync();
        await StackFixture.GotoInteractiveAsync(page, "/production/adjustments");
        await page.Locator("select").Nth(0).SelectOptionAsync(new SelectOptionValue { Value = wo.Id.ToString() });
        await Expect(page.Locator("select").Nth(1).Locator("option")).Not.ToHaveCountAsync(1);
        await page.Locator("select").Nth(1).SelectOptionAsync(new SelectOptionValue { Index = 1 });
        await page.Locator("select").Nth(2).SelectOptionAsync(new SelectOptionValue { Value = data.WorkerId.ToString() });
        await page.Locator("input[type=date]").Nth(0).FillAsync(workDate.ToString("yyyy-MM-dd"));
        await page.Locator("textarea").FillAsync("salah hitung");
        await page.GetByLabel($"{line.ColorSize.ColorName} · {line.ColorSize.SizeCode}").FillAsync("-5");
        await page.GetByRole(AriaRole.Button, new() { Name = "Simpan penyesuaian" }).ClickAsync();

        await Expect(page.GetByText("Penyesuaian tersimpan.")).ToBeVisibleAsync();
        var progress = await stack.Seed.GetAsync<WoProgressDto>($"/api/v1/work-orders/{wo.Id}/progress");
        Assert.Equal(25, progress.Steps[0].TotalOutput);
    }
}
