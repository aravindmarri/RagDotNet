using CommunityToolkit.DocumentExtraction.PdfPig;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DataIngestion;
using Microsoft.Extensions.DocumentExtraction;
using Microsoft.Extensions.Documents;
using UglyToad.PdfPig.DocumentLayoutAnalysis;
using UglyToad.PdfPig.DocumentLayoutAnalysis.PageSegmenter;

namespace RagDotNet.Rag;

/// <summary>
/// The "after" version: reads a PDF with <see cref="DocumentExtractionClient"/>
/// (preview) and the local PdfPig provider, then turns the result into an
/// <see cref="IngestionDocument"/> that keeps headings and table rows, so a
/// header-aware chunker can split it by section.
/// </summary>
internal static class StructuredPdfReader
{
    // Docstrum groups words into layout blocks (a heading, a paragraph, a table
    // cell) instead of one block per page. The role callback is our own
    // heuristic: PdfPig gives us font sizes, it does not detect headings.
    // The client lives for the whole run of this console app, so it is not disposed.
    private static readonly DocumentExtractionClient Extractor =
        new PdfPigDocumentExtractionClient(
            pageSegmenter: DocstrumBoundingBoxes.Instance,
            roleResolver: ResolveRole);

    public static async Task<IngestionDocument> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        await using FileStream stream = File.OpenRead(path);
        ExtractionDocument extracted = await Extractor.ExtractAsync(
            stream, Path.GetFileName(path), "application/pdf", cancellationToken: cancellationToken);

        return ToIngestionDocument(extracted);
    }

    /// <summary>
    /// Returns a custom role string. Use your own names: the provider rewrites some
    /// well-known ones (for example "title" and "sectionHeading" become "heading").
    /// Body text in these PDFs is 11pt, section headings 14pt, sub-headings 12pt and
    /// the title 20pt. Tune the numbers for your own documents.
    /// </summary>
    internal static string? ResolveRole(TextBlock block)
    {
        if (block.TextLines.Count != 1)
            return null; // headings are one line; paragraphs are not

        double size = block.TextLines[0].Words.SelectMany(w => w.Letters).Max(l => l.PointSize);
        return size switch
        {
            >= 18 => "heading-1",
            >= 13 => "heading-2",
            >= 11.5 => "heading-3",
            _ => null,
        };
    }

    internal static IngestionDocument ToIngestionDocument(ExtractionDocument extracted)
    {
        var section = new IngestionDocumentSection();
        var run = new List<Block>(); // body blocks between two headings

        foreach (ExtractionDocumentTextElement element in
                 extracted.EnumerateContent().OfType<ExtractionDocumentTextElement>())
        {
            string text = ((TextContent)element.Content!).Text.Trim();
            if (text.Length == 0)
                continue;

            int? level = element.Role switch
            {
                "heading-1" => 1,
                "heading-2" => 2,
                "heading-3" => 3,
                _ => null,
            };

            if (level is null)
            {
                ExtractionDocumentSourceReference? source = element.Sources.FirstOrDefault();
                run.Add(new Block(
                    text.ReplaceLineEndings(" "),
                    source?.Page.PageNumber ?? 0,
                    source?.Polygon.Max(p => p.Y) ?? 0,
                    source?.Polygon.Min(p => p.X) ?? 0));
                continue;
            }

            FlushRun();
            section.Elements.Add(new IngestionDocumentHeader($"{new string('#', level.Value)} {text}") { Level = level });
        }

        FlushRun();

        var document = new IngestionDocument(extracted.Identifier);
        document.Sections.Add(section);
        return document;

        // The PdfPig provider does not infer tables, but Docstrum puts each table
        // cell in its own block, and cells in the same row share a top edge. So:
        // blocks that line up horizontally become a table row; a block alone on
        // its line is a paragraph. (Assumes a single-column layout with simple tables, like these PDFs:
        // no empty cells, merged cells or tables split across pages.)
        void FlushRun()
        {
            var table = new List<string[]>();
            foreach (List<Block> line in GroupIntoLines(run))
            {
                if (line.Count > 1)
                {
                    table.Add(line.OrderBy(b => b.Left).Select(b => b.Text).ToArray());
                    continue;
                }

                FlushTable(table);
                section.Elements.Add(new IngestionDocumentParagraph(line[0].Text));
            }

            FlushTable(table);
            run.Clear();
        }

        void FlushTable(List<string[]> table)
        {
            if (table.Count == 0)
                return;

            // Markdown table, first row as the header. One element per table means
            // the header row ("Free | Team | Business") stays in the same chunk as
            // the values, so "600" stays attached to "Team".
            var lines = new List<string>
            {
                "| " + string.Join(" | ", table[0]) + " |",
                "|" + string.Concat(Enumerable.Repeat(" --- |", table[0].Length)),
            };
            lines.AddRange(table.Skip(1).Select(cells => "| " + string.Join(" | ", cells) + " |"));
            section.Elements.Add(new IngestionDocumentParagraph(string.Join("\n", lines)));
            table.Clear();
        }
    }

    private static IEnumerable<List<Block>> GroupIntoLines(IEnumerable<Block> blocks)
    {
        var line = new List<Block>();
        // Reading order: page, then top to bottom (PDF y grows upwards).
        foreach (Block block in blocks.OrderBy(b => b.Page).ThenByDescending(b => b.Top))
        {
            if (line.Count > 0 && (line[0].Page != block.Page || Math.Abs(line[0].Top - block.Top) > 1.5))
            {
                yield return line;
                line = [];
            }

            line.Add(block);
        }

        if (line.Count > 0)
            yield return line;
    }

    private sealed record Block(string Text, int Page, double Top, double Left);
}
