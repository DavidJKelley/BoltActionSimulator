using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using BoltAction.Core;

namespace BoltAction.Tests;

/// <summary>Lists printed as PDF by other army builders. The PDFs are made here, in the layouts that such programs use.</summary>
public class ListImportTests
{
    private static readonly IReadOnlyList<Book> Books = Book.LoadAll(Path.Combine(AppContext.BaseDirectory, "Data", "Books"));

    public static TheoryData<string> Nations => [.. Books.Select(b => b.Nation)];

    /// <summary>One line: text at a place from the left; "|" starts the next piece at 440.</summary>
    private static byte[] Pdf(bool packed, params string[][] pages)
    {
        var latin = Encoding.Latin1;
        byte[] Zip(byte[] b) { var m = new MemoryStream(); using (var z = new ZLibStream(m, CompressionLevel.Fastest, true)) z.Write(b); return m.ToArray(); }
        var file = new MemoryStream();
        void Put(string s) => file.Write(latin.GetBytes(s));
        void Stream(int id, string dict, byte[] body) { body = Zip(body); Put($"{id} 0 obj\n<<{dict} /Filter /FlateDecode /Length {body.Length}>>\nstream\n"); file.Write(body); Put("\nendstream\nendobj\n"); }
        var objects = new List<(int Id, string Text)>
        {
            (1, "<</Type /Catalog /Pages 2 0 R>>"), (2, $"<</Type /Pages /Count {pages.Length} /MediaBox [0 0 595 842] /Resources <</Font <</F1 3 0 R>>>> /Kids [{string.Join(" ", pages.Select((_, i) => $"{10 + 2 * i} 0 R"))}]>>"),
            // Every letter is half as wide as it is high
            (3, $"<</Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding /FirstChar 32 /Widths [{string.Join(" ", Enumerable.Repeat(500, 224))}]>>")
        };
        for (var i = 0; i < pages.Length; i++) objects.Add((10 + 2 * i, $"<</Type /Page /Parent 2 0 R /Contents {11 + 2 * i} 0 R>>"));
        Put("%PDF-1.5\n");
        if (packed)
        {
            var texts = string.Join(" ", objects.Select(o => o.Text));
            var at = 0;
            var index = string.Join(" ", objects.Select(o => { var s = $"{o.Id} {at}"; at += o.Text.Length + 1; return s; })) + " ";
            Stream(5, $"/Type /ObjStm /N {objects.Count} /First {index.Length}", latin.GetBytes(index + texts));
        }
        else foreach (var (id, text) in objects) Put($"{id} 0 obj\n{text}\nendobj\n");
        for (var i = 0; i < pages.Length; i++)
        {
            var s = new StringBuilder("BT /F1 10 Tf 14 TL 1 0 0 1 40 800 Tm\n");
            foreach (var line in pages[i])
            {
                var x = 0;
                foreach (var piece in line.Split('|')) { s.Append($"{x} 0 Td ({piece.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)")}) Tj\n{-x} 0 Td\n"); x += 400; }
                s.Append("T*\n");
            }
            Stream(11 + 2 * i, "", latin.GetBytes(s + "ET"));
        }
        Put("trailer\n<</Root 1 0 R>>\n%%EOF");
        return file.ToArray();
    }

    private static ImportedList Import(params string[][] pages) => ListImport.FromLines(PdfText.Read(Pdf(true, pages)), Books, "my list");

    [Theory, InlineData(false), InlineData(true)]
    public void TextIsReadInOrder(bool packed)
    {
        var lines = PdfText.Read(Pdf(packed, ["Fallschirmjäger (Late War)|Veteran (166 pts)", "second"], ["next page"]));
        Assert.Equal(["Fallschirmjäger (Late War)  Veteran (166 pts)", "second", "next page"], lines.Select(l => l.Text));
        Assert.Equal([0, 0, 1], lines.Select(l => l.Page));
    }

    [Fact]
    public void FontsWithTheirOwnNumbersAreRead()
    {
        var map = "1 begincodespacerange <0000> <FFFF> endcodespacerange 1 beginbfchar <0003> <FB02> endbfchar 1 beginbfrange <0010> <0012> <0041> endbfrange";
        var page = "BT /F 10 Tf 1 0 0 -1 50 100 Tm <0010> Tj 5 0 Td <00110003> Tj ET";
        var pdf = "%PDF-1.4\n1 0 obj <</Type/Catalog/Pages 2 0 R>> endobj 2 0 obj <</Type/Pages/Kids[3 0 R]/MediaBox[0 0 600 800]>> endobj " +
            "3 0 obj <</Type/Page/Resources<</Font<</F 4 0 R>>>>/Contents 7 0 R>> endobj 4 0 obj <</Type/Font/Subtype/Type0/Encoding/Identity-H/DescendantFonts[5 0 R]/ToUnicode 6 0 R>> endobj " +
            $"5 0 obj <</Type/Font/Subtype/CIDFontType2/DW 500/W[16[500 500]]>> endobj 6 0 obj <</Length {map.Length}>> stream\n{map}\nendstream endobj 7 0 obj <</Length {page.Length}>> stream\n{page}\nendstream endobj";
        Assert.Equal("ABfl", Assert.Single(PdfText.Read(Encoding.ASCII.GetBytes(pdf))).Text);
    }

    [Fact]
    public void OtherFilesAreRefused()
    {
        Assert.Throws<InvalidDataException>(() => PdfText.Read("hello"u8.ToArray()));
        var good = Pdf(true, ["Platoon Commander|Regular (30 pts)"]);
        // Damaged files give an error that can be shown, or some of the text; nothing else
        var random = new Random(1);
        for (var i = 0; i < 400; i++)
        {
            var bad = (byte[])good.Clone();
            for (var k = 0; k < 12; k++) bad[random.Next(9, bad.Length)] = (byte)random.Next(256);
            try { ListImport.FromLines(PdfText.Read(i % 2 == 0 ? bad : bad[..random.Next(20, bad.Length)]), Books, "x"); }
            catch (InvalidDataException) { }
        }
        Assert.Throws<InvalidDataException>(() => Import(["Dear Sir or Madam,", "your bill is 120 pts"]));
    }

    [Fact]
    public void AListLikeWarlordsBecomesAnArmy()
    {
        var list = Import(
            ["Desert Test", "Germany", "4 Order Dice|435pts", "Army Special Rules", "(Armies of Germany)"],
            ["Platoon #1", "Rifle Platoon (220 pts)", "Required",
             "Platoon Commander (Leutnant, Oberleutnant)|Inexperienced (21 pts)", "Composition: 1 Officer", "Weapon|Type", "1 x Rifle|S",
             "Fallschirmjäger Squad (Late War)|Veteran (166 pts)", "Composition: 1 NCO + 6 Soldiers",
             "Options:Additional men x 2,NCO: Submachine gun (SMG),Squad: Submachine gun (SMG) x 5,", "Squad: German light machine gun (LMG),Squad: Panzerfaust,Add anti-tank grenades",
             "Special Rules: Assault, Stubborn"],
            ["Platoon #2", "Armoured Platoon (215 pts)", "Hetzer|Regular (215 pts)", "Damage Value: Medium tank (9+)", "Options:Command Vehicle", "Special Rules: Weak Sides"]);
        Assert.Equal((3, 3), (list.Units, list.Exact));
        Assert.Equal(["Rifle", "Armoured"], list.Army.Elements("Platoon").Select(p => (string)p.Attribute("type")!));
        Assert.Contains(list.Notes, n => n.Contains("435 points and the army 402"));
        Assert.Contains(list.Notes, n => n.Contains("4 order dice"));
        Assert.Empty(Book.Check(Books, list.Army));
        var army = ArmyFile.Read(list.Army);
        Assert.Equal(402, army.Points);
        var squad = army.Units[1];
        Assert.Equal((7, Quality.Veteran), (squad.Figures.Count, squad.Quality));
        Assert.True(army.Units[2].Has(Rules.CommandVehicle));
    }

    [Fact]
    public void AnotherLayoutWithPointsBelowTheNameIsUnderstoodToo()
    {
        var list = Import(["v3 Armies of Germany – Rifle Platoon (All)".Replace('–', '-'), "Total Points: 74", "Order Dice: 2",
            "Platoon Commander", "30pts Reg", "Composition: 1 Officer", "Spähtruppen Squad", "44pts Reg", "Infiltrators"]);
        Assert.Equal((2, 2), (list.Units, list.Exact));
        Assert.Equal("germany", (string?)list.Army.Attribute("book"));
    }

    [Fact]
    public void AListLikeEasyArmysBecomesAnArmy()
    {
        var list = Import(["Order Dice: 5|Total Points: 625", "PLATOON #1", "*v3 Armies of Germany - Armoured Platoon (All)", "COMMAND VEHICLE",
            "StuG III Ausf. F, G, H or StuG IV (Armies of Germany (v3) page 65)|Regular 225", "Vehicle|Type", "1|StuG III", "with Schürzen armour skirts|Schürzen",
            "CMD VEHICLE OPTIONS", "Command Vehicle rule (v3) (Version 3 Rulebook page 188)|10", "Command Vehicle special rule",
            "VEHICLE", "RSO with Pak 40 (Armies of Germany (v3) page 69)|Regular 125", "1|RSO/PaK 40", "RSO with Pak 40 (Armies of Germany (v3) page 69)|Regular 125",
            "PLATOON #2", "*v3 Armies of Germany - Rifle Platoon (All)", "Platoon Commander (Armies of Germany (v3) page 30)|Regular 30", "INFANTRY",
            "Spähtruppen Squad (Armies of Germany (v3) page 40)|Regular 40", "Infiltrators (Armies of Germany (v3) page 40)|4",
            "Unit Special Rules", "HE (2\")", "(v3 page 97) Regular rules follow 12"]);
        Assert.Equal((5, 5), (list.Units, list.Exact));
        var units = list.Army.Descendants("Unit").ToList();
        Assert.Equal([235, 125, 125, 30, 44], units.Select(u => (int)u.Attribute("points")!));
        Assert.Equal("RSO with Pak 40 #2", (string?)units[2].Attribute("name"));
        Assert.Contains("schurzen", (string?)units[0].Attribute("options"));
    }

    [Fact]
    public void WhatLiesOutsideThePageIsNotRead()
    {
        var page = "BT /F 10 Tf 1 0 0 1 50 900 Tm (above) Tj ET q 0 100 600 600 re W n BT /F 10 Tf 1 0 0 1 50 500 Tm (shown) Tj 0 -450 Td (cut) Tj ET Q BT /F 10 Tf 1 0 0 1 50 50 Tm (foot) Tj ET";
        var pdf = "%PDF-1.4\n1 0 obj <</Type/Catalog/Pages 2 0 R>> endobj 2 0 obj <</Type/Pages/Kids[3 0 R]/MediaBox[0 0 600 800]>> endobj " +
            $"3 0 obj <</Type/Page/Resources<</Font<</F 4 0 R>>>>/Contents 7 0 R>> endobj 4 0 obj <</Type/Font/Subtype/Type1/BaseFont/Helvetica>> endobj 7 0 obj <</Length {page.Length}>> stream\n{page}\nendstream endobj";
        Assert.Equal(["shown", "foot"], PdfText.Read(Encoding.ASCII.GetBytes(pdf)).Select(l => l.Text));
    }

    [Fact]
    public void PagesThatArePicturesAreRecognised()
    {
        var page = "q 500 0 0 700 50 50 cm /I Do Q";
        var pdf = "%PDF-1.4\n1 0 obj <</Type/Catalog/Pages 2 0 R>> endobj 2 0 obj <</Type/Pages/Kids[3 0 R]/MediaBox[0 0 600 800]>> endobj " +
            $"3 0 obj <</Type/Page/Resources<</XObject<</I 4 0 R>>>>/Contents 7 0 R>> endobj 4 0 obj <</Type/XObject/Subtype/Image/Width 1000/Height 1400/Filter/DCTDecode/Length 4>> stream\njpeg\nendstream endobj 7 0 obj <</Length {page.Length}>> stream\n{page}\nendstream endobj";
        var bytes = Encoding.ASCII.GetBytes(pdf);
        IReadOnlyList<PictureWord> Look(PdfPicture p)
        {
            Assert.Equal((true, 1000, 1400, 4), (p.Jpeg, p.Width, p.Height, p.Data.Length));
            // As text recognition gives it: numbers torn apart, and a Roman three with small letters
            string[] rows = ["Germany", "Armoured Platoon (1 45 pts)", "Panzer Ill Ausf E, F Regular (1 45 pts)", "Options:Add a second co-axial MMG", "Howling Cow Rocket Launcher Inexperienced (36 pts)"];
            return [.. rows.SelectMany((r, i) => { var x = 0.0; return r.Split(' ').Select(w => { var word = new PictureWord(i, x, 40 * i, 10 * w.Length, 20, w); x += 10 * w.Length + 6; return word; }); })];
        }
        Assert.Empty(PdfText.Read(bytes));
        var list = ListImport.FromLines(PdfText.Read(bytes, Look), Books, "x");
        Assert.Equal((2, 2), (list.Units, list.Exact));
        Assert.Equal(["Panzer III Ausf. E, F", "Howling Cow Rocket Launcher"], list.Army.Descendants("Unit").Select(u => (string?)u.Attribute("name")));
    }

    [Fact]
    public void WhatIsNotUnderstoodIsSaid()
    {
        var list = Import(["Germany", "Rifle Platoon", "Platoon Commander|Regular (30 pts)", "Space Marines|Veteran (99 pts)", "Spähtruppen Squad|Regular (47 pts)", "Options:Jet packs x 2"]);
        Assert.Equal((3, 1), (list.Units, list.Exact));
        Assert.Contains(list.Notes, n => n.StartsWith("Space Marines (99 points) was left out"));
        Assert.Contains(list.Notes, n => n.Contains("Jet packs"));
        Assert.Contains(list.Notes, n => n.Contains("47 points in the list and 40 here"));
        Assert.Equal(2, list.Army.Descendants("Unit").Count());
    }

    /// <summary>Every unit of a book, with each of its options in turn, is found again with the same points.</summary>
    [Theory, MemberData(nameof(Nations))]
    public void EveryUnitOfTheBooksIsFoundAgain(string nation)
    {
        var book = Books.First(b => b.Nation == nation);
        var wrong = new List<string>();
        var total = 0;
        foreach (var e in book.Entries)
        {
            var q = e.DefaultQuality;
            var pages = new List<string[]>();
            var points = new List<int>();
            foreach (var o in e.Options.Where(o => o.For[(int)q] && o.Needs.Length == 0).Prepend(null))
            {
                var problems = new List<string>();
                var cost = e.Build("x", q, o is null ? new Dictionary<string, int>() : new() { [o.Id] = 1 }, problems).Attribute("points")!.Value;
                if (problems.Count > 0) continue;
                points.Add(int.Parse(cost));
                pages.Add([$"{e.Name}|{q} ({cost} pts)", o is null ? "Composition: some" : $"Options:{System.Text.RegularExpressions.Regex.Replace(o.Text, "up to [0-9]+", "man")}"]);
            }
            var list = Import([[book.Title, "Rifle Platoon"], .. pages]);
            total += pages.Count;
            var units = list.Army.Descendants("Unit").ToList();
            if (units.Count != pages.Count || units.Any(u => (string?)u.Attribute("entry") != e.Key)) wrong.Add($"{e.Name}: {units.Count} of {pages.Count}, {units.FirstOrDefault()?.Attribute("entry")?.Value}");
            else if (list.Exact != list.Units) wrong.Add($"{e.Name}: {string.Join("; ", list.Notes.Take(3))}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {book.Entries.Count} units, {total} lines:\n" + string.Join("\n", wrong));
    }
}
