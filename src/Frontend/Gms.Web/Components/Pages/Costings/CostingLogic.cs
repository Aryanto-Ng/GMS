using System.Globalization;
using Gms.Shared.Costings;
using Gms.Web.Infrastructure.Format;

namespace Gms.Web.Components.Pages.Costings;

/// <summary>Isian angka costing (format id-ID) dan teks perbandingan. Nilai resmi tetap dihitung server.</summary>
public static class CostingInput
{
    /// <summary>Nilai untuk kotak isian: koma desimal, tanpa pemisah ribuan.</summary>
    public static string Format(decimal? value) =>
        value is { } v ? v.ToString("0.#####", CultureInfo.InvariantCulture).Replace('.', ',') : string.Empty;

    /// <summary>Kosong = null tanpa galat (Draft boleh belum lengkap).</summary>
    public static (decimal? Value, string? Error) Parse(string? text, int decimals, decimal max, bool allowZero = false)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        if (!IdNumber.TryParseDecimal(text, out var value, out var error))
        {
            return (null, error);
        }

        if (value < 0 || (value == 0 && !allowZero))
        {
            return (null, allowZero ? "Tidak boleh negatif" : "Harus lebih dari 0");
        }

        if (decimal.Round(value, decimals) != value)
        {
            return (null, $"Maksimal {decimals} desimal");
        }

        return value > max ? (null, "Angka terlalu besar") : (value, null);
    }

    public static (decimal? Value, string? Error) Seconds(string? text) =>
        Parse(text, CostingLimits.SecondsDecimals, CostingLimits.MaxStandardSeconds);

    public static (decimal? Value, string? Error) Rate(string? text) => Parse(text, CostingLimits.RateDecimals, CostingLimits.MaxRatePerSecond);

    public static (decimal? Value, string? Error) Adjustment(string? text) =>
        Parse(text, CostingLimits.PercentDecimals, CostingLimits.MaxAdjustmentPercent, allowZero: true);

    public static string Money(decimal? value) => value is { } v ? IdFormat.Rate(v) : "—";

    /// <summary>"▲ +50 (+8,3%)"; null bila tidak ada perubahan atau salah satu nilai kosong.</summary>
    public static (string Visible, string Spoken)? Delta(decimal? before, decimal? after)
    {
        if (before is not { } o || after is not { } n || o == n)
        {
            return null;
        }

        var up = n > o;
        var sign = up ? "+" : "−";
        var diff = IdFormat.Amount(Math.Abs(n - o));
        var percent = o == 0 ? null : IdFormat.Number(Math.Abs((n - o) / o * 100m), 1);
        return ($"{(up ? "▲" : "▼")} {sign}{diff}{(percent is null ? string.Empty : $" ({sign}{percent}%)")}",
            $"{(up ? "naik" : "turun")} {diff} rupiah{(percent is null ? string.Empty : $", {percent} persen")}");
    }
}
