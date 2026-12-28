using Gms.Shared.Master;
using Gms.Web.Infrastructure.Format;

namespace Gms.Web.Components.Pages.Master.FgParts;

/// <summary>Logika murni grid tarif (hanya baca): format sel dan daftar sel belum bertarif.</summary>
public static class TariffLogic
{
    public static string FormatCell(decimal? rate) => rate is { } r ? IdFormat.Amount(r) : string.Empty;

    /// <summary>Sel (langkah × size) tanpa tarif menurut urutan baris lalu kolom.</summary>
    public static IReadOnlyList<(RoutingStepDto Step, Gms.Shared.Common.SizeRef Size)> Missing(FgTariffGridDto grid) =>
        [.. from step in grid.InternalSteps
            from size in grid.Sizes
            where !grid.Cells.Any(c => c.ProcessId == step.ProcessId && c.SizeId == size.Id && c.Rate is not null)
            select (step, size)];
}
