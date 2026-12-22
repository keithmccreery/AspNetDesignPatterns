using KAM.Common.Results;

using Microsoft.Extensions.Logging;

namespace KAM.Common.Tests.Results;

[TestFixture]
public class ResultLoggingExtensionsTests
{
    private RecordingLogger _logger = null!;

    [SetUp]
    public void SetUp() => _logger = new RecordingLogger();

    [TestCase(ErrorType.Validation, LogLevel.Information)]
    [TestCase(ErrorType.NotFound, LogLevel.Information)]
    [TestCase(ErrorType.Unauthorized, LogLevel.Warning)]
    [TestCase(ErrorType.Forbidden, LogLevel.Warning)]
    [TestCase(ErrorType.Conflict, LogLevel.Warning)]
    [TestCase(ErrorType.Upstream, LogLevel.Error)]
    [TestCase(ErrorType.Unavailable, LogLevel.Error)]
    [TestCase(ErrorType.Failure, LogLevel.Error)]
    public void LogOnFailure_logs_every_failure_at_the_level_for_its_type(ErrorType type, LogLevel expected)
    {
        // Arrange
        Result result = Result.Failure(new Error("X.Code", "x", type));

        // Act
        result.LogOnFailure(_logger, operation: "Op");

        // Assert
        _logger.Entries.Should().ContainSingle().Which.Level.Should().Be(expected);
    }

    [Test]
    public void LogOnFailure_logs_once_and_returns_the_result_unchanged()
    {
        // Arrange
        Result<int> result = Result.Failure<int>(Error.Upstream("X.Down", "not here"));

        // Act
        Result<int> returned = result.LogOnFailure(_logger, operation: "FindWidget");

        // Assert
        using (new AssertionScope())
        {
            returned.Should().BeSameAs(result);
            _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error);
            _logger.Entries[0].Message.Should().Contain("FindWidget").And.Contain("X.Down");
        }
    }

    [Test]
    public void LogOnFailure_is_a_no_op_for_a_success()
    {
        // Arrange & Act
        Result.Success(1).LogOnFailure(_logger);

        // Assert
        _logger.Entries.Should().BeEmpty();
    }

    [Test]
    public void LogOnFailure_logs_the_attached_exception_and_context_in_one_event()
    {
        // Arrange
        Error error = Error.Upstream("Weather.Down", "unavailable")
            .WithException(new HttpRequestException("no route"))
            .WithContext(new { City = "Berlin" });

        // Act
        Result.Failure<int>(error).LogOnFailure(_logger, operation: "GetForecast");

        // Assert
        using (new AssertionScope())
        {
            _logger.Entries.Should().ContainSingle();
            _logger.Entries[0].Exception.Should().BeOfType<HttpRequestException>();
            _logger.Entries[0].Message.Should().Contain("Weather.Down").And.Contain("Berlin");
        }
    }

    [Test]
    public void LogOnSuccess_logs_at_the_requested_level_only_for_a_success()
    {
        // Arrange & Act
        Result.Success(1).LogOnSuccess(_logger, LogLevel.Debug, operation: "Save");
        Result.Failure<int>(Error.Failure("E", "e")).LogOnSuccess(_logger);

        // Assert
        using (new AssertionScope())
        {
            _logger.Entries.Should().ContainSingle();
            _logger.Entries[0].Level.Should().Be(LogLevel.Debug);
        }
    }

    [Test]
    public void LogResult_routes_success_and_failure_to_the_right_level()
    {
        // Arrange & Act
        Result.Success(1).LogResult(_logger, operation: "A");
        Result.Failure<int>(Error.Failure("E", "e")).LogResult(_logger, operation: "B");

        // Assert
        _logger.Entries.Select(e => e.Level).Should().Equal(LogLevel.Information, LogLevel.Error);
    }

    [Test]
    public void LogError_includes_the_caller_site()
    {
        // Arrange & Act
        Result.Failure<int>(Error.Failure("E.Code", "msg")).LogError(_logger);

        // Assert
        _logger.Entries[0].Message.Should()
            .Contain(nameof(LogError_includes_the_caller_site))
            .And.Contain("E.Code");
    }

    [Test]
    public void LogError_is_a_no_op_for_a_success()
    {
        // Arrange & Act
        Result.Success(1).LogError(_logger);

        // Assert
        _logger.Entries.Should().BeEmpty();
    }

    [Test]
    public async Task LogOnFailureAsync_awaits_then_logs()
    {
        // Arrange
        Task<Result<int>> task = Task.FromResult(Result.Failure<int>(Error.Failure("E", "e")));

        // Act
        await task.LogOnFailureAsync(_logger, operation: "AsyncOp");

        // Assert
        _logger.Entries.Should().ContainSingle(e => e.Message.Contains("AsyncOp"));
    }

    [Test]
    public async Task LogOnFailureAsync_awaits_a_non_generic_Result_task_then_logs()
    {
        // Arrange
        Task<Result> task = Task.FromResult((Result) Error.Failure("E", "e"));

        // Act
        await task.LogOnFailureAsync(_logger, operation: "AsyncOp");

        // Assert
        _logger.Entries.Should().ContainSingle(e => e.Message.Contains("AsyncOp"));
    }

    [Test]
    public async Task LogResultAsync_awaits_a_non_generic_Result_task_then_routes_by_outcome()
    {
        // Arrange & Act
        await Task.FromResult(Result.Success()).LogResultAsync(_logger, operation: "A");
        await Task.FromResult((Result) Error.Failure("E", "e")).LogResultAsync(_logger, operation: "B");

        // Assert
        _logger.Entries.Select(e => e.Level).Should().Equal(LogLevel.Information, LogLevel.Error);
    }

    [Test]
    public async Task LogResultAsync_awaits_a_generic_Result_task_then_routes_by_outcome()
    {
        // Arrange & Act
        await Task.FromResult(Result.Success(1)).LogResultAsync(_logger, operation: "A");
        await Task.FromResult(Result.Failure<int>(Error.Failure("E", "e"))).LogResultAsync(_logger, operation: "B");

        // Assert
        _logger.Entries.Select(e => e.Level).Should().Equal(LogLevel.Information, LogLevel.Error);
    }

    private sealed class RecordingLogger : ILogger
    {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception), exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}
