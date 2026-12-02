using Microsoft.Extensions.DataIngestion;
using Microsoft.ML.Tokenizers;

namespace RagDotNet.Rag;

/// <summary>
/// Splits a structured document at its headings with the HeaderChunker from
/// Microsoft.Extensions.DataIngestion (preview), so every chunk is one section
/// and starts with its heading path.
/// </summary>
internal static class SectionChunks
{
    private static readonly HeaderChunker Chunker = new(
        new IngestionChunkerOptions(TiktokenTokenizer.CreateForModel("gpt-4o"))
        {
            MaxTokensPerChunk = 400,
            OverlapTokens = 0,
        });

    public static async Task<List<string>> ChunkAsync(IngestionDocument document, CancellationToken cancellationToken = default)
    {
        var chunks = new List<string>();
        await foreach (IngestionChunk<string> chunk in Chunker.ProcessAsync(document, cancellationToken))
        {
            // Content already starts with the heading path (for example
            // "## Data retention ### Backups"), so the embedding sees the section.
            chunks.Add(chunk.Content);
        }

        return chunks;
    }
}
