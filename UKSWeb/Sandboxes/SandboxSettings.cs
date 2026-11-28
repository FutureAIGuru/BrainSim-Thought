// The sandbox limits from configuration (appsettings.json or environment variables).
namespace UKSWeb;

/// <summary>How much each visitor may add and how long an unused sandbox lives.</summary>
/// <param name="ThoughtLimit">Thoughts, links and sequence elements a sandbox may add to its starting content.</param>
/// <param name="IdleMinutes">Minutes without user activity after which a sandbox is discarded.</param>
public sealed record SandboxSettings(int ThoughtLimit, double IdleMinutes)
{
    public TimeSpan IdleTimeout => TimeSpan.FromMinutes(IdleMinutes);

    /// <summary>Reads <c>ThoughtLimitPerUser</c> (default 1000) and <c>SandboxIdleMinutes</c> (default 30).</summary>
    /// <exception cref="InvalidOperationException">A value is out of range.</exception>
    public static SandboxSettings From(IConfiguration configuration)
    {
        var thoughtLimit = configuration.GetValue<int>("ThoughtLimitPerUser", 1000);
        if (thoughtLimit < 1) throw new InvalidOperationException("ThoughtLimitPerUser must be a positive integer.");
        var idleMinutes = configuration.GetValue<double>("SandboxIdleMinutes", 30);
        if (!double.IsFinite(idleMinutes) || idleMinutes <= 0 || idleMinutes > TimeSpan.MaxValue.TotalMinutes)
            throw new InvalidOperationException("SandboxIdleMinutes must be a positive, finite duration.");
        return new SandboxSettings(thoughtLimit, idleMinutes);
    }
}
