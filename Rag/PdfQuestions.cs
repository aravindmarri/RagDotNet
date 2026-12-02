namespace RagDotNet.Rag;

/// <summary>A question about the sample PDFs and a phrase the correct answer must contain.</summary>
internal sealed record PdfQuestion(string Question, string ExpectedPhrase);

/// <summary>
/// Questions whose answers sit in a table or under one specific heading of the
/// Fernbrook sample PDFs. Used by <c>dotnet run -- --eval</c> to compare the plain
/// and structured PDF pipelines on the same questions.
/// </summary>
internal static class PdfQuestions
{
    public static readonly PdfQuestion[] All =
    [
        new("What is the API rate limit on the Team plan?", "600"),
        new("How long are audit logs kept on the Business plan?", "400 days"),
        new("What is the maximum file upload size on the Free plan?", "25 MB"),
        new("How much storage does each user get on the Business plan?", "250 GB"),
        new("How long are workspace backups kept?", "35 days"),
        new("How long does an export download link stay valid?", "7 days"),
        new("How long do deleted notes stay in the trash?", "30 days"),
        new("What is the first response time for a SEV2 incident?", "30 minutes"),
        new("Who is paged for a SEV1 incident?", "engineering manager"),
        new("How often is the status page updated during a SEV2 incident?", "60 minutes"),
    ];

    public static bool IsCorrect(PdfQuestion question, string answer) =>
        answer.Contains(question.ExpectedPhrase, StringComparison.OrdinalIgnoreCase);
}
