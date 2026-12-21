using KAM.Common.Pagination;

namespace AspNetDesignPatterns.Api.Features.Library.Services;

// Keyset positions the repository pages by. Handlers decode them from the request and pass them
// to ILibraryService, so they cross the service boundary and live in Services/, not with the
// repository in LibraryDatabase/.

/// <summary>
/// A position in the book list: the sort key (title, then id) of the last book on a page.
/// Encoded into the opaque <c>nextCursor</c> by <see cref="CursorCodec"/>.
/// </summary>
internal sealed record BookCursor(string Title, int Id);

/// <summary>A position in a member's loan list: the id of the last loan on a page.</summary>
internal sealed record LoanCursor(int Id);
