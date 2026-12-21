using Gebeta.Documents.Application;
using Gebeta.Documents.Domain;
using Gebeta.Documents.Infrastructure.Pdf;
using PdfSharp.Pdf.IO;

namespace Gebeta.Documents.Tests;

public class LetterPdfTests
{
    /// <summary>A real 8-bit PNG with transparency: a filled shape on nothing.</summary>
    private static byte[] Png(int width, int height, (byte R, byte G, byte B) ink, Func<double, double, bool> inside)
    {
        using var raw = new MemoryStream();
        for (var y = 0; y < height; y++)
        {
            raw.WriteByte(0);
            for (var x = 0; x < width; x++)
            {
                raw.Write(inside((x * 2.0 / width) - 1, (y * 2.0 / height) - 1) ? [ink.R, ink.G, ink.B, 220] : [255, 255, 255, 0]);
            }
        }

        using var packed = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, true))
        {
            z.Write(raw.ToArray());
        }

        static byte[] Big(uint n) => [(byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n];
        static byte[] Chunk(string type, byte[] data)
        {
            byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
            var crc = 0xFFFFFFFFu;
            foreach (var b in body)
            {
                crc ^= b;
                for (var k = 0; k < 8; k++)
                {
                    crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
                }
            }

            return [.. Big((uint)data.Length), .. body, .. Big(~crc)];
        }

        return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", [.. Big((uint)width), .. Big((uint)height), 8, 6, 0, 0, 0]), .. Chunk("IDAT", packed.ToArray()), .. Chunk("IEND", [])];
    }

    private static byte[] Signature => Png(400, 140, (20, 40, 140), (x, y) => Math.Abs(y - (0.7 * Math.Sin(x * 9) * (1 - Math.Abs(x)))) < 0.07);

    private static byte[] Stamp => Png(400, 400, (90, 40, 150), (x, y) => Math.Sqrt((x * x) + (y * y)) is (> 0.9 and < 0.98) or (> 0.6 and < 0.64) || (Math.Abs(y) < 0.08 && Math.Abs(x) < 0.45));

    private static LetterSheet Sheet(string body, LetterLanguage language = LetterLanguage.Amharic, OutgoingKind kind = OutgoingKind.Letter)
    {
        var (at, me) = (new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero), new Actor(Guid.NewGuid(), "አልማዝ ተስፋዬ", [], true));
        var am = language == LetterLanguage.Amharic;
        var letter = OutgoingLetter.Write(Guid.NewGuid(), new OutgoingDetails(kind, language, null, am ? "ለገቢዎች ሚኒስቴር" : "Ministry of Revenues", "አዲስ አበባ", [new Recipient(Guid.NewGuid(), "Finance", null, null)], [], null,
            am ? "የ2018 ዓ.ም. የኦዲት ሪፖርት ስለመላክ" : "Audited statements of 2018", body, LetterUrgency.Normal, false, 2, [], new Person(me.UserId, me.Name), am ? "ዋና ሥራ አስኪያጅ" : "General Manager"), null, me, at).Value;
        letter.Submit(me, at);
        letter.Approve(null, me, at, Guid.NewGuid());
        letter.AssignNumber("OUT/0001/2019", "Abc_defghijklmnopqrst-", new DateOnly(2026, 12, 18), me, at);
        return new LetterSheet("Abay Food Complex PLC", "0040000001", letter, letter.ToName ?? "ፋይናንስ", "የሕግ አገልግሎት", ["የኦዲት አገልግሎት ኮርፖሬሽን", "Addis Ababa Revenues Bureau"], Signature, Stamp,
            "https://erp.example.et/v/Abc_defghijklmnopqrst-");
    }

    private const string Short = "በቀን 30/03/2019 በቁጥር MOR/LTO/4471/19 በጻፋችሁልን ደብዳቤ የ2018 ዓ.ም. የሒሳብ መግለጫዎቻችን በኦዲተር ተረጋግጠው እንዲላኩ መጠየቃችሁ ይታወሳል።\n\nበዚሁ መሠረት የተጠየቁትን መግለጫዎች ከዚህ ደብዳቤ ጋር አያይዘን የላክን መሆኑን እንገልጻለን።\n\nከሠላምታ ጋር";

    [Fact]
    public void Draws_a_short_letter_on_one_page_and_a_long_one_on_as_many_as_it_needs()
    {
        var pdf = new LetterPdf();
        var one = pdf.Draw(Sheet(Short));
        var many = pdf.Draw(Sheet(string.Join("\n\n", Enumerable.Repeat(Short, 12)) + "\n\n" + new string('x', 400), LetterLanguage.English, OutgoingKind.Memo));
        if (Environment.GetEnvironmentVariable("GEBETA_PDF_OUT") is { Length: > 0 } folder) // to look at them
        {
            File.WriteAllBytes(Path.Combine(folder, "one.pdf"), one);
            File.WriteAllBytes(Path.Combine(folder, "many.pdf"), many);
        }

        using var first = PdfReader.Open(new MemoryStream(one), PdfDocumentOpenMode.Import);
        using var second = PdfReader.Open(new MemoryStream(many), PdfDocumentOpenMode.Import);
        Assert.Equal((1, "OUT/0001/2019 የ2018 ዓ.ም. የኦዲት ሪፖርት ስለመላክ"), (first.PageCount, first.Info.Title));
        Assert.InRange(second.PageCount, 3, 8);
        Assert.InRange(one.Length, 10_000, 400_000); // the letters it uses are inside, not the whole font
    }

    [Fact]
    public void Knows_a_picture_it_cannot_draw()
    {
        var pdf = new LetterPdf();
        Assert.True(pdf.CanDraw(Signature));
        Assert.False(pdf.CanDraw([.. Signature.Take(40)]));
        Assert.False(pdf.CanDraw("not a picture"u8.ToArray()));
    }
}
