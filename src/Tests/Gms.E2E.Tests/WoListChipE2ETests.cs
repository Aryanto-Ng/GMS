using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Gms.E2E.Tests;

/// <summary>Chip cepat yang dinyalakan tautan Beranda harus tetap mati setelah dimatikan pengguna, walau tabnya dirender ulang.</summary>
[Collection(StackCollection.Name)]
public sealed class WoListChipE2ETests(StackFixture stack)
{
    [Fact]
    public async Task Chip_Terlambat_tetap_mati_setelah_berpindah_tab_dan_menyala_lagi_dari_tautan_Beranda()
    {
        var page = await stack.LoginAsAdminAsync();
        await StackFixture.GotoInteractiveAsync(page, "/");
        var link = page.Locator("[aria-label='WO Terlambat'] h3 a");
        var chip = page.GetByRole(AriaRole.Button, new() { Name = "Terlambat", Exact = true });
        var home = page.GetByRole(AriaRole.Tab, new() { Name = "Beranda" });
        var listTab = page.GetByRole(AriaRole.Tab, new() { NameRegex = new("Work ?Order|WoList") });

        await link.ClickAsync();
        await Expect(chip).ToHaveAttributeAsync("aria-pressed", "true");
        await chip.ClickAsync();
        await Expect(chip).ToHaveAttributeAsync("aria-pressed", "false");

        await home.ClickAsync();
        await Expect(link).ToBeVisibleAsync();
        await listTab.ClickAsync();
        await Expect(chip).ToBeVisibleAsync();
        await Task.Delay(700); // beri kesempatan render ulang dari server sebelum memastikan chip tetap mati
        await Expect(chip).ToHaveAttributeAsync("aria-pressed", "false");

        await home.ClickAsync();
        await link.ClickAsync();
        await Expect(chip).ToHaveAttributeAsync("aria-pressed", "true");
    }
}
