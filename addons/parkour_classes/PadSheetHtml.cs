using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using ParkourMovement;

namespace ParkourClasses;

// The gamepad sheet as one web page, for a printer: two layouts to a side of paper, then the list of moves.
public static class PadSheetHtml
{
    private static readonly string[] Inks = { "#16191d", "#0a6577", "#a3420a", "#6a3fae" };

    public static string Write(string title, IEnumerable<PadPage> pages, IEnumerable<MoveInfo> moves)
    {
        var text = new StringBuilder($"<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<title>{Say(title)}</title>\n<style>\n{Style}</style>\n</head>\n<body>\n<h1>{Say(title)}</h1>\n");
        foreach (var page in pages) Page(text, page);
        text.Append("<h2 class=\"moves\">Every move</h2>\n<p class=\"note\">The number is the agility a move needs. Moves without one are always there.</p>\n<div class=\"list\">\n");
        foreach (var group in moves.GroupBy(m => m.Group))
        {
            text.Append($"<h3>{Say(group.Key)}</h3>\n<table>\n");
            foreach (var move in group)
            {
                int at = MoveList.UnlocksAt(move);
                text.Append($"<tr><th>{Say(move.Name)}</th><td>{Say(MoveList.HowTo(move, true))}{(move.Magic ? " (magic)" : "")}</td><td class=\"at\">{(at > AgilityTable.Min ? at : "")}</td></tr>\n");
            }
            text.Append("</table>\n");
        }
        return text.Append("</div>\n</body>\n</html>\n").ToString();
    }

    private static void Page(StringBuilder text, PadPage page)
    {
        text.Append($"<section>\n<h2>{Say(page.Title)}</h2>\n<p class=\"note\">{Say(page.Note)}</p>\n<div class=\"pad\">\n");
        Side(text, page, PadSheet.LeftSide);
        string names = string.Concat(PadSheet.Spots.Select(s => FormattableString.Invariant($"<text x='{s.At.X}' y='{s.At.Y}' class='{(s.Part is PadPart.Back or PadPart.Start ? "small" : "")}'>{Say(PadSheet.Name(s.Part))}</text>")));
        text.Append($"<div class=\"middle\">{PadSheet.Art("#16191d", "#eef0f2", "#ffffff").Replace("</svg>", names + "</svg>")}\n");
        for (int i = 0; i < page.Layers.Length; i++) text.Append($"<p style=\"color:{Inks[i % Inks.Length]}\">{Tag(page.Layers[i].Tag)}{Say(page.Layers[i].When)}</p>\n");
        text.Append("</div>\n");
        Side(text, page, PadSheet.RightSide);
        text.Append("</div>\n</section>\n");
    }

    private static void Side(StringBuilder text, PadPage page, PadPart[] parts)
    {
        text.Append("<dl>\n");
        foreach (var part in parts)
        {
            var lines = page.For(part).ToArray();
            if (lines.Length == 0) continue;
            string name = PadSheet.Name(part);
            text.Append($"<dt style=\"border-color:#{PadSheet.ColorOf(name).Darkened(0.25f).ToHtml(false)}\">{Say(name)}</dt><dd>{string.Concat(lines.Select(l => $"<p style=\"color:{Inks[l.Layer % Inks.Length]}\">{Tag(l.Tag)}{Say(l.Text)}</p>"))}</dd>\n");
        }
        text.Append("</dl>\n");
    }

    private static string Tag(string tag) => tag == "" ? "" : $"<b>{Say(tag)}:</b> ";
    private static string Say(string text) => WebUtility.HtmlEncode(MoveList.Fill(text, true));

    private const string Style = """
        @page { size: letter landscape; margin: 8mm; }
        * { box-sizing: border-box; margin: 0; -webkit-print-color-adjust: exact; print-color-adjust: exact; }
        body { font: 9pt/1.2 system-ui, "Segoe UI", "Liberation Sans", Arial, sans-serif; color: #16191d; background: #fff; max-width: 260mm; margin: 0 auto; }
        h1 { font-size: 17pt; margin-bottom: 2mm; }
        h2 { font-size: 13pt; }
        .note { color: #4a525c; margin-bottom: 1.5mm; }
        section { break-inside: avoid; border-top: 0.5mm solid #16191d; padding: 1mm 0 2mm; }
        section:nth-of-type(3) { break-before: page; }
        .pad { display: grid; grid-template-columns: 1fr 48mm 1fr; gap: 6mm; }
        .middle svg { width: 100%; height: auto; display: block; margin-bottom: 1.5mm; }
        text { font-size: 13px; font-weight: 600; text-anchor: middle; dominant-baseline: central; }
        text.small { font-size: 10px; }
        dl { display: grid; grid-template-columns: 17mm 1fr; gap: 0.6mm 2.5mm; align-content: start; }
        dt { border: 0.5mm solid; border-radius: 1.5mm; text-align: center; font-weight: 600; font-size: 8.5pt; align-self: start; white-space: nowrap; }
        .moves { break-before: page; }
        .list { columns: 2; column-gap: 7mm; font-size: 7.2pt; line-height: 1.14; }
        .list h3 { font-size: 10pt; margin: 1.5mm 0 0.5mm; break-after: avoid; }
        table { border-collapse: collapse; width: 100%; }
        tr { break-inside: avoid; }
        th, td { text-align: left; vertical-align: top; padding: 0.5mm 2mm 0.5mm 0; border-bottom: 0.2mm solid #d3d7db; }
        th { width: 29mm; font-weight: 600; }
        .at { width: 6mm; padding-right: 0; text-align: right; color: #0a6577; font-weight: 600; }

        """;
}
