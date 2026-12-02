using System.Text;
using RagDotNet.Rag;

// RagDotNet — a local "chat with your documents" assistant.
//
// It loads the .md, .txt and .pdf files in the docs/ folder, splits them into
// passages, embeds them into an in-memory vector store, and then answers your
// questions using only the passages it retrieves. Every answer shows which
// files it came from and how close each match was.
//
// PDFs can be read two ways, so you can compare them on the same questions:
//   --pdf plain       every word joined with spaces, then fixed-size word chunks
//   --pdf structured  DocumentExtractionClient (preview) + header-based chunks (default)
// Other switches:
//   --eval            ask the PDF questions in Rag/PdfQuestions.cs and score them
//   --show-chunks     print the PDF chunks that get embedded, then exit
//
// Everything runs locally through Ollama: no API key, no cloud calls.

const string OllamaUri = "http://localhost:11434";
const string EmbeddingModel = "nomic-embed-text"; // 768-dimension embeddings
const string ChatModel = "llama3.2";

Console.OutputEncoding = Encoding.UTF8;

string pdfMode = ArgValue(args, "--pdf") ?? "structured";
if (pdfMode is not ("plain" or "structured"))
{
    Console.WriteLine("Use --pdf plain or --pdf structured.");
    return;
}

bool eval = args.Contains("--eval");
bool showChunks = args.Contains("--show-chunks");

// docs/ is copied next to the app on build, so this works from both
// `dotnet run` and a published build.
string docsFolder = Path.Combine(AppContext.BaseDirectory, "docs");
IReadOnlyList<LoadedDocument> documents = DocumentLoader.LoadFrom(docsFolder);
string[] pdfs = Directory.Exists(docsFolder)
    ? Directory.GetFiles(docsFolder, "*.pdf", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase).ToArray()
    : [];

if (documents.Count == 0 && pdfs.Length == 0)
{
    Console.WriteLine($"No .md, .txt or .pdf files found in:\n  {docsFolder}");
    Console.WriteLine("Add some documents there and run again.");
    return;
}

// Split each PDF into chunks with the selected strategy.
var pdfChunks = new List<(string Source, List<string> Chunks)>();
foreach (string pdf in pdfs)
{
    List<string> chunks = pdfMode == "plain"
        ? TextChunker.Chunk(PlainPdfReader.ReadText(pdf)).ToList()
        : await SectionChunks.ChunkAsync(await StructuredPdfReader.ReadAsync(pdf));
    pdfChunks.Add((Path.GetFileName(pdf), chunks));
}

if (showChunks)
{
    foreach ((string source, List<string> chunks) in pdfChunks)
    {
        for (int i = 0; i < chunks.Count; i++)
            Console.WriteLine($"--- {source} chunk {i + 1}/{chunks.Count} ---\n{chunks[i]}\n");
    }
    return;
}

Console.WriteLine($"Loaded {documents.Count + pdfs.Length} document(s): " +
    string.Join(", ", documents.Select(d => d.Source).Concat(pdfs.Select(Path.GetFileName))));
Console.WriteLine($"PDF mode: {pdfMode}. Indexing with '{EmbeddingModel}' — embedding every chunk locally...");

var engine = new RagEngine(OllamaUri, EmbeddingModel, ChatModel);
int chunkCount = await engine.IndexAsync(documents);
foreach ((string source, List<string> chunks) in pdfChunks)
    chunkCount += await engine.IndexChunksAsync(source, chunks);

Console.WriteLine($"Indexed {chunkCount} chunks.\n");

if (eval)
{
    int correct = 0;
    foreach (PdfQuestion q in PdfQuestions.All)
    {
        RagAnswer answer = await AnswerAsync(engine, q.Question);
        bool ok = PdfQuestions.IsCorrect(q, answer.Text);
        if (ok) correct++;
        Console.WriteLine($"   {(ok ? "PASS" : "FAIL")} (expected \"{q.ExpectedPhrase}\")\n");
    }

    Console.WriteLine($"PDF mode '{pdfMode}': {correct}/{PdfQuestions.All.Length} answers contain the expected value.");
}
else if (Console.IsInputRedirected)
{
    // Non-interactive (piped input, CI): run a few sample questions so the app
    // still demonstrates itself. The last one is deliberately out of scope.
    string[] samples =
    [
        "How do I create an IEmbeddingGenerator that uses Ollama?",
        "What is a good chunk size for RAG, and why add overlap?",
        "What is the API rate limit on the Team plan?",
        "How long are workspace backups kept?",
        "How do I deploy a Blazor app to Azure App Service?",
    ];

    foreach (string q in samples)
        await AnswerAsync(engine, q);
}
else
{
    Console.WriteLine("Type a question about the docs, or 'exit' to quit.\n");
    while (true)
    {
        Console.Write("> ");
        string? line = Console.ReadLine();
        if (line is null || line.Trim().Equals("exit", StringComparison.OrdinalIgnoreCase))
            break;
        if (string.IsNullOrWhiteSpace(line))
            continue;

        Console.WriteLine();
        await AnswerAsync(engine, line.Trim());
    }
}

static async Task<RagAnswer> AnswerAsync(RagEngine engine, string question)
{
    RagAnswer answer = await engine.AskAsync(question);

    Console.WriteLine($"Q: {question}");
    Console.WriteLine($"A: {answer.Text}");

    string sources = string.Join(
        ", ",
        answer.Matches
            .GroupBy(m => m.Source)
            .Select(g => $"{g.Key} ({g.Max(m => m.Score):F2})"));
    Console.WriteLine($"   sources: {sources}");
    Console.WriteLine();
    return answer;
}

static string? ArgValue(string[] args, string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}
