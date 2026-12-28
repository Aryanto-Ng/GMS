using System.Net;
using Gms.Api.Tests.Infrastructure;
using Gms.Shared.Enums;
using Gms.Shared.Master;
using Gms.Shared.Problems;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Tests.Master;

/// <summary>Size Berlaku, Routing, Tarif, kesiapan, dan salin dari FG lain (FSD Master Data AC-MD-15 s.d. AC-MD-27).</summary>
[Collection(ApiCollection.Name)]
public sealed class FgStructureTests(ApiFixture fixture)
{
    private TestHost H => fixture.Main;

    private const string Base = "/api/v1/master/fgs";

    // ===== Size Berlaku =====

    [Fact]
    public async Task Size_berlaku_wajib_minimal_satu_dan_hanya_size_aktif_dapat_ditambahkan()
    {
        var fg = await H.NewFgAsync();
        var active = await H.NewSizeAsync();
        var inactive = await H.NewSizeAsync();
        (await H.Api.PostAsync($"/api/v1/master/sizes/{inactive.Id}/deactivate?rowVersion={inactive.RowVersion}", null, H.AdminToken)).Ok();

        var empty = await H.PutSizesAsync(fg.Id, []);
        Assert.Contains("sizeIds", ProblemAssert.Is(empty, HttpStatusCode.UnprocessableEntity, ProblemTypes.ValidationFailed).Errors!.Keys);

        var withInactive = await H.PutSizesAsync(fg.Id, [active.Id, inactive.Id]);
        var problem = ProblemAssert.Is(withInactive, HttpStatusCode.UnprocessableEntity, ProblemTypes.ValidationFailed);
        Assert.Contains(problem.Errors!["sizeIds"], m => m.Contains("nonaktif"));

        var unknown = await H.PutSizesAsync(fg.Id, [Guid.NewGuid()]);
        ProblemAssert.Is(unknown, HttpStatusCode.UnprocessableEntity, ProblemTypes.ValidationFailed);

        var ok = (await H.PutSizesAsync(fg.Id, [active.Id])).Ok().As<FgSizesDto>();
        Assert.Equal([active.Id], ok.SizeIds);
    }

    [Fact]
    public async Task Size_berlaku_terurut_menurut_urutan_tampil()
    {
        var fg = await H.NewFgAsync();
        var third = await H.NewSizeAsync(sortOrder: 300);
        var first = await H.NewSizeAsync(sortOrder: 100);
        var second = await H.NewSizeAsync(sortOrder: 200);

        var result = (await H.PutSizesAsync(fg.Id, [third.Id, first.Id, second.Id])).Ok().As<FgSizesDto>();

        Assert.Equal([first.Id, second.Id, third.Id], result.SizeIds);
    }

    [Fact]
    public async Task Menghapus_size_bertarif_butuh_konfirmasi_lalu_menghapus_tarif_size_itu_saja()
    {
        var setup = await H.NewReadyFgAsync();
        var before = await H.GetGridAsync(setup.Fg.Id);
        Assert.Equal(4, before.Cells.Count(c => c.Rate is not null));

        var blocked = await H.PutSizesAsync(setup.Fg.Id, [setup.Small.Id]);
        var problem = ProblemAssert.Is(blocked, HttpStatusCode.Conflict, ProblemTypes.RuleViolation);
        Assert.Equal(ProblemCodes.FgSizeHasTariffs, problem.Code);
        Assert.Equal(2, problem.Violations![0].Current);

        // Belum ada yang berubah.
        Assert.Equal(4, (await H.GetGridAsync(setup.Fg.Id)).Cells.Count(c => c.Rate is not null));

        (await H.PutSizesAsync(setup.Fg.Id, [setup.Small.Id], confirm: true)).Ok();
        var after = await H.GetGridAsync(setup.Fg.Id);
        Assert.Equal([setup.Small.Id], after.Sizes.Select(s => s.Id));
        Assert.Equal(2, after.Cells.Count(c => c.Rate is not null));
        Assert.All(after.Cells, c => Assert.Equal(setup.Small.Id, c.SizeId));
    }

    [Fact]
    public async Task Menambah_size_membuat_FG_belum_siap_sampai_tarifnya_diisi()
    {
        var setup = await H.NewReadyFgAsync();
        Assert.True(setup.Fg.IsReady);
        var extra = await H.NewSizeAsync(sortOrder: 30);

        (await H.PutSizesAsync(setup.Fg.Id, [setup.Small.Id, setup.Medium.Id, extra.Id])).Ok();

        var fg = await H.GetFgAsync(setup.Fg.Id);
        Assert.False(fg.IsReady);
        var readiness = await H.GetReadinessAsync(setup.Fg.Id);
        Assert.Contains(readiness.Items, i => !i.Ok && i.Code == "fg.tariffs" && i.Message.Contains("Cutting") && i.Message.Contains(extra.Code));
        Assert.Contains(readiness.Items, i => !i.Ok && i.Message.Contains("Sewing"));
    }

    // ===== Routing =====

    [Fact]
    public async Task Routing_menolak_kosong_ganda_tidak_dikenal_dan_proses_nonaktif()
    {
        var fg = await H.NewFgAsync();
        var a = await H.NewProcessAsync();
        var inactive = await H.NewProcessAsync();
        (await H.Api.PostAsync($"/api/v1/master/processes/{inactive.Id}/deactivate?rowVersion={inactive.RowVersion}", null, H.AdminToken)).Ok();

        Guid[][] invalids = [[], [a.Id, a.Id], [Guid.NewGuid()], [a.Id, inactive.Id]];
        foreach (var invalid in invalids)
        {
            var response = await H.PutRoutingAsync(fg.Id, invalid);
            var problem = ProblemAssert.Is(response, HttpStatusCode.UnprocessableEntity, ProblemTypes.ValidationFailed);
            Assert.Contains("processIds", problem.Errors!.Keys);
        }

        var ok = (await H.PutRoutingAsync(fg.Id, [a.Id])).Ok().As<FgRoutingDto>();
        Assert.Single(ok.Steps);
        Assert.Equal(1, ok.Steps[0].Seq);
    }

    [Fact]
    public async Task Mengubah_urutan_routing_memakai_unik_deferrable_dan_tidak_menghapus_tarif()
    {
        var setup = await H.NewReadyFgAsync();
        var tariffsBefore = (await H.GetGridAsync(setup.Fg.Id)).Cells.Where(c => c.Rate is not null).ToList();

        // Urutan semula CUT, EMB, SEW -> SEW, EMB, CUT (menukar langkah 1 dan 3).
        var result = (await H.PutRoutingAsync(setup.Fg.Id, [setup.Sew.Id, setup.Emb.Id, setup.Cut.Id])).Ok().As<FgRoutingDto>();

        Assert.Equal([setup.Sew.Id, setup.Emb.Id, setup.Cut.Id], result.Steps.Select(s => s.ProcessId));
        Assert.Equal([1, 2, 3], result.Steps.Select(s => s.Seq));

        var grid = await H.GetGridAsync(setup.Fg.Id);
        Assert.Equal([setup.Sew.Id, setup.Cut.Id], grid.InternalSteps.Select(s => s.ProcessId));
        var tariffsAfter = grid.Cells.Where(c => c.Rate is not null).ToList();
        Assert.Equal(tariffsBefore.Count, tariffsAfter.Count);
        foreach (var cell in tariffsBefore)
        {
            Assert.Equal(cell.Rate, tariffsAfter.Single(c => c.ProcessId == cell.ProcessId && c.SizeId == cell.SizeId).Rate);
        }
    }

    [Fact]
    public async Task Menghapus_langkah_bertarif_butuh_konfirmasi_dan_hanya_menghapus_tarif_langkah_itu()
    {
        var setup = await H.NewReadyFgAsync();

        var blocked = await H.PutRoutingAsync(setup.Fg.Id, [setup.Cut.Id, setup.Emb.Id]);
        var problem = ProblemAssert.Is(blocked, HttpStatusCode.Conflict, ProblemTypes.RuleViolation);
        Assert.Equal(ProblemCodes.FgStepHasTariffs, problem.Code);

        (await H.PutRoutingAsync(setup.Fg.Id, [setup.Cut.Id, setup.Emb.Id], confirm: true)).Ok();
        var grid = await H.GetGridAsync(setup.Fg.Id);
        Assert.Equal([setup.Cut.Id], grid.InternalSteps.Select(s => s.ProcessId));
        Assert.Equal(2, grid.Cells.Count(c => c.Rate is not null));
    }

    [Fact]
    public async Task Menghapus_langkah_vendor_tidak_butuh_konfirmasi_karena_tidak_punya_tarif()
    {
        var setup = await H.NewReadyFgAsync();

        (await H.PutRoutingAsync(setup.Fg.Id, [setup.Cut.Id, setup.Sew.Id])).Ok();

        Assert.Empty((await H.GetGridAsync(setup.Fg.Id)).VendorSteps);
    }

    [Fact]
    public async Task Menambah_langkah_Internal_baru_membuat_FG_belum_siap()
    {
        var setup = await H.NewReadyFgAsync();
        var qc = await H.NewProcessAsync(ProcessType.Internal, name: "QC");

        (await H.PutRoutingAsync(setup.Fg.Id, [setup.Cut.Id, setup.Emb.Id, setup.Sew.Id, qc.Id])).Ok();

        Assert.False((await H.GetFgAsync(setup.Fg.Id)).IsReady);
        var grid = await H.GetGridAsync(setup.Fg.Id);
        Assert.All(grid.Cells.Where(c => c.ProcessId == qc.Id), c => Assert.Null(c.Rate));
    }

    // ===== Tarif =====

    [Fact]
    public async Task Grid_tarif_memuat_langkah_Internal_x_size_dan_langkah_vendor_terpisah()
    {
        var setup = await H.NewReadyFgAsync(fillTariffs: false);

        var grid = await H.GetGridAsync(setup.Fg.Id);

        Assert.Equal([setup.Cut.Id, setup.Sew.Id], grid.InternalSteps.Select(s => s.ProcessId));
        Assert.Equal([setup.Emb.Id], grid.VendorSteps.Select(s => s.ProcessId));
        Assert.Equal([setup.Small.Id, setup.Medium.Id], grid.Sizes.Select(s => s.Id));
        Assert.Equal(4, grid.Cells.Count);
        Assert.All(grid.Cells, c => Assert.Null(c.Rate));
    }

    [Fact]
    public async Task Grid_tarif_hanya_baca_menampilkan_versi_berlaku_dan_penanda_terjadwal()
    {
        var setup = await H.NewReadyFgAsync();
        await H.SetTariffsAsync(setup.Fg.Id, [new TariffCell(setup.Cut.Id, setup.Small.Id, 1250.12345m)]);

        var grid = await H.GetGridAsync(setup.Fg.Id);

        Assert.Equal(1250.12345m, grid.Cells.Single(c => c.ProcessId == setup.Cut.Id && c.SizeId == setup.Small.Id).Rate);
        Assert.StartsWith("CST-", grid.EffectiveCostingCode);
        Assert.NotNull(grid.EffectiveDate);
        Assert.Null(grid.ScheduledCostingCode);
        // Rute simpan tarif sudah dihapus (AC-MD-E01).
        var put = await H.Api.PutAsync($"{Base}/{setup.Fg.Id}/tariffs", new { cells = Array.Empty<TariffCell>(), rowVersion = 1 }, H.AdminToken);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, put.Status);
    }

    [Fact]
    public async Task Menghapus_size_bertarif_butuh_konfirmasi_dan_riwayat_costing_tetap_utuh()
    {
        var setup = await H.NewReadyFgAsync();

        var withoutConfirm = await H.PutSizesAsync(setup.Fg.Id, [setup.Small.Id]);
        Assert.Equal(ProblemCodes.FgSizeHasTariffs,
            ProblemAssert.Is(withoutConfirm, HttpStatusCode.Conflict, ProblemTypes.RuleViolation).Code);
        (await H.PutSizesAsync(setup.Fg.Id, [setup.Small.Id], confirm: true)).Ok();

        Assert.True((await H.GetFgAsync(setup.Fg.Id)).IsReady);
        await using var db = H.CreateDbContext();
        Assert.Equal(4, await db.CostingCells.CountAsync(c => db.Costings.Any(v => v.Id == c.CostingId && v.FgId == setup.Fg.Id)));
        var sizeAudit = await db.Database
            .SqlQuery<string>($"SELECT new_value::text AS \"Value\" FROM audit_logs WHERE event_type = 'FgSizesChanged' AND target_id = {setup.Fg.Id.ToString()} ORDER BY id DESC LIMIT 1")
            .SingleAsync();
        Assert.Contains("removedTariffs", sizeAudit);
    }

    // ===== Kesiapan =====

    [Fact]
    public async Task Kesiapan_menjelaskan_alasan_spesifik_dan_berubah_siap_setelah_dilengkapi()
    {
        var fg = await H.NewFgAsync();

        var empty = await H.GetReadinessAsync(fg.Id);
        Assert.False(empty.IsReady);
        Assert.Contains(empty.Items, i => i.Code == "fg.sizes" && !i.Ok && i.FixTarget == "sizes");
        Assert.Contains(empty.Items, i => i.Code == "fg.routing" && !i.Ok && i.FixTarget == "routing");

        var setup = await H.NewReadyFgAsync(fillTariffs: false);
        var missing = await H.GetReadinessAsync(setup.Fg.Id);
        Assert.False(missing.IsReady);
        Assert.Equal(4, missing.Items.Count(i => i.Code == "fg.tariffs" && !i.Ok));
        Assert.Contains(missing.Items, i => i.Message == $"Tarif {setup.Cut.Name} untuk size {setup.Small.Code}: belum ada costing yang disetujui.");

        await H.FillAllTariffsAsync(setup.Fg.Id);
        var ready = await H.GetReadinessAsync(setup.Fg.Id);
        Assert.True(ready.IsReady);
        Assert.All(ready.Items, i => Assert.True(i.Ok));
        Assert.True((await H.GetFgAsync(setup.Fg.Id)).IsReady);
    }

    [Fact]
    public async Task FG_dengan_routing_hanya_vendor_tidak_butuh_tarif_dan_langsung_siap()
    {
        var size = await H.NewSizeAsync();
        var vendorProcess = await H.NewProcessAsync(ProcessType.Vendor);
        var fg = await H.NewFgAsync();
        (await H.PutSizesAsync(fg.Id, [size.Id])).Ok();
        (await H.PutRoutingAsync(fg.Id, [vendorProcess.Id])).Ok();

        Assert.True((await H.GetFgAsync(fg.Id)).IsReady);
    }

    // ===== Salin dari FG lain =====

    [Fact]
    public async Task Salin_pratinjau_menampilkan_routing_tarif_dan_size_yang_dilewati()
    {
        var source = await H.NewReadyFgAsync();
        var onlySmall = await H.NewFgAsync();
        (await H.PutSizesAsync(onlySmall.Id, [source.Small.Id])).Ok();

        var preview = (await H.Api.PostAsync($"{Base}/{onlySmall.Id}/copy-from/preview",
            new CopyFgRequest(source.Fg.Id), H.AdminToken)).Ok().As<CopyFgPreviewDto>();

        Assert.Equal(3, preview.Steps.Count);
        Assert.Equal(2, preview.Cells.Count);
        Assert.All(preview.Cells, c => Assert.Equal(source.Small.Id, c.SizeId));
        Assert.Equal([source.Medium.Code], preview.SkippedSizeCodes);
        Assert.False(preview.WillOverwriteExisting);
    }

    [Fact]
    public async Task Salin_ke_FG_kosong_menyalin_routing_saja_bila_sumber_tanpa_waktu_standar()
    {
        var source = await H.NewReadyFgAsync();
        var target = await H.NewFgAsync();
        (await H.PutSizesAsync(target.Id, [source.Small.Id, source.Medium.Id])).Ok();

        var preview = (await H.Api.PostAsync($"{Base}/{target.Id}/copy-from/preview",
            new CopyFgRequest(source.Fg.Id), H.AdminToken)).Ok().As<CopyFgPreviewDto>();
        var copied = (await H.Api.PostAsync($"{Base}/{target.Id}/copy-from", new CopyFgRequest(source.Fg.Id), H.AdminToken)).Ok().As<FgDto>();

        Assert.Null(preview.SourceCostingCode);
        Assert.Contains("waktu standar", preview.CostingSkippedReason);
        Assert.False(copied.IsReady);
        var targetGrid = await H.GetGridAsync(target.Id);
        Assert.Equal([source.Cut.Id, source.Sew.Id], targetGrid.InternalSteps.Select(s => s.ProcessId));
        Assert.All(targetGrid.Cells, c => Assert.Null(c.Rate));
        await using var db = H.CreateDbContext();
        Assert.False(await db.Costings.AnyAsync(c => c.FgId == target.Id));
    }

    [Fact]
    public async Task Salin_ke_FG_yang_sudah_punya_routing_butuh_konfirmasi_menimpa()
    {
        var source = await H.NewReadyFgAsync();
        var target = await H.NewReadyFgAsync();
        (await H.PutSizesAsync(target.Fg.Id, [source.Small.Id, source.Medium.Id], confirm: true)).Ok();

        var withoutConfirm = await H.Api.PostAsync($"{Base}/{target.Fg.Id}/copy-from", new CopyFgRequest(source.Fg.Id), H.AdminToken);
        Assert.Equal(ProblemCodes.FgCopyNeedsConfirm, ProblemAssert.Is(withoutConfirm, HttpStatusCode.Conflict, ProblemTypes.RuleViolation).Code);
        Assert.Equal(target.Cut.Id, (await H.GetGridAsync(target.Fg.Id)).InternalSteps[0].ProcessId);

        (await H.Api.PostAsync($"{Base}/{target.Fg.Id}/copy-from", new CopyFgRequest(source.Fg.Id, true), H.AdminToken)).Ok();
        Assert.Equal(source.Cut.Id, (await H.GetGridAsync(target.Fg.Id)).InternalSteps[0].ProcessId);
    }

    [Fact]
    public async Task Salin_menolak_sumber_yang_sama_tidak_ada_atau_belum_punya_routing()
    {
        var fg = await H.NewFgAsync();
        var noRouting = await H.NewFgAsync();

        foreach (var sourceId in new[] { fg.Id, Guid.NewGuid(), noRouting.Id })
        {
            var response = await H.Api.PostAsync($"{Base}/{fg.Id}/copy-from/preview", new CopyFgRequest(sourceId), H.AdminToken);
            Assert.Contains("sourceFgId", ProblemAssert.Is(response, HttpStatusCode.UnprocessableEntity, ProblemTypes.ValidationFailed).Errors!.Keys);
        }
    }

    [Fact]
    public async Task Struktur_FG_dilindungi_permission_terpisah_untuk_routing_dan_tarif()
    {
        var setup = await H.NewReadyFgAsync();
        var fgEditOnly = await H.CreateReadyUserAsync((await H.CreateRoleAsync(null,
            Gms.Shared.Security.Permissions.MasterData.FG.View, Gms.Shared.Security.Permissions.MasterData.FG.Edit)).Id);
        var tariffView = await H.CreateReadyUserAsync((await H.CreateRoleAsync(null,
            Gms.Shared.Security.Permissions.MasterData.FG.View, Gms.Shared.Security.Permissions.MasterData.Tarif.View)).Id);

        // Hanya FG.Edit: tidak boleh melihat/ubah tarif maupun routing.
        ProblemAssert.Is(await H.Api.GetAsync($"{Base}/{setup.Fg.Id}/tariffs", fgEditOnly.Token), HttpStatusCode.Forbidden, ProblemTypes.Forbidden);
        ProblemAssert.Is(await H.Api.GetAsync($"{Base}/{setup.Fg.Id}/routing", fgEditOnly.Token), HttpStatusCode.Forbidden, ProblemTypes.Forbidden);
        Assert.True((await H.Api.GetAsync($"{Base}/{setup.Fg.Id}/sizes", fgEditOnly.Token)).IsSuccess);

        Assert.True((await H.Api.GetAsync($"{Base}/{setup.Fg.Id}/tariffs", tariffView.Token)).IsSuccess);

        // Salin butuh Routing.Edit.
        var copy = await H.Api.PostAsync($"{Base}/{setup.Fg.Id}/copy-from/preview", new CopyFgRequest(setup.Fg.Id), fgEditOnly.Token);
        ProblemAssert.Is(copy, HttpStatusCode.Forbidden, ProblemTypes.Forbidden);
    }
}
