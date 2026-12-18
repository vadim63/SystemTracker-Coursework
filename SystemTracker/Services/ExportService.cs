using System.Data;
using System.IO;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace SystemTracker.Services;

public static class ExportService
{
    public static void ToCsv(ReportResult report, string path)
    {
        WriteCsv(report, path, ';', true);
    }

    public static void WriteCsv(ReportResult report, string path, char separator, bool bom)
    {
        string Escape(string value)
        {
            var trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0]) && !decimal.TryParse(value, out _))
                value = "'" + value;
            return value.IndexOfAny(new[] { separator, '"', '\n', '\r' }) < 0
                ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        using var writer = new StreamWriter(path, false, new UTF8Encoding(bom));
        if (bom)
        {
            writer.WriteLine(Escape(report.Title));
            writer.WriteLine(Escape(report.Subtitle));
        }
        writer.WriteLine(string.Join(separator, report.Table.Columns.Cast<DataColumn>().Select(c => Escape(c.ColumnName))));
        foreach (DataRow row in report.Table.Rows)
            writer.WriteLine(string.Join(separator, row.ItemArray.Select(v => Escape(Convert.ToString(v) ?? ""))));
    }

    public static void ToPdf(ReportResult report, string path)
    {
        const double margin = 40, rowH = 20;
        using var doc = new PdfDocument { Info = { Title = report.Title } };
        var family = System.Windows.SystemFonts.MessageFontFamily.Source;
        var title = new XFont(family, 16, XFontStyleEx.Bold);
        var sub = new XFont(family, 9, XFontStyleEx.Regular);
        var head = new XFont(family, 9, XFontStyleEx.Bold);
        var body = new XFont(family, 9, XFontStyleEx.Regular);

        var cols = report.Table.Columns.Count;
        PdfPage? page = null;
        XGraphics? g = null;
        double y = 0, width = 0;

        void NewPage()
        {
            g?.Dispose();
            page = doc.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            page.Orientation = cols > 5 ? PdfSharp.PageOrientation.Landscape : PdfSharp.PageOrientation.Portrait;
            g = XGraphics.FromPdfPage(page);
            width = page.Width.Point - 2 * margin;
            y = margin;
        }

        var headers = report.Table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();
        var headerColor = new XSolidBrush(XColor.FromArgb(220, 230, 245));

        IEnumerable<string> Wrap(string value, XFont font, double max)
        {
            foreach (var line in value.Replace("\r", "").Split('\n'))
            {
                var part = "";
                foreach (var symbol in line.EnumerateRunes())
                {
                    if (part.Length > 0 && g!.MeasureString(part + symbol, font).Width > max)
                    {
                        yield return part;
                        part = "";
                    }
                    part += symbol;
                }
                yield return part;
            }
        }

        void Row(IEnumerable<string> cells, XFont font, XBrush back)
        {
            var colW = width / cols;
            var lines = cells.Select(c => Wrap(c, font, colW - 8).ToArray()).ToArray();
            var height = lines.Max(l => l.Length);
            for (var i = 0; i < height; i++)
            {
                if (y + rowH > page!.Height.Point - margin)
                {
                    NewPage();
                    if (font != head) Row(headers, head, headerColor);
                }
                g!.DrawRectangle(back, margin, y, width, rowH);
                for (var c = 0; c < cols; c++)
                    if (i < lines[c].Length)
                        g.DrawString(lines[c][i], font, XBrushes.Black,
                            new XRect(margin + c * colW + 4, y + 4, colW - 8, rowH), XStringFormats.TopLeft);
                y += rowH;
            }
            g!.DrawLine(XPens.LightGray, margin, y, margin + width, y);
        }

        NewPage();
        g!.DrawString(report.Title, title, XBrushes.Black, new XRect(margin, y, width, 24), XStringFormats.TopLeft);
        y += 28;
        g.DrawString(report.Subtitle, sub, XBrushes.Gray, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
        y += 14;
        g.DrawString($"Сформировано: {DateTime.Now:dd.MM.yyyy HH:mm}, пользователь: {Session.User.FullName}", sub, XBrushes.Gray,
            new XRect(margin, y, width, 14), XStringFormats.TopLeft);
        y += 26;

        Row(headers, head, headerColor);
        foreach (DataRow row in report.Table.Rows)
            Row(row.ItemArray.Select(v => Convert.ToString(v) ?? ""), body, XBrushes.White);
        g.Dispose();
        doc.Save(path);
    }
}
