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
        var sb = new StringBuilder();
        sb.AppendLine(Escape(report.Title));
        sb.AppendLine(Escape(report.Subtitle));
        sb.AppendLine(string.Join(';', report.Table.Columns.Cast<DataColumn>().Select(c => Escape(c.ColumnName))));
        foreach (DataRow row in report.Table.Rows)
            sb.AppendLine(string.Join(';', row.ItemArray.Select(v => Escape(Convert.ToString(v) ?? ""))));
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    private static string Escape(string s) =>
        s.Contains(';') || s.Contains('"') || s.Contains('\n') || s.Contains('\r') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    public static void ToPdf(ReportResult report, string path)
    {
        const double margin = 40, rowH = 20;
        var doc = new PdfDocument { Info = { Title = report.Title } };
        var title = new XFont("Segoe UI", 16, XFontStyleEx.Bold);
        var sub = new XFont("Segoe UI", 9, XFontStyleEx.Regular);
        var head = new XFont("Segoe UI", 9, XFontStyleEx.Bold);
        var body = new XFont("Segoe UI", 9, XFontStyleEx.Regular);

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

        void Row(IEnumerable<string> cells, XFont font, XBrush back)
        {
            var colW = width / cols;
            g!.DrawRectangle(back, margin, y, width, rowH);
            var x = margin;
            foreach (var c in cells)
            {
                g.DrawString(Trim(c, font, colW - 8), font, XBrushes.Black, new XRect(x + 4, y + 4, colW - 8, rowH), XStringFormats.TopLeft);
                x += colW;
            }
            g.DrawLine(XPens.LightGray, margin, y + rowH, margin + width, y + rowH);
            y += rowH;
        }

        string Trim(string s, XFont f, double max)
        {
            if (g!.MeasureString(s, f).Width <= max) return s;
            while (s.Length > 1 && g.MeasureString(s + "…", f).Width > max) s = s[..^1];
            return s + "…";
        }

        NewPage();
        g!.DrawString(report.Title, title, XBrushes.Black, new XRect(margin, y, width, 24), XStringFormats.TopLeft);
        y += 28;
        g.DrawString(report.Subtitle, sub, XBrushes.Gray, new XRect(margin, y, width, 14), XStringFormats.TopLeft);
        y += 14;
        g.DrawString($"Сформировано: {DateTime.Now:dd.MM.yyyy HH:mm}, пользователь: {Session.User.FullName}", sub, XBrushes.Gray,
            new XRect(margin, y, width, 14), XStringFormats.TopLeft);
        y += 26;

        var headers = report.Table.Columns.Cast<DataColumn>().Select(c => c.ColumnName).ToList();
        Row(headers, head, new XSolidBrush(XColor.FromArgb(220, 230, 245)));
        foreach (DataRow row in report.Table.Rows)
        {
            if (y + rowH > page!.Height.Point - margin)
            {
                NewPage();
                Row(headers, head, new XSolidBrush(XColor.FromArgb(220, 230, 245)));
            }
            Row(row.ItemArray.Select(v => Convert.ToString(v) ?? ""), body, XBrushes.White);
        }
        g.Dispose();
        doc.Save(path);
    }
}
