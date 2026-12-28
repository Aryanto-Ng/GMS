using ClosedXML.Excel;
using Gms.Shared.Common;

namespace Gms.Api.Common;

/// <summary>Ekspor tabel sederhana: judul kolom tebal, angka disimpan sebagai angka, tanggal sebagai tanggal (AC-CS-20).</summary>
public static class ExcelTable
{
    public const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public sealed record Sheet(string Name, IReadOnlyList<string> Headers, IEnumerable<object?[]> Rows);

    public static FileContent Build(string fileName, params Sheet[] sheets)
    {
        using var workbook = new XLWorkbook();
        foreach (var sheet in sheets)
        {
            var target = workbook.AddWorksheet(sheet.Name);
            for (var i = 0; i < sheet.Headers.Count; i++)
            {
                target.Cell(1, i + 1).Value = sheet.Headers[i];
            }

            var header = target.Range(1, 1, 1, sheet.Headers.Count);
            header.Style.Font.Bold = true;
            header.Style.Fill.BackgroundColor = XLColor.LightGray;

            var row = 2;
            foreach (var values in sheet.Rows)
            {
                for (var i = 0; i < values.Length; i++)
                {
                    Write(target.Cell(row, i + 1), values[i]);
                }

                row++;
            }

            target.SheetView.FreezeRows(1);
            target.Columns().AdjustToContents(1, Math.Min(row, 200));
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return new FileContent(fileName, ContentType, stream.ToArray());
    }

    private static void Write(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null:
                break;
            case decimal number:
                cell.Value = number;
                cell.Style.NumberFormat.Format = "#,##0.#####";
                break;
            case int number:
                cell.Value = number;
                break;
            case DateOnly date:
                cell.Value = date.ToDateTime(TimeOnly.MinValue);
                cell.Style.DateFormat.Format = "dd-mm-yyyy";
                break;
            case DateTime moment:
                cell.Value = moment;
                cell.Style.DateFormat.Format = "dd-mm-yyyy hh:mm";
                break;
            default:
                cell.Value = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture);
                break;
        }
    }
}
