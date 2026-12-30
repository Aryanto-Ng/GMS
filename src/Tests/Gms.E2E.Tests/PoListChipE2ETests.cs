using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Gms.E2E.Tests;

/// <summary>Chip cepat Daftar PO mengikuti tautan Beranda, juga setelah pengguna mematikannya pada tab yang sama.</summary>
[Collection(StackCollection.Name)]
public sealed class PoListChipE2ETests(StackFixture stack)
{
    [Theory]
    [InlineData("PO Terlambat", "Terlambat")]
    [InlineData("Jatuh Tempo 7 Hari", "Jatuh Tempo 7 Hari")]
    [InlineData("PO Belum Ada No. Customer", "PO Customer belum ada")]
    [InlineData("Kebutuhan Belum Terencana", "Sisa Rencana")]
    public async Task Chip_menyala_lagi_dari_tautan_Beranda_setelah_dimatikan(string card, string label)
    {
        var page = await stack.LoginAsAdminAsync();
        await StackFixture.GotoInteractiveAsync(page, "/");
        var link = page.Locator($"[aria-label='{card}'] h3 a");
        var chip = page.Locator("button.gms-chipbtn:visible").Filter(new() { HasText = label });
        var home = page.GetByRole(AriaRole.Tab, new() { Name = "Beranda" });

        await link.ClickAsync();
        await Expect(chip).ToHaveAttributeAsync("aria-pressed", "true");
        await chip.ClickAsync();
        await Expect(chip).ToHaveAttributeAsync("aria-pressed", "false");

        await home.ClickAsync();
        await link.ClickAsync();
        await Expect(chip).ToHaveAttributeAsync("aria-pressed", "true");
    }
}
