using Gms.Api.Security;
using Gms.Domain.Costings;
using Gms.Domain.Master;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Costings;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Costings;

/// <summary>
/// Pembuat versi Draft (dipakai buat manual, salin dari FG lain, dan perubahan massal). Pemanggil WAJIB sudah membuka
/// transaksi, mengunci baris FG, dan memastikan tidak ada versi terbuka.
/// </summary>
public sealed class CostingDrafts(GmsDbContext db, ICurrentUser user, TimeProvider time)
{
    public static readonly CostingStatus[] OpenStatuses = [CostingStatus.Draft, CostingStatus.PendingApproval, CostingStatus.Rejected];

    public Task<string?> OpenCodeAsync(Guid fgId, CancellationToken ct) =>
        db.Costings.AsNoTracking().Where(c => c.FgId == fgId && OpenStatuses.Contains(c.Status))
            .Select(c => c.Code).FirstOrDefaultAsync(ct);

    /// <summary>Versi Approved terbaru, termasuk yang Terjadwal (AC-CS-02), beserta baris dan sel.</summary>
    public Task<Costing?> LatestApprovedAsync(Guid fgId, CancellationToken ct) =>
        EffectiveTariffs.Approved(db, fgId).OrderByDescending(c => c.EffectiveDate)
            .Include(c => c.Lines).ThenInclude(l => l.Cells).FirstOrDefaultAsync(ct);

    public async Task<Costing> AddAsync(
        Fg fg, CostingStructure structure, IEnumerable<CostingLine> source, CostingOrigin origin, CancellationToken ct)
    {
        var version = 1 + (await db.Costings.Where(c => c.FgId == fg.Id).MaxAsync(c => (int?)c.Version, ct) ?? 0);
        var costing = new Costing
        {
            FgId = fg.Id,
            Version = version,
            Code = $"CST-{fg.Code}-v{version.ToString(System.Globalization.CultureInfo.InvariantCulture)}",
            Origin = origin,
            CreatedAt = time.GetUtcNow(),
            CreatedBy = user.Id,
        };
        costing.Lines = CostingLines.Build(costing.Id, structure, source);
        db.Costings.Add(costing);
        return costing;
    }
}
