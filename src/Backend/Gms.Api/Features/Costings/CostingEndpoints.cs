using Gms.Api.Security;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Security;
using Microsoft.AspNetCore.Mvc;

namespace Gms.Api.Features.Costings;

/// <summary>Rute costing (ApiConventions 4.13).</summary>
public static class CostingEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        MapCostings(app);
        MapGlobalChanges(app);
    }

    private static void MapCostings(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/costings").WithTags("Costing");

        group.MapGet("", async ([AsParameters] CostingFilter filter, [FromServices] CostingQueries q, CancellationToken ct) =>
            Results.Ok(await q.ListAsync(filter.ToQuery(), ct))).RequirePermission(Permissions.Costing.View);
        group.MapGet("/counts", async (string? q, Guid? customerId, [FromServices] CostingQueries queries, CancellationToken ct) =>
            Results.Ok(await queries.CountsAsync(q, customerId, ct))).RequirePermission(Permissions.Costing.View);
        group.MapGet("/without-tariff", async ([AsParameters] CostingFilter filter, [FromServices] CostingQueries q, CancellationToken ct) =>
            Results.Ok(await q.ListWithoutTariffAsync(filter.ToQuery(), ct))).RequirePermission(Permissions.Costing.View);
        group.MapGet("/fg-options", async (string? q, [FromServices] CostingQueries queries, CancellationToken ct) =>
            Results.Ok(await queries.FgOptionsAsync(q, ct))).RequirePermission(Permissions.Costing.Create);
        group.MapGet("/history", async (Guid fgId, [FromServices] CostingQueries q, CancellationToken ct) =>
            Results.Ok(await q.HistoryAsync(fgId, ct))).RequirePermission(Permissions.Costing.View);
        group.MapGet("/by-code", async (string code, [FromServices] CostingQueries q, CancellationToken ct) =>
            Results.Ok(await q.GetByCodeAsync(code, ct))).RequirePermission(Permissions.Costing.View);
        group.MapGet("/export", async ([AsParameters] CostingFilter filter, [FromServices] CostingExportHandler h, CancellationToken ct) =>
        {
            var file = await h.ListAsync(filter.ToQuery(), ct);
            return Results.File(file.Bytes, file.ContentType, file.FileName);
        }).RequirePermission(Permissions.Costing.Export);
        group.MapGet("/{id:guid}", async (Guid id, [FromServices] CostingQueries q, CancellationToken ct) =>
            Results.Ok(await q.GetAsync(id, ct))).RequirePermission(Permissions.Costing.View);

        group.MapPost("", async (CreateCostingRequest request, [FromServices] CostingDraftHandler h, CancellationToken ct) =>
        {
            var created = await h.CreateAsync(request, ct);
            return Results.Created($"/api/v1/costings/{created.Id}", created);
        }).RequirePermission(Permissions.Costing.Create);
        group.MapPut("/{id:guid}", async (Guid id, SaveCostingRequest request, [FromServices] CostingDraftHandler h, CancellationToken ct) =>
            Results.Ok(await h.SaveAsync(id, request, ct))).RequirePermission(Permissions.Costing.Edit);

        group.MapPost("/{id:guid}/submit", async (Guid id, CostingActionRequest r, [FromServices] CostingWorkflowHandler h, CancellationToken ct) =>
            Results.Ok(await h.SubmitAsync(id, r.RowVersion, ct))).RequirePermission(Permissions.Costing.Submit);
        group.MapPost("/{id:guid}/recall", async (Guid id, CostingActionRequest r, [FromServices] CostingWorkflowHandler h, CancellationToken ct) =>
            Results.Ok(await h.RecallAsync(id, r.RowVersion, ct))).RequirePermission(Permissions.Costing.Submit);
        group.MapPost("/{id:guid}/approve", async (Guid id, CostingActionRequest r, [FromServices] CostingWorkflowHandler h, CancellationToken ct) =>
            Results.Ok(await h.ApproveAsync(id, r.RowVersion, ct))).RequirePermission(Permissions.Costing.Approve);
        group.MapPost("/{id:guid}/reject", async (Guid id, ReasonRequest r, [FromServices] CostingWorkflowHandler h, CancellationToken ct) =>
            Results.Ok(await h.RejectAsync(id, r, ct))).RequirePermission(Permissions.Costing.Reject);
        group.MapPost("/{id:guid}/revise", async (Guid id, CostingActionRequest r, [FromServices] CostingWorkflowHandler h, CancellationToken ct) =>
            Results.Ok(await h.ReviseAsync(id, r.RowVersion, ct))).RequirePermission(Permissions.Costing.Edit);
        group.MapPost("/{id:guid}/discard", async (Guid id, CostingActionRequest r, [FromServices] CostingWorkflowHandler h, CancellationToken ct) =>
            Results.Ok(await h.DiscardAsync(id, r.RowVersion, ct))).RequirePermission(Permissions.Costing.Discard);
        group.MapPost("/{id:guid}/cancel-schedule", async (Guid id, ReasonRequest r, [FromServices] CostingWorkflowHandler h, CancellationToken ct) =>
            Results.Ok(await h.CancelScheduleAsync(id, r, ct))).RequirePermission(Permissions.Costing.Approve);
    }

    private static void MapGlobalChanges(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/costing-global-changes").WithTags("Costing - Perubahan Massal");

        group.MapGet("", async ([AsParameters] GlobalChangeFilter filter, [FromServices] GlobalChangeQueries q, CancellationToken ct) =>
            Results.Ok(await q.ListAsync(filter.ToQuery(), ct))).RequirePermission(Permissions.Costing.GlobalChange.View);
        group.MapGet("/counts", async (string? q, [FromServices] GlobalChangeQueries queries, CancellationToken ct) =>
            Results.Ok(await queries.CountsAsync(q, ct))).RequirePermission(Permissions.Costing.GlobalChange.View);
        group.MapGet("/filter-options", async ([FromServices] GlobalChangeQueries q, CancellationToken ct) =>
            Results.Ok(await q.FilterOptionsAsync(ct))).RequirePermission(Permissions.Costing.GlobalChange.View);
        group.MapGet("/by-code", async (string code, [FromServices] GlobalChangeQueries q, CancellationToken ct) =>
            Results.Ok(await q.GetByCodeAsync(code, ct))).RequirePermission(Permissions.Costing.GlobalChange.View);
        group.MapGet("/export", async ([AsParameters] GlobalChangeFilter filter, [FromServices] CostingExportHandler h, CancellationToken ct) =>
        {
            var file = await h.GlobalChangesAsync(filter.ToQuery(), ct);
            return Results.File(file.Bytes, file.ContentType, file.FileName);
        }).RequirePermission(Permissions.Costing.GlobalChange.Export);
        group.MapGet("/{id:guid}", async (Guid id, [FromServices] GlobalChangeQueries q, CancellationToken ct) =>
            Results.Ok(await q.GetAsync(id, ct))).RequirePermission(Permissions.Costing.GlobalChange.View);
        group.MapGet("/{id:guid}/preview", async (
                Guid id, bool? skipped, string? q, int? page, int? pageSize, [FromServices] GlobalChangeQueries queries, CancellationToken ct) =>
            Results.Ok(await queries.PreviewAsync(id,
                new GlobalChangePreviewQuery { Skipped = skipped ?? false, Q = q, Page = page ?? 1, PageSize = pageSize ?? 25 }, ct)))
            .RequirePermission(Permissions.Costing.GlobalChange.Create)
            .RequirePermission(Permissions.Costing.View); // pratinjau menampilkan rate dan tarif

        group.MapPost("", async (SaveGlobalChangeRequest request, [FromServices] GlobalChangeHandler h, CancellationToken ct) =>
        {
            var created = await h.CreateAsync(request, ct);
            return Results.Created($"/api/v1/costing-global-changes/{created.Id}", created);
        }).RequirePermission(Permissions.Costing.GlobalChange.Create);
        group.MapPut("/{id:guid}", async (Guid id, SaveGlobalChangeRequest request, [FromServices] GlobalChangeHandler h, CancellationToken ct) =>
            Results.Ok(await h.UpdateAsync(id, request, ct))).RequirePermission(Permissions.Costing.GlobalChange.Create);
        group.MapPost("/{id:guid}/apply", async (Guid id, ApplyGlobalChangeRequest r, [FromServices] GlobalChangeHandler h, CancellationToken ct) =>
            Results.Ok(await h.ApplyAsync(id, r, ct))).RequirePermission(Permissions.Costing.GlobalChange.Apply);
        group.MapPost("/{id:guid}/cancel", async (Guid id, CostingActionRequest r, [FromServices] GlobalChangeHandler h, CancellationToken ct) =>
            Results.Ok(await h.CancelAsync(id, r.RowVersion, ct))).RequirePermission(Permissions.Costing.GlobalChange.Cancel);
    }

    private sealed record CostingFilter(
        int? Page, int? PageSize, string? Q, string? Sort, CostingDisplayStatus? Status, Guid? CustomerId)
    {
        public CostingListQuery ToQuery() => new()
        {
            Page = Page ?? 1, PageSize = PageSize ?? 25, Q = Q, Sort = Sort, Status = Status, CustomerId = CustomerId,
        };
    }

    private sealed record GlobalChangeFilter(int? Page, int? PageSize, string? Q, string? Sort, GlobalChangeStatus? Status)
    {
        public GlobalChangeListQuery ToQuery() => new()
        {
            Page = Page ?? 1, PageSize = PageSize ?? 25, Q = Q, Sort = Sort, Status = Status,
        };
    }
}
