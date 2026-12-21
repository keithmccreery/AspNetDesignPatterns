namespace AspNetDesignPatterns.Api.Features.Library.Books;

/// <summary>
/// <c>GET /library/books/{bookId}</c>. The route value binds by name, parsed into the typed id by
/// its TryParse (LibraryIds.cs). No validator: an id that matches nothing is a 404, which the
/// handler already returns, so there's no rule a validator could add.
/// </summary>
internal sealed record GetBookRequest(BookId BookId);
