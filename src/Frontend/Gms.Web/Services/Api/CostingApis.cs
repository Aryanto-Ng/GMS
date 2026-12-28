using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Master;
using Gms.Web.Infrastructure.Http;

namespace Gms.Web.Services.Api;

/// <summary>Tautan layar costing. Kode FG bebas karakter (boleh "/"), jadi tiap segmen di-escape dan rutenya catch-all.</summary>
public static class CostingLinks
{
    public static string Detail(string code) => "/costing/" + Escape(code);

    public static string Change(string code) => "/costing/massal/" + Escape(code);

    private static string Escape(string code) => string.Join('/', code.Split('/').Select(Uri.EscapeDataString));
}

/// <summary>Implementasi <see cref="ICostingApi"/> ke API sungguhan (ApiConventions 4.13).</summary>
public sealed class HttpCostingApi(GmsApiClient client) : ICostingApi
{
    private const string Base = "/api/v1/costings";

    private static string Query(CostingListQuery q) => ApiQuery.Build(
        ("page", q.Page), ("pageSize", q.PageSize), ("q", q.Q), ("sort", q.Sort), ("status", q.Status), ("customerId", q.CustomerId));

    public Task<PagedResult<CostingListItem>> ListAsync(CostingListQuery query, CancellationToken ct = default) =>
        client.GetAsync<PagedResult<CostingListItem>>(Base + Query(query), ct);

    public Task<CostingCounts> GetCountsAsync(string? q = null, Guid? customerId = null, CancellationToken ct = default) =>
        client.GetAsync<CostingCounts>($"{Base}/counts" + ApiQuery.Build(("q", q), ("customerId", customerId)), ct);

    public Task<PagedResult<FgWithoutTariffItem>> ListWithoutTariffAsync(CostingListQuery query, CancellationToken ct = default) =>
        client.GetAsync<PagedResult<FgWithoutTariffItem>>($"{Base}/without-tariff" + Query(query), ct);

    public Task<IReadOnlyList<CostingFgOption>> GetFgOptionsAsync(string? q = null, CancellationToken ct = default) =>
        client.GetAsync<IReadOnlyList<CostingFgOption>>($"{Base}/fg-options" + ApiQuery.Build(("q", q)), ct);

    public Task<IReadOnlyList<CostingHistoryItem>> GetHistoryAsync(Guid fgId, CancellationToken ct = default) =>
        client.GetAsync<IReadOnlyList<CostingHistoryItem>>($"{Base}/history" + ApiQuery.Build(("fgId", fgId)), ct);

    public Task<CostingDetailDto> GetAsync(Guid id, CancellationToken ct = default) => client.GetAsync<CostingDetailDto>($"{Base}/{id}", ct);

    public Task<CostingDetailDto> GetByCodeAsync(string code, CancellationToken ct = default) =>
        client.GetAsync<CostingDetailDto>($"{Base}/by-code" + ApiQuery.Build(("code", code)), ct);

    public Task<CostingDetailDto> CreateAsync(CreateCostingRequest request, CancellationToken ct = default) =>
        client.PostAsync<CostingDetailDto>(Base, request, ct);

    public Task<CostingDetailDto> SaveAsync(Guid id, SaveCostingRequest request, CancellationToken ct = default) =>
        client.PutAsync<CostingDetailDto>($"{Base}/{id}", request, ct);

    private Task<CostingDetailDto> ActAsync(Guid id, string action, object body, CancellationToken ct) =>
        client.PostAsync<CostingDetailDto>($"{Base}/{id}/{action}", body, ct);

    public Task<CostingDetailDto> SubmitAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) => ActAsync(id, "submit", request, ct);

    public Task<CostingDetailDto> RecallAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) => ActAsync(id, "recall", request, ct);

    public Task<CostingDetailDto> ApproveAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) => ActAsync(id, "approve", request, ct);

    public Task<CostingDetailDto> RejectAsync(Guid id, ReasonRequest request, CancellationToken ct = default) => ActAsync(id, "reject", request, ct);

    public Task<CostingDetailDto> ReviseAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) => ActAsync(id, "revise", request, ct);

    public Task<CostingDetailDto> DiscardAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) => ActAsync(id, "discard", request, ct);

    public Task<CostingDetailDto> CancelScheduleAsync(Guid id, ReasonRequest request, CancellationToken ct = default) =>
        ActAsync(id, "cancel-schedule", request, ct);

    public Task<FileContent> ExportAsync(CostingListQuery query, CancellationToken ct = default) =>
        client.DownloadAsync($"{Base}/export" + Query(query), ct);
}

public sealed class HttpCostingGlobalChangeApi(GmsApiClient client) : ICostingGlobalChangeApi
{
    private const string Base = "/api/v1/costing-global-changes";

    private static string Query(GlobalChangeListQuery q) => ApiQuery.Build(
        ("page", q.Page), ("pageSize", q.PageSize), ("q", q.Q), ("sort", q.Sort), ("status", q.Status));

    public Task<PagedResult<GlobalChangeListItem>> ListAsync(GlobalChangeListQuery query, CancellationToken ct = default) =>
        client.GetAsync<PagedResult<GlobalChangeListItem>>(Base + Query(query), ct);

    public Task<IReadOnlyDictionary<GlobalChangeStatus, int>> GetCountsAsync(string? q = null, CancellationToken ct = default) =>
        client.GetAsync<IReadOnlyDictionary<GlobalChangeStatus, int>>($"{Base}/counts" + ApiQuery.Build(("q", q)), ct);

    public Task<GlobalChangeFilterOptions> GetFilterOptionsAsync(CancellationToken ct = default) =>
        client.GetAsync<GlobalChangeFilterOptions>($"{Base}/filter-options", ct);

    public Task<GlobalChangeDetailDto> GetAsync(Guid id, CancellationToken ct = default) => client.GetAsync<GlobalChangeDetailDto>($"{Base}/{id}", ct);

    public Task<GlobalChangeDetailDto> GetByCodeAsync(string code, CancellationToken ct = default) =>
        client.GetAsync<GlobalChangeDetailDto>($"{Base}/by-code" + ApiQuery.Build(("code", code)), ct);

    public Task<GlobalChangeDetailDto> CreateAsync(SaveGlobalChangeRequest request, CancellationToken ct = default) =>
        client.PostAsync<GlobalChangeDetailDto>(Base, request, ct);

    public Task<GlobalChangeDetailDto> UpdateAsync(Guid id, SaveGlobalChangeRequest request, CancellationToken ct = default) =>
        client.PutAsync<GlobalChangeDetailDto>($"{Base}/{id}", request, ct);

    public Task<GlobalChangePreview> PreviewAsync(Guid id, GlobalChangePreviewQuery query, CancellationToken ct = default) =>
        client.GetAsync<GlobalChangePreview>($"{Base}/{id}/preview" + ApiQuery.Build(
            ("skipped", query.Skipped), ("q", query.Q), ("page", query.Page), ("pageSize", query.PageSize)), ct);

    public Task<GlobalChangeDetailDto> ApplyAsync(Guid id, ApplyGlobalChangeRequest request, CancellationToken ct = default) =>
        client.PostAsync<GlobalChangeDetailDto>($"{Base}/{id}/apply", request, ct);

    public Task<GlobalChangeDetailDto> CancelAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) =>
        client.PostAsync<GlobalChangeDetailDto>($"{Base}/{id}/cancel", request, ct);

    public Task<FileContent> ExportAsync(GlobalChangeListQuery query, CancellationToken ct = default) =>
        client.DownloadAsync($"{Base}/export" + Query(query), ct);
}

public sealed class HttpCostingDashboardApi(GmsApiClient client) : ICostingDashboardApi
{
    public Task<CostingPendingWidget> GetPendingAsync(CancellationToken ct = default) =>
        client.GetAsync<CostingPendingWidget>("/api/v1/dashboard/costing-pending", ct);

    public Task<CostingSummaryWidget> GetSummaryAsync(CancellationToken ct = default) =>
        client.GetAsync<CostingSummaryWidget>("/api/v1/dashboard/costing-summary", ct);

    public Task<CostingMineWidget> GetMineAsync(CancellationToken ct = default) =>
        client.GetAsync<CostingMineWidget>("/api/v1/dashboard/costing-mine", ct);
}

/// <summary>Ekspor Excel daftar master (FG, Customer, Process).</summary>
public sealed class HttpMasterExportApi(GmsApiClient client) : IMasterExportApi
{
    public Task<FileContent> ExportAsync(MasterExportEntity entity, MasterListQuery query, CancellationToken ct = default) =>
        client.DownloadAsync($"/api/v1/master/{entity.ToString().ToLowerInvariant()}/export" + ApiQuery.Build(
            ("q", query.Q), ("sort", query.Sort), ("status", query.Status.ToString().ToLowerInvariant()),
            ("readyOnly", (query as FgListQuery)?.ReadyOnly == true ? true : null)), ct);
}

/// <summary>Ekspor tiruan (teks), seperti ekspor mock modul lain.</summary>
public sealed class MockMasterExportApi : IMasterExportApi
{
    public Task<FileContent> ExportAsync(MasterExportEntity entity, MasterListQuery query, CancellationToken ct = default) =>
        Task.FromResult(new FileContent($"{entity.ToString().ToLowerInvariant()}.txt", "text/plain", "Ekspor tiruan"u8.ToArray()));
}
