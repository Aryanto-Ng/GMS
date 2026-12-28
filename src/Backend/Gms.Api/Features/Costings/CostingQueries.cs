using Gms.Api.Common;
using Gms.Api.Security;
using Gms.Domain.Costings;
using Gms.Domain.Master;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Enums;
using Gms.Shared.Security;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Costings;

/// <summary>Read model costing: daftar, hitungan chip, riwayat, dan detail (GET tidak menulis apa pun).</summary>
public sealed class CostingQueries(GmsDbContext db, ICurrentUser user, AppTimeZone zone, TimeProvider time)
{
    private DateOnly Today => zone.Today(time);

    // ===== Status tampilan =====

    public static CostingDisplayStatus Display(CostingStatus status, DateOnly? effective, bool superseded, DateOnly today) => status switch
    {
        CostingStatus.Draft => CostingDisplayStatus.Draft,
        CostingStatus.PendingApproval => CostingDisplayStatus.PendingApproval,
        CostingStatus.Rejected => CostingDisplayStatus.Rejected,
        CostingStatus.Cancelled => CostingDisplayStatus.Cancelled,
        CostingStatus.Discarded => CostingDisplayStatus.Discarded,
        _ => effective > today ? CostingDisplayStatus.Scheduled
            : superseded ? CostingDisplayStatus.Superseded : CostingDisplayStatus.Active,
    };

    private IQueryable<Costing> ApplyStatus(IQueryable<Costing> set, CostingDisplayStatus? status)
    {
        var today = Today;
        return status switch
        {
            null => set,
            CostingDisplayStatus.Scheduled => set.Where(c => c.Status == CostingStatus.Approved && c.EffectiveDate > today),
            CostingDisplayStatus.Active => set.Where(c => c.Status == CostingStatus.Approved && c.EffectiveDate <= today
                && !db.Costings.Any(n => n.FgId == c.FgId && n.Status == CostingStatus.Approved
                    && n.EffectiveDate <= today && n.EffectiveDate > c.EffectiveDate)),
            CostingDisplayStatus.Superseded => set.Where(c => c.Status == CostingStatus.Approved && c.EffectiveDate <= today
                && db.Costings.Any(n => n.FgId == c.FgId && n.Status == CostingStatus.Approved
                    && n.EffectiveDate <= today && n.EffectiveDate > c.EffectiveDate)),
            CostingDisplayStatus.Draft => set.Where(c => c.Status == CostingStatus.Draft),
            CostingDisplayStatus.PendingApproval => set.Where(c => c.Status == CostingStatus.PendingApproval),
            CostingDisplayStatus.Rejected => set.Where(c => c.Status == CostingStatus.Rejected),
            CostingDisplayStatus.Cancelled => set.Where(c => c.Status == CostingStatus.Cancelled),
            _ => set.Where(c => c.Status == CostingStatus.Discarded),
        };
    }

    // ===== Daftar =====

    private IQueryable<Fg> FilteredFgs(string? q, Guid? customerId)
    {
        var fgs = db.Fgs.AsNoTracking().AsQueryable();
        if (customerId is { } customer)
        {
            fgs = fgs.Where(f => f.CustomerId == customer);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = Paging.LikePattern(q.Trim());
            fgs = fgs.Where(f => EF.Functions.ILike(f.Code, pattern, Paging.LikeEscape) || EF.Functions.ILike(f.Name, pattern, Paging.LikeEscape));
        }

        return fgs;
    }

    private IQueryable<Costing> Filtered(string? q, Guid? customerId)
    {
        var fgIds = FilteredFgs(null, customerId).Select(f => f.Id);
        var costings = db.Costings.AsNoTracking().Where(c => fgIds.Contains(c.FgId));
        if (string.IsNullOrWhiteSpace(q))
        {
            return costings;
        }

        // Kotak cari daftar: kode/nama FG ATAU kode costing.
        var matchingFgIds = FilteredFgs(q, customerId).Select(f => f.Id);
        var pattern = Paging.LikePattern(q.Trim());
        return costings.Where(c => matchingFgIds.Contains(c.FgId) || EF.Functions.ILike(c.Code, pattern, Paging.LikeEscape));
    }

    public async Task<PagedResult<CostingListItem>> ListAsync(CostingListQuery query, CancellationToken ct)
    {
        var today = Today;
        var rows = ApplyStatus(Filtered(query.Q, query.CustomerId), query.Status)
            .Join(db.Fgs, c => c.FgId, f => f.Id, (c, f) => new { c, f });

        var parts = (query.Sort ?? string.Empty).Split(':', 2, StringSplitOptions.TrimEntries);
        var descending = parts.Length == 2 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
        rows = parts[0].ToLowerInvariant() switch
        {
            "code" => descending ? rows.OrderByDescending(x => x.c.Code) : rows.OrderBy(x => x.c.Code),
            "fg" or "fgcode" => descending
                ? rows.OrderByDescending(x => x.f.Code).ThenByDescending(x => x.c.Version)
                : rows.OrderBy(x => x.f.Code).ThenByDescending(x => x.c.Version),
            "effectivedate" => descending
                ? rows.OrderByDescending(x => x.c.EffectiveDate).ThenBy(x => x.f.Code)
                : rows.OrderBy(x => x.c.EffectiveDate).ThenBy(x => x.f.Code),
            _ => rows.OrderBy(x => x.f.Code).ThenByDescending(x => x.c.Version),
        };

        var page = await rows.Select(x => new
        {
            x.c.Id, x.c.Code, x.c.FgId, FgCode = x.f.Code, FgName = x.f.Name, x.c.Version, x.c.Status, x.c.Origin, x.c.EffectiveDate,
            Superseded = db.Costings.Any(n => n.FgId == x.c.FgId && n.Status == CostingStatus.Approved
                && n.EffectiveDate <= today && n.EffectiveDate > x.c.EffectiveDate),
            Submitter = db.Users.Where(u => u.Id == x.c.SubmittedBy).Select(u => u.FullName).FirstOrDefault(),
            x.c.SubmittedAt,
        }).ToPagedAsync(query.Page, query.PageSize, ct);

        var items = page.Items.Select(r => new CostingListItem(r.Id, r.Code, r.FgId, r.FgCode, r.FgName, r.Version,
            Display(r.Status, r.EffectiveDate, r.Superseded, today), r.Origin, r.EffectiveDate, r.Submitter, r.SubmittedAt)).ToList();
        return new PagedResult<CostingListItem>(items, page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<CostingCounts> CountsAsync(string? q, Guid? customerId, CancellationToken ct)
    {
        var counts = new Dictionary<CostingDisplayStatus, int>();
        foreach (var status in Enum.GetValues<CostingDisplayStatus>())
        {
            counts[status] = await ApplyStatus(Filtered(q, customerId), status).CountAsync(ct);
        }

        return new CostingCounts(counts, await WithoutTariff(q, customerId).CountAsync(ct));
    }

    /// <summary>FG aktif tanpa versi yang berlaku hari ini.</summary>
    public IQueryable<Fg> WithoutTariff(string? q, Guid? customerId)
    {
        var today = Today;
        return FilteredFgs(q, customerId).Where(f => f.IsActive
            && !db.Costings.Any(c => c.FgId == f.Id && c.Status == CostingStatus.Approved && c.EffectiveDate <= today));
    }

    public async Task<PagedResult<FgWithoutTariffItem>> ListWithoutTariffAsync(CostingListQuery query, CancellationToken ct)
    {
        var today = Today;
        return await WithoutTariff(query.Q, query.CustomerId).OrderBy(f => f.Code)
            .Select(f => new FgWithoutTariffItem(
                f.Id, f.Code, f.Name,
                db.Costings.Where(c => c.FgId == f.Id && CostingDrafts.OpenStatuses.Contains(c.Status)).Select(c => (Guid?)c.Id).FirstOrDefault(),
                db.Costings.Where(c => c.FgId == f.Id && CostingDrafts.OpenStatuses.Contains(c.Status)).Select(c => c.Code).FirstOrDefault(),
                db.Costings.Where(c => c.FgId == f.Id && c.Status == CostingStatus.Approved && c.EffectiveDate > today)
                    .Min(c => c.EffectiveDate)))
            .ToPagedAsync(query.Page, query.PageSize, ct);
    }

    public async Task<IReadOnlyList<CostingFgOption>> FgOptionsAsync(string? q, CancellationToken ct) =>
        await FilteredFgs(q, null)
            .Where(f => f.IsActive
                && db.FgSizes.Any(s => s.FgId == f.Id)
                && db.FgRoutingSteps.Any(s => s.FgId == f.Id && db.Processes.Any(p => p.Id == s.ProcessId && p.Type == ProcessType.Internal)))
            .OrderBy(f => f.Code).Take(50)
            .Select(f => new CostingFgOption(
                f.Id, f.Code, f.Name,
                db.Costings.Where(c => c.FgId == f.Id && CostingDrafts.OpenStatuses.Contains(c.Status)).Select(c => c.Code).FirstOrDefault(),
                db.Costings.Where(c => c.FgId == f.Id && c.Status == CostingStatus.Approved)
                    .OrderByDescending(c => c.EffectiveDate).Select(c => (int?)c.Version).FirstOrDefault()))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<CostingHistoryItem>> HistoryAsync(Guid fgId, CancellationToken ct)
    {
        if (!await db.Fgs.AnyAsync(f => f.Id == fgId, ct))
        {
            throw ProblemException.NotFound("FG");
        }

        var today = Today;
        var current = await EffectiveTariffs.CurrentAsync(db, fgId, today, ct);
        var rows = await db.Costings.AsNoTracking().Where(c => c.FgId == fgId).OrderByDescending(c => c.Version)
            .Select(c => new
            {
                c.Id, c.Code, c.Version, c.Status, c.Origin, c.EffectiveDate,
                Submitter = db.Users.Where(u => u.Id == c.SubmittedBy).Select(u => u.FullName).FirstOrDefault(),
                c.SubmittedAt,
                Decider = db.Users.Where(u => u.Id == c.DecidedBy).Select(u => u.FullName).FirstOrDefault(),
                c.DecidedAt, c.DecisionReason,
                Canceller = db.Users.Where(u => u.Id == c.CancelledBy).Select(u => u.FullName).FirstOrDefault(),
                c.CancelledAt,
            })
            .ToListAsync(ct);

        return rows.Select(r => new CostingHistoryItem(r.Id, r.Code, r.Version,
            Display(r.Status, r.EffectiveDate, current is not null && r.Id != current.Id, today), r.Origin, r.EffectiveDate,
            r.Submitter, r.SubmittedAt, r.Decider, r.DecidedAt, r.DecisionReason,
            r.Canceller, r.CancelledAt)).ToList();
    }

    // ===== Detail =====

    public async Task<CostingDetailDto> GetByCodeAsync(string code, CancellationToken ct)
    {
        var id = await db.Costings.AsNoTracking().Where(c => c.Code == code).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct)
                 ?? throw ProblemException.NotFound("Costing");
        return await GetAsync(id, ct);
    }

    public async Task<CostingDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        var costing = await db.Costings.AsNoTracking().Include(c => c.Lines).ThenInclude(l => l.Cells)
            .SingleOrDefaultAsync(c => c.Id == id, ct) ?? throw ProblemException.NotFound("Costing");
        var fg = await db.Fgs.AsNoTracking().Where(f => f.Id == costing.FgId).Select(f => new { f.Code, f.Name, f.IsActive }).SingleAsync(ct);
        var today = Today;

        var editable = costing.Status is CostingStatus.Draft or CostingStatus.Rejected;
        var issues = new List<CostingStructureIssue>();
        var storedProcessIds = costing.Lines.Select(l => l.ProcessId).ToHashSet();
        var storedSizeIds = costing.Lines.SelectMany(l => l.Cells).Select(c => c.SizeId).ToHashSet();
        var processNames = await db.Processes.AsNoTracking().Where(p => storedProcessIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => (p.Code, p.Name), ct);
        var storedSizes = await db.Sizes.AsNoTracking().Where(z => storedSizeIds.Contains(z.Id))
            .OrderBy(z => z.SortOrder).ThenBy(z => z.Code)
            .Select(z => new SizeRef(z.Id, z.Code, z.Name, z.SortOrder)).ToListAsync(ct);

        // Bawaan: apa yang tersimpan. Hanya versi yang masih dapat diubah disesuaikan dengan struktur FG saat ini.
        IReadOnlyList<SizeRef> sizes = storedSizes;
        var lines = costing.Lines.OrderBy(l => l.Seq).ToList();

        // Pending Approval juga diperiksa agar approver melihat selisihnya sebelum menyetujui (AC-CS-09);
        // grid yang ditampilkan tetap sel tersimpan.
        if (editable || costing.Status == CostingStatus.PendingApproval)
        {
            var structure = await CostingStructure.LoadAsync(db, costing.FgId, ct);
            foreach (var step in structure.Steps)
            {
                processNames[step.ProcessId] = (step.Code, step.Name);
                if (!storedProcessIds.Contains(step.ProcessId))
                {
                    issues.Add(new CostingStructureIssue(CostingStructureIssueKind.StepAdded, step.Name));
                }
            }

            issues.AddRange(costing.Lines.Where(l => structure.Steps.All(s => s.ProcessId != l.ProcessId)).OrderBy(l => l.Seq)
                .Select(l => new CostingStructureIssue(CostingStructureIssueKind.StepRemoved, processNames[l.ProcessId].Name)));
            issues.AddRange(structure.Sizes.Where(z => !storedSizeIds.Contains(z.Id))
                .Select(z => new CostingStructureIssue(CostingStructureIssueKind.SizeAdded, z.Code)));
            issues.AddRange(storedSizes.Where(z => structure.Sizes.All(s => s.Id != z.Id))
                .Select(z => new CostingStructureIssue(CostingStructureIssueKind.SizeRemoved, z.Code)));

            if (editable)
            {
                sizes = structure.Sizes;
                lines = CostingLines.Build(costing.Id, structure, costing.Lines);

                // Rate bawaan hanya mengisi baris BARU; baris tersimpan yang rate-nya dikosongkan pengguna tetap kosong.
                foreach (var line in lines.Where(l => storedProcessIds.Contains(l.ProcessId)))
                {
                    var stored = costing.Lines.Single(l => l.ProcessId == line.ProcessId);
                    if (stored.RatePerSecond is null)
                    {
                        line.RatePerSecond = null;
                        foreach (var cell in line.Cells)
                        {
                            cell.Tariff = null;
                        }
                    }
                }
            }
        }

        var lineDtos = lines.Select(l =>
        {
            var cells = l.Cells.ToDictionary(c => c.SizeId);
            return new CostingLineDto(l.ProcessId, processNames[l.ProcessId].Code, processNames[l.ProcessId].Name, l.Seq,
                l.RatePerSecond, l.AdjustmentPercent,
                sizes.Select(z => cells.TryGetValue(z.Id, out var c)
                    ? new CostingCellDto(z.Id, c.StandardSeconds, c.Tariff)
                    : new CostingCellDto(z.Id, null, null)).ToList());
        }).ToList();
        var totals = Totals(lines, sizes);

        var comparison = await ComparisonAsync(costing, lines, sizes, totals, ct);

        var openCode = await db.Costings.AsNoTracking()
            .Where(c => c.FgId == costing.FgId && c.Id != id && CostingDrafts.OpenStatuses.Contains(c.Status))
            .Select(c => c.Code).FirstOrDefaultAsync(ct);
        var current = await EffectiveTariffs.CurrentAsync(db, costing.FgId, today, ct);
        var display = Display(costing.Status, costing.EffectiveDate, current is not null && current.Id != costing.Id, today);

        var names = await db.Users.AsNoTracking().Where(u => u.Id == costing.SubmittedBy || u.Id == costing.DecidedBy || u.Id == costing.CancelledBy)
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var globalCode = costing.GlobalChangeId is { } gid
            ? await db.CostingGlobalChanges.AsNoTracking().Where(g => g.Id == gid).Select(g => g.Code).FirstOrDefaultAsync(ct)
            : null;
        var own = costing.SubmittedBy is { } submitter && submitter == user.Id;

        return new CostingDetailDto(
            costing.Id, costing.Code, costing.FgId, fg.Code, fg.Name, costing.Version, costing.Status, display, costing.Origin,
            costing.EffectiveDate, costing.Notes,
            costing.SubmittedBy is { } s ? names.GetValueOrDefault(s) : null, costing.SubmittedAt,
            costing.DecidedBy is { } d ? names.GetValueOrDefault(d) : null, costing.DecidedAt,
            costing.DecisionReason, globalCode, sizes, lineDtos, totals, comparison, issues,
            AllowedActions(costing, display, own, fg.IsActive, openCode),
            own,
            costing.Status == CostingStatus.PendingApproval && costing.EffectiveDate < today,
            openCode, costing.RowVersion,
            costing.CancelledBy is { } x ? names.GetValueOrDefault(x) : null, costing.CancelledAt);
    }

    private static List<CostingSizeTotal> Totals(IReadOnlyList<CostingLine> lines, IReadOnlyList<SizeRef> sizes) =>
        sizes.Select(size =>
        {
            var values = lines.Select(l => l.Cells.FirstOrDefault(c => c.SizeId == size.Id)?.Tariff).ToList();
            return new CostingSizeTotal(size.Id, values.Count == 0 || values.Any(v => v is null) ? null : values.Sum(v => v!.Value));
        }).ToList();

    /// <summary>Pembanding = versi Approved terbaru; untuk versi Approved = versi Approved sebelumnya (AC-CS-08).</summary>
    private async Task<CostingComparison?> ComparisonAsync(
        Costing costing, List<CostingLine> lines, IReadOnlyList<SizeRef> sizes, List<CostingSizeTotal> totals, CancellationToken ct)
    {
        if (costing.Status is CostingStatus.Cancelled or CostingStatus.Discarded)
        {
            return null;
        }

        var approved = EffectiveTariffs.Approved(db, costing.FgId).Where(c => c.Id != costing.Id);
        if (costing.Status == CostingStatus.Approved)
        {
            approved = approved.Where(c => c.EffectiveDate < costing.EffectiveDate);
        }

        var previous = await approved.OrderByDescending(c => c.EffectiveDate)
            .Include(c => c.Lines).ThenInclude(l => l.Cells).FirstOrDefaultAsync(ct);
        if (previous is null)
        {
            return null;
        }

        var baseCells = previous.Lines.SelectMany(l => l.Cells)
            .Select(c => new CostingBaseCell(c.ProcessId, c.SizeId, c.StandardSeconds, c.Tariff)).ToList();
        var oldTariffs = baseCells.ToDictionary(c => (c.ProcessId, c.SizeId), c => c.Tariff);
        var newTariffs = lines.SelectMany(l => l.Cells).ToDictionary(c => (c.ProcessId, c.SizeId), c => c.Tariff);
        var changed = oldTariffs.Keys.Union(newTariffs.Keys)
            .Count(k => oldTariffs.GetValueOrDefault(k) != newTariffs.GetValueOrDefault(k));

        var baseTotals = Totals(previous.Lines.ToList(), sizes);
        var differences = totals.Join(baseTotals, t => t.SizeId, b => b.SizeId, (t, b) => t.Total - b.Total)
            .Where(x => x is not null).Select(x => x!.Value).ToList();
        decimal? average = differences.Count == 0 ? null : Math.Round(differences.Average(), 5, MidpointRounding.AwayFromZero);

        return new CostingComparison(previous.Code, previous.Version, changed, average, baseCells, baseTotals);
    }

    private List<CostingAction> AllowedActions(Costing costing, CostingDisplayStatus display, bool own, bool fgActive, string? openCode)
    {
        var actions = new List<CostingAction>();
        void Add(CostingAction action, string permission, bool when = true)
        {
            if (when && user.HasPermission(permission))
            {
                actions.Add(action);
            }
        }

        var mayDecide = !own || user.IsAdministrator;
        switch (costing.Status)
        {
            case CostingStatus.Draft:
                Add(CostingAction.Edit, Permissions.Costing.Edit);
                Add(CostingAction.Submit, Permissions.Costing.Submit, fgActive);
                Add(CostingAction.Discard, Permissions.Costing.Discard);
                break;
            case CostingStatus.PendingApproval:
                Add(CostingAction.Recall, Permissions.Costing.Submit, own);
                Add(CostingAction.Approve, Permissions.Costing.Approve, mayDecide && fgActive);
                Add(CostingAction.Reject, Permissions.Costing.Reject, mayDecide);
                break;
            case CostingStatus.Rejected:
                Add(CostingAction.Revise, Permissions.Costing.Edit);
                break;
            default:
                Add(CostingAction.CancelSchedule, Permissions.Costing.Approve, display == CostingDisplayStatus.Scheduled);
                Add(CostingAction.CreateNewVersion, Permissions.Costing.Create, openCode is null && fgActive);
                break;
        }

        return actions;
    }
}
