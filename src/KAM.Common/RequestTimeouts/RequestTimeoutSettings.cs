using KAM.Common.DependencyInjection.Settings;

namespace KAM.Common.RequestTimeouts;

/// <summary>
/// How long a request may run before the server stops it, bound from the "RequestTimeouts"
/// section. <see cref="Default"/> applies to every endpoint; an endpoint that needs a different
/// limit names one of <see cref="Policies"/> with <c>.WithRequestTimeout("name")</c>. See
/// <see cref="RequestTimeoutExtensions"/> for how these become framework policies, and this
/// folder's README for what a timeout does and does not stop.
/// </summary>
public sealed class RequestTimeoutSettings : SettingsBase<RequestTimeoutSettings>, ISettingsSection
{
    public static string Section => "RequestTimeouts";

    /// <summary>The limit for every endpoint that doesn't name a policy.</summary>
    public TimeSpan Default { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Named limits, keyed by the name an endpoint passes to <c>.WithRequestTimeout("name")</c>.
    /// The name can't contain <c>:</c>, <c>IConfiguration</c>'s path separator, for the same
    /// reason an authorization policy name can't (see <c>Authorization/README.md</c>).
    /// </summary>
    public Dictionary<string, TimeSpan> Policies { get; init; } = [];
}
