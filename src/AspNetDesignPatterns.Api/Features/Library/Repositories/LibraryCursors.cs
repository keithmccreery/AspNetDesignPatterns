using KAM.Common.Pagination;

namespace AspNetDesignPatterns.Api.Features.Library.Repositories;

// Keyset positions the repository pages by. They live here, not next to the list requests that
// carry them encoded, so Books/ and Loans/ depend on Repositories/ and never the other way round.

/// <summary>
/// A position in the book list: the sort key (title, then id) of the last book on a page.
/// Encoded into the opaque <c>nextCursor</c> by <see cref="CursorCodec"/>.
/// </summary>
internal sealed record BookCursor(string Title, int Id);

/// <summary>A position in a member's loan list: the id of the last loan on a page.</summary>
internal sealed record LoanCursor(int Id);
