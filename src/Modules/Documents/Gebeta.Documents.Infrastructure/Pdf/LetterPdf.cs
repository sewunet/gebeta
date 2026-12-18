using System.Globalization;
using System.Reflection;
using Gebeta.Documents.Application;
using Gebeta.Documents.Domain;
using Gebeta.SharedKernel.Ethiopia;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using QRCoder;

namespace Gebeta.Documents.Infrastructure.Pdf;

/// <summary>
/// Draws the final letter on A4 (PDFsharp, MIT): company, number and date in both calendars, addressee, subject, text, signature with the stamp over its
/// edge, enclosures and copies. Every page has the number, the page count and the QR code that leads to the check page. The font is inside the PDF.
/// </summary>
public sealed class LetterPdf : ILetterPdf
{
    private const string Family = "Gebeta Letter";
    private const double Left = 62, Right = 62, Top = 50, Bottom = 92, Leading = 1.65;
    private static readonly XColor Ink = XColor.FromArgb(20, 24, 32), Grey = XColor.FromArgb(95, 105, 118);

    static LetterPdf() => GlobalFontSettings.FontResolver ??= new Fonts();

    public bool CanDraw(byte[] picture)
    {
        try
        {
            using var document = new PdfDocument();
            using var g = XGraphics.FromPdfPage(document.AddPage());
            using var image = Load(picture);
            g.DrawImage(image, 0, 0, 10, 10);
            using var result = new MemoryStream();
            document.Save(result, false);
            return true;
        }
#pragma warning disable CA1031 // whatever the library cannot read is a picture we cannot use
        catch (Exception)
#pragma warning restore CA1031
        {
            return false;
        }
    }

    public byte[] Draw(LetterSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        var l = sheet.Letter;
        var am = l.Language == LetterLanguage.Amharic;
        string T(string english, string amharic) => am ? amharic : english;
        using var document = new PdfDocument();
        document.Info.Title = l.Confidential ? l.Number! : $"{l.Number} {l.Subject}";
        document.Info.Author = sheet.Company;
        document.Info.Creator = "Gebeta ERP";
        document.Language = am ? "am-ET" : "en";
        using var pen = new Writer(document);

        pen.Line(sheet.Company, 15, bold: true, XStringAlignment.Center);
        if (sheet.Tin.Length > 0)
        {
            pen.Line($"{T("TIN", "የግብር ከፋይ መለያ ቁጥር")} {sheet.Tin}", 9, align: XStringAlignment.Center, color: Grey);
        }

        if (l.Kind == OutgoingKind.Memo)
        {
            pen.Space(6);
            pen.Line(T("INTERNAL MEMO", "የውስጥ ማስታወሻ"), 13, bold: true, XStringAlignment.Center);
        }

        pen.Space(14);
        pen.Line($"{T("Ref. No.", "ቁጥር")} {l.Number}", 10.5, bold: true, XStringAlignment.Far);
        pen.Line($"{T("Date", "ቀን")} {DateText(l.LetterDate!.Value, am)}", 10.5, align: XStringAlignment.Far);
        pen.Space(12);
        pen.Paragraph($"{T("To", "ለ")}፦ {sheet.To}".Replace("To፦", "To:", StringComparison.Ordinal), 11, bold: true);
        foreach (var line in (l.ToAddress ?? string.Empty).Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            pen.Paragraph(line, 11);
        }

        if (l.Kind == OutgoingKind.Memo && sheet.From.Length > 0)
        {
            pen.Paragraph(T($"From: {sheet.From}", $"ከ፦ {sheet.From}"), 11, bold: true);
        }

        pen.Space(12);
        pen.Paragraph(T($"Subject: {l.Subject}", $"ጉዳዩ፦ {l.Subject}"), 11.5, bold: true, align: XStringAlignment.Center);
        pen.Space(10);
        foreach (var paragraph in l.Body.Split("\n\n", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var line in paragraph.Split('\n', StringSplitOptions.TrimEntries))
            {
                pen.Paragraph(line, 11, justify: true);
            }

            pen.Space(7);
        }

        Sign(pen, sheet);
        if (l.Enclosures > 0)
        {
            pen.Space(8);
            pen.Line($"{T("Enclosures", "አባሪ")}: {l.Enclosures}", 9.5);
        }

        if (sheet.Copies.Count > 0)
        {
            pen.Space(8);
            pen.Line(T("Copies to:", "ግልባጭ፦"), 9.5, bold: true);
            foreach (var copy in sheet.Copies)
            {
                pen.Paragraph($"•  {copy}", 9.5, indent: 12);
            }
        }

        pen.Finish(l.Number!, sheet.CheckUrl, T("Check this letter:", "የደብዳቤውን ትክክለኛነት ያረጋግጡ፦"), (page, of) => T($"Page {page} of {of}", $"ገጽ {page} ከ {of}"));
        using var result = new MemoryStream();
        document.Save(result, false);
        return result.ToArray();
    }

    /// <summary>The signature above the signer's name, the stamp to its left and partly over it, as on paper.</summary>
    private static void Sign(Writer pen, LetterSheet sheet)
    {
        const double box = 220, signatureHeight = 62, stampSize = 108;
        pen.Space(10);
        pen.Need(signatureHeight + 60);
        var (x, y) = (pen.Width - Right - box, pen.Y);
        using (var signature = Load(sheet.Signature))
        {
            var scale = Math.Min((box - 20) / signature.PointWidth, signatureHeight / signature.PointHeight);
            var (w, h) = (signature.PointWidth * scale, signature.PointHeight * scale);
            pen.Graphics.DrawImage(signature, x + ((box - w) / 2), y + signatureHeight - h, w, h);
        }

        if (sheet.Stamp is not null)
        {
            using var stamp = Load(sheet.Stamp);
            var scale = stampSize / Math.Max(stamp.PointWidth, stamp.PointHeight);
            var (w, h) = (stamp.PointWidth * scale, stamp.PointHeight * scale);
            pen.Graphics.DrawImage(stamp, x - (w / 2) + 18, y + 45 - (h / 2) + 10, w, h);
        }

        pen.Y = y + signatureHeight + 4;
        pen.Graphics.DrawLine(new XPen(Ink, 0.6), x, pen.Y, x + box, pen.Y);
        pen.Y += 3;
        pen.Centered(sheet.Letter.SignerName, 11, true, x, box);
        if (sheet.Letter.SignerTitle is { } title)
        {
            pen.Centered(title, 10, false, x, box);
        }

        pen.Y = Math.Max(pen.Y, sheet.Stamp is null ? 0 : y + 45 + 10 + (stampSize / 2));
    }

    private static string DateText(DateOnly date, bool amharic) =>
        $"{EthiopianDate.FromGregorian(date).ToLongString(amharic)} ({date.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})";

    private static XImage Load(byte[] picture) => XImage.FromStream(new MemoryStream(picture, 0, picture.Length, false, true));

    /// <summary>Writes down the page and goes on to the next when it is full.</summary>
    private sealed class Writer : IDisposable
    {
        private readonly PdfDocument _document;

        public Writer(PdfDocument document)
        {
            _document = document;
            Graphics = null!;
            NewPage();
        }

        public XGraphics Graphics { get; private set; }
        public double Y { get; set; }
        public double Width { get; private set; }
        private double Height { get; set; }

        public void Dispose() => Graphics.Dispose();

        public void Space(double points) => Y += points;

        public void Need(double points)
        {
            if (Y + points > Height - Bottom)
            {
                NewPage();
            }
        }

        public void Line(string text, double size, bool bold = false, XStringAlignment align = XStringAlignment.Near, XColor? color = null) => Paragraph(text, size, bold, align, color: color);

        public void Centered(string text, double size, bool bold, double x, double width)
        {
            var font = FontOf(size, bold);
            foreach (var words in Wrap(text, font, width))
            {
                Graphics.DrawString(string.Join(' ', words), font, new XSolidBrush(Ink), new XRect(x, Y, width, size * 1.4), XStringFormats.TopCenter);
                Y += size * 1.45;
            }
        }

        public void Paragraph(string text, double size, bool bold = false, XStringAlignment align = XStringAlignment.Near, bool justify = false, double indent = 0, XColor? color = null)
        {
            var (font, brush, height, width) = (FontOf(size, bold), new XSolidBrush(color ?? Ink), size * Leading, Width - Left - Right - indent);
            var lines = Wrap(text, font, width);
            for (var i = 0; i < lines.Count; i++)
            {
                Need(height);
                var line = string.Join(' ', lines[i]);
                var free = width - Graphics.MeasureString(line, font).Width;
                if (justify && i < lines.Count - 1 && lines[i].Count > 1 && free > 0 && free < width * 0.3)
                {
                    var (x, gap) = (Left + indent, Graphics.MeasureString(" ", font).Width + (free / (lines[i].Count - 1)));
                    foreach (var word in lines[i])
                    {
                        Graphics.DrawString(word, font, brush, x, Y + size);
                        x += Graphics.MeasureString(word, font).Width + gap;
                    }
                }
                else
                {
                    var x = Left + indent + (align == XStringAlignment.Center ? free / 2 : align == XStringAlignment.Far ? free : 0);
                    Graphics.DrawString(line, font, brush, x, Y + size);
                }

                Y += height;
            }
        }

        /// <summary>The foot of every page, once their number is known.</summary>
        public void Finish(string number, string? url, string check, Func<int, int, string> pageOf)
        {
            Graphics.Dispose();
            var modules = url is null ? null : Code(url);
            for (var i = 0; i < _document.PageCount; i++)
            {
                using var g = XGraphics.FromPdfPage(_document.Pages[i]);
                var y = Height - Bottom + 22;
                var (small, grey) = (FontOf(8, false), new XSolidBrush(Grey));
                g.DrawLine(new XPen(Grey, 0.4), Left, y - 6, Width - Right, y - 6);
                var x = Left;
                if (modules is not null)
                {
                    const double side = 52;
                    var cell = side / modules.Count;
                    for (var row = 0; row < modules.Count; row++)
                    {
                        for (var column = 0; column < modules.Count; column++)
                        {
                            if (modules[row][column])
                            {
                                g.DrawRectangle(XBrushes.Black, x + (column * cell), y + (row * cell), cell + 0.05, cell + 0.05);
                            }
                        }
                    }

                    x += side + 10;
                    g.DrawString(check, small, grey, x, y + 14);
                    g.DrawString(url!, small, grey, x, y + 27);
                }

                var page = $"{number}   {pageOf(i + 1, _document.PageCount)}";
                g.DrawString(page, small, grey, Width - Right - g.MeasureString(page, small).Width, y + 44);
            }

            Graphics = XGraphics.FromPdfPage(_document.Pages[^1]);
        }

        private void NewPage()
        {
            Graphics?.Dispose();
            var page = _document.AddPage();
            page.Size = PdfSharp.PageSize.A4;
            (Width, Height, Y) = (page.Width.Point, page.Height.Point, Top);
            Graphics = XGraphics.FromPdfPage(page);
        }

        private List<List<string>> Wrap(string text, XFont font, double width)
        {
            var lines = new List<List<string>> { new() };
            var used = 0d;
            var space = Graphics.MeasureString("a a", font).Width - Graphics.MeasureString("aa", font).Width;
            foreach (var whole in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                foreach (var word in Fit(whole, font, width))
                {
                    var length = Graphics.MeasureString(word, font).Width;
                    if (lines[^1].Count > 0 && used + space + length > width)
                    {
                        lines.Add([]);
                        used = 0;
                    }

                    used += (lines[^1].Count > 0 ? space : 0) + length;
                    lines[^1].Add(word);
                }
            }

            return lines;
        }

        /// <summary>A word longer than the line, such as a web address, in pieces that fit.</summary>
        private IEnumerable<string> Fit(string word, XFont font, double width)
        {
            while (word.Length > 1 && Graphics.MeasureString(word, font).Width > width)
            {
                var n = word.Length - 1;
                while (n > 1 && Graphics.MeasureString(word[..n], font).Width > width)
                {
                    n--;
                }

                yield return word[..n];
                word = word[n..];
            }

            yield return word;
        }

        private static XFont FontOf(double size, bool bold) => new(Family, size, bold ? XFontStyleEx.Bold : XFontStyleEx.Regular);

        private static List<System.Collections.BitArray> Code(string url)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
            return [.. data.ModuleMatrix.Skip(4).SkipLast(4).Select(row => new System.Collections.BitArray(row.Cast<bool>().Skip(4).SkipLast(4).ToArray()))]; // the quiet zone is the paper around it
        }
    }

    private sealed class Fonts : IFontResolver
    {
        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(isBold ? "NotoSerifEthiopic-Bold" : "NotoSerifEthiopic-Regular");

        public byte[]? GetFont(string faceName)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(faceName) ?? throw new InvalidOperationException($"The font {faceName} is not in the program.");
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }
}
