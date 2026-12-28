using System.Net;
using Gms.Api.Tests.Infrastructure;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Dashboard;
using Gms.Shared.Master;
using Gms.Shared.Notifications;
using Gms.Shared.Problems;
using Gms.Shared.Security;
using Gms.Shared.WorkOrders;
using Microsoft.EntityFrameworkCore;
using static Gms.Api.Tests.Infrastructure.PoHelpers;
using P = Gms.Shared.Security.Permissions;

namespace Gms.Api.Tests.Costings;

/// <summary>Costing FG (FSD Costing v1.0): perhitungan, approval, tanggal berlaku, pemakaian tarif, dan konkurensi.</summary>
[Collection(ApiCollection.Name)]
public sealed class CostingWorkflowTests(ApiFixture fixture)
{
    private TestHost H => fixture.Main;

    private async Task<TestUser> UserAsync(params string[] permissions) =>
        await H.CreateReadyUserAsync((await H.CreateRoleAsync(null, permissions)).Id);

    private Task<TestUser> StaffAsync() =>
        UserAsync(P.Costing.View, P.Costing.Create, P.Costing.Edit, P.Costing.Submit, P.Costing.Discard);

    private Task<TestUser> ManagerAsync() => UserAsync(P.Costing.View, P.Costing.Approve, P.Costing.Reject, P.Costing.Export);

    [Fact]
    public async Task Alur_lengkap_menghitung_tarif_menerapkan_hak_approver_dan_memberi_notifikasi()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var staff = await StaffAsync();
        var manager = await ManagerAsync();

        var draft = await H.CreateCostingAsync(fg.Fg.Id, staff.Token);
        Assert.Equal($"CST-{fg.Fg.Code}-v1", draft.Code);
        Assert.Equal(CostingStatus.Draft, draft.Status);
        Assert.Equal([fg.Cut.Id, fg.Sew.Id], draft.Lines.Select(l => l.ProcessId));
        Assert.All(draft.Lines.SelectMany(l => l.Cells), c => Assert.Null(c.Tariff));

        // Belum lengkap: ditolak dengan satu pelanggaran per sel.
        var incomplete = await H.CostingActionAsync(draft, "submit", staff.Token);
        var problem = ProblemAssert.Is(incomplete, HttpStatusCode.Conflict, ProblemTypes.RuleViolation);
        Assert.Equal(ProblemCodes.CostingIncomplete, problem.Code);
        Assert.Equal(4, problem.Violations!.Count);

        var saved = await H.SaveCostingAsync(draft, Today(), 5m, 120m, staff.Token);
        Assert.All(saved.Lines.SelectMany(l => l.Cells), c => Assert.Equal(600m, c.Tariff));
        Assert.All(saved.Totals, t => Assert.Equal(1200m, t.Total));
        Assert.NotEqual(draft.RowVersion, saved.RowVersion);

        var pending = (await H.CostingActionAsync(saved, "submit", staff.Token)).Ok("submit").As<CostingDetailDto>();
        Assert.Equal(CostingStatus.PendingApproval, pending.Status);
        Assert.Contains(CostingAction.Recall, pending.AllowedActions);
        Assert.DoesNotContain(CostingAction.Approve, pending.AllowedActions);
        Assert.Contains(await H.NotificationsAsync(manager.Token), n => n.TypeCode == "NE-13");

        var seenByManager = await H.GetCostingAsync(pending.Id, manager.Token);
        Assert.Contains(CostingAction.Approve, seenByManager.AllowedActions);
        var approved = (await H.CostingActionAsync(seenByManager, "approve", manager.Token)).Ok("approve").As<CostingDetailDto>();
        Assert.Equal(CostingDisplayStatus.Active, approved.DisplayStatus);
        Assert.True((await H.GetFgAsync(fg.Fg.Id)).IsReady);
        Assert.Contains(await H.NotificationsAsync(staff.Token), n => n.TypeCode == "NE-14");
        Assert.DoesNotContain(await H.NotificationsAsync(manager.Token), n => n.TypeCode == "NE-14");

        var grid = await H.GetGridAsync(fg.Fg.Id);
        Assert.Equal(approved.Code, grid.EffectiveCostingCode);
        Assert.All(grid.Cells, c => Assert.Equal(600m, c.Rate));
    }

    [Fact]
    public async Task Pengaju_tidak_boleh_memutuskan_sendiri_kecuali_Administrator()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var both = await UserAsync(P.Costing.View, P.Costing.Create, P.Costing.Edit, P.Costing.Submit, P.Costing.Approve, P.Costing.Reject);
        var pending = await H.PendingCostingAsync(fg.Fg.Id, both.Token);

        foreach (var response in new[]
                 {
                     await H.CostingActionAsync(pending, "approve", both.Token),
                     await H.CostingReasonAsync(pending, "reject", "tidak", both.Token),
                 })
        {
            Assert.Equal(ProblemCodes.CostingSelfApproval,
                ProblemAssert.Is(response, HttpStatusCode.Forbidden, ProblemTypes.Forbidden).Code);
        }

        var own = await H.NewReadyFgAsync(fillTariffs: false);
        var adminPending = await H.PendingCostingAsync(own.Fg.Id, H.AdminToken);
        (await H.CostingActionAsync(adminPending, "approve", H.AdminToken)).Ok("Administrator menyetujui ajuannya sendiri");
    }

    [Fact]
    public async Task Tolak_wajib_beralasan_lalu_revisi_dan_hanya_satu_versi_terbuka()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var staff = await StaffAsync();
        var manager = await ManagerAsync();
        var pending = await H.PendingCostingAsync(fg.Fg.Id, staff.Token);

        ProblemAssert.Is(await H.CostingReasonAsync(pending, "reject", "  ", manager.Token),
            HttpStatusCode.UnprocessableEntity, ProblemTypes.ValidationFailed);
        var rejected = (await H.CostingReasonAsync(pending, "reject", "Rate terlalu tinggi", manager.Token)).Ok().As<CostingDetailDto>();
        Assert.Equal("Rate terlalu tinggi", rejected.DecisionReason);
        Assert.Contains(await H.NotificationsAsync(staff.Token), n => n.TypeCode == "NE-15");

        var second = await H.Api.PostAsync("/api/v1/costings", new CreateCostingRequest(fg.Fg.Id), staff.Token);
        Assert.Equal(ProblemCodes.CostingOpenVersionExists,
            ProblemAssert.Is(second, HttpStatusCode.Conflict, ProblemTypes.RuleViolation).Code);

        var revised = (await H.CostingActionAsync(rejected, "revise", staff.Token)).Ok().As<CostingDetailDto>();
        var discarded = (await H.CostingActionAsync(revised, "discard", staff.Token)).Ok().As<CostingDetailDto>();
        Assert.Equal(CostingStatus.Discarded, discarded.Status);
        Assert.EndsWith("-v2", (await H.CreateCostingAsync(fg.Fg.Id, staff.Token)).Code);
    }

    [Fact]
    public async Task Versi_Terjadwal_belum_dipakai_rilis_WO_dan_dapat_dibatalkan()
    {
        var (world, po, wo) = await H.NewWoSetupAsync();
        var fgId = world.Fg.Fg.Id;
        var current = (await H.GetGridAsync(fgId)).EffectiveCostingCode!;

        var draft = await H.CreateCostingAsync(fgId, H.AdminToken);

        // Sumber versi migrasi tidak punya waktu standar: wajib diisi (AC-CS-22).
        Assert.All(draft.Lines.SelectMany(l => l.Cells), c => Assert.Null(c.StandardSeconds));

        // Tanggal harus setelah versi disetujui terbaru (hari ini).
        var sameDay = await H.SaveCostingAsync(draft, Today(), 10m, 100m, H.AdminToken);
        Assert.Equal(ProblemCodes.CostingEffectiveDateInvalid, ProblemAssert.Is(await H.CostingActionAsync(sameDay, "submit", H.AdminToken),
            HttpStatusCode.Conflict, ProblemTypes.RuleViolation).Code);

        var future = await H.SaveCostingAsync(sameDay, Today(30), 10m, 100m, H.AdminToken);
        var pending = (await H.CostingActionAsync(future, "submit", H.AdminToken)).Ok().As<CostingDetailDto>();
        var scheduled = (await H.CostingActionAsync(pending, "approve", H.AdminToken)).Ok().As<CostingDetailDto>();
        Assert.Equal(CostingDisplayStatus.Scheduled, scheduled.DisplayStatus);
        Assert.Contains(CostingAction.CancelSchedule, scheduled.AllowedActions);

        var preview = (await H.Api.PostAsync($"/api/v1/work-orders/{wo.Id}/release/preview", new { }, H.AdminToken)).Ok().As<WoReleasePreviewDto>();
        Assert.Equal(current, preview.CostingCode);
        Assert.Equal(scheduled.Code, preview.ScheduledCostingCode);
        Assert.Equal(Today(30), preview.ScheduledDate);

        var liveRates = (await H.GetGridAsync(fgId)).Cells.Select(c => c.Rate!.Value).Order().ToList();
        await H.WoDoAsync(wo.Id, "release");
        await using (var db = H.CreateDbContext())
        {
            var rates = await db.WoTariffSnapshots.Where(s => s.WoId == wo.Id).Select(s => s.Rate).ToListAsync();
            Assert.Equal(liveRates, rates.Order().ToList());
        }

        var cancelled = (await H.CostingReasonAsync(scheduled, "cancel-schedule", "Batal naik", H.AdminToken)).Ok().As<CostingDetailDto>();
        Assert.Equal(CostingStatus.Cancelled, cancelled.Status);
        Assert.Null((await H.GetGridAsync(fgId)).ScheduledCostingCode);
    }

    [Fact]
    public async Task Disetujui_setelah_tanggal_berlaku_lewat_digeser_ke_hari_persetujuan()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var pending = await H.PendingCostingAsync(fg.Fg.Id, H.AdminToken);
        await using (var db = H.CreateDbContext())
        {
            await db.Costings.Where(c => c.Id == pending.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(c => c.EffectiveDate, Today(-3)));
        }

        var reloaded = await H.GetCostingAsync(pending.Id, H.AdminToken);
        Assert.True(reloaded.EffectiveDatePassed);
        var approved = (await H.CostingActionAsync(reloaded, "approve", H.AdminToken)).Ok().As<CostingDetailDto>();
        Assert.Equal(Today(), approved.EffectiveDate);
    }

    [Fact]
    public async Task Routing_berubah_menandai_draft_dan_menolak_persetujuan()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var pending = await H.PendingCostingAsync(fg.Fg.Id, H.AdminToken);
        var qc = await H.NewProcessAsync(name: "QC");
        (await H.PutRoutingAsync(fg.Fg.Id, [fg.Cut.Id, fg.Sew.Id, qc.Id], confirm: true)).Ok();

        var response = await H.CostingActionAsync(await H.GetCostingAsync(pending.Id, H.AdminToken), "approve", H.AdminToken);
        Assert.Equal(ProblemCodes.CostingStructureMismatch,
            ProblemAssert.Is(response, HttpStatusCode.Conflict, ProblemTypes.RuleViolation).Code);

        var recalled = (await H.CostingActionAsync(await H.GetCostingAsync(pending.Id, H.AdminToken), "recall", H.AdminToken))
            .Ok().As<CostingDetailDto>();
        Assert.Contains(recalled.StructureIssues, i => i.Kind == CostingStructureIssueKind.StepAdded && i.Subject == "QC");
        Assert.Equal(3, recalled.Lines.Count);
    }

    [Fact]
    public async Task Dua_persetujuan_dan_dua_pembuatan_bersamaan_tepat_satu_berhasil()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var creates = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => H.Api.PostAsync("/api/v1/costings", new CreateCostingRequest(fg.Fg.Id), H.AdminToken)));
        Assert.Single(creates, r => r.IsSuccess);
        Assert.All(creates.Where(r => !r.IsSuccess), r => Assert.Equal(HttpStatusCode.Conflict, r.Status));

        var draft = creates.Single(r => r.IsSuccess).As<CostingDetailDto>();
        var saved = await H.SaveCostingAsync(draft, Today(), 5m, 60m, H.AdminToken);
        var pending = (await H.CostingActionAsync(saved, "submit", H.AdminToken)).Ok().As<CostingDetailDto>();

        var approvals = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => H.CostingActionAsync(pending, "approve", H.AdminToken)));
        Assert.Single(approvals, r => r.IsSuccess);
        Assert.All(approvals.Where(r => !r.IsSuccess), r => Assert.Equal(HttpStatusCode.Conflict, r.Status));
    }

    [Fact]
    public async Task Versi_usang_ditolak_saat_menyimpan_dan_angka_tidak_valid_ditolak_per_sel()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var draft = await H.CreateCostingAsync(fg.Fg.Id, H.AdminToken);
        await H.SaveCostingAsync(draft, null, 5m, 10m, H.AdminToken);

        var stale = await H.Api.PutAsync($"/api/v1/costings/{draft.Id}", CostingHelpers.SaveRequest(draft, null, 6m, 10m), H.AdminToken);
        ProblemAssert.Is(stale, HttpStatusCode.Conflict, ProblemTypes.ConcurrencyConflict);

        var latest = await H.GetCostingAsync(draft.Id, H.AdminToken);
        var bad = await H.Api.PutAsync($"/api/v1/costings/{draft.Id}", CostingHelpers.SaveRequest(latest, null, 1.123456m, 1.234m), H.AdminToken);
        var errors = ProblemAssert.Is(bad, HttpStatusCode.UnprocessableEntity, ProblemTypes.ValidationFailed).Errors!;
        Assert.Contains("lines[0].ratePerSecond", errors.Keys);
        Assert.Contains("lines[0].cells[0].standardSeconds", errors.Keys);
    }

    [Fact]
    public async Task Daftar_widget_ekspor_dan_izin()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var staff = await StaffAsync();
        var manager = await ManagerAsync();
        var pending = await H.PendingCostingAsync(fg.Fg.Id, staff.Token);

        var list = (await H.Api.GetAsync($"/api/v1/costings?q={fg.Fg.Code}&status=PendingApproval", manager.Token))
            .Ok().As<PagedResult<CostingListItem>>();
        Assert.Equal(pending.Code, Assert.Single(list.Items).Code);
        var counts = (await H.Api.GetAsync($"/api/v1/costings/counts?q={fg.Fg.Code}", manager.Token)).Ok().As<CostingCounts>();
        Assert.Equal(1, counts.ByStatus[CostingDisplayStatus.PendingApproval]);
        Assert.Equal(1, counts.WithoutTariff);
        var byCode = (await H.Api.GetAsync($"/api/v1/costings/by-code?code={Uri.EscapeDataString(pending.Code)}", manager.Token))
            .Ok().As<CostingDetailDto>();
        Assert.Equal(pending.Id, byCode.Id);

        var widget = (await H.Api.GetAsync($"/api/v1/dashboard/{DashboardWidgetIds.CostingPending}", manager.Token))
            .Ok().As<CostingPendingWidget>();
        Assert.True(widget.Count >= 1);
        (await H.Api.GetAsync($"/api/v1/dashboard/{DashboardWidgetIds.CostingSummary}", manager.Token)).Ok();
        var mine = (await H.Api.GetAsync($"/api/v1/dashboard/{DashboardWidgetIds.CostingMine}", staff.Token)).Ok().As<CostingMineWidget>();
        Assert.Equal(1, mine.PendingApproval);
        ProblemAssert.Is(await H.Api.GetAsync($"/api/v1/dashboard/{DashboardWidgetIds.CostingPending}", staff.Token),
            HttpStatusCode.Forbidden, ProblemTypes.Forbidden);

        var file = await H.Api.DownloadAsync("/api/v1/costings/export", manager.Token);
        Assert.Equal(HttpStatusCode.OK, file.Status);
        Assert.Equal((byte)'P', file.Bytes[0]);
        Assert.Equal(HttpStatusCode.Forbidden, (await H.Api.DownloadAsync("/api/v1/costings/export", staff.Token)).Status);
        foreach (var route in new[] { "fgs", "customers", "processes" })
        {
            Assert.Equal(HttpStatusCode.OK, (await H.Api.DownloadAsync($"/api/v1/master/{route}/export?status=all", H.AdminToken)).Status);
            Assert.Equal(HttpStatusCode.Forbidden, (await H.Api.DownloadAsync($"/api/v1/master/{route}/export", manager.Token)).Status);
        }
    }

    [Fact]
    public async Task Rate_bawaan_proses_butuh_Costing_Edit_dan_mengisi_draft_baru()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var masterOnly = await UserAsync(P.MasterData.Process.View, P.MasterData.Process.Edit);
        var route = $"/api/v1/master/processes/{fg.Cut.Id}";

        var denied = await H.Api.PutAsync(route,
            new SaveProcessRequest(fg.Cut.Code, fg.Cut.Name, fg.Cut.Type, fg.Cut.RowVersion) { DefaultRatePerSecond = 7m }, masterOnly.Token);
        ProblemAssert.Is(denied, HttpStatusCode.Forbidden, ProblemTypes.Forbidden);

        var current = (await H.Api.GetAsync(route, H.AdminToken)).Ok().As<ProcessDto>();
        var saved = (await H.Api.PutAsync(route,
            new SaveProcessRequest(current.Code, current.Name, current.Type, current.RowVersion) { DefaultRatePerSecond = 7m }, H.AdminToken))
            .Ok().As<ProcessDto>();
        Assert.Equal(7m, saved.DefaultRatePerSecond);
        Assert.Null((await H.Api.GetAsync(route, masterOnly.Token)).Ok().As<ProcessDto>().DefaultRatePerSecond);

        var draft = await H.CreateCostingAsync(fg.Fg.Id, H.AdminToken);
        Assert.Equal(7m, draft.Lines.Single(l => l.ProcessId == fg.Cut.Id).RatePerSecond);
    }
}
