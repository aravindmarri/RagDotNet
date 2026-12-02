using UglyToad.PdfPig;

namespace RagDotNet.Rag;

/// <summary>
/// The "before" version: the quickest way to get text out of a PDF. Every word on
/// every page is joined with spaces, so the text is all there, but headings,
/// paragraphs and table rows are flattened into one long stream of words.
/// </summary>
internal static class PlainPdfReader
{
    public static string ReadText(string path)
    {
        using PdfDocument pdf = PdfDocument.Open(path);
        return string.Join(
            "\n",
            pdf.GetPages().Select(page => string.Join(" ", page.GetWords().Select(w => w.Text))));
    }
}
