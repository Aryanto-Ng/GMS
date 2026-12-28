using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Notifications;

namespace Gms.Api.Tests.Infrastructure;

public static class CostingHelpers
{
    private const string Base = "/api/v1/costings";

    public static async Task<CostingDetailDto> CreateCostingAsync(this TestHost h, Guid fgId, string token) =>
        (await h.Api.PostAsync(Base, new CreateCostingRequest(fgId), token)).Ok("buat costing").As<CostingDetailDto>();

    public static async Task<CostingDetailDto> GetCostingAsync(this TestHost h, Guid id, string token) =>
        (await h.Api.GetAsync($"{Base}/{id}", token)).Ok("detail costing").As<CostingDetailDto>();

    /// <summary>Semua baris memakai rate yang sama dan semua sel waktu yang sama.</summary>
    public static SaveCostingRequest SaveRequest(CostingDetailDto current, DateOnly? effective, decimal rate, decimal seconds) =>
        new(effective, null,
            current.Lines.Select(l => new SaveCostingLine(l.ProcessId, rate, 0m,
                current.Sizes.Select(s => new SaveCostingCell(s.Id, seconds)).ToList())).ToList(),
            current.RowVersion);

    public static async Task<CostingDetailDto> SaveCostingAsync(
        this TestHost h, CostingDetailDto current, DateOnly? effective, decimal rate, decimal seconds, string token) =>
        (await h.Api.PutAsync($"{Base}/{current.Id}", SaveRequest(current, effective, rate, seconds), token))
            .Ok("simpan costing").As<CostingDetailDto>();

    public static Task<ApiResponse> CostingActionAsync(this TestHost h, CostingDetailDto current, string action, string token) =>
        h.Api.PostAsync($"{Base}/{current.Id}/{action}", new CostingActionRequest(current.RowVersion), token);

    public static Task<ApiResponse> CostingReasonAsync(this TestHost h, CostingDetailDto current, string action, string reason, string token) =>
        h.Api.PostAsync($"{Base}/{current.Id}/{action}", new ReasonRequest(reason, current.RowVersion), token);

    public static async Task<CostingDetailDto> PendingCostingAsync(this TestHost h, Guid fgId, string token)
    {
        var saved = await h.SaveCostingAsync(await h.CreateCostingAsync(fgId, token), PoHelpers.Today(), 5m, 120m, token);
        return (await h.CostingActionAsync(saved, "submit", token)).Ok("ajukan costing").As<CostingDetailDto>();
    }

    public static async Task<IReadOnlyList<NotificationItem>> NotificationsAsync(this TestHost h, string token) =>
        (await h.Api.GetAsync("/api/v1/notifications?pageSize=200", token)).Ok("notifikasi").As<PagedResult<NotificationItem>>().Items;
}
