using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>Army lists as PDF files, written and read again.</summary>
public class ListExportTests
{
    private static readonly string Data = Path.Combine(AppContext.BaseDirectory, "Data");
    private static readonly IReadOnlyList<Book> Books = Book.LoadAll(Path.Combine(Data, "Books"));

    public static TheoryData<string> Armies => [.. Directory.GetFiles(Path.Combine(Data, "Armies"), "*.xml").Select(p => Path.GetFileName(p))];

    [Theory, MemberData(nameof(Armies))]
    public void AnExportedListComesBackAsTheSameArmy(string file)
    {
        var army = XElement.Load(Path.Combine(Data, "Armies", file));
        var pdf = ListExport.ToPdf(army, Books);
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, pdf);
            var back = ListImport.FromPdf(path, Books);
            Assert.True(XNode.DeepEquals(army, back.Army));
            Assert.Equal(back.Units, back.Exact);
        }
        finally { File.Delete(path); }

        // The printed words alone, as another program sees them
        var lines = PdfText.Read(pdf);
        var read = ArmyFile.Read(army);
        var said = lines.Select(l => l.Text).ToList();
        Assert.Contains(read.Name, said);
        Assert.Contains(said, l => l.EndsWith($"{read.Points}pts"));
        foreach (var u in read.Units.Where(u => u.SpotterFor is null)) Assert.Contains(said, l => l.EndsWith($"{u.Quality} ({u.Points} pts)"));
        Assert.Equal(lines.Max(l => l.Page) + 1, said.Count(l => l.StartsWith("Page ") && l.Contains(" of ")));
        var words = ListImport.FromLines(lines, Books, "x");
        Assert.True(words.Units >= read.Units.Count(u => u.SpotterFor is null) - 1 && words.Exact >= words.Units * 0.8, $"{words.Exact} of {words.Units}\n{string.Join("\n", words.Notes)}");
    }

    [Fact]
    public void LettersOutsideTheUsualSetArePrinted()
    {
        var army = XElement.Parse("<Army name=\"Żółw (1) \\ test\"><Platoon type=\"Rifle\"><Unit name=\"Drużyna Büchse\" type=\"Infantry\" quality=\"Regular\" points=\"10\"><Model/></Unit></Platoon></Army>");
        var text = string.Join("\n", PdfText.Read(ListExport.ToPdf(army, Books)).Select(l => l.Text));
        Assert.Contains("(1) \\ test", text);
        Assert.Contains("Büchse", text);
    }

    [Fact]
    public void ADamagedArmyInsideAPdfIsNotUsed()
    {
        var pdf = ListExport.ToPdf(XElement.Load(Path.Combine(Data, "Armies", "US-Infantry.xml")), Books);
        var at = pdf.AsSpan().IndexOf("<Platoon"u8);
        pdf[at + 2] = (byte)'<';
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, pdf);
            // Then the printed words are read
            Assert.True(ListImport.FromPdf(path, Books).Units > 5);
        }
        finally { File.Delete(path); }
    }
}
