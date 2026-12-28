using Gms.Shared.Common;

namespace Gms.Shared.Costings;

/// <summary>Status tersimpan sebuah versi costing (FSD Costing 2.3).</summary>
public enum CostingStatus
{
    Draft,
    PendingApproval,
    Rejected,
    Approved,
    Cancelled,
    Discarded,
}

/// <summary>
/// Status yang ditampilkan. <c>Approved</c> dipecah menurut tanggal (dihitung server saat dibaca, tidak disimpan):
/// Scheduled = tanggal berlaku di depan; Active = versi berlaku hari ini; Superseded = sudah diganti.
/// </summary>
public enum CostingDisplayStatus
{
    Draft,
    PendingApproval,
    Scheduled,
    Active,
    Superseded,
    Rejected,
    Cancelled,
    Discarded,
}

public enum CostingOrigin
{
    Manual,
    Mass,
    Migration,
}

/// <summary>Aksi yang boleh dilakukan pemanggil saat ini. UI tidak menebak dari permission atau nama role.</summary>
public enum CostingAction
{
    Edit,
    Submit,
    Recall,
    Approve,
    Reject,
    Revise,
    Discard,
    CancelSchedule,
    CreateNewVersion,
}

public enum CostingStructureIssueKind
{
    StepAdded,
    StepRemoved,
    SizeAdded,
    SizeRemoved,
}

public enum GlobalChangeStatus
{
    Draft,
    Applied,
    Cancelled,
}

/// <summary>Batas angka costing (FSD 2.2). Dipakai validasi klien dan server.</summary>
public static class CostingLimits
{
    public const int SecondsDecimals = 2;
    public const int RateDecimals = 5;
    public const int PercentDecimals = 2;

    public const decimal MaxStandardSeconds = 999_999.99m;
    public const decimal MaxRatePerSecond = 9_999_999.99999m;
    public const decimal MaxAdjustmentPercent = 1_000m;
    public const decimal MaxTariff = 9_999_999_999_999.99999m;

    public const int NotesMaxLength = 1000;
    public const int ReasonMaxLength = 500;
}

/// <summary>
/// Satu-satunya rumus tarif. Klien memakainya untuk pratinjau saat mengetik; server memakainya untuk nilai resmi.
/// </summary>
public static class CostingMath
{
    /// <summary>Tarif = rate × detik × (1 + adj/100), 5 desimal, setengah ke atas menjauhi nol.</summary>
    public static decimal Tariff(decimal ratePerSecond, decimal standardSeconds, decimal adjustmentPercent) =>
        Math.Round(ratePerSecond * standardSeconds * (1m + adjustmentPercent / 100m), CostingLimits.RateDecimals, MidpointRounding.AwayFromZero);

    /// <summary>Rate baru pada Perubahan Biaya Massal.</summary>
    public static decimal AdjustRate(decimal ratePerSecond, decimal percent) =>
        Math.Round(ratePerSecond * (1m + percent / 100m), CostingLimits.RateDecimals, MidpointRounding.AwayFromZero);
}

// ---------------------------------------------------------------- Daftar dan riwayat

public sealed record CostingListQuery : PageQuery
{
    public CostingDisplayStatus? Status { get; init; }

    public Guid? CustomerId { get; init; }
}

public sealed record CostingListItem(
    Guid Id,
    string Code,
    Guid FgId,
    string FgCode,
    string FgName,
    int Version,
    CostingDisplayStatus Status,
    CostingOrigin Origin,
    DateOnly? EffectiveDate,
    string? SubmittedByName,
    DateTimeOffset? SubmittedAt);

/// <summary>Angka chip filter (mengikuti <c>q</c> dan <c>customerId</c>). <see cref="WithoutTariff"/> dihitung per FG.</summary>
public sealed record CostingCounts(IReadOnlyDictionary<CostingDisplayStatus, int> ByStatus, int WithoutTariff);

/// <summary>FG aktif tanpa versi yang berlaku hari ini (chip "Tanpa tarif berlaku").</summary>
public sealed record FgWithoutTariffItem(Guid FgId, string FgCode, string FgName, Guid? OpenCostingId, string? OpenCostingCode, DateOnly? ScheduledDate);

/// <summary>Pilihan FG pada dialog "Buat Costing": FG aktif dengan Size Berlaku dan minimal 1 langkah Internal.</summary>
public sealed record CostingFgOption(Guid FgId, string FgCode, string FgName, string? OpenCostingCode, int? SourceVersion);

public sealed record CostingHistoryItem(
    Guid Id,
    string Code,
    int Version,
    CostingDisplayStatus Status,
    CostingOrigin Origin,
    DateOnly? EffectiveDate,
    string? SubmittedByName,
    DateTimeOffset? SubmittedAt,
    string? DecidedByName,
    DateTimeOffset? DecidedAt,
    string? DecisionReason,
    string? CancelledByName = null,
    DateTimeOffset? CancelledAt = null);

// ---------------------------------------------------------------- Detail dan approval

/// <summary><see cref="Tariff"/> null selama rate atau waktu belum lengkap. Versi migrasi: waktu null, tarif terisi.</summary>
public sealed record CostingCellDto(Guid SizeId, decimal? StandardSeconds, decimal? Tariff);

public sealed record CostingLineDto(
    Guid ProcessId,
    string ProcessCode,
    string ProcessName,
    int Seq,
    decimal? RatePerSecond,
    decimal AdjustmentPercent,
    IReadOnlyList<CostingCellDto> Cells);

/// <summary><see cref="Total"/> null bila ada sel yang belum bertarif pada size itu.</summary>
public sealed record CostingSizeTotal(Guid SizeId, decimal? Total);

public sealed record CostingBaseCell(Guid ProcessId, Guid SizeId, decimal? StandardSeconds, decimal? Tariff);

/// <summary>Versi Approved terbaru sebagai pembanding (AC-CS-08). Selisih dan persen dihitung klien dari pasangan lama/baru.</summary>
public sealed record CostingComparison(
    string BaseCode,
    int BaseVersion,
    int ChangedCells,
    decimal? AverageChangePerPcs,
    IReadOnlyList<CostingBaseCell> Cells,
    IReadOnlyList<CostingSizeTotal> Totals);

public sealed record CostingStructureIssue(CostingStructureIssueKind Kind, string Subject);

/// <summary>
/// Detail satu versi. Untuk Draft/Rejected, <see cref="Sizes"/> dan <see cref="Lines"/> sudah disesuaikan dengan routing dan
/// Size Berlaku FG saat ini (AC-CS-06; GET tidak menulis apa pun) dan selisihnya ada pada <see cref="StructureIssues"/>.
/// Untuk status lain isinya apa adanya seperti tersimpan.
/// </summary>
public sealed record CostingDetailDto(
    Guid Id,
    string Code,
    Guid FgId,
    string FgCode,
    string FgName,
    int Version,
    CostingStatus Status,
    CostingDisplayStatus DisplayStatus,
    CostingOrigin Origin,
    DateOnly? EffectiveDate,
    string? Notes,
    string? SubmittedByName,
    DateTimeOffset? SubmittedAt,
    string? DecidedByName,
    DateTimeOffset? DecidedAt,
    string? DecisionReason,
    string? GlobalChangeCode,
    IReadOnlyList<SizeRef> Sizes,
    IReadOnlyList<CostingLineDto> Lines,
    IReadOnlyList<CostingSizeTotal> Totals,
    CostingComparison? Comparison,
    IReadOnlyList<CostingStructureIssue> StructureIssues,
    IReadOnlyList<CostingAction> AllowedActions,
    bool IsOwnSubmission,
    bool EffectiveDatePassed,
    string? OpenVersionCode,
    uint RowVersion,
    string? CancelledByName = null,
    DateTimeOffset? CancelledAt = null);

public sealed record CreateCostingRequest(Guid FgId);

public sealed record SaveCostingCell(Guid SizeId, decimal? StandardSeconds);

public sealed record SaveCostingLine(Guid ProcessId, decimal? RatePerSecond, decimal AdjustmentPercent, IReadOnlyList<SaveCostingCell> Cells);

/// <summary>Draft boleh tidak lengkap. Tarif tidak dikirim: dihitung server.</summary>
public sealed record SaveCostingRequest(DateOnly? EffectiveDate, string? Notes, IReadOnlyList<SaveCostingLine> Lines, uint RowVersion);

public sealed record CostingActionRequest(uint RowVersion);

/// <summary>Klien bertipe Costing (ADR-014: <c>HttpCostingApi</c> dan <c>MockCostingApi</c>).</summary>
public interface ICostingApi
{
    Task<PagedResult<CostingListItem>> ListAsync(CostingListQuery query, CancellationToken ct = default);
    Task<CostingCounts> GetCountsAsync(string? q = null, Guid? customerId = null, CancellationToken ct = default);
    Task<PagedResult<FgWithoutTariffItem>> ListWithoutTariffAsync(CostingListQuery query, CancellationToken ct = default);
    Task<IReadOnlyList<CostingFgOption>> GetFgOptionsAsync(string? q = null, CancellationToken ct = default);
    Task<IReadOnlyList<CostingHistoryItem>> GetHistoryAsync(Guid fgId, CancellationToken ct = default);
    Task<CostingDetailDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<CostingDetailDto> GetByCodeAsync(string code, CancellationToken ct = default);
    Task<CostingDetailDto> CreateAsync(CreateCostingRequest request, CancellationToken ct = default);
    Task<CostingDetailDto> SaveAsync(Guid id, SaveCostingRequest request, CancellationToken ct = default);
    Task<CostingDetailDto> SubmitAsync(Guid id, CostingActionRequest request, CancellationToken ct = default);
    Task<CostingDetailDto> RecallAsync(Guid id, CostingActionRequest request, CancellationToken ct = default);
    Task<CostingDetailDto> ApproveAsync(Guid id, CostingActionRequest request, CancellationToken ct = default);
    Task<CostingDetailDto> RejectAsync(Guid id, ReasonRequest request, CancellationToken ct = default);
    Task<CostingDetailDto> ReviseAsync(Guid id, CostingActionRequest request, CancellationToken ct = default);
    Task<CostingDetailDto> DiscardAsync(Guid id, CostingActionRequest request, CancellationToken ct = default);
    Task<CostingDetailDto> CancelScheduleAsync(Guid id, ReasonRequest request, CancellationToken ct = default);
    Task<FileContent> ExportAsync(CostingListQuery query, CancellationToken ct = default);
}

// ---------------------------------------------------------------- Perubahan Biaya Massal

public sealed record GlobalChangeListQuery : PageQuery
{
    public GlobalChangeStatus? Status { get; init; }
}

public sealed record GlobalChangeListItem(
    Guid Id,
    string Code,
    GlobalChangeStatus Status,
    decimal Percent,
    DateOnly EffectiveDate,
    string Reason,
    int? DraftCount,
    string CreatedByName,
    DateTimeOffset CreatedAt);

/// <summary><see cref="ProcessIds"/> kosong = semua proses internal.</summary>
public sealed record GlobalChangeCriteria(
    decimal Percent,
    DateOnly EffectiveDate,
    string Reason,
    Guid? CustomerId,
    string? FgKind,
    IReadOnlyList<Guid> ProcessIds,
    IReadOnlyList<Guid> ExcludedFgIds);

public sealed record SaveGlobalChangeRequest(GlobalChangeCriteria Criteria, uint RowVersion = 0);

/// <summary>Hasil per FG setelah Apply. <see cref="SkipReason"/> terisi bila FG dilewati.</summary>
public sealed record GlobalChangeResultItem(
    Guid FgId,
    string FgCode,
    string FgName,
    Guid? CostingId,
    string? CostingCode,
    CostingDisplayStatus? CostingStatus,
    string? SkipReason);

public sealed record GlobalChangeDetailDto(
    Guid Id,
    string Code,
    GlobalChangeStatus Status,
    GlobalChangeCriteria Criteria,
    string CreatedByName,
    DateTimeOffset CreatedAt,
    string? AppliedByName,
    DateTimeOffset? AppliedAt,
    IReadOnlyList<GlobalChangeResultItem> Results,
    uint RowVersion);

public sealed record GlobalChangePreviewQuery : PageQuery
{
    /// <summary><c>true</c> = daftar yang dilewati.</summary>
    public bool Skipped { get; init; }
}

public sealed record GlobalChangeRateChange(string ProcessName, decimal OldRate, decimal NewRate);

public sealed record GlobalChangePreviewRow(
    Guid FgId,
    string FgCode,
    string FgName,
    bool Excluded,
    IReadOnlyList<GlobalChangeRateChange> Rates,
    decimal? OldTotalMin,
    decimal? OldTotalMax,
    decimal? NewTotalMin,
    decimal? NewTotalMax,
    string? SkipReason);

/// <summary>
/// <see cref="PreviewHash"/> merangkum himpunan terdampak beserta versi sumbernya. Apply wajib mengirimnya kembali;
/// bila data berubah, server menolak (409 <c>costing.preview-stale</c>).
/// </summary>
public sealed record GlobalChangePreview(
    int AffectedCount,
    int ExcludedCount,
    int SkippedCount,
    string PreviewHash,
    PagedResult<GlobalChangePreviewRow> Rows);

public sealed record ApplyGlobalChangeRequest(string PreviewHash, uint RowVersion);

/// <summary>Sumber dropdown kriteria, agar layar ini tidak membutuhkan izin Master Data.</summary>
public sealed record GlobalChangeFilterOptions(IReadOnlyList<LookupItem> Customers, IReadOnlyList<string> FgKinds, IReadOnlyList<LookupItem> Processes);

public interface ICostingGlobalChangeApi
{
    Task<PagedResult<GlobalChangeListItem>> ListAsync(GlobalChangeListQuery query, CancellationToken ct = default);
    Task<IReadOnlyDictionary<GlobalChangeStatus, int>> GetCountsAsync(string? q = null, CancellationToken ct = default);
    Task<GlobalChangeFilterOptions> GetFilterOptionsAsync(CancellationToken ct = default);
    Task<GlobalChangeDetailDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<GlobalChangeDetailDto> GetByCodeAsync(string code, CancellationToken ct = default);
    Task<GlobalChangeDetailDto> CreateAsync(SaveGlobalChangeRequest request, CancellationToken ct = default);
    Task<GlobalChangeDetailDto> UpdateAsync(Guid id, SaveGlobalChangeRequest request, CancellationToken ct = default);
    Task<GlobalChangePreview> PreviewAsync(Guid id, GlobalChangePreviewQuery query, CancellationToken ct = default);
    Task<GlobalChangeDetailDto> ApplyAsync(Guid id, ApplyGlobalChangeRequest request, CancellationToken ct = default);
    Task<GlobalChangeDetailDto> CancelAsync(Guid id, CostingActionRequest request, CancellationToken ct = default);
    Task<FileContent> ExportAsync(GlobalChangeListQuery query, CancellationToken ct = default);
}

// ---------------------------------------------------------------- Beranda W-14 s.d. W-16

public sealed record CostingWidgetItem(Guid Id, string Code, string FgCode, CostingStatus Status, DateTimeOffset At);

public sealed record CostingActivityItem(Guid Id, string Code, string FgCode, CostingStatus Status, string? ActorName, DateTimeOffset At);

public sealed record CostingPendingWidget(int Count, IReadOnlyList<CostingWidgetItem> Oldest);

public sealed record CostingSummaryWidget(int Draft, int PendingApproval, int Rejected, int FgWithoutTariff, IReadOnlyList<CostingActivityItem> Recent);

public sealed record CostingMineWidget(int Draft, int PendingApproval, int Rejected, IReadOnlyList<CostingWidgetItem> Items);

/// <summary>Terpisah dari <c>IDashboardApi</c>; dimuat independen seperti widget lain.</summary>
public interface ICostingDashboardApi
{
    Task<CostingPendingWidget> GetPendingAsync(CancellationToken ct = default);
    Task<CostingSummaryWidget> GetSummaryAsync(CancellationToken ct = default);
    Task<CostingMineWidget> GetMineAsync(CancellationToken ct = default);
}
