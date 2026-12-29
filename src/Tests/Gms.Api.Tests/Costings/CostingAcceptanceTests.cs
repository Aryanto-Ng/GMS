using System.Net;
using Gms.Api.Tests.Infrastructure;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Dashboard;
using Gms.Shared.Master;
using Gms.Shared.Problems;
using Microsoft.EntityFrameworkCore;
using static Gms.Api.Tests.Infrastructure.PoHelpers;
using P = Gms.Shared.Security.Permissions;

namespace Gms.Api.Tests.Costings;

/// <summary>QA: acceptance criteria dan edge case FSD Costing yang belum dicakup tes pengembang.</summary>
[Collection(ApiCollection.Name)]
public sealed class CostingAcceptanceTests(ApiFixture fixture)
{
    private const string Base = "/api/v1/costings";
    private TestHost H => fixture.Main;

    private async Task<TestUser> UserAsync(params string[] permissions) =>
        await H.CreateReadyUserAsync((await H.CreateRoleAsync(null, permissions)).Id);

    [Fact]
    public async Task Pratinjau_perubahan_massal_mewajibkan_izin_melihat_costing()
    {
        const string url = "/api/v1/costing-global-changes";
        var withoutView = await UserAsync(P.Costing.GlobalChange.View, P.Costing.GlobalChange.Create);
        var withView = await UserAsync(P.Costing.GlobalChange.View, P.Costing.GlobalChange.Create, P.Costing.View);
        var change = (await H.Api.PostAsync(url,
            new SaveGlobalChangeRequest(new GlobalChangeCriteria(5m, Today(5), "uji izin", null, null, [], [])), withoutView.Token))
            .Ok().As<GlobalChangeDetailDto>();

        ProblemAssert.Is(await H.Api.GetAsync($"{url}/{change.Id}/preview", withoutView.Token),
            HttpStatusCode.Forbidden, ProblemTypes.Forbidden);
        (await H.Api.GetAsync($"{url}/{change.Id}/preview", withView.Token)).Ok();
    }

    private async Task<CostingDetailDto> Ok(CostingDetailDto current, string action) =>
        (await H.CostingActionAsync(current, action, H.AdminToken)).Ok(action).As<CostingDetailDto>();

    private async Task<CostingDetailDto> ApprovedAsync(Guid fgId, DateOnly effective, decimal rate, decimal seconds)
    {
        var saved = await H.SaveCostingAsync(await H.CreateCostingAsync(fgId, H.AdminToken), effective, rate, seconds, H.AdminToken);
        return await Ok(await Ok(saved, "submit"), "approve");
    }

    private async Task DeactivateFgAsync(Guid fgId)
    {
        var fg = await H.GetFgAsync(fgId);
        (await H.Api.PostAsync($"/api/v1/master/fgs/{fgId}/deactivate?rowVersion={fg.RowVersion}", null, H.AdminToken)).Ok("nonaktifkan FG");
    }

    private static void IsRule(ApiResponse response, string code) =>
        Assert.Equal(code, ProblemAssert.Is(response, HttpStatusCode.Conflict, ProblemTypes.RuleViolation).Code);

    [Fact] // AC-CS-01
    public async Task Costing_ditolak_untuk_FG_tanpa_Size_atau_langkah_Internal_atau_nonaktif()
    {
        var empty = await H.NewFgAsync();
        IsRule(await H.Api.PostAsync(Base, new CreateCostingRequest(empty.Id), H.AdminToken), ProblemCodes.CostingFgNotEligible);

        var inactive = await H.NewReadyFgAsync(fillTariffs: false);
        await DeactivateFgAsync(inactive.Fg.Id);
        IsRule(await H.Api.PostAsync(Base, new CreateCostingRequest(inactive.Fg.Id), H.AdminToken), ProblemCodes.CostingFgNotEligible);
    }

    [Fact] // AC-CS-02 (rumus, setengah ke atas 5 desimal) dan AC-CS-03 (adjustment)
    public async Task Tarif_dibulatkan_5_desimal_setengah_menjauhi_nol_dengan_adjustment()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var draft = await H.CreateCostingAsync(fg.Fg.Id, H.AdminToken);
        // 0.00001 x 0.5 = 0.000005 -> 0.00001 ; 5 x 120 x 1.1 = 660
        var request = new SaveCostingRequest(null, null,
        [
            new SaveCostingLine(fg.Cut.Id, 0.00001m, 0m, draft.Sizes.Select(s => new SaveCostingCell(s.Id, 0.5m)).ToList()),
            new SaveCostingLine(fg.Sew.Id, 5m, 10m, draft.Sizes.Select(s => new SaveCostingCell(s.Id, 120m)).ToList()),
        ], draft.RowVersion);
        var saved = (await H.Api.PutAsync($"{Base}/{draft.Id}", request, H.AdminToken)).Ok().As<CostingDetailDto>();

        Assert.All(saved.Lines.Single(l => l.ProcessId == fg.Cut.Id).Cells, c => Assert.Equal(0.00001m, c.Tariff));
        Assert.All(saved.Lines.Single(l => l.ProcessId == fg.Sew.Id).Cells, c => Assert.Equal(660m, c.Tariff));
    }

    [Fact] // AC-CS-05, AC-CS-12
    public async Task Versi_selain_Draft_tidak_dapat_diubah_dibuang_atau_diajukan_ulang()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var pending = await H.PendingCostingAsync(fg.Fg.Id, H.AdminToken);
        var approved = await Ok(pending, "approve");

        foreach (var current in new[] { approved })
        {
            var put = await H.Api.PutAsync($"{Base}/{current.Id}", CostingHelpers.SaveRequest(current, Today(9), 9m, 9m), H.AdminToken);
            ProblemAssert.Is(put, HttpStatusCode.Conflict, ProblemTypes.StateConflict);
            foreach (var action in new[] { "submit", "recall", "approve", "revise", "discard" })
            {
                ProblemAssert.Is(await H.CostingActionAsync(current, action, H.AdminToken),
                    HttpStatusCode.Conflict, ProblemTypes.StateConflict);
            }
        }

        // Versi yang sudah berlaku tidak dapat dibatalkan jadwalnya.
        ProblemAssert.Is(await H.CostingReasonAsync(approved, "cancel-schedule", "x", H.AdminToken),
            HttpStatusCode.Conflict, ProblemTypes.StateConflict);
    }

    [Fact] // E3
    public async Task FG_nonaktif_menolak_submit_dan_approve_tetapi_boleh_recall_dan_discard()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var pending = await H.PendingCostingAsync(fg.Fg.Id, H.AdminToken);
        await DeactivateFgAsync(fg.Fg.Id);

        IsRule(await H.CostingActionAsync(pending, "approve", H.AdminToken), ProblemCodes.CostingFgNotEligible);
        var draft = await Ok(pending, "recall");
        IsRule(await H.CostingActionAsync(draft, "submit", H.AdminToken), ProblemCodes.CostingFgNotEligible);
        Assert.Equal(CostingStatus.Discarded, (await Ok(draft, "discard")).Status);
    }

    [Fact] // AC-CS-05a
    public async Task Versi_baru_harus_berlaku_setelah_versi_Terjadwal()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        await ApprovedAsync(fg.Fg.Id, Today(20), 5m, 100m);
        var draft = await H.CreateCostingAsync(fg.Fg.Id, H.AdminToken);

        foreach (var date in new[] { Today(-1), Today(10), Today(20) })
        {
            draft = await H.SaveCostingAsync(draft, date, 6m, 100m, H.AdminToken);
            IsRule(await H.CostingActionAsync(draft, "submit", H.AdminToken), ProblemCodes.CostingEffectiveDateInvalid);
        }

        draft = await H.SaveCostingAsync(draft, Today(21), 6m, 100m, H.AdminToken);
        Assert.Equal(CostingStatus.PendingApproval, (await Ok(draft, "submit")).Status);
    }

    [Fact] // E9: costing pertama masih Terjadwal
    public async Task FG_dengan_costing_pertama_Terjadwal_belum_Siap_Produksi()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var scheduled = await ApprovedAsync(fg.Fg.Id, Today(5), 5m, 100m);

        Assert.Equal(CostingDisplayStatus.Scheduled, scheduled.DisplayStatus);
        Assert.False((await H.GetFgAsync(fg.Fg.Id)).IsReady);
        Assert.Null((await H.GetGridAsync(fg.Fg.Id)).EffectiveCostingCode);
    }

    [Fact] // E1, E2
    public async Task Ubah_routing_setelah_approve_tidak_merusak_riwayat_dan_langkah_baru_membuat_FG_belum_Siap()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var approved = await ApprovedAsync(fg.Fg.Id, Today(), 5m, 100m);

        var qc = await H.NewProcessAsync(name: "QC");
        (await H.PutRoutingAsync(fg.Fg.Id, [fg.Cut.Id, fg.Sew.Id, qc.Id], confirm: true)).Ok();
        Assert.False((await H.GetFgAsync(fg.Fg.Id)).IsReady);

        (await H.PutRoutingAsync(fg.Fg.Id, [fg.Sew.Id], confirm: true)).Ok("hapus langkah Cutting");
        var history = await H.GetCostingAsync(approved.Id, H.AdminToken);
        Assert.Equal([fg.Cut.Id, fg.Sew.Id], history.Lines.Select(l => l.ProcessId));
        Assert.All(history.Lines.SelectMany(l => l.Cells), c => Assert.Equal(500m, c.Tariff));
    }

    [Fact] // AC-CS-08
    public async Task Perbandingan_approval_memakai_versi_disetujui_terbaru()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var first = await ApprovedAsync(fg.Fg.Id, Today(), 5m, 100m);
        var draft = await H.SaveCostingAsync(await H.CreateCostingAsync(fg.Fg.Id, H.AdminToken), Today(1), 5m, 110m, H.AdminToken);
        var pending = await Ok(draft, "submit");

        var comparison = pending.Comparison!;
        Assert.Equal(first.Code, comparison.BaseCode);
        Assert.Equal(4, comparison.ChangedCells);
        Assert.Equal(100m, comparison.AverageChangePerPcs);
        Assert.All(comparison.Totals, t => Assert.Equal(1000m, t.Total));
    }

    [Fact] // AC-CS-17
    public async Task Perubahan_massal_Draft_dapat_diubah_dan_status_Cancelled_permanen()
    {
        const string changes = "/api/v1/costing-global-changes";
        var criteria = new GlobalChangeCriteria(5m, Today(5), "awal", null, null, [], []);
        var change = (await H.Api.PostAsync(changes, new SaveGlobalChangeRequest(criteria), H.AdminToken)).Ok().As<GlobalChangeDetailDto>();

        var updated = (await H.Api.PutAsync($"{changes}/{change.Id}",
            new SaveGlobalChangeRequest(criteria with { Reason = "baru" }, change.RowVersion), H.AdminToken)).Ok().As<GlobalChangeDetailDto>();
        Assert.Equal("baru", updated.Criteria.Reason);

        var cancelled = (await H.Api.PostAsync($"{changes}/{change.Id}/cancel",
            new CostingActionRequest(updated.RowVersion), H.AdminToken)).Ok().As<GlobalChangeDetailDto>();
        ProblemAssert.Is(await H.Api.PutAsync($"{changes}/{change.Id}",
            new SaveGlobalChangeRequest(criteria, cancelled.RowVersion), H.AdminToken), HttpStatusCode.Conflict, ProblemTypes.StateConflict);
        ProblemAssert.Is(await H.Api.PostAsync($"{changes}/{change.Id}/apply",
            new ApplyGlobalChangeRequest("x", cancelled.RowVersion), H.AdminToken), HttpStatusCode.Conflict, ProblemTypes.StateConflict);
    }

    [Fact] // Bagian 5 + NFR: izin diperiksa di server untuk setiap endpoint
    public async Task Pengguna_tanpa_izin_costing_ditolak_di_semua_endpoint()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var pending = await H.PendingCostingAsync(fg.Fg.Id, H.AdminToken);
        var outsider = await UserAsync(P.MasterData.FG.View);
        var t = outsider.Token;
        var action = new CostingActionRequest(pending.RowVersion);
        var reason = new ReasonRequest("x", pending.RowVersion);
        var id = $"{Base}/{pending.Id}";

        var responses = new List<ApiResponse>
        {
            await H.Api.GetAsync(Base, t),
            await H.Api.GetAsync($"{Base}/counts", t),
            await H.Api.GetAsync($"{Base}/without-tariff", t),
            await H.Api.GetAsync($"{Base}/fg-options", t),
            await H.Api.GetAsync($"{Base}/history?fgId={fg.Fg.Id}", t),
            await H.Api.GetAsync($"{Base}/by-code?code={pending.Code}", t),
            await H.Api.GetAsync(id, t),
            await H.Api.PostAsync(Base, new CreateCostingRequest(fg.Fg.Id), t),
            await H.Api.PutAsync(id, CostingHelpers.SaveRequest(pending, null, 1m, 1m), t),
            await H.Api.PostAsync($"{id}/submit", action, t),
            await H.Api.PostAsync($"{id}/recall", action, t),
            await H.Api.PostAsync($"{id}/approve", action, t),
            await H.Api.PostAsync($"{id}/reject", reason, t),
            await H.Api.PostAsync($"{id}/revise", action, t),
            await H.Api.PostAsync($"{id}/discard", action, t),
            await H.Api.PostAsync($"{id}/cancel-schedule", reason, t),
            await H.Api.GetAsync("/api/v1/costing-global-changes", t),
            await H.Api.GetAsync("/api/v1/costing-global-changes/filter-options", t),
            await H.Api.GetAsync($"/api/v1/dashboard/{DashboardWidgetIds.CostingSummary}", t),
            await H.Api.GetAsync($"/api/v1/dashboard/{DashboardWidgetIds.CostingMine}", t),
        };

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Forbidden, r.Status));
    }

    [Theory] // ENH-AM-01 / AC-AM-E01: role tidak boleh memiliki action Costing tanpa View
    [InlineData(P.Costing.Approve)]
    [InlineData(P.Costing.GlobalChange.Apply)]
    public async Task Role_dengan_action_costing_tanpa_View_ditolak_server(string permission)
    {
        var error = await Assert.ThrowsAnyAsync<Exception>(() => H.CreateRoleAsync(null, permission));
        Assert.Contains("membutuhkan", error.Message);
    }

    [Fact] // ENH-BR-01 W-14: paling lama menunggu di urutan pertama, maksimal 5
    public async Task Widget_menunggu_approval_mengurutkan_yang_paling_lama_dan_maksimal_5()
    {
        for (var i = 0; i < 6; i++)
        {
            var fg = await H.NewReadyFgAsync(fillTariffs: false);
            await H.PendingCostingAsync(fg.Fg.Id, H.AdminToken);
        }

        var widget = (await H.Api.GetAsync($"/api/v1/dashboard/{DashboardWidgetIds.CostingPending}", H.AdminToken))
            .Ok().As<CostingPendingWidget>();
        Assert.True(widget.Count >= 6);
        Assert.Equal(5, widget.Oldest.Count);
        Assert.Equal(widget.Oldest.OrderBy(i => i.At).Select(i => i.Id), widget.Oldest.Select(i => i.Id));
    }

    [Fact] // AC-CS-09 + Costing-UI 5.3: layar approval butuh daftar ketidakcocokan
    public async Task Detail_PendingApproval_memuat_ketidakcocokan_routing()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var pending = await H.PendingCostingAsync(fg.Fg.Id, H.AdminToken);
        var qc = await H.NewProcessAsync(name: "QC");
        (await H.PutRoutingAsync(fg.Fg.Id, [fg.Cut.Id, fg.Sew.Id, qc.Id], confirm: true)).Ok();

        var detail = await H.GetCostingAsync(pending.Id, H.AdminToken);
        Assert.Contains(detail.StructureIssues, i => i.Kind == CostingStructureIssueKind.StepAdded && i.Subject == "QC");
    }

    [Fact] // AC-CS-19: riwayat tetap menyebut siapa yang menyetujui versi yang jadwalnya kemudian dibatalkan
    public async Task Riwayat_versi_dibatalkan_tetap_menyimpan_approver()
    {
        var fg = await H.NewReadyFgAsync(fillTariffs: false);
        var staff = await UserAsync(P.Costing.View, P.Costing.Create, P.Costing.Edit, P.Costing.Submit);
        var approver = await UserAsync(P.Costing.View, P.Costing.Approve);
        var canceller = await UserAsync(P.Costing.View, P.Costing.Approve);

        var saved = await H.SaveCostingAsync(await H.CreateCostingAsync(fg.Fg.Id, staff.Token), Today(30), 5m, 100m, staff.Token);
        var pending = (await H.CostingActionAsync(saved, "submit", staff.Token)).Ok().As<CostingDetailDto>();
        var scheduled = (await H.CostingActionAsync(pending, "approve", approver.Token)).Ok().As<CostingDetailDto>();
        var cancelled = (await H.CostingReasonAsync(scheduled, "cancel-schedule", "batal", canceller.Token)).Ok().As<CostingDetailDto>();

        Assert.Equal("batal", cancelled.DecisionReason);
        await using var db = H.CreateDbContext();
        var row = await db.Costings.AsNoTracking().SingleAsync(c => c.Id == cancelled.Id);
        Assert.Equal(approver.Id, row.DecidedBy);
        Assert.Equal(canceller.Id, row.CancelledBy);
        var history = Assert.Single((await H.Api.GetAsync($"/api/v1/costings/history?fgId={fg.Fg.Id}", canceller.Token))
            .Ok().As<List<CostingHistoryItem>>());
        Assert.Equal(cancelled.DecidedByName, history.DecidedByName);
        Assert.Equal(cancelled.CancelledByName, history.CancelledByName);
    }
}
