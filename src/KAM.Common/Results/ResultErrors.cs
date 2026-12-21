namespace KAM.Common.Results;

/// <summary>
/// Every <see cref="Error"/> the <c>Results</c> helpers themselves return, defined once like a
/// feature's <c>&lt;Name&gt;Errors</c> class: the code is what callers, logs and tests match on, so it
/// is never a string literal at the call site. Public, so a consuming app can match on it too.
/// </summary>
public static class ResultErrors
{
    /// <summary>
    /// <see cref="ResultUtilities.FirstSuccess{TIn, TOut}"/> was given an empty sequence, so there was
    /// nothing to succeed or fail: a caller bug, not an expected outcome (HTTP 500).
    /// </summary>
    public static readonly Error NoItems = Error.Failure(
        "Result.NoItems",
        "No items were provided.");
}
