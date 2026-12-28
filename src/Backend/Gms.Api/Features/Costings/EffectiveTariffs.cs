using Gms.Domain.Costings;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Costings;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Costings;

/// <summary>Kepala versi costing yang berlaku/terjadwal.</summary>
public sealed record CostingVersionRef(Guid Id, string Code, DateOnly EffectiveDate);

/// <summary>
/// SATU-SATUNYA sumber penentuan tarif FG (ADR-017): versi efektif pada tanggal D = versi Approved dengan tanggal berlaku
/// terbesar yang tidak melewati D. Dipakai kesiapan FG, grid tarif, pratinjau rilis, dan snapshot WO.
/// </summary>
public static class EffectiveTariffs
{
    public static IQueryable<Costing> Approved(GmsDbContext db, Guid fgId) =>
        db.Costings.AsNoTracking().Where(c => c.FgId == fgId && c.Status == CostingStatus.Approved);

    public static Task<CostingVersionRef?> CurrentAsync(GmsDbContext db, Guid fgId, DateOnly today, CancellationToken ct) =>
        Approved(db, fgId).Where(c => c.EffectiveDate <= today)
            .OrderByDescending(c => c.EffectiveDate)
            .Select(c => new CostingVersionRef(c.Id, c.Code, c.EffectiveDate!.Value))
            .FirstOrDefaultAsync(ct);

    /// <summary>Versi Terjadwal terdekat.</summary>
    public static Task<CostingVersionRef?> ScheduledAsync(GmsDbContext db, Guid fgId, DateOnly today, CancellationToken ct) =>
        Approved(db, fgId).Where(c => c.EffectiveDate > today)
            .OrderBy(c => c.EffectiveDate)
            .Select(c => new CostingVersionRef(c.Id, c.Code, c.EffectiveDate!.Value))
            .FirstOrDefaultAsync(ct);

    /// <summary>Tarif terisi pada satu versi. Pemanggil wajib mengirisnya dengan routing internal dan Size Berlaku saat ini.</summary>
    public static async Task<Dictionary<(Guid ProcessId, Guid SizeId), decimal>> TariffsAsync(
        GmsDbContext db, Guid? costingId, CancellationToken ct)
    {
        if (costingId is not { } id)
        {
            return [];
        }

        var cells = await db.CostingCells.AsNoTracking()
            .Where(c => c.CostingId == id && c.Tariff != null)
            .Select(c => new { c.ProcessId, c.SizeId, c.Tariff })
            .ToListAsync(ct);
        return cells.ToDictionary(c => (c.ProcessId, c.SizeId), c => c.Tariff!.Value);
    }
}
