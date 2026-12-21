namespace AspNetDesignPatterns.Api.Features.Library.Services;

// What ILibraryService returns and handlers map from (BookResponse.From, LoanResponse.From). They
// cross the service boundary, so they live here, not with the repository that fills them.

/// <summary>A <c>books</c> row.</summary>
internal sealed class BookRow
{
    public BookId Id { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Author { get; init; } = string.Empty;

    public int PublishedYear { get; init; }

    public int TotalCopies { get; init; }

    public int AvailableCopies { get; init; }
}

/// <summary>A <c>loans</c> row joined to its book's title.</summary>
internal sealed class LoanRow
{
    public LoanId Id { get; init; }

    public BookId BookId { get; init; }

    public string BookTitle { get; init; } = string.Empty;

    public DateTimeOffset BorrowedAt { get; init; }

    public DateTimeOffset DueAt { get; init; }

    public DateTimeOffset? ReturnedAt { get; init; }
}
