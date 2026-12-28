using System.Security.Claims;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Enums;
using Gms.Shared.Problems;
using Gms.Shared.Security;
using Gms.Web.Infrastructure.Auth;
using Microsoft.AspNetCore.Components.Authorization;

namespace Gms.Web.Services.Api;

/// <summary>State costing tiruan (singleton, ADR-014). Nilai disimpan mentah; tarif, total, status tampilan, dan aksi dihitung saat dibaca.</summary>
public sealed class MockCostingStore
{
    public sealed class Version
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public required Guid FgId { get; init; }
        public required string FgCode { get; init; }
        public required string FgName { get; init; }
        public required int Number { get; init; }
        public CostingStatus Status { get; set; }
        public CostingOrigin Origin { get; init; }
        public DateOnly? EffectiveDate { get; set; }
        public string? Notes { get; set; }
        public string? SubmittedBy { get; set; }
        public DateTimeOffset? SubmittedAt { get; set; }
        public string? DecidedBy { get; set; }
        public DateTimeOffset? DecidedAt { get; set; }
        public string? CancelledBy { get; set; }
        public DateTimeOffset? CancelledAt { get; set; }
        public string? Reason { get; set; }
        public string? ChangeCode { get; init; }
        public uint RowVersion { get; set; } = 1;
        public List<SizeRef> Sizes { get; set; } = [];
        public List<Line> Lines { get; set; } = [];
        public string Code => $"CST-{FgCode}-v{Number}";
    }

    public sealed record Line(Guid ProcessId, string Code, string Name, int Seq, decimal? Rate, decimal Adjustment, Dictionary<Guid, decimal?> Seconds)
    {
        public decimal? Tariff(Guid sizeId) =>
            Rate is { } rate && Seconds.GetValueOrDefault(sizeId) is { } s ? CostingMath.Tariff(rate, s, Adjustment) : null;
    }

    public sealed class Change
    {
        public Guid Id { get; init; } = Guid.NewGuid();
        public required string Code { get; init; }
        public GlobalChangeStatus Status { get; set; }
        public required GlobalChangeCriteria Criteria { get; set; }
        public required string CreatedBy { get; init; }
        public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
        public string? AppliedBy { get; set; }
        public DateTimeOffset? AppliedAt { get; set; }
        public List<GlobalChangeResultItem> Results { get; set; } = [];
        public uint RowVersion { get; set; } = 1;
    }

    public object Gate { get; } = new();
    public List<Version> Versions { get; } = [];
    public List<Change> Changes { get; } = [];
    public MockFgApi Fgs { get; }
    public MockProcessApi Processes { get; }
    public MockSizeApi Sizes { get; }
    public MockCustomerApi Customers { get; }

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    public MockCostingStore(MockFgApi fgs, MockProcessApi processes, MockSizeApi sizes, MockCustomerApi customers)
    {
        Fgs = fgs;
        Processes = processes;
        Sizes = sizes;
        Customers = customers;

        // Kemeja sudah punya versi 1 yang berlaku (selaras tarif tiruan FG: rate 5 per detik).
        var (refs, steps) = Structure(MockFgApi.KemejaId);
        var seconds = new Dictionary<Guid, decimal> { [MockProcessApi.CuttingId] = 70, [MockProcessApi.SewingId] = 500, [MockProcessApi.QcId] = 80 };
        Versions.Add(new Version
        {
            FgId = MockFgApi.KemejaId, FgCode = "KMJ-001", FgName = "Kemeja Wearpak Lengan Panjang", Number = 1, Status = CostingStatus.Approved,
            Origin = CostingOrigin.Manual, EffectiveDate = Today.AddDays(-30), SubmittedBy = "Staf Demo", DecidedBy = "Administrator",
            DecidedAt = DateTimeOffset.UtcNow.AddDays(-30), SubmittedAt = DateTimeOffset.UtcNow.AddDays(-31), Sizes = refs,
            Lines = steps.Select(s => new Line(s.ProcessId, s.ProcessCode, s.ProcessName, s.Seq, 5m, 0m,
                refs.ToDictionary(z => z.Id, z => (decimal?)seconds.GetValueOrDefault(s.ProcessId, 60)))).ToList(),
        });
    }

    /// <summary>Size Berlaku dan langkah Internal FG saat ini.</summary>
    public (List<SizeRef> Sizes, List<Gms.Shared.Master.RoutingStepDto> Steps) Structure(Guid fgId)
    {
        var ids = Fgs.GetSizesAsync(fgId).Result.SizeIds;
        var sizes = ids.Select(id => Sizes.GetAsync(id).Result).OrderBy(s => s.SortOrder).ThenBy(s => s.Code)
            .Select(s => new SizeRef(s.Id, s.Code, s.Name, s.SortOrder)).ToList();
        var steps = Fgs.GetRoutingAsync(fgId).Result.Steps.Where(s => s.ProcessType == ProcessType.Internal).OrderBy(s => s.Seq).ToList();
        return (sizes, steps);
    }

    public Version? Current(Guid fgId) => Versions
        .Where(v => v.FgId == fgId && v.Status == CostingStatus.Approved && v.EffectiveDate <= Today)
        .MaxBy(v => v.EffectiveDate);

    public Version? Open(Guid fgId) => Versions.FirstOrDefault(v => v.FgId == fgId && IsOpen(v.Status));

    public static bool IsOpen(CostingStatus status) => status is CostingStatus.Draft or CostingStatus.PendingApproval or CostingStatus.Rejected;

    public CostingDisplayStatus Display(Version v) => v.Status switch
    {
        CostingStatus.Draft => CostingDisplayStatus.Draft,
        CostingStatus.PendingApproval => CostingDisplayStatus.PendingApproval,
        CostingStatus.Rejected => CostingDisplayStatus.Rejected,
        CostingStatus.Cancelled => CostingDisplayStatus.Cancelled,
        CostingStatus.Discarded => CostingDisplayStatus.Discarded,
        _ => v.EffectiveDate > Today ? CostingDisplayStatus.Scheduled
            : Current(v.FgId)?.Id == v.Id ? CostingDisplayStatus.Active : CostingDisplayStatus.Superseded,
    };

    public static ApiException Problem(int status, string title, string detail, string code) => MockAccessStore.Problem(
        status == 403 ? ProblemTypes.Forbidden : ProblemTypes.RuleViolation, status, title, detail, code);
}

/// <summary>Meniru aturan API costing: satu versi terbuka per FG, pengaju tidak menyetujui ajuannya sendiri, rowVersion.</summary>
public sealed class MockCostingApi(MockCostingStore store, AuthenticationStateProvider auth) : ICostingApi
{
    private async Task<ClaimsPrincipal> UserAsync() => (await auth.GetAuthenticationStateAsync()).User;

    private MockCostingStore.Version Find(Guid id) => store.Versions.FirstOrDefault(v => v.Id == id)
        ?? throw MockAccessStore.Problem(ProblemTypes.NotFound, 404, "Data tidak ditemukan.", "Costing tidak ditemukan.", null);

    private IEnumerable<MockCostingStore.Version> Filtered(CostingListQuery q) => store.Versions
        .Where(v => string.IsNullOrWhiteSpace(q.Q) || v.Code.Contains(q.Q.Trim(), StringComparison.OrdinalIgnoreCase)
            || v.FgName.Contains(q.Q.Trim(), StringComparison.OrdinalIgnoreCase))
        .Where(v => q.CustomerId is null || store.Fgs.GetAsync(v.FgId).Result.CustomerId == q.CustomerId)
        .Where(v => q.Status is null || store.Display(v) == q.Status)
        .OrderBy(v => v.FgCode).ThenByDescending(v => v.Number);

    private static PagedResult<T> Page<T>(List<T> all, PageQuery q) =>
        new(all.Skip((q.Page - 1) * q.PageSize).Take(q.PageSize).ToList(), q.Page, q.PageSize, all.Count);

    public Task<PagedResult<CostingListItem>> ListAsync(CostingListQuery query, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            return Task.FromResult(Page(Filtered(query).Select(v => new CostingListItem(v.Id, v.Code, v.FgId, v.FgCode, v.FgName, v.Number,
                store.Display(v), v.Origin, v.EffectiveDate, v.SubmittedBy, v.SubmittedAt)).ToList(), query));
        }
    }

    private List<FgWithoutTariffItem> WithoutTariff(string? q) => store.Fgs.LookupAsync(q).Result
        .Where(f => store.Current(f.Id) is null)
        .Select(f => new FgWithoutTariffItem(f.Id, f.Code, f.Name, store.Open(f.Id)?.Id, store.Open(f.Id)?.Code,
            store.Versions.Where(v => v.FgId == f.Id && v.Status == CostingStatus.Approved && v.EffectiveDate > MockCostingStore.Today).Min(v => v.EffectiveDate)))
        .ToList();

    public Task<CostingCounts> GetCountsAsync(string? q = null, Guid? customerId = null, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            var rows = Filtered(new CostingListQuery { Q = q, CustomerId = customerId }).ToList();
            var counts = Enum.GetValues<CostingDisplayStatus>().ToDictionary(s => s, s => rows.Count(v => store.Display(v) == s));
            return Task.FromResult(new CostingCounts(counts, WithoutTariff(q).Count));
        }
    }

    public Task<PagedResult<FgWithoutTariffItem>> ListWithoutTariffAsync(CostingListQuery query, CancellationToken ct = default)
    {
        lock (store.Gate) { return Task.FromResult(Page(WithoutTariff(query.Q), query)); }
    }

    public Task<IReadOnlyList<CostingFgOption>> GetFgOptionsAsync(string? q = null, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            IReadOnlyList<CostingFgOption> options = store.Fgs.LookupAsync(q).Result
                .Where(f => { var s = store.Structure(f.Id); return s.Sizes.Count > 0 && s.Steps.Count > 0; })
                .Select(f => new CostingFgOption(f.Id, f.Code, f.Name, store.Open(f.Id)?.Code,
                    store.Versions.Where(v => v.FgId == f.Id && v.Status == CostingStatus.Approved).MaxBy(v => v.EffectiveDate)?.Number))
                .ToList();
            return Task.FromResult(options);
        }
    }

    public Task<IReadOnlyList<CostingHistoryItem>> GetHistoryAsync(Guid fgId, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            IReadOnlyList<CostingHistoryItem> items = store.Versions.Where(v => v.FgId == fgId).OrderByDescending(v => v.Number)
                .Select(v => new CostingHistoryItem(v.Id, v.Code, v.Number, store.Display(v), v.Origin, v.EffectiveDate,
                    v.SubmittedBy, v.SubmittedAt, v.DecidedBy, v.DecidedAt, v.Reason, v.CancelledBy, v.CancelledAt)).ToList();
            return Task.FromResult(items);
        }
    }

    public async Task<CostingDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var user = await UserAsync();
        lock (store.Gate) { return Detail(Find(id), user); }
    }

    public async Task<CostingDetailDto> GetByCodeAsync(string code, CancellationToken ct = default)
    {
        var user = await UserAsync();
        lock (store.Gate)
        {
            var version = store.Versions.FirstOrDefault(v => v.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
            return Detail(Find(version?.Id ?? Guid.Empty), user);
        }
    }

    private static List<CostingSizeTotal> Totals(IReadOnlyList<MockCostingStore.Line> lines, IReadOnlyList<SizeRef> sizes) => sizes.Select(size =>
    {
        var values = lines.Select(l => l.Tariff(size.Id)).ToList();
        return new CostingSizeTotal(size.Id, values.Count == 0 || values.Any(v => v is null) ? null : values.Sum(v => v!.Value));
    }).ToList();

    private CostingDetailDto Detail(MockCostingStore.Version v, ClaimsPrincipal user)
    {
        var issues = new List<CostingStructureIssue>();
        var sizes = v.Sizes;
        var lines = v.Lines;
        if (v.Status is CostingStatus.Draft or CostingStatus.Rejected)
        {
            var (current, steps) = store.Structure(v.FgId);
            issues.AddRange(steps.Where(s => v.Lines.All(l => l.ProcessId != s.ProcessId))
                .Select(s => new CostingStructureIssue(CostingStructureIssueKind.StepAdded, s.ProcessName)));
            issues.AddRange(v.Lines.Where(l => steps.All(s => s.ProcessId != l.ProcessId))
                .Select(l => new CostingStructureIssue(CostingStructureIssueKind.StepRemoved, l.Name)));
            issues.AddRange(current.Where(s => v.Sizes.All(o => o.Id != s.Id))
                .Select(s => new CostingStructureIssue(CostingStructureIssueKind.SizeAdded, s.Code)));
            issues.AddRange(v.Sizes.Where(s => current.All(o => o.Id != s.Id))
                .Select(s => new CostingStructureIssue(CostingStructureIssueKind.SizeRemoved, s.Code)));
            sizes = current;
            lines = steps.Select(s => v.Lines.FirstOrDefault(l => l.ProcessId == s.ProcessId)
                ?? new MockCostingStore.Line(s.ProcessId, s.ProcessCode, s.ProcessName, s.Seq, null, 0m, [])).ToList();
        }

        var lineDtos = lines.Select(l => new CostingLineDto(l.ProcessId, l.Code, l.Name, l.Seq, l.Rate, l.Adjustment,
            sizes.Select(z => new CostingCellDto(z.Id, l.Seconds.GetValueOrDefault(z.Id), l.Tariff(z.Id))).ToList())).ToList();
        var totals = Totals(lines, sizes);

        CostingComparison? comparison = null;
        var previous = store.Versions.Where(o => o.FgId == v.FgId && o.Id != v.Id && o.Status == CostingStatus.Approved
                && (v.Status != CostingStatus.Approved || o.EffectiveDate < v.EffectiveDate))
            .MaxBy(o => o.EffectiveDate);
        if (previous is not null && v.Status is not (CostingStatus.Cancelled or CostingStatus.Discarded))
        {
            var cells = previous.Lines.SelectMany(l => previous.Sizes.Select(z =>
                new CostingBaseCell(l.ProcessId, z.Id, l.Seconds.GetValueOrDefault(z.Id), l.Tariff(z.Id)))).ToList();
            var old = cells.ToDictionary(c => (c.ProcessId, c.SizeId), c => c.Tariff);
            var changed = lines.Sum(l => sizes.Count(z => old.GetValueOrDefault((l.ProcessId, z.Id)) != l.Tariff(z.Id)));
            var baseTotals = Totals(previous.Lines, sizes);
            var differences = totals.Zip(baseTotals, (n, o) => n.Total - o.Total).Where(d => d is not null).Select(d => d!.Value).ToList();
            comparison = new CostingComparison(previous.Code, previous.Number, changed,
                differences.Count == 0 ? null : differences.Average(), cells, baseTotals);
        }

        var own = v.SubmittedBy == user.DisplayName();
        var display = store.Display(v);
        var openCode = store.Versions.FirstOrDefault(o => o.FgId == v.FgId && o.Id != v.Id && MockCostingStore.IsOpen(o.Status))?.Code;
        var actions = new List<CostingAction>();
        void Add(CostingAction action, string permission, bool when = true)
        {
            if (when && user.HasPermission(permission)) { actions.Add(action); }
        }

        var mayDecide = !own || user.IsAdmin();
        switch (v.Status)
        {
            case CostingStatus.Draft:
                Add(CostingAction.Edit, Permissions.Costing.Edit);
                Add(CostingAction.Submit, Permissions.Costing.Submit);
                Add(CostingAction.Discard, Permissions.Costing.Discard);
                break;
            case CostingStatus.PendingApproval:
                Add(CostingAction.Recall, Permissions.Costing.Submit, own);
                Add(CostingAction.Approve, Permissions.Costing.Approve, mayDecide);
                Add(CostingAction.Reject, Permissions.Costing.Reject, mayDecide);
                break;
            case CostingStatus.Rejected:
                Add(CostingAction.Revise, Permissions.Costing.Edit);
                break;
            case CostingStatus.Approved or CostingStatus.Cancelled or CostingStatus.Discarded:
                Add(CostingAction.CancelSchedule, Permissions.Costing.Approve, display == CostingDisplayStatus.Scheduled);
                Add(CostingAction.CreateNewVersion, Permissions.Costing.Create, openCode is null);
                break;
        }

        return new CostingDetailDto(v.Id, v.Code, v.FgId, v.FgCode, v.FgName, v.Number, v.Status, display, v.Origin, v.EffectiveDate, v.Notes,
            v.SubmittedBy, v.SubmittedAt, v.DecidedBy, v.DecidedAt, v.Reason, v.ChangeCode, sizes, lineDtos, totals, comparison, issues,
            actions, own, v.Status == CostingStatus.PendingApproval && v.EffectiveDate < MockCostingStore.Today, openCode, v.RowVersion, v.CancelledBy, v.CancelledAt);
    }

    public async Task<CostingDetailDto> CreateAsync(CreateCostingRequest request, CancellationToken ct = default)
    {
        var user = await UserAsync();
        var fg = await store.Fgs.GetAsync(request.FgId, ct);
        lock (store.Gate)
        {
            var (sizes, steps) = store.Structure(fg.Id);
            if (sizes.Count == 0 || steps.Count == 0)
            {
                throw MockCostingStore.Problem(409, "FG belum dapat dibuatkan costing.",
                    "Costing hanya untuk FG aktif yang memiliki Size Berlaku dan minimal 1 langkah Internal.", ProblemCodes.CostingFgNotEligible);
            }

            if (store.Open(fg.Id) is { } open)
            {
                throw MockCostingStore.Problem(409, "Versi terbuka sudah ada.", $"FG ini masih memiliki versi terbuka ({open.Code}).",
                    ProblemCodes.CostingOpenVersionExists);
            }

            var source = store.Versions.Where(v => v.FgId == fg.Id && v.Status == CostingStatus.Approved).MaxBy(v => v.EffectiveDate);
            var version = new MockCostingStore.Version
            {
                FgId = fg.Id, FgCode = fg.Code, FgName = fg.Name, Status = CostingStatus.Draft, Origin = CostingOrigin.Manual,
                Number = 1 + store.Versions.Where(v => v.FgId == fg.Id).Select(v => v.Number).DefaultIfEmpty().Max(),
                Sizes = sizes,
                Lines = steps.Select(s =>
                {
                    var from = source?.Lines.FirstOrDefault(l => l.ProcessId == s.ProcessId);
                    return new MockCostingStore.Line(s.ProcessId, s.ProcessCode, s.ProcessName, s.Seq,
                        from?.Rate ?? store.Processes.GetAsync(s.ProcessId).Result.DefaultRatePerSecond, from?.Adjustment ?? 0m,
                        from is null ? [] : new(from.Seconds));
                }).ToList(),
            };
            store.Versions.Add(version);
            return Detail(version, user);
        }
    }

    private async Task<CostingDetailDto> ActAsync(Guid id, uint rowVersion, CostingStatus required, Action<MockCostingStore.Version, ClaimsPrincipal> act)
    {
        var user = await UserAsync();
        lock (store.Gate)
        {
            var version = Find(id);
            if (version.RowVersion != rowVersion)
            {
                throw MockAccessStore.Problem(ProblemTypes.ConcurrencyConflict, 409, "Data sudah berubah.",
                    "Data diubah pengguna lain. Muat ulang lalu coba lagi.", null);
            }

            if (version.Status != required)
            {
                throw MockCostingStore.Problem(409, "Status tidak sesuai.", $"Aksi tidak dapat dilakukan pada costing berstatus {version.Status}.",
                    ProblemCodes.CostingStatusInvalid);
            }

            act(version, user);
            version.RowVersion++;
            return Detail(version, user);
        }
    }

    public Task<CostingDetailDto> SaveAsync(Guid id, SaveCostingRequest request, CancellationToken ct = default) =>
        ActAsync(id, request.RowVersion, CostingStatus.Draft, (v, _) =>
        {
            var (sizes, steps) = store.Structure(v.FgId);
            v.EffectiveDate = request.EffectiveDate;
            v.Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
            v.Sizes = sizes;
            v.Lines = steps.Select(s =>
            {
                var line = request.Lines.FirstOrDefault(l => l.ProcessId == s.ProcessId);
                return new MockCostingStore.Line(s.ProcessId, s.ProcessCode, s.ProcessName, s.Seq, line?.RatePerSecond, line?.AdjustmentPercent ?? 0m,
                    line?.Cells.ToDictionary(c => c.SizeId, c => c.StandardSeconds) ?? []);
            }).ToList();
        });

    public Task<CostingDetailDto> SubmitAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) =>
        ActAsync(id, request.RowVersion, CostingStatus.Draft, (v, user) =>
        {
            var missing = v.Lines.SelectMany(l => v.Sizes.Where(z => l.Tariff(z.Id) is null)
                .Select(z => new RuleViolation(ProblemCodes.CostingIncomplete, $"{l.Name} / {z.Code}", null, null, $"{l.Name} size {z.Code}: belum lengkap.")))
                .ToList();
            if (missing.Count > 0)
            {
                throw new ApiException(MockCostingStore.Problem(409, "Costing belum lengkap.", "Lengkapi semua sel lalu ajukan lagi.",
                    ProblemCodes.CostingIncomplete).Problem with { Violations = missing });
            }

            if (v.EffectiveDate is not { } date || date < MockCostingStore.Today
                || store.Versions.Any(o => o.FgId == v.FgId && o.Id != v.Id && o.Status == CostingStatus.Approved && o.EffectiveDate >= date))
            {
                throw MockCostingStore.Problem(409, "Tanggal Mulai Berlaku tidak sah.",
                    "Wajib diisi, tidak sebelum hari ini, dan setelah versi disetujui terbaru.", ProblemCodes.CostingEffectiveDateInvalid);
            }

            v.Status = CostingStatus.PendingApproval;
            v.SubmittedBy = user.DisplayName();
            v.SubmittedAt = DateTimeOffset.UtcNow;
            v.Reason = null;
        });

    public Task<CostingDetailDto> RecallAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) =>
        ActAsync(id, request.RowVersion, CostingStatus.PendingApproval, (v, user) =>
        {
            if (v.SubmittedBy != user.DisplayName())
            {
                throw MockCostingStore.Problem(403, "Akses ditolak.", "Hanya pengaju yang dapat menarik ajuan ini.", ProblemCodes.CostingNotSubmitter);
            }

            v.Status = CostingStatus.Draft;
            v.SubmittedBy = null;
            v.SubmittedAt = null;
        });

    private static void Decide(MockCostingStore.Version v, ClaimsPrincipal user, CostingStatus status, string? reason)
    {
        if (v.SubmittedBy == user.DisplayName() && !user.IsAdmin())
        {
            throw MockCostingStore.Problem(403, "Akses ditolak.", "Anda tidak dapat memutuskan costing yang Anda ajukan sendiri.",
                ProblemCodes.CostingSelfApproval);
        }

        v.Status = status;
        v.DecidedBy = user.DisplayName();
        v.DecidedAt = DateTimeOffset.UtcNow;
        v.Reason = reason;
    }

    public Task<CostingDetailDto> ApproveAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) =>
        ActAsync(id, request.RowVersion, CostingStatus.PendingApproval, (v, user) =>
        {
            Decide(v, user, CostingStatus.Approved, null);
            if (v.EffectiveDate < MockCostingStore.Today) { v.EffectiveDate = MockCostingStore.Today; }
        });

    public Task<CostingDetailDto> RejectAsync(Guid id, ReasonRequest request, CancellationToken ct = default) =>
        ActAsync(id, request.RowVersion, CostingStatus.PendingApproval, (v, user) => Decide(v, user, CostingStatus.Rejected, request.Reason));

    public Task<CostingDetailDto> ReviseAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) =>
        ActAsync(id, request.RowVersion, CostingStatus.Rejected, (v, _) => v.Status = CostingStatus.Draft);

    public Task<CostingDetailDto> DiscardAsync(Guid id, CostingActionRequest request, CancellationToken ct = default) =>
        ActAsync(id, request.RowVersion, CostingStatus.Draft, (v, _) => v.Status = CostingStatus.Discarded);

    public Task<CostingDetailDto> CancelScheduleAsync(Guid id, ReasonRequest request, CancellationToken ct = default) =>
        ActAsync(id, request.RowVersion, CostingStatus.Approved, (v, user) =>
        {
            if (v.EffectiveDate <= MockCostingStore.Today)
            {
                throw MockCostingStore.Problem(409, "Jadwal tidak dapat dibatalkan.", "Versi ini sudah berlaku.", ProblemCodes.CostingStatusInvalid);
            }

            v.Status = CostingStatus.Cancelled;
            v.CancelledBy = user.DisplayName();
            v.CancelledAt = DateTimeOffset.UtcNow;
            v.Reason = request.Reason;
        });

    public Task<FileContent> ExportAsync(CostingListQuery query, CancellationToken ct = default) =>
        Task.FromResult(new FileContent("costing.txt", "text/plain", "Ekspor tiruan"u8.ToArray()));
}

public sealed class MockCostingGlobalChangeApi(MockCostingStore store, AuthenticationStateProvider auth) : ICostingGlobalChangeApi
{
    private async Task<string> NameAsync() => (await auth.GetAuthenticationStateAsync()).User.DisplayName();

    private MockCostingStore.Change Find(Guid id) => store.Changes.FirstOrDefault(c => c.Id == id)
        ?? throw MockAccessStore.Problem(ProblemTypes.NotFound, 404, "Data tidak ditemukan.", "Perubahan massal tidak ditemukan.", null);

    private IEnumerable<MockCostingStore.Change> Search(string? q) => store.Changes
        .Where(c => string.IsNullOrWhiteSpace(q) || c.Code.Contains(q.Trim(), StringComparison.OrdinalIgnoreCase)
            || c.Criteria.Reason.Contains(q.Trim(), StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(c => c.CreatedAt);

    private static GlobalChangeDetailDto Dto(MockCostingStore.Change c) => new(c.Id, c.Code, c.Status, c.Criteria, c.CreatedBy, c.CreatedAt,
        c.AppliedBy, c.AppliedAt, c.Results, c.RowVersion);

    public Task<PagedResult<GlobalChangeListItem>> ListAsync(GlobalChangeListQuery query, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            var all = Search(query.Q).Where(c => query.Status is null || c.Status == query.Status)
                .Select(c => new GlobalChangeListItem(c.Id, c.Code, c.Status, c.Criteria.Percent, c.Criteria.EffectiveDate, c.Criteria.Reason,
                    c.Status == GlobalChangeStatus.Applied ? c.Results.Count(r => r.CostingId is not null) : null, c.CreatedBy, c.CreatedAt)).ToList();
            return Task.FromResult(new PagedResult<GlobalChangeListItem>(
                all.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList(), query.Page, query.PageSize, all.Count));
        }
    }

    public Task<IReadOnlyDictionary<GlobalChangeStatus, int>> GetCountsAsync(string? q = null, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            IReadOnlyDictionary<GlobalChangeStatus, int> counts = Enum.GetValues<GlobalChangeStatus>()
                .ToDictionary(s => s, s => Search(q).Count(c => c.Status == s));
            return Task.FromResult(counts);
        }
    }

    public async Task<GlobalChangeFilterOptions> GetFilterOptionsAsync(CancellationToken ct = default)
    {
        var customers = await store.Customers.LookupAsync(null, ct);
        var processes = (await store.Processes.LookupAsync(null, ct))
            .Where(p => store.Processes.GetAsync(p.Id).Result.Type == ProcessType.Internal).ToList();
        var kinds = (await store.Fgs.LookupAsync(null, ct)).Select(f => store.Fgs.GetAsync(f.Id).Result.Kind).OfType<string>().Distinct().Order().ToList();
        return new GlobalChangeFilterOptions(customers, kinds, processes);
    }

    public Task<GlobalChangeDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        lock (store.Gate) { return Task.FromResult(Dto(Find(id))); }
    }

    public Task<GlobalChangeDetailDto> GetByCodeAsync(string code, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            return Task.FromResult(Dto(Find(store.Changes.FirstOrDefault(c => c.Code.Equals(code, StringComparison.OrdinalIgnoreCase))?.Id ?? Guid.Empty)));
        }
    }

    public async Task<GlobalChangeDetailDto> CreateAsync(SaveGlobalChangeRequest request, CancellationToken ct = default)
    {
        var name = await NameAsync();
        lock (store.Gate)
        {
            var change = new MockCostingStore.Change
            {
                Code = $"CM-{MockCostingStore.Today:yyyyMM}-{store.Changes.Count + 1:0000}", Criteria = request.Criteria, CreatedBy = name,
            };
            store.Changes.Add(change);
            return Dto(change);
        }
    }

    private MockCostingStore.Change Draft(Guid id, uint rowVersion)
    {
        var change = Find(id);
        if (change.Status != GlobalChangeStatus.Draft || change.RowVersion != rowVersion)
        {
            throw MockCostingStore.Problem(409, "Data sudah berubah.", "Muat ulang halaman lalu coba lagi.", ProblemCodes.CostingStatusInvalid);
        }

        change.RowVersion++;
        return change;
    }

    public Task<GlobalChangeDetailDto> UpdateAsync(Guid id, SaveGlobalChangeRequest request, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            var change = Draft(id, request.RowVersion);
            change.Criteria = request.Criteria;
            return Task.FromResult(Dto(change));
        }
    }

    /// <summary>Rencana: FG dengan versi berlaku dan tanpa versi terbuka terdampak; selain itu dilewati.</summary>
    private List<(GlobalChangePreviewRow Row, MockCostingStore.Version? Source)> Plan(GlobalChangeCriteria criteria) =>
        store.Fgs.LookupAsync(null).Result.Select(f =>
        {
            var source = store.Current(f.Id);
            var skip = source is null ? "Belum punya versi costing yang disetujui."
                : store.Open(f.Id) is { } open ? $"Sudah ada versi terbuka ({open.Code})." : null;
            if (skip is not null)
            {
                return (new GlobalChangePreviewRow(f.Id, f.Code, f.Name, false, [], null, null, null, null, skip), source);
            }

            bool Selected(Guid processId) => criteria.ProcessIds.Count == 0 || criteria.ProcessIds.Contains(processId);
            var changed = source!.Lines.Select(l => Selected(l.ProcessId) && l.Rate is { } r
                ? l with { Rate = CostingMath.AdjustRate(r, criteria.Percent) } : l).ToList();
            var oldTotals = source.Sizes.Select(z => source.Lines.Sum(l => l.Tariff(z.Id) ?? 0)).ToList();
            var newTotals = source.Sizes.Select(z => changed.Sum(l => l.Tariff(z.Id) ?? 0)).ToList();
            var rates = source.Lines.Where(l => Selected(l.ProcessId) && l.Rate is not null)
                .Select(l => new GlobalChangeRateChange(l.Name, l.Rate!.Value, CostingMath.AdjustRate(l.Rate.Value, criteria.Percent))).ToList();
            return (new GlobalChangePreviewRow(f.Id, f.Code, f.Name, criteria.ExcludedFgIds.Contains(f.Id), rates,
                oldTotals.Min(), oldTotals.Max(), newTotals.Min(), newTotals.Max(), null), source);
        }).ToList();

    private static string Hash(GlobalChangeCriteria c, IEnumerable<(GlobalChangePreviewRow Row, MockCostingStore.Version? Source)> plan) =>
        $"{c.Percent}|{c.EffectiveDate:yyyy-MM-dd}|" + string.Join(',', plan.Where(p => p.Row.SkipReason is null && !p.Row.Excluded).Select(p => p.Source!.Code));

    public Task<GlobalChangePreview> PreviewAsync(Guid id, GlobalChangePreviewQuery query, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            var change = Find(id);
            var plan = Plan(change.Criteria);
            var rows = plan.Select(p => p.Row).Where(r => (r.SkipReason is not null) == query.Skipped)
                .Where(r => string.IsNullOrWhiteSpace(query.Q) || r.FgCode.Contains(query.Q, StringComparison.OrdinalIgnoreCase)
                    || r.FgName.Contains(query.Q, StringComparison.OrdinalIgnoreCase)).ToList();
            return Task.FromResult(new GlobalChangePreview(
                plan.Count(p => p.Row.SkipReason is null && !p.Row.Excluded), plan.Count(p => p.Row.Excluded),
                plan.Count(p => p.Row.SkipReason is not null), Hash(change.Criteria, plan),
                new PagedResult<GlobalChangePreviewRow>(rows.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToList(),
                    query.Page, query.PageSize, rows.Count)));
        }
    }

    public async Task<GlobalChangeDetailDto> ApplyAsync(Guid id, ApplyGlobalChangeRequest request, CancellationToken ct = default)
    {
        var name = await NameAsync();
        lock (store.Gate)
        {
            var change = Find(id);
            var plan = Plan(change.Criteria);
            if (Hash(change.Criteria, plan) != request.PreviewHash)
            {
                throw MockCostingStore.Problem(409, "Pratinjau usang.", "Data sudah berubah sejak pratinjau. Muat ulang pratinjau.",
                    ProblemCodes.CostingPreviewStale);
            }

            Draft(id, request.RowVersion);
            change.Results = plan.Select(p =>
            {
                var (row, source) = p;
                if (row.SkipReason is not null || row.Excluded)
                {
                    return new GlobalChangeResultItem(row.FgId, row.FgCode, row.FgName, null, null, null, row.SkipReason ?? "Dikecualikan pengguna.");
                }

                var version = new MockCostingStore.Version
                {
                    FgId = row.FgId, FgCode = row.FgCode, FgName = row.FgName, Status = CostingStatus.Draft, Origin = CostingOrigin.Mass,
                    Number = 1 + store.Versions.Where(v => v.FgId == row.FgId).Max(v => v.Number), ChangeCode = change.Code,
                    EffectiveDate = change.Criteria.EffectiveDate, Sizes = source!.Sizes,
                    Lines = source.Lines.Select(l => change.Criteria.ProcessIds.Count == 0 || change.Criteria.ProcessIds.Contains(l.ProcessId)
                        ? l with { Rate = l.Rate is { } r ? CostingMath.AdjustRate(r, change.Criteria.Percent) : null, Seconds = new(l.Seconds) }
                        : l with { Seconds = new(l.Seconds) }).ToList(),
                };
                store.Versions.Add(version);
                return new GlobalChangeResultItem(row.FgId, row.FgCode, row.FgName, version.Id, version.Code, CostingDisplayStatus.Draft, null);
            }).ToList();
            change.Status = GlobalChangeStatus.Applied;
            change.AppliedBy = name;
            change.AppliedAt = DateTimeOffset.UtcNow;
            return Dto(change);
        }
    }

    public Task<GlobalChangeDetailDto> CancelAsync(Guid id, CostingActionRequest request, CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            var change = Draft(id, request.RowVersion);
            change.Status = GlobalChangeStatus.Cancelled;
            return Task.FromResult(Dto(change));
        }
    }

    public Task<FileContent> ExportAsync(GlobalChangeListQuery query, CancellationToken ct = default) =>
        Task.FromResult(new FileContent("perubahan-massal.txt", "text/plain", "Ekspor tiruan"u8.ToArray()));
}

public sealed class MockCostingDashboardApi(MockCostingStore store, AuthenticationStateProvider auth) : ICostingDashboardApi
{
    private static CostingWidgetItem Item(MockCostingStore.Version v) => new(v.Id, v.Code, v.FgCode, v.Status, v.SubmittedAt ?? DateTimeOffset.UtcNow);

    public Task<CostingPendingWidget> GetPendingAsync(CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            var pending = store.Versions.Where(v => v.Status == CostingStatus.PendingApproval).OrderBy(v => v.SubmittedAt).ToList();
            return Task.FromResult(new CostingPendingWidget(pending.Count, pending.Take(5).Select(Item).ToList()));
        }
    }

    public Task<CostingSummaryWidget> GetSummaryAsync(CancellationToken ct = default)
    {
        lock (store.Gate)
        {
            int Count(CostingStatus s) => store.Versions.Count(v => v.Status == s);
            var without = store.Fgs.LookupAsync(null).Result.Count(f => store.Current(f.Id) is null);
            var recent = store.Versions.OrderByDescending(v => v.DecidedAt ?? v.SubmittedAt).Take(5)
                .Select(v => new CostingActivityItem(v.Id, v.Code, v.FgCode, v.Status, v.DecidedBy ?? v.SubmittedBy,
                    v.DecidedAt ?? v.SubmittedAt ?? DateTimeOffset.UtcNow)).ToList();
            return Task.FromResult(new CostingSummaryWidget(Count(CostingStatus.Draft), Count(CostingStatus.PendingApproval),
                Count(CostingStatus.Rejected), without, recent));
        }
    }

    public async Task<CostingMineWidget> GetMineAsync(CancellationToken ct = default)
    {
        var name = (await auth.GetAuthenticationStateAsync()).User.DisplayName();
        lock (store.Gate)
        {
            var mine = store.Versions.Where(v => v.SubmittedBy == name && MockCostingStore.IsOpen(v.Status)).ToList();
            return new CostingMineWidget(mine.Count(v => v.Status == CostingStatus.Draft), mine.Count(v => v.Status == CostingStatus.PendingApproval),
                mine.Count(v => v.Status == CostingStatus.Rejected), mine.Take(5).Select(Item).ToList());
        }
    }
}
