using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Gms.Domain.Costings;
using Gms.Domain.Master;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Costings;
using Gms.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Costings;

/// <summary>Rencana per FG. <see cref="SkipReason"/> terisi = FG dilewati.</summary>
public sealed class GlobalChangePlanItem
{
    public required Fg Fg { get; init; }
    public bool Excluded { get; init; }
    public string? SkipReason { get; init; }
    public Costing? Source { get; init; }
    public CostingStructure Structure { get; init; } = CostingStructure.Empty;

    /// <summary>Baris sumber dengan rate baru pada proses terpilih.</summary>
    public List<CostingLine> NewSource { get; init; } = [];

    public List<GlobalChangeRateChange> Rates { get; init; } = [];
    public (decimal? Min, decimal? Max) OldTotal { get; init; }
    public (decimal? Min, decimal? Max) NewTotal { get; init; }
}

public sealed record GlobalChangePlan(IReadOnlyList<GlobalChangePlanItem> Items, string Hash)
{
    public IEnumerable<GlobalChangePlanItem> Affected => Items.Where(i => i.SkipReason is null && !i.Excluded);
}

/// <summary>Menghitung dampak Perubahan Biaya Massal (FSD Costing 4.3). Dipakai pratinjau dan Apply agar hasilnya identik.</summary>
public sealed class GlobalChangePlanner(GmsDbContext db)
{
    /// <summary>FG aktif sesuai filter yang memiliki minimal 1 langkah Internal di antara proses terpilih.</summary>
    public Task<List<Fg>> CandidatesAsync(CostingGlobalChange change, CancellationToken ct)
    {
        var processIds = change.ProcessIds;
        var allProcesses = processIds.Count == 0;
        var fgs = db.Fgs.AsNoTracking().Where(f => f.IsActive
            && db.FgRoutingSteps.Any(s => s.FgId == f.Id
                && db.Processes.Any(p => p.Id == s.ProcessId && p.Type == ProcessType.Internal)
                && (allProcesses || processIds.Contains(s.ProcessId))));
        if (change.CustomerId is { } customer)
        {
            fgs = fgs.Where(f => f.CustomerId == customer);
        }

        if (change.FgKind is { } kind)
        {
            fgs = fgs.Where(f => f.Kind == kind);
        }

        return fgs.OrderBy(f => f.Code).ToListAsync(ct);
    }

    public async Task<GlobalChangePlan> BuildAsync(CostingGlobalChange change, CancellationToken ct)
    {
        var fgs = await CandidatesAsync(change, ct);
        var ids = fgs.Select(f => f.Id).ToList();
        var structures = await CostingStructure.LoadManyAsync(db, ids, ct);
        var approved = await db.Costings.AsNoTracking()
            .Where(c => ids.Contains(c.FgId) && c.Status == CostingStatus.Approved)
            .Include(c => c.Lines).ThenInclude(l => l.Cells)
            .ToListAsync(ct);
        var latest = approved.GroupBy(c => c.FgId).ToDictionary(g => g.Key, g => g.MaxBy(c => c.EffectiveDate)!);
        var open = await db.Costings.AsNoTracking()
            .Where(c => ids.Contains(c.FgId) && CostingDrafts.OpenStatuses.Contains(c.Status))
            .ToDictionaryAsync(c => c.FgId, c => c.Code, ct);

        var excluded = change.ExcludedFgIds.ToHashSet();
        var items = fgs.Select(fg => Plan(change, fg, structures[fg.Id], latest.GetValueOrDefault(fg.Id), open.GetValueOrDefault(fg.Id),
            excluded.Contains(fg.Id))).ToList();
        return new GlobalChangePlan(items, Hash(change, items));
    }

    private static GlobalChangePlanItem Plan(
        CostingGlobalChange change, Fg fg, CostingStructure structure, Costing? source, string? openCode, bool excluded)
    {
        GlobalChangePlanItem Skip(string reason) => new()
        {
            Fg = fg, Excluded = excluded, SkipReason = reason, Source = source, Structure = structure,
        };

        if (source is null)
        {
            return Skip("Belum punya versi costing yang disetujui.");
        }

        if (source.Lines.All(l => l.Cells.All(c => c.StandardSeconds is null)))
        {
            return Skip("Versi terbaru tidak memiliki waktu standar (hasil migrasi).");
        }

        if (openCode is not null)
        {
            return Skip($"Sudah ada versi terbuka ({openCode}).");
        }

        if (source.EffectiveDate >= change.EffectiveDate)
        {
            return Skip("Sudah ada jadwal pada atau setelah tanggal yang dipilih.");
        }

        if (structure.Sizes.Count == 0)
        {
            return Skip("FG belum memiliki Size Berlaku.");
        }

        var rates = new List<GlobalChangeRateChange>();
        var newSource = new List<CostingLine>();
        var sourceLines = source.Lines.ToDictionary(l => l.ProcessId);
        foreach (var step in structure.Steps)
        {
            if (!sourceLines.TryGetValue(step.ProcessId, out var line))
            {
                continue;
            }

            var selected = change.ProcessIds.Count == 0 || change.ProcessIds.Contains(step.ProcessId);
            var rate = line.RatePerSecond;
            if (selected && rate is { } old)
            {
                var updated = CostingMath.AdjustRate(old, change.Percent);
                if (updated <= 0 || updated > CostingLimits.MaxRatePerSecond)
                {
                    return Skip($"Rate {step.Name} menjadi 0 atau terlalu besar setelah pembulatan.");
                }

                if (line.Cells.Any(c => c.StandardSeconds is not null
                        && CostingLines.Tariff(updated, c.StandardSeconds, line.AdjustmentPercent) is null))
                {
                    return Skip($"Tarif {step.Name} menjadi 0 atau terlalu besar setelah pembulatan.");
                }

                rates.Add(new GlobalChangeRateChange(step.Name, old, updated));
                rate = updated;
            }

            newSource.Add(new CostingLine
            {
                ProcessId = line.ProcessId, RatePerSecond = rate, AdjustmentPercent = line.AdjustmentPercent, Cells = line.Cells,
            });
        }

        if (rates.Count == 0)
        {
            return Skip("Versi terbaru tidak memuat proses terpilih.");
        }

        return new GlobalChangePlanItem
        {
            Fg = fg, Excluded = excluded, Source = source, Structure = structure, NewSource = newSource, Rates = rates,
            OldTotal = Range(structure, CostingLines.Build(Guid.Empty, structure, source.Lines)),
            NewTotal = Range(structure, CostingLines.Build(Guid.Empty, structure, newSource)),
        };
    }

    /// <summary>Total per pcs terkecil dan terbesar antar size (hanya size yang lengkap).</summary>
    private static (decimal? Min, decimal? Max) Range(CostingStructure structure, List<CostingLine> lines)
    {
        var totals = structure.Sizes
            .Select(size => lines.Select(l => l.Cells.First(c => c.SizeId == size.Id).Tariff).ToList())
            .Where(values => values.Count > 0 && values.All(v => v is not null))
            .Select(values => values.Sum(v => v!.Value))
            .ToList();
        return totals.Count == 0 ? (null, null) : (totals.Min(), totals.Max());
    }

    private static string Hash(CostingGlobalChange change, IEnumerable<GlobalChangePlanItem> items)
    {
        var inv = CultureInfo.InvariantCulture;
        var text = new StringBuilder()
            .Append(change.Percent.ToString("0.##", inv)).Append('|').Append(change.EffectiveDate.ToString("yyyy-MM-dd", inv));
        foreach (var item in items.Where(i => i.SkipReason is null && !i.Excluded).OrderBy(i => i.Fg.Id))
        {
            text.Append('\n').Append(item.Fg.Id).Append('|').Append(item.Source!.Id);
            foreach (var step in item.Structure.Steps)
            {
                var line = item.NewSource.FirstOrDefault(l => l.ProcessId == step.ProcessId);
                text.Append('|').Append(step.ProcessId).Append('=').Append(line?.RatePerSecond?.ToString("0.#####", inv));
            }

            text.Append('|').AppendJoin(',', item.Structure.Sizes.Select(s => s.Id));
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
