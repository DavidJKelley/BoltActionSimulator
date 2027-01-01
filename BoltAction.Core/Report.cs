using System.Net;
using System.Text;

namespace BoltAction.Core;

/// <summary>A piece of a report. The simulation screen and the saved file show the same pieces.</summary>
public abstract record Block;
/// <summary>A heading within the report.</summary>
public sealed record Heading(string Text) : Block;
/// <summary>A paragraph; muted for remarks.</summary>
public sealed record Paragraph(string Text, bool Muted = false) : Block;
/// <summary>Points to read, each with a few words that name it.</summary>
public sealed record Bullets(IReadOnlyList<(string Lead, string Text)> Items) : Block;
/// <summary>A table; its first column is text, the others are figures.</summary>
public sealed record Table(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows) : Block;
/// <summary>Wins of the first army, draws, and wins of the second, as one bar.</summary>
public sealed record WinBar(string First, int FirstWins, int Draws, string Second, int SecondWins) : Block;
/// <summary>Something for those who want to know more: closed until it is asked for.</summary>
public sealed record Details(string Title, IReadOnlyList<Block> Blocks) : Block;

/// <summary>A finished report, which ReportView shows in the game and ToHtml writes to a file.</summary>
public sealed record Report(string Title, string Subtitle, IReadOnlyList<Block> Blocks)
{
    /// <summary>The report as a web page in one file, for any browser and for printing.</summary>
    public string ToHtml()
    {
        static string E(string s) => WebUtility.HtmlEncode(s);
        var b = new StringBuilder();
        b.Append($$"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>{{E(Title)}}</title>
            <style>
            body { font: 15px/1.5 "Segoe UI", system-ui, sans-serif; color: #1c2432; background: #fff; max-width: 1000px; margin: 32px auto; padding: 0 20px; }
            h1 { font-weight: 600; font-size: 28px; line-height: 1.2; margin: 0 0 4px; } h2 { font-size: 18px; margin: 32px 0 8px; } .muted { color: #566074; }
            table { border-collapse: collapse; width: 100%; font-variant-numeric: tabular-nums; } .scroll { overflow-x: auto; }
            th, td { padding: 5px 10px; text-align: right; border-bottom: 1px solid #dde2ea; } th { color: #566074; font-size: 13px; vertical-align: bottom; }
            th:first-child, td:first-child { text-align: left; } li { margin: 0 0 8px; }
            .bar { display: flex; height: 26px; margin: 16px 0 6px; } .bar div { min-width: 0; } .a { background: #1f8fae; } .d { background: #b9c0cc; } .b { background: #d1495b; }
            .bar { gap: 2px; } .key { display: flex; justify-content: space-between; gap: 16px; }
            .chart { display: block; width: 100%; min-width: 640px; margin: 10px 0 4px; }
            .iText { fill: #1c2432; } .iDim { fill: #566074; } .iGrid { fill: #dde2ea; } .iNeutral { fill: #b9c0cc; } .iFirst { fill: #1f8fae; } .iSecond { fill: #d1495b; }
            .iFirstTrack { fill: #bfe0ea; } .iSecondTrack { fill: #f3cdd2; } .iSurface { fill: #fff; }
            .sText { stroke: #1c2432; } .sDim { stroke: #8a94a8; } .sGrid { stroke: #dde2ea; } .sFirst { stroke: #1f8fae; } .sSecond { stroke: #d1495b; }
            .hit { fill: transparent; } .hit:hover { fill: #1c2432; fill-opacity: 0.06; }
            details { margin: 32px 0 0; } summary { font-size: 18px; font-weight: 600; cursor: pointer; }
            @media print { body { margin: 0; max-width: none; } h2 { break-after: avoid; } tr { break-inside: avoid; } * { print-color-adjust: exact; } }
            </style></head><body>
            <h1>{{E(Title)}}</h1><p class="muted">{{E(Subtitle)}}</p>

            """);
        foreach (var block in Blocks) b.AppendLine(Piece(block));
        return b.Append("</body></html>\n").ToString();

        static string Piece(Block block) => block switch
            {
                Heading h => $"<h2>{E(h.Text)}</h2>",
                Paragraph p => $"<p{(p.Muted ? " class=\"muted\"" : "")}>{E(p.Text)}</p>",
                Bullets l => $"<ul>{string.Concat(l.Items.Select(i => $"<li><strong>{E(i.Lead)}</strong> {E(i.Text)}</li>"))}</ul>",
                Table t => $"<div class=\"scroll\"><table><tr>{string.Concat(t.Columns.Select(c => $"<th>{E(c)}</th>"))}</tr>\n" +
                    string.Join("\n", t.Rows.Select(r => $"<tr>{string.Concat(r.Select(c => $"<td>{E(c)}</td>"))}</tr>")) + "</table></div>",
                WinBar w => $"<div class=\"bar\"><div class=\"a\" style=\"flex:{w.FirstWins}\"></div><div class=\"d\" style=\"flex:{w.Draws}\"></div><div class=\"b\" style=\"flex:{w.SecondWins}\"></div></div>" +
                    $"<div class=\"key\"><span>{E(w.First)}: {w.FirstWins}</span><span>Draws: {w.Draws}</span><span>{E(w.Second)}: {w.SecondWins}</span></div>",
                Chart c => c.ToSvg(),
                Details d => $"<details><summary>{E(d.Title)}</summary>\n{string.Join("\n", d.Blocks.Select(Piece))}</details>",
                _ => ""
            };
    }
}
