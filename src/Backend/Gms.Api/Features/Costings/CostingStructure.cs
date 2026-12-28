using Gms.Domain.Costings;
using Gms.Infrastructure.Persistence;
using Gms.Shared.Common;
using Gms.Shared.Costings;
using Gms.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace Gms.Api.Features.Costings;

public sealed record CostingStep(Guid ProcessId, string Code, string Name, int Seq, decimal? DefaultRate);

/// <summary>Susunan yang harus dicakup costing: langkah Internal (urut routing) × Size Berlaku saat ini.</summary>
public sealed record CostingStructure(IReadOnlyList<CostingStep> Steps, IReadOnlyList<SizeRef> Sizes)
{
    public static readonly CostingStructure Empty = new([], []);

    public static async Task<CostingStructure> LoadAsync(GmsDbContext db, Guid fgId, CancellationToken ct) =>
        (await LoadManyAsync(db, [fgId], ct)).GetValueOrDefault(fgId, Empty);

    public static async Task<Dictionary<Guid, CostingStructure>> LoadManyAsync(
        GmsDbContext db, IReadOnlyCollection<Guid> fgIds, CancellationToken ct)
    {
        var steps = await db.FgRoutingSteps.AsNoTracking().Where(s => fgIds.Contains(s.FgId))
            .Join(db.Processes.Where(p => p.Type == ProcessType.Internal), s => s.ProcessId, p => p.Id,
                (s, p) => new { s.FgId, s.Seq, p.Id, p.Code, p.Name, p.DefaultRatePerSecond })
            .ToListAsync(ct);
        var sizes = await db.FgSizes.AsNoTracking().Where(s => fgIds.Contains(s.FgId))
            .Join(db.Sizes, s => s.SizeId, z => z.Id, (s, z) => new { s.FgId, z.Id, z.Code, z.Name, z.SortOrder })
            .ToListAsync(ct);

        return fgIds.Distinct().ToDictionary(
            id => id,
            id => new CostingStructure(
                steps.Where(s => s.FgId == id).OrderBy(s => s.Seq)
                    .Select(s => new CostingStep(s.Id, s.Code, s.Name, s.Seq, s.DefaultRatePerSecond)).ToList(),
                sizes.Where(s => s.FgId == id).OrderBy(s => s.SortOrder).ThenBy(s => s.Code, StringComparer.Ordinal)
                    .Select(s => new SizeRef(s.Id, s.Code, s.Name, s.SortOrder)).ToList()));
    }

    /// <summary>Apakah himpunan sel tersimpan persis sama dengan susunan ini (AC-CS-09).</summary>
    public bool Matches(IEnumerable<CostingLine> lines)
    {
        var stored = lines.SelectMany(l => l.Cells.Select(c => (l.ProcessId, c.SizeId))).ToHashSet();
        var wanted = Steps.SelectMany(s => Sizes.Select(z => (s.ProcessId, z.Id))).ToHashSet();
        return stored.SetEquals(wanted);
    }
}

public static class CostingLines
{
    /// <summary>Tarif resmi satu sel; null bila belum lengkap atau hasilnya di luar rentang yang dapat disimpan.</summary>
    public static decimal? Tariff(decimal? rate, decimal? seconds, decimal adjustment)
    {
        if (rate is not { } r || seconds is not { } s)
        {
            return null;
        }

        var tariff = CostingMath.Tariff(r, s, adjustment);
        return tariff > 0 && tariff <= CostingLimits.MaxTariff ? tariff : null;
    }

    /// <summary>
    /// Menyusun baris untuk <paramref name="structure"/> dengan nilai dari <paramref name="source"/> (baris atau sel yang tidak ada
    /// di sumber menjadi kosong). Rate kosong diisi rate bawaan proses.
    /// </summary>
    public static List<CostingLine> Build(Guid costingId, CostingStructure structure, IEnumerable<CostingLine> source)
    {
        var byProcess = source.ToDictionary(l => l.ProcessId);
        return structure.Steps.Select(step =>
        {
            byProcess.TryGetValue(step.ProcessId, out var from);
            var rate = from?.RatePerSecond ?? step.DefaultRate;
            var adjustment = from?.AdjustmentPercent ?? 0m;
            var seconds = from?.Cells.ToDictionary(c => c.SizeId, c => c.StandardSeconds) ?? [];
            return new CostingLine
            {
                CostingId = costingId,
                ProcessId = step.ProcessId,
                Seq = step.Seq,
                RatePerSecond = rate,
                AdjustmentPercent = adjustment,
                Cells = structure.Sizes.Select(size =>
                {
                    var value = seconds.GetValueOrDefault(size.Id);
                    return new CostingCell
                    {
                        CostingId = costingId, ProcessId = step.ProcessId, SizeId = size.Id,
                        StandardSeconds = value, Tariff = Tariff(rate, value, adjustment),
                    };
                }).ToList(),
            };
        }).ToList();
    }

    /// <summary>Menyamakan baris tersimpan (terlacak) dengan <paramref name="desired"/> tanpa hapus-sisip pada kunci yang sama.</summary>
    public static void Replace(GmsDbContext db, Costing costing, IReadOnlyList<CostingLine> desired)
    {
        var current = costing.Lines.ToDictionary(l => l.ProcessId);
        foreach (var removed in costing.Lines.Where(l => desired.All(d => d.ProcessId != l.ProcessId)).ToList())
        {
            db.CostingCells.RemoveRange(removed.Cells);
            db.CostingLines.Remove(removed);
        }

        foreach (var line in desired)
        {
            if (!current.TryGetValue(line.ProcessId, out var existing))
            {
                db.CostingLines.Add(line);
                continue;
            }

            existing.Seq = line.Seq;
            existing.RatePerSecond = line.RatePerSecond;
            existing.AdjustmentPercent = line.AdjustmentPercent;

            var cells = existing.Cells.ToDictionary(c => c.SizeId);
            db.CostingCells.RemoveRange(existing.Cells.Where(c => line.Cells.All(d => d.SizeId != c.SizeId)).ToList());
            foreach (var cell in line.Cells)
            {
                if (cells.TryGetValue(cell.SizeId, out var stored))
                {
                    stored.StandardSeconds = cell.StandardSeconds;
                    stored.Tariff = cell.Tariff;
                }
                else
                {
                    db.CostingCells.Add(cell);
                }
            }
        }
    }
}
