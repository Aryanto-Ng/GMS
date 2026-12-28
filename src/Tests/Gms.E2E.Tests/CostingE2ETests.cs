using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Gms.E2E.Tests;

/// <summary>Costing FG pada tumpukan nyata: klien Http, rute catch-all, siklus draft → approval, dan perubahan massal.</summary>
[Collection(StackCollection.Name)]
public sealed class CostingE2ETests(StackFixture stack)
{
    [Fact]
    public async Task Buat_dari_tab_tarif_isi_ajukan_dan_setujui_lalu_perubahan_massal_membuat_draft()
    {
        var data = await stack.Seed.CreateBaseDataAsync(); // sudah punya costing v1 aktif
        var page = await stack.LoginAsAdminAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);

        // Tab Tarif FG: tautan costing dan riwayat.
        await StackFixture.GotoInteractiveAsync(page, $"/master/fgs/{data.FgId}");
        await page.GetByRole(AriaRole.Tab, new() { Name = "Tarif" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = $"CST-{data.FgCode}-v1" }).First).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Buat Costing" }).ClickAsync();
        var create = page.GetByRole(AriaRole.Dialog, new() { Name = "Buat Costing" });
        await Expect(create).ToContainTextAsync("Disalin dari versi 1");
        await create.GetByRole(AriaRole.Button, new() { Name = "Buat Draft" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex($"/costing/CST-{data.FgCode}-v2$"));

        // Isi tanggal (harus setelah versi 1) dan ubah waktu, simpan, ajukan.
        var tomorrow = DateTime.UtcNow.AddHours(7).AddDays(1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await page.GetByLabel("Tanggal mulai berlaku").FillAsync(tomorrow);
        await page.GetByLabel(new Regex("^Cutting .*, size S.*, waktu standar detik$")).FillAsync("100");
        await Expect(page.Locator(".gms-costing")).ToContainTextAsync("Rp 500");
        await page.GetByRole(AriaRole.Button, new() { Name = "Simpan Draft" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Ajukan Approval" }).ClickAsync();
        await page.GetByRole(AriaRole.Dialog, new() { Name = "Ajukan Approval?" }).GetByRole(AriaRole.Button, new() { Name = "Ajukan Approval" }).ClickAsync();

        // Administrator boleh menyetujui ajuannya sendiri (AC-CS-07).
        await Expect(page.Locator(".gms-costing")).ToContainTextAsync("Rp 350 → Rp 500");
        await page.GetByRole(AriaRole.Button, new() { Name = "Setujui" }).ClickAsync();
        await page.GetByRole(AriaRole.Dialog, new() { Name = "Setujui costing?" }).GetByRole(AriaRole.Button, new() { Name = "Setujui Costing" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Batalkan Jadwal" })).ToBeVisibleAsync();

        // Daftar.
        await StackFixture.GotoInteractiveAsync(page, "/costing");
        await page.GetByLabel("Cari FG atau kode costing").FillAsync(data.FgCode);
        await page.GetByLabel("Cari FG atau kode costing").PressAsync("Tab");
        await Expect(page.Locator(".gms-table tbody tr")).ToHaveCountAsync(2);

        // Perubahan massal: versi terjadwal mulai besok, jadi tanggal massal harus sesudahnya.
        await StackFixture.GotoInteractiveAsync(page, "/costing/massal/baru");
        await page.GetByLabel("Persentase").FillAsync("+10");
        await page.GetByLabel("Tanggal mulai berlaku").FillAsync(DateTime.UtcNow.AddDays(40).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        await page.GetByLabel("Alasan").FillAsync("Kenaikan upah E2E");
        await page.GetByRole(AriaRole.Button, new() { Name = "Buat Pratinjau" }).ClickAsync();
        await Expect(page).ToHaveURLAsync(new Regex("/costing/massal/CM-"));
        await page.GetByRole(AriaRole.Button, new() { Name = "Buat Pratinjau" }).ClickAsync();
        await page.GetByLabel("Cari FG").FillAsync(data.FgCode);
        await page.GetByLabel("Cari FG").PressAsync("Tab");
        await Expect(page.GetByRole(AriaRole.Table, new() { Name = "FG yang terdampak" })).ToContainTextAsync("Rp 5 → Rp 5,5");
        await page.GetByRole(AriaRole.Button, new() { Name = "Terapkan" }).ClickAsync();
        await page.GetByRole(AriaRole.Dialog, new() { Name = "Terapkan perubahan?" }).GetByRole(AriaRole.Button, new() { Name = "Terapkan" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = $"CST-{data.FgCode}-v3" })).ToBeVisibleAsync();

        // Widget Beranda dimuat dari server.
        await StackFixture.GotoInteractiveAsync(page, "/");
        await Expect(page.GetByRole(AriaRole.Region, new() { Name = "Ringkasan Costing" })).ToContainTextAsync("FG tanpa tarif berlaku");

        // Ekspor Excel master.
        await StackFixture.GotoInteractiveAsync(page, "/master/fgs");
        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Button, new() { Name = "Ekspor Excel" }).ClickAsync());
        Assert.EndsWith(".xlsx", download.SuggestedFilename);

        Assert.Empty(errors);
    }

    [Fact]
    public async Task Kode_FG_berkarakter_khusus_dapat_dibuka_lalu_tolak_wajib_beralasan_dan_direvisi()
    {
        var data = await stack.Seed.CreateBaseDataAsync();
        var fgCode = $"QA/{data.FgCode}.v1/B"; // garis miring dan titik menguji rute catch-all ("_" menunggu BUG-006)
        var fg = await stack.Seed.PostAsync<Gms.Shared.Master.FgDto>("/api/v1/master/fgs",
            new Gms.Shared.Master.SaveFgRequest(fgCode, "Kemeja Khusus", "Kemeja", data.CustomerId, null));
        var sizes = await stack.Seed.PutAsync<Gms.Shared.Master.FgSizesDto>($"/api/v1/master/fgs/{fg.Id}/sizes",
            new Gms.Shared.Master.SaveFgSizesRequest([data.SizeSId], false, fg.RowVersion));
        await stack.Seed.PutAsync<Gms.Shared.Master.FgRoutingDto>($"/api/v1/master/fgs/{fg.Id}/routing",
            new Gms.Shared.Master.SaveRoutingRequest([data.CuttingId], false, sizes.RowVersion));
        var draft = await stack.Seed.PostAsync<Gms.Shared.Costings.CostingDetailDto>("/api/v1/costings",
            new Gms.Shared.Costings.CreateCostingRequest(fg.Id));

        var page = await stack.LoginAsAdminAsync();
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);

        // Dibuka dari daftar (klik tautan), bukan hanya lewat URL.
        await StackFixture.GotoInteractiveAsync(page, "/costing");
        await page.GetByLabel("Cari FG atau kode costing").FillAsync(fgCode);
        await page.GetByLabel("Cari FG atau kode costing").PressAsync("Tab");
        await Expect(page.Locator(".gms-table tbody tr")).ToHaveCountAsync(1); // tunggu hasil filter, bukan daftar lama
        await page.GetByRole(AriaRole.Link, new() { Name = draft.Code }).ClickAsync();
        await Expect(page.Locator(".gms-costing")).ToBeVisibleAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = $"{draft.Code} · Kemeja Khusus" })).ToBeVisibleAsync();

        // Muat ulang penuh pada URL yang sama.
        await page.RunAndWaitForWebSocketAsync(async () => await page.ReloadAsync());
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = $"{draft.Code} · Kemeja Khusus" })).ToBeVisibleAsync();

        await page.GetByLabel("Tanggal mulai berlaku").FillAsync(DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        await page.GetByLabel(new Regex("^Cutting .*rate per detik$")).FillAsync("5");
        await page.GetByLabel(new Regex("^Cutting .*waktu standar detik$")).FillAsync("100");
        await page.GetByRole(AriaRole.Button, new() { Name = "Simpan Draft" }).ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Ajukan Approval" }).ClickAsync();
        await page.GetByRole(AriaRole.Dialog, new() { Name = "Ajukan Approval?" }).GetByRole(AriaRole.Button, new() { Name = "Ajukan Approval" }).ClickAsync();

        // Tolak: aksi destruktif memakai dialog dengan alasan wajib.
        await page.GetByRole(AriaRole.Button, new() { Name = "Tolak" }).ClickAsync();
        var reject = page.GetByRole(AriaRole.Dialog, new() { Name = "Tolak costing?" });
        var confirm = reject.GetByRole(AriaRole.Button, new() { Name = "Tolak Costing" });
        await Expect(confirm).ToBeDisabledAsync();
        await reject.GetByRole(AriaRole.Textbox).FillAsync("Waktu terlalu lama");
        await reject.GetByRole(AriaRole.Textbox).PressAsync("Tab");
        await confirm.ClickAsync();
        await Expect(page.GetByText(new Regex("Ditolak oleh .*: Waktu terlalu lama"))).ToBeVisibleAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Revisi" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Simpan Draft" })).ToBeVisibleAsync();

        Assert.Empty(errors);
    }
}
