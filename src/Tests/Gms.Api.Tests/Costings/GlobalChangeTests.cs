using System.Net;
using Gms.Api.Tests.Infrastructure;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Master;
using Gms.Shared.Problems;
using static Gms.Api.Tests.Infrastructure.PoHelpers;

namespace Gms.Api.Tests.Costings;

/// <summary>Perubahan Biaya Massal (FSD Costing 4.3) dan salin costing dari FG lain (AC-MD-E04).</summary>
[Collection(ApiCollection.Name)]
public sealed class GlobalChangeTests(ApiFixture fixture)
{
    private const string Base = "/api/v1/costing-global-changes";
    private TestHost H => fixture.Main;

    private async Task<CostingDetailDto> ApprovedAsync(Guid fgId, decimal rate, decimal seconds)
    {
        var saved = await H.SaveCostingAsync(await H.CreateCostingAsync(fgId, H.AdminToken), Today(), rate, seconds, H.AdminToken);
        var pending = (await H.CostingActionAsync(saved, "submit", H.AdminToken)).Ok().As<CostingDetailDto>();
        return (await H.CostingActionAsync(pending, "approve", H.AdminToken)).Ok().As<CostingDetailDto>();
    }

    [Fact]
    public async Task Pratinjau_menjelaskan_yang_dilewati_dan_Apply_membuat_draft_dengan_rate_baru()
    {
        var kind = MasterHelpers.Code("Jenis");
        var ready = await H.NewReadyFgAsync(fillTariffs: false);
        var migrated = await H.NewReadyFgAsync();
        var fresh = await H.NewReadyFgAsync(fillTariffs: false);
        foreach (var fg in new[] { ready, migrated, fresh })
        {
            (await H.Api.PutAsync($"/api/v1/master/fgs/{fg.Fg.Id}",
                new SaveFgRequest(fg.Fg.Code, fg.Fg.Name, kind, null, null, (await H.GetFgAsync(fg.Fg.Id)).RowVersion), H.AdminToken)).Ok();
        }

        await ApprovedAsync(ready.Fg.Id, 4m, 100m);
        var criteria = new GlobalChangeCriteria(12.5m, Today(10), "Kenaikan UMK", null, kind, [], []);
        var change = (await H.Api.PostAsync(Base, new SaveGlobalChangeRequest(criteria), H.AdminToken)).Ok().As<GlobalChangeDetailDto>();
        Assert.StartsWith("CM-", change.Code);

        var preview = (await H.Api.GetAsync($"{Base}/{change.Id}/preview", H.AdminToken)).Ok().As<GlobalChangePreview>();
        Assert.Equal(1, preview.AffectedCount);
        Assert.Equal(2, preview.SkippedCount);
        var row = Assert.Single(preview.Rows.Items);
        Assert.All(row.Rates, r => Assert.Equal((4m, 4.5m), (r.OldRate, r.NewRate)));
        Assert.Equal(800m, row.OldTotalMin);
        Assert.Equal(900m, row.NewTotalMax);
        var skipped = (await H.Api.GetAsync($"{Base}/{change.Id}/preview?skipped=true", H.AdminToken)).Ok().As<GlobalChangePreview>();
        Assert.Contains(skipped.Rows.Items, r => r.FgId == migrated.Fg.Id && r.SkipReason!.Contains("waktu standar"));
        Assert.Contains(skipped.Rows.Items, r => r.FgId == fresh.Fg.Id && r.SkipReason!.Contains("Belum punya"));

        var stale = await H.Api.PostAsync($"{Base}/{change.Id}/apply", new ApplyGlobalChangeRequest("usang", change.RowVersion), H.AdminToken);
        Assert.Equal(ProblemCodes.CostingPreviewStale, ProblemAssert.Is(stale, HttpStatusCode.Conflict, ProblemTypes.RuleViolation).Code);

        var applied = (await H.Api.PostAsync($"{Base}/{change.Id}/apply",
            new ApplyGlobalChangeRequest(preview.PreviewHash, change.RowVersion), H.AdminToken)).Ok().As<GlobalChangeDetailDto>();
        Assert.Equal(GlobalChangeStatus.Applied, applied.Status);
        var result = applied.Results.Single(r => r.FgId == ready.Fg.Id);
        var draft = await H.GetCostingAsync(result.CostingId!.Value, H.AdminToken);
        Assert.Equal(CostingStatus.Draft, draft.Status);
        Assert.Equal(CostingOrigin.Mass, draft.Origin);
        Assert.Equal(Today(10), draft.EffectiveDate);
        Assert.Equal(change.Code, draft.GlobalChangeCode);
        Assert.All(draft.Lines.SelectMany(l => l.Cells), c => Assert.Equal(450m, c.Tariff));

        var again = await H.Api.PostAsync($"{Base}/{change.Id}/apply",
            new ApplyGlobalChangeRequest(preview.PreviewHash, applied.RowVersion), H.AdminToken);
        ProblemAssert.Is(again, HttpStatusCode.Conflict, ProblemTypes.StateConflict);

        var list = (await H.Api.GetAsync($"{Base}?q={change.Code}", H.AdminToken)).Ok().As<PagedResult<GlobalChangeListItem>>();
        Assert.Equal(1, Assert.Single(list.Items).DraftCount);
        Assert.Equal(HttpStatusCode.OK, (await H.Api.DownloadAsync($"{Base}/export", H.AdminToken)).Status);
    }

    [Fact]
    public async Task Kriteria_tidak_valid_ditolak_dan_draft_dapat_dibatalkan()
    {
        var bad = await H.Api.PostAsync(Base,
            new SaveGlobalChangeRequest(new GlobalChangeCriteria(-100m, Today(-1), " ", null, null, [], [])), H.AdminToken);
        var errors = ProblemAssert.Is(bad, HttpStatusCode.UnprocessableEntity, ProblemTypes.ValidationFailed).Errors!;
        Assert.Equal(["effectiveDate", "percent", "reason"], errors.Keys.Order(StringComparer.Ordinal));

        var change = (await H.Api.PostAsync(Base,
            new SaveGlobalChangeRequest(new GlobalChangeCriteria(5m, Today(5), "uji", null, null, [], [])), H.AdminToken))
            .Ok().As<GlobalChangeDetailDto>();
        var cancelled = (await H.Api.PostAsync($"{Base}/{change.Id}/cancel", new CostingActionRequest(change.RowVersion), H.AdminToken))
            .Ok().As<GlobalChangeDetailDto>();
        Assert.Equal(GlobalChangeStatus.Cancelled, cancelled.Status);
    }

    [Fact]
    public async Task Salin_dari_FG_lain_membuat_Costing_Draft_untuk_size_yang_cocok()
    {
        var source = await H.NewReadyFgAsync(fillTariffs: false);
        await ApprovedAsync(source.Fg.Id, 2m, 50m);
        var target = await H.NewFgAsync();
        (await H.PutSizesAsync(target.Id, [source.Small.Id])).Ok();

        var preview = (await H.Api.PostAsync($"/api/v1/master/fgs/{target.Id}/copy-from/preview",
            new CopyFgRequest(source.Fg.Id), H.AdminToken)).Ok().As<CopyFgPreviewDto>();
        Assert.Equal($"CST-{source.Fg.Code}-v1", preview.SourceCostingCode);
        Assert.Equal([source.Medium.Code], preview.SkippedSizeCodes);
        (await H.Api.PostAsync($"/api/v1/master/fgs/{target.Id}/copy-from", new CopyFgRequest(source.Fg.Id), H.AdminToken)).Ok();

        var history = (await H.Api.GetAsync($"/api/v1/costings/history?fgId={target.Id}", H.AdminToken))
            .Ok().As<List<CostingHistoryItem>>();
        var draft = await H.GetCostingAsync(Assert.Single(history).Id, H.AdminToken);
        Assert.Equal(CostingStatus.Draft, draft.Status);
        Assert.All(draft.Lines.SelectMany(l => l.Cells), c => Assert.Equal(100m, c.Tariff));
        Assert.False((await H.GetFgAsync(target.Id)).IsReady);
    }
}
