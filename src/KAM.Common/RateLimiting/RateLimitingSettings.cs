using KAM.Common.DependencyInjection.Settings;

namespace KAM.Common.RateLimiting;

/// <summary>
/// How many requests each caller may make, bound from the "RateLimiting" section. <see cref="Default"/>
/// applies to every endpoint; an endpoint that needs a stricter limit names one of
/// <see cref="Policies"/> with <c>.RequireRateLimiting("name")</c>, and a request must then pass
/// both. See <see cref="RateLimitingExtensions"/> for how a caller is identified, and this
/// folder's README for what an in-memory limit can't do.
/// </summary>
public sealed class RateLimitingSettings : SettingsBase<RateLimitingSettings>, ISettingsSection
{
    public static string Section => "RateLimiting";

    /// <summary>The limit every endpoint shares, per caller.</summary>
    public SlidingWindowSettings Default { get; init; } = new();

    /// <summary>
    /// Named limits, keyed by the name an endpoint passes to <c>.RequireRateLimiting("name")</c>.
    /// The name can't contain <c>:</c>, <c>IConfiguration</c>'s path separator (see
    /// <c>Authorization/README.md</c>).
    /// </summary>
    public Dictionary<string, SlidingWindowSettings> Policies { get; init; } = [];
}

/// <summary>
/// A sliding-window limit: at most <see cref="PermitLimit"/> requests in any <see cref="Window"/>.
/// The window moves forward one segment at a time (<see cref="Window"/> divided by
/// <see cref="SegmentsPerWindow"/>), and the requests in the segment that drops off become
/// available again.
/// </summary>
public sealed class SlidingWindowSettings
{
    /// <summary>The most requests a caller may make in one <see cref="Window"/>.</summary>
    public int PermitLimit { get; init; } = 100;

    /// <summary>The length of the window.</summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How many steps the window slides in. More segments release requests more evenly; one
    /// segment is a fixed window, which lets a caller send twice the limit around a reset.
    /// </summary>
    public int SegmentsPerWindow { get; init; } = 6;
}
