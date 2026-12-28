// The per-sandbox Thought limit. This is a rule of the web host; the UKS library has no quotas.
namespace UKSWeb;

public static class Quota
{
    /// <summary>What the limit counts: Thoughts, links and sequence elements.</summary>
    public static int Size(UKS.UKS store) => store.ThoughtCount() + store.LinkCount() + store.SequenceElementCount();

    /// <summary>About how much memory a store takes: a Thought or link with its label averages 400 bytes (measured 2026-12-28).</summary>
    public static double Megabytes(UKS.UKS store) => Size(store) * 400 / 1e6;

    /// <summary>How much the sandbox has added to the content it started with, beyond its <see cref="Sandbox.Allowance"/>.</summary>
    public static int AddedSoFar(Sandbox sandbox) => Size(sandbox.Store) - sandbox.InitialSize - sandbox.Allowance;

    /// <summary>
    /// The 409 response if the sandbox has already added its limit, else null. Checked before a change,
    /// so the limit is approximate: the change that crosses it is kept (a text import is at most 1 MB).
    /// </summary>
    public static IResult? Reached(Sandbox sandbox, SandboxSettings settings) =>
        AddedSoFar(sandbox) >= settings.ThoughtLimit ? LimitReached(settings) : null;

    /// <summary>The response once the limit is reached.</summary>
    private static IResult LimitReached(SandboxSettings settings) => Results.Json(new ApiError(
        $"This demo is limited to {settings.ThoughtLimit} added Thoughts, including relationships. Delete some content before adding more.",
        Limit: settings.ThoughtLimit), statusCode: StatusCodes.Status409Conflict);
}
