using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace AnimeNotepad.Services;

public static class PdfPrintService
{
    public static void SaveTextAsPdf(
        string outputPath,
        string text,
        string documentTitle,
        string paperSize,
        bool landscape,
        double fontSizePt,
        bool includeHeader)
    {
        double pageWidth = paperSize.Equals("A4", StringComparison.OrdinalIgnoreCase) ? 595.28 : 612.0;
        double pageHeight = paperSize.Equals("A4", StringComparison.OrdinalIgnoreCase) ? 841.89 : 792.0;
        if (landscape)
        {
            (pageWidth, pageHeight) = (pageHeight, pageWidth);
        }

        const double margin = 48.0;
        double usableWidth = pageWidth - (margin * 2);
        double charWidth = fontSizePt * 0.56;
        int maxCharsPerLine = Math.Max(20, (int)Math.Floor(usableWidth / charWidth));
        double lineHeight = fontSizePt * 1.38;

        double topY = pageHeight - margin;
        double bottomY = margin + (includeHeader ? 18.0 : 0.0);
        double contentStartY = includeHeader ? topY - 26.0 : topY;
        int linesPerPage = Math.Max(1, (int)Math.Floor((contentStartY - bottomY) / lineHeight));

        var wrappedLines = WrapText(text, maxCharsPerLine);
        var pages = Paginate(wrappedLines, linesPerPage);

        WritePdfDocument(
            outputPath,
            pages,
            pageWidth,
            pageHeight,
            margin,
            topY,
            contentStartY,
            lineHeight,
            fontSizePt,
            documentTitle,
            includeHeader);
    }

    private static List<string> WrapText(string text, int maxCharsPerLine)
    {
        var result = new List<string>();
        string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        string[] rawLines = normalized.Split('\n');

        foreach (string raw in rawLines)
        {
            string expanded = raw.Replace("\t", "    ");
            if (expanded.Length <= maxCharsPerLine)
            {
                result.Add(expanded);
                continue;
            }

            int pos = 0;
            while (pos < expanded.Length)
            {
                int remaining = expanded.Length - pos;
                if (remaining <= maxCharsPerLine)
                {
                    result.Add(expanded[pos..]);
                    break;
                }

                int breakAt = expanded.LastIndexOf(' ', pos + maxCharsPerLine - 1, maxCharsPerLine);
                if (breakAt <= pos)
                {
                    result.Add(expanded.Substring(pos, maxCharsPerLine));
                    pos += maxCharsPerLine;
                }
                else
                {
                    result.Add(expanded[pos..breakAt]);
                    pos = breakAt + 1;
                }
            }
        }

        if (result.Count == 0)
        {
            result.Add(string.Empty);
        }

        return result;
    }

    private static List<List<string>> Paginate(List<string> lines, int linesPerPage)
    {
        var pages = new List<List<string>>();
        for (int i = 0; i < lines.Count; i += linesPerPage)
        {
            int count = Math.Min(linesPerPage, lines.Count - i);
            pages.Add(lines.GetRange(i, count));
        }
        return pages;
    }

    private static void WritePdfDocument(
        string outputPath,
        List<List<string>> pages,
        double pageWidth,
        double pageHeight,
        double margin,
        double topY,
        double contentStartY,
        double lineHeight,
        double fontSizePt,
        string documentTitle,
        bool includeHeader)
    {
        // PDF objects:
        // 1 = Catalog, 2 = Pages, 3 = Font (Helvetica), 4.. = Page & Content pairs
        int pageCount = pages.Count;
        var objectOffsets = new List<long>();

        using var ms = new MemoryStream();
        void WriteAscii(string s)
        {
            byte[] bytes = Encoding.Latin1.GetBytes(s);
            ms.Write(bytes, 0, bytes.Length);
        }

        WriteAscii("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");

        // Obj 1: Catalog
        objectOffsets.Add(ms.Position);
        WriteAscii("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        // Obj 2: Pages
        objectOffsets.Add(ms.Position);
        var kids = new StringBuilder();
        for (int i = 0; i < pageCount; i++)
        {
            int pageObjId = 4 + (i * 2);
            kids.Append(pageObjId).Append(" 0 R ");
        }
        WriteAscii($"2 0 obj\n<< /Type /Pages /Kids [ {kids}] /Count {pageCount} >>\nendobj\n");

        // Obj 3: Font (WinAnsiEncoding supports Spanish accented characters)
        objectOffsets.Add(ms.Position);
        WriteAscii("3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n");

        string wStr = pageWidth.ToString("0.##", CultureInfo.InvariantCulture);
        string hStr = pageHeight.ToString("0.##", CultureInfo.InvariantCulture);

        for (int p = 0; p < pageCount; p++)
        {
            int pageObjId = 4 + (p * 2);
            int contentObjId = pageObjId + 1;

            var streamSb = new StringBuilder();
            if (includeHeader)
            {
                string headerLeft = EscapePdfString(documentTitle);
                string headerRight = EscapePdfString($"Página {p + 1} de {pageCount}");
                streamSb.Append("BT\n");
                streamSb.Append("/F1 9 Tf\n");
                streamSb.Append($"1 0 0 1 {margin.ToString("0.##", CultureInfo.InvariantCulture)} {topY.ToString("0.##", CultureInfo.InvariantCulture)} Tm\n");
                streamSb.Append($"({headerLeft}) Tj\n");
                streamSb.Append("ET\n");

                double rightX = Math.Max(margin + 150, pageWidth - margin - 80);
                streamSb.Append("BT\n");
                streamSb.Append("/F1 9 Tf\n");
                streamSb.Append($"1 0 0 1 {rightX.ToString("0.##", CultureInfo.InvariantCulture)} {topY.ToString("0.##", CultureInfo.InvariantCulture)} Tm\n");
                streamSb.Append($"({headerRight}) Tj\n");
                streamSb.Append("ET\n");

                double ruleY = topY - 6.0;
                streamSb.Append($"0.5 w 0.7 0.7 0.7 RG {margin.ToString("0.##", CultureInfo.InvariantCulture)} {ruleY.ToString("0.##", CultureInfo.InvariantCulture)} m {(pageWidth - margin).ToString("0.##", CultureInfo.InvariantCulture)} {ruleY.ToString("0.##", CultureInfo.InvariantCulture)} l S 0 0 0 RG\n");
            }

            streamSb.Append("BT\n");
            streamSb.Append($"/F1 {fontSizePt.ToString("0.##", CultureInfo.InvariantCulture)} Tf\n");
            streamSb.Append($"{lineHeight.ToString("0.##", CultureInfo.InvariantCulture)} TL\n");
            streamSb.Append($"{margin.ToString("0.##", CultureInfo.InvariantCulture)} {contentStartY.ToString("0.##", CultureInfo.InvariantCulture)} Td\n");

            foreach (string line in pages[p])
            {
                streamSb.Append($"({EscapePdfString(line)}) Tj T*\n");
            }
            streamSb.Append("ET\n");

            byte[] contentBytes = Encoding.Latin1.GetBytes(streamSb.ToString());

            // Page object
            objectOffsets.Add(ms.Position);
            WriteAscii($"{pageObjId} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {wStr} {hStr}] /Resources << /Font << /F1 3 0 R >> >> /Contents {contentObjId} 0 R >>\nendobj\n");

            // Content object
            objectOffsets.Add(ms.Position);
            WriteAscii($"{contentObjId} 0 obj\n<< /Length {contentBytes.Length} >>\nstream\n");
            ms.Write(contentBytes, 0, contentBytes.Length);
            WriteAscii("\nendstream\nendobj\n");
        }

        long xrefOffset = ms.Position;
        WriteAscii($"xref\n0 {objectOffsets.Count + 1}\n");
        WriteAscii("0000000000 65535 f \n");
        foreach (long offset in objectOffsets)
        {
            WriteAscii($"{offset:D10} 00000 n \n");
        }

        WriteAscii($"trailer\n<< /Size {objectOffsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefOffset}\n%%EOF\n");

        File.WriteAllBytes(outputPath, ms.ToArray());
    }

    private static string EscapePdfString(string input)
    {
        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (c == '\\') sb.Append("\\\\");
            else if (c == '(') sb.Append("\\(");
            else if (c == ')') sb.Append("\\)");
            else if (c <= 0xFF) sb.Append(c);
            else sb.Append('?');
        }
        return sb.ToString();
    }
}
