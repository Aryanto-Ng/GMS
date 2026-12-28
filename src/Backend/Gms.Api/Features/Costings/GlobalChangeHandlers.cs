using Gms.Api.Audit;
using Gms.Api.Common;
using Gms.Api.Security;
using Gms.Domain.Costings;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Enums;
using Gms.Shared.Problems;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Costings;

/// <summary>Daftar, detail, pilihan filter, dan pratinjau Perubahan Biaya Massal.</summary>
public sealed class GlobalChangeQueries(GmsDbContext db, AppTimeZone zone, TimeProvider time, GlobalChangePlanner planner)
{
    private IQueryable<CostingGlobalChange> Filtered(string? q)
    {
        var set = db.CostingGlobalChanges.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = Paging.LikePattern(q.Trim());
            set = set.Where(g => EF.Functions.ILike(g.Code, pattern, Paging.LikeEscape) || EF.Functions.ILike(g.Reason, pattern, Paging.LikeEscape));
        }

        return set;
    }

    public async Task<PagedResult<GlobalChangeListItem>> ListAsync(GlobalChangeListQuery query, CancellationToken ct)
    {
        var set = Filtered(query.Q);
        if (query.Status is { } status)
        {
            set = set.Where(g => g.Status == status);
        }

        var page = await set.OrderByDescending(g => g.CreatedAt).ThenByDescending(g => g.Code).Select(g => new
        {
            g.Id, g.Code, g.Status, g.Percent, g.EffectiveDate, g.Reason, g.CreatedAt,
            Drafts = db.CostingGlobalChangeItems.Count(i => i.GlobalChangeId == g.Id && i.ResultCostingId != null),
            Creator = db.Users.Where(u => u.Id == g.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
        }).ToPagedAsync(query.Page, query.PageSize, ct);

        var items = page.Items.Select(r => new GlobalChangeListItem(r.Id, r.Code, r.Status, r.Percent, r.EffectiveDate, r.Reason,
            r.Status == GlobalChangeStatus.Applied ? r.Drafts : null, r.Creator ?? "-", r.CreatedAt)).ToList();
        return new PagedResult<GlobalChangeListItem>(items, page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<IReadOnlyDictionary<GlobalChangeStatus, int>> CountsAsync(string? q, CancellationToken ct)
    {
        var grouped = await Filtered(q).GroupBy(g => g.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return Enum.GetValues<GlobalChangeStatus>().ToDictionary(s => s, s => grouped.FirstOrDefault(g => g.Key == s)?.Count ?? 0);
    }

    public async Task<GlobalChangeFilterOptions> FilterOptionsAsync(CancellationToken ct)
    {
        var customers = await db.Customers.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.Id, c.Code, c.Name)).ToListAsync(ct);
        var kinds = await db.Fgs.AsNoTracking().Where(f => f.IsActive && f.Kind != null).Select(f => f.Kind!).Distinct()
            .OrderBy(k => k).ToListAsync(ct);
        var processes = await db.Processes.AsNoTracking().Where(p => p.IsActive && p.Type == ProcessType.Internal).OrderBy(p => p.Code)
            .Select(p => new LookupItem(p.Id, p.Code, p.Name)).ToListAsync(ct);
        return new GlobalChangeFilterOptions(customers, kinds, processes);
    }

    public async Task<GlobalChangeDetailDto> GetByCodeAsync(string code, CancellationToken ct)
    {
        var id = await db.CostingGlobalChanges.AsNoTracking().Where(g => g.Code == code).Select(g => (Guid?)g.Id).FirstOrDefaultAsync(ct)
                 ?? throw ProblemException.NotFound("Perubahan massal");
        return await GetAsync(id, ct);
    }

    public async Task<GlobalChangeDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var change = await db.CostingGlobalChanges.AsNoTracking().SingleOrDefaultAsync(g => g.Id == id, ct)
                     ?? throw ProblemException.NotFound("Perubahan massal");
        var today = zone.Today(time);
        var rows = await db.CostingGlobalChangeItems.AsNoTracking().Where(i => i.GlobalChangeId == id)
            .Join(db.Fgs, i => i.FgId, f => f.Id, (i, f) => new { i, f })
            .OrderBy(x => x.f.Code)
            .Select(x => new
            {
                x.i.FgId, FgCode = x.f.Code, FgName = x.f.Name, x.i.ResultCostingId, x.i.SkipReason,
                Result = db.Costings.Where(c => c.Id == x.i.ResultCostingId)
                    .Select(c => new
                    {
                        c.Code, c.Status, c.EffectiveDate,
                        Superseded = db.Costings.Any(n => n.FgId == c.FgId && n.Status == CostingStatus.Approved
                            && n.EffectiveDate <= today && n.EffectiveDate > c.EffectiveDate),
                    })
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        var names = await db.Users.AsNoTracking().Where(u => u.Id == change.CreatedBy || u.Id == change.AppliedBy)
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var results = rows.Select(r => new GlobalChangeResultItem(r.FgId, r.FgCode, r.FgName, r.ResultCostingId, r.Result?.Code,
            r.Result is null ? null : CostingQueries.Display(r.Result.Status, r.Result.EffectiveDate, r.Result.Superseded, today),
            r.SkipReason)).ToList();

        return new GlobalChangeDetailDto(change.Id, change.Code, change.Status,
            new GlobalChangeCriteria(change.Percent, change.EffectiveDate, change.Reason, change.CustomerId, change.FgKind,
                change.ProcessIds, change.ExcludedFgIds),
            change.CreatedBy is { } c ? names.GetValueOrDefault(c, "-") : "-", change.CreatedAt,
            change.AppliedBy is { } a ? names.GetValueOrDefault(a) : null, change.AppliedAt, results, change.RowVersion);
    }

    public async Task<GlobalChangePreview> PreviewAsync(Guid id, GlobalChangePreviewQuery query, CancellationToken ct)
    {
        var change = await db.CostingGlobalChanges.AsNoTracking().SingleOrDefaultAsync(g => g.Id == id, ct)
                     ?? throw ProblemException.NotFound("Perubahan massal");
        if (change.Status != GlobalChangeStatus.Draft)
        {
            throw ProblemException.StateConflict("Pratinjau hanya untuk perubahan massal berstatus Draft.", ProblemCodes.CostingStatusInvalid);
        }

        var plan = await planner.BuildAsync(change, ct);
        IEnumerable<GlobalChangePlanItem> rows = plan.Items.Where(i => query.Skipped ? i.SkipReason is not null : i.SkipReason is null);
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var term = query.Q.Trim();
            rows = rows.Where(i => i.Fg.Code.Contains(term, StringComparison.OrdinalIgnoreCase)
                                   || i.Fg.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var filtered = rows.ToList();
        var (page, size) = Paging.Normalize(query.Page, query.PageSize);
        var items = filtered.Skip((page - 1) * size).Take(size).Select(i => new GlobalChangePreviewRow(
            i.Fg.Id, i.Fg.Code, i.Fg.Name, i.Excluded, i.Rates, i.OldTotal.Min, i.OldTotal.Max, i.NewTotal.Min, i.NewTotal.Max,
            i.SkipReason)).ToList();

        return new GlobalChangePreview(
            plan.Affected.Count(),
            plan.Items.Count(i => i.Excluded && i.SkipReason is null),
            plan.Items.Count(i => i.SkipReason is not null),
            plan.Hash,
            new PagedResult<GlobalChangePreviewRow>(items, page, size, filtered.Count));
    }
}

/// <summary>Buat, ubah, terapkan, batalkan Perubahan Biaya Massal. Apply hanya menghasilkan Costing Draft (FSD 2.4).</summary>
public sealed class GlobalChangeHandler(
    GmsDbContext db, ICurrentUser user, IAuditWriter audit, TimeProvider time, AppTimeZone zone, NumberSequences sequences,
    GlobalChangePlanner planner, CostingDrafts drafts, GlobalChangeQueries queries)
{
    public async Task<GlobalChangeDetailDto> CreateAsync(SaveGlobalChangeRequest request, CancellationToken ct)
    {
        await ValidateAsync(request.Criteria, ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var change = new CostingGlobalChange
        {
            Code = await sequences.NextMonthlyCodeAsync("CM", ct),
            CreatedAt = time.GetUtcNow(),
            CreatedBy = user.Id,
        };
        Apply(change, request.Criteria);
        db.CostingGlobalChanges.Add(change);
        audit.Add(AuditEvents.CostingGlobalChangeCreated, "CostingGlobalChange", change.Id.ToString(), null, request.Criteria);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await queries.GetAsync(change.Id, ct);
    }

    public async Task<GlobalChangeDetailDto> UpdateAsync(Guid id, SaveGlobalChangeRequest request, CancellationToken ct)
    {
        var change = await LoadDraftAsync(id, request.RowVersion, "Ubah", ct);
        await ValidateAsync(request.Criteria, ct);
        Apply(change, request.Criteria);
        Touch(change);
        audit.Add(AuditEvents.CostingGlobalChangeUpdated, "CostingGlobalChange", id.ToString(), null, request.Criteria);
        await db.SaveChangesAsync(ct);
        return await queries.GetAsync(id, ct);
    }

    public async Task<GlobalChangeDetailDto> CancelAsync(Guid id, uint rowVersion, CancellationToken ct)
    {
        var change = await LoadDraftAsync(id, rowVersion, "Pembatalan", ct);
        change.Status = GlobalChangeStatus.Cancelled;
        change.CancelledBy = user.Id;
        change.CancelledAt = time.GetUtcNow();
        Touch(change);
        audit.Add(AuditEvents.CostingGlobalChangeCancelled, "CostingGlobalChange", id.ToString(),
            new { status = "Draft" }, new { status = "Cancelled" });
        await db.SaveChangesAsync(ct);
        return await queries.GetAsync(id, ct);
    }

    public async Task<GlobalChangeDetailDto> ApplyAsync(Guid id, ApplyGlobalChangeRequest request, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var change = await LoadDraftAsync(id, request.RowVersion, "Penerapan", ct);
        if (change.EffectiveDate < zone.Today(time))
        {
            throw ProblemException.Rule(ProblemCodes.CostingEffectiveDateInvalid,
                "Tanggal Mulai Berlaku sudah lewat. Ubah tanggalnya lebih dulu.");
        }

        // Kunci seluruh kandidat lebih dulu, baru hitung ulang: hasil yang dipakai dibaca di bawah kunci.
        var candidates = await planner.CandidatesAsync(change, ct);
        await RowLocks.LockFgsAsync(db, candidates.Select(f => f.Id).ToList(), ct);
        var plan = await planner.BuildAsync(change, ct);
        if (!string.Equals(plan.Hash, request.PreviewHash, StringComparison.Ordinal))
        {
            throw ProblemException.Rule(ProblemCodes.CostingPreviewStale,
                "Data sudah berubah sejak pratinjau. Muat ulang pratinjau lalu coba lagi.");
        }

        if (!plan.Affected.Any())
        {
            throw ProblemException.Rule(ProblemCodes.CostingFgNotEligible, "Tidak ada FG yang terdampak.");
        }

        foreach (var item in plan.Items)
        {
            var row = new CostingGlobalChangeItem
            {
                GlobalChangeId = id, FgId = item.Fg.Id, SourceCostingId = item.Source?.Id,
                SkipReason = item.SkipReason ?? (item.Excluded ? "Dikecualikan pengguna." : null),
            };
            if (row.SkipReason is null)
            {
                var costing = await drafts.AddAsync(item.Fg, item.Structure, item.NewSource, CostingOrigin.Mass, ct);
                costing.EffectiveDate = change.EffectiveDate;
                costing.GlobalChangeId = id;
                row.ResultCostingId = costing.Id;
            }

            db.CostingGlobalChangeItems.Add(row);
        }

        change.Status = GlobalChangeStatus.Applied;
        change.AppliedBy = user.Id;
        change.AppliedAt = time.GetUtcNow();
        Touch(change);
        audit.Add(AuditEvents.CostingGlobalChangeApplied, "CostingGlobalChange", id.ToString(), new { status = "Draft" },
            new { status = "Applied", drafts = plan.Affected.Count(), skipped = plan.Items.Count(i => i.SkipReason is not null) });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return await queries.GetAsync(id, ct);
    }

    private async Task<CostingGlobalChange> LoadDraftAsync(Guid id, uint rowVersion, string aksi, CancellationToken ct)
    {
        var change = await db.CostingGlobalChanges.SingleOrDefaultAsync(g => g.Id == id, ct)
                     ?? throw ProblemException.NotFound("Perubahan massal");
        if (change.Status != GlobalChangeStatus.Draft)
        {
            throw ProblemException.StateConflict(
                $"{aksi} tidak dapat dilakukan pada perubahan massal berstatus {change.Status}. Muat ulang halaman.",
                ProblemCodes.CostingStatusInvalid);
        }

        db.Entry(change).Property(g => g.RowVersion).OriginalValue = rowVersion;
        return change;
    }

    private void Touch(CostingGlobalChange change)
    {
        change.UpdatedAt = time.GetUtcNow();
        change.UpdatedBy = user.Id;
    }

    private static void Apply(CostingGlobalChange change, GlobalChangeCriteria criteria)
    {
        change.Percent = criteria.Percent;
        change.EffectiveDate = criteria.EffectiveDate;
        change.Reason = criteria.Reason.Trim();
        change.CustomerId = criteria.CustomerId;
        change.FgKind = string.IsNullOrWhiteSpace(criteria.FgKind) ? null : criteria.FgKind.Trim();
        change.ProcessIds = (criteria.ProcessIds ?? []).Distinct().ToList();
        change.ExcludedFgIds = (criteria.ExcludedFgIds ?? []).Distinct().ToList();
    }

    private async Task ValidateAsync(GlobalChangeCriteria criteria, CancellationToken ct)
    {
        var errors = new ErrorBag();
        if (criteria.Percent <= -100 || criteria.Percent == 0 || criteria.Percent > CostingLimits.MaxAdjustmentPercent
            || decimal.Round(criteria.Percent, CostingLimits.PercentDecimals) != criteria.Percent)
        {
            errors.Add("percent",
                $"Persentase harus lebih besar dari -100, bukan 0, maksimal {CostingLimits.MaxAdjustmentPercent:0}, {CostingLimits.PercentDecimals} desimal.");
        }

        if (criteria.EffectiveDate < zone.Today(time))
        {
            errors.Add("effectiveDate", "Tanggal Mulai Berlaku tidak boleh sebelum hari ini.");
        }

        var reason = criteria.Reason?.Trim() ?? string.Empty;
        if (reason.Length == 0)
        {
            errors.Add("reason", "Alasan wajib diisi.");
        }
        else if (reason.Length > CostingLimits.ReasonMaxLength)
        {
            errors.Add("reason", $"Alasan maksimal {CostingLimits.ReasonMaxLength} karakter.");
        }

        if (criteria.FgKind?.Trim().Length > 100)
        {
            errors.Add("fgKind", "Jenis FG maksimal 100 karakter.");
        }

        if (criteria.CustomerId is { } customer && !await db.Customers.AnyAsync(c => c.Id == customer, ct))
        {
            errors.Add("customerId", "Customer tidak ditemukan.");
        }

        var processIds = (criteria.ProcessIds ?? []).Distinct().ToList();
        if (processIds.Count > 0
            && await db.Processes.CountAsync(p => processIds.Contains(p.Id) && p.Type == ProcessType.Internal, ct) != processIds.Count)
        {
            errors.Add("processIds", "Pilih hanya proses bertipe Internal yang terdaftar.");
        }

        errors.ThrowIfAny();
    }
}
