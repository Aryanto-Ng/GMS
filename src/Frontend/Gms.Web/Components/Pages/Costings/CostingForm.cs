using Gms.Shared.Common;
using Gms.Shared.Costings;

namespace Gms.Web.Components.Pages.Costings;

/// <summary>Isian grid costing sebagai teks id-ID. Tarif di sini hanya pratinjau (rumus bersama <see cref="CostingMath"/>).</summary>
public sealed class CostingForm
{
    public sealed class Row
    {
        public required Guid ProcessId { get; init; }
        public required string Name { get; init; }
        public string Rate { get; set; } = string.Empty;
        public string Adjustment { get; set; } = "0";
        public Dictionary<Guid, string> Seconds { get; } = [];
        public string Fill { get; set; } = string.Empty;

        /// <summary>Tarif tersimpan; dipakai versi migrasi yang tidak punya waktu dan rate.</summary>
        public Dictionary<Guid, decimal?> Stored { get; } = [];
    }

    public IReadOnlyList<SizeRef> Sizes { get; private init; } = [];
    public IReadOnlyList<Row> Rows { get; private init; } = [];

    public static CostingForm From(CostingDetailDto detail) => new()
    {
        Sizes = detail.Sizes,
        Rows = detail.Lines.Select(line =>
        {
            var row = new Row
            {
                ProcessId = line.ProcessId, Name = line.ProcessName, Rate = CostingInput.Format(line.RatePerSecond),
                Adjustment = CostingInput.Format(line.AdjustmentPercent),
            };
            foreach (var cell in line.Cells)
            {
                row.Seconds[cell.SizeId] = CostingInput.Format(cell.StandardSeconds);
                row.Stored[cell.SizeId] = cell.Tariff;
            }

            return row;
        }).ToList(),
    };

    public decimal? Tariff(Row row, Guid sizeId)
    {
        var rate = CostingInput.Rate(row.Rate).Value;
        var seconds = CostingInput.Seconds(row.Seconds.GetValueOrDefault(sizeId)).Value;
        if (rate is null && seconds is null && row.Rate.Length == 0 && string.IsNullOrEmpty(row.Seconds.GetValueOrDefault(sizeId)))
        {
            return row.Stored.GetValueOrDefault(sizeId);
        }

        return rate is { } r && seconds is { } s && CostingInput.Adjustment(row.Adjustment) is { Error: null } adj
            ? CostingMath.Tariff(r, s, adj.Value ?? 0m)
            : null;
    }

    public decimal? Total(Guid sizeId)
    {
        var values = Rows.Select(r => Tariff(r, sizeId)).ToList();
        return values.Count == 0 || values.Any(v => v is null) ? null : values.Sum(v => v!.Value);
    }

    public bool HasErrors => Rows.Any(r => CostingInput.Rate(r.Rate).Error is not null || CostingInput.Adjustment(r.Adjustment).Error is not null
        || r.Seconds.Values.Any(v => CostingInput.Seconds(v).Error is not null));

    public bool IsComplete => Rows.Count > 0 && Sizes.Count > 0 && Sizes.All(s => Total(s.Id) is not null);

    public IReadOnlyList<SaveCostingLine> ToLines() => Rows.Select(r => new SaveCostingLine(
        r.ProcessId, CostingInput.Rate(r.Rate).Value, CostingInput.Adjustment(r.Adjustment).Value ?? 0m,
        Sizes.Select(s => new SaveCostingCell(s.Id, CostingInput.Seconds(r.Seconds.GetValueOrDefault(s.Id)).Value)).ToList())).ToList();
}
