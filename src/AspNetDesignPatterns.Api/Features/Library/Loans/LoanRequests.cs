namespace AspNetDesignPatterns.Api.Features.Library.Loans;

// The single-loan requests. Route values bind by name ({bookId} → BookId, {loanId} → LoanId),
// parsed into the typed id by its TryParse (LibraryIds.cs); MemberId binds from the access token.
// No validators: an id that matches nothing is a 404, which the handler already returns, so
// there's no rule a validator could add.

/// <summary><c>POST /library/books/{bookId}/loans</c>: borrow one copy.</summary>
internal sealed record BorrowBookRequest(BookId BookId, MemberId Member);

/// <summary><c>GET /library/loans/{loanId}</c>: one of the caller's loans.</summary>
internal sealed record GetLoanRequest(LoanId LoanId, MemberId Member);

/// <summary><c>POST /library/loans/{loanId}/return</c>.</summary>
internal sealed record ReturnLoanRequest(LoanId LoanId, MemberId Member);
