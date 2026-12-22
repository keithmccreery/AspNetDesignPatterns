using AspNetDesignPatterns.Api.Features.Library;
using AspNetDesignPatterns.Api.Features.Library.Services;

using AspNetDesignPatterns.Api.Tests.TestSupport;

namespace AspNetDesignPatterns.Api.Tests.Features.Library.Services.LibraryDatabase;

/// <summary>
/// The repository's own contract, for the outcomes the service's checks normally reach first:
/// the writes that lose a race report it as <see langword="null"/>, not an exception.
/// </summary>
[TestFixture]
public class LibraryRepositoryTests
{
    private static readonly MemberId Alice = new("alice");
    private static readonly DateTimeOffset Due = LibraryTestDatabase.Now.AddDays(7);

    private LibraryTestDatabase _database = null!;

    [SetUp]
    public async Task SetUp() => _database = await LibraryTestDatabase.CreateAsync();

    [TearDown]
    public void TearDown() => _database.Dispose();

    private Task<LoanRow?> InsertLoanAsync(BookId bookId) =>
        _database.UseRepositoryAsync(repository =>
            repository.InsertLoanAsync(bookId, Alice, LibraryTestDatabase.Now, Due, CancellationToken.None));

    private Task<LoanRow?> CloseLoanAsync(LoanId loanId) =>
        _database.UseRepositoryAsync(repository =>
            repository.CloseLoanAsync(loanId, LibraryTestDatabase.Now, CancellationToken.None));

    [Test]
    public async Task InsertLoanAsync_returns_null_when_the_member_already_has_an_open_loan_of_the_book()
    {
        // Arrange
        BookId bookId = _database.AddBook("Dracula", copies: 2);
        await InsertLoanAsync(bookId);

        // Act
        LoanRow? second = await InsertLoanAsync(bookId);

        // Assert
        second.Should().BeNull();
        _database.LoanCount().Should().Be(1);
    }

    [Test]
    public async Task InsertLoanAsync_records_a_new_loan_once_the_previous_one_is_returned()
    {
        // Arrange — the unique index is partial: it covers open loans only
        BookId bookId = _database.AddBook("Dracula");
        LoanRow first = (await InsertLoanAsync(bookId))!;
        await CloseLoanAsync(first.Id);

        // Act
        LoanRow? second = await InsertLoanAsync(bookId);

        // Assert
        second.Should().NotBeNull();
        _database.LoanCount().Should().Be(2);
    }

    [Test]
    public async Task CloseLoanAsync_returns_the_closed_loan_then_null_once_it_is_already_returned()
    {
        // Arrange
        LoanRow loan = (await InsertLoanAsync(_database.AddBook("Emma")))!;

        // Act
        LoanRow? first = await CloseLoanAsync(loan.Id);
        LoanRow? second = await CloseLoanAsync(loan.Id);

        // Assert
        first!.ReturnedAt.Should().Be(LibraryTestDatabase.Now);
        second.Should().BeNull();
    }
}
