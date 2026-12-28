using Gms.Domain.Common;
using Gms.Shared.Costings;

namespace Gms.Domain.Costings;

/// <summary>
/// Satu versi costing sebuah FG (FSD Costing 2.1). Tarif resmi FG pada suatu tanggal = sel versi Approved dengan
/// <see cref="EffectiveDate"/> terbaru yang tidak melewati tanggal itu (ADR-017). Tidak pernah dihapus.
/// </summary>
public sealed class Costing : VersionedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid FgId { get; set; }
    public int Version { get; set; }

    /// <summary><c>CST-{KodeFG}-v{n}</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public CostingStatus Status { get; set; } = CostingStatus.Draft;
    public CostingOrigin Origin { get; set; } = CostingOrigin.Manual;

    /// <summary>Wajib sejak diajukan.</summary>
    public DateOnly? EffectiveDate { get; set; }

    public string? Notes { get; set; }

    public Guid? SubmittedBy { get; set; }
    public DateTimeOffset? SubmittedAt { get; set; }

    /// <summary>Pemutus ajuan: approve atau reject. Tidak diubah oleh pembatalan jadwal (AC-CS-19).</summary>
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }

    public Guid? CancelledBy { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }

    /// <summary>Alasan tolak atau batal jadwal.</summary>
    public string? DecisionReason { get; set; }

    public Guid? GlobalChangeId { get; set; }

    public ICollection<CostingLine> Lines { get; set; } = [];
}

/// <summary>
/// Satu langkah internal pada satu versi. Sengaja TIDAK ber-FK ke routing FG agar riwayat tetap utuh
/// ketika routing berubah (FSD E2).
/// </summary>
public sealed class CostingLine
{
    public Guid CostingId { get; set; }
    public Guid ProcessId { get; set; }

    /// <summary>Urutan routing saat terakhir disimpan (untuk tampilan riwayat).</summary>
    public int Seq { get; set; }

    public decimal? RatePerSecond { get; set; }
    public decimal AdjustmentPercent { get; set; }

    public ICollection<CostingCell> Cells { get; set; } = [];
}

/// <summary>Waktu standar dan tarif hasil per size. Versi migrasi: tarif terisi tanpa waktu dan rate.</summary>
public sealed class CostingCell
{
    public Guid CostingId { get; set; }
    public Guid ProcessId { get; set; }
    public Guid SizeId { get; set; }
    public decimal? StandardSeconds { get; set; }
    public decimal? Tariff { get; set; }
}

/// <summary>Perubahan Biaya Massal (FSD 2.4): menaikkan atau menurunkan rate per detik, menghasilkan Costing Draft.</summary>
public sealed class CostingGlobalChange : VersionedEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary><c>CM-YYYYMM-NNNN</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public GlobalChangeStatus Status { get; set; } = GlobalChangeStatus.Draft;
    public decimal Percent { get; set; }
    public DateOnly EffectiveDate { get; set; }
    public string Reason { get; set; } = string.Empty;

    public Guid? CustomerId { get; set; }
    public string? FgKind { get; set; }

    /// <summary>Kosong = semua proses internal.</summary>
    public List<Guid> ProcessIds { get; set; } = [];

    public List<Guid> ExcludedFgIds { get; set; } = [];

    public Guid? AppliedBy { get; set; }
    public DateTimeOffset? AppliedAt { get; set; }
    public Guid? CancelledBy { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
}

/// <summary>Hasil per FG, ditulis saat Apply: draft yang dibuat atau alasan dilewati.</summary>
public sealed class CostingGlobalChangeItem
{
    public Guid GlobalChangeId { get; set; }
    public Guid FgId { get; set; }
    public Guid? SourceCostingId { get; set; }
    public Guid? ResultCostingId { get; set; }
    public string? SkipReason { get; set; }
}
