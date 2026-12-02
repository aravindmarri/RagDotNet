using RagDotNet.Rag;

namespace RagDotNet.Tests;

/// <summary>
/// Deterministic checks on the PDF chunks (no Ollama needed): the structured
/// pipeline must keep each table together with its header row, and keep each
/// retention rule under its own heading. The plain pipeline is checked too, to
/// document why it gives wrong answers.
/// </summary>
public sealed class PdfChunkingTests
{
    private static readonly string PlansPdf =
        Path.Combine(AppContext.BaseDirectory, "docs", "fernbrook-plans-and-limits.pdf");

    [Fact]
    public async Task Structured_chunk_keeps_table_header_with_rows()
    {
        List<string> chunks = await SectionChunks.ChunkAsync(await StructuredPdfReader.ReadAsync(PlansPdf));

        string table = Assert.Single(chunks, c => c.Contains("API requests per minute"));
        Assert.Contains("| Limit | Free | Team | Business |", table);
        Assert.Contains("| API requests per minute | 60 | 600 | 3,000 |", table);
    }

    [Fact]
    public async Task Structured_chunks_split_retention_rules_by_heading()
    {
        List<string> chunks = await SectionChunks.ChunkAsync(await StructuredPdfReader.ReadAsync(PlansPdf));

        string backups = Assert.Single(chunks, c => c.Contains("### Backups"));
        Assert.Contains("35 days", backups);
        Assert.DoesNotContain("trash", backups);
    }

    [Fact]
    public void Plain_chunks_separate_table_rows_from_the_header()
    {
        string[] chunks = TextChunker.Chunk(PlainPdfReader.ReadText(PlansPdf)).ToArray();

        // Fixed-size word chunks cut the table: one chunk holds the upload-limit
        // row without the "Limit Free Team Business" header row. (Because of the
        // overlap, the row also appears in the previous chunk, with the header.)
        Assert.Contains(chunks, c => c.Contains("Maximum file upload") && !c.Contains("Limit Free Team Business"));
    }
}
