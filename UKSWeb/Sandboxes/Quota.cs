// The per-sandbox Thought limit. This is a rule of the web host; the UKS library has no quotas.
namespace UKSWeb;

public static class Quota
{
    /// <summary>What the limit counts: Thoughts, links and sequence elements.</summary>
    public static int Size(UKS.UKS store) => store.ThoughtCount() + store.LinkCount() + store.SequenceElementCount();

    /// <summary>How much the sandbox has added to the content it started with.</summary>
    public static int AddedSoFar(Sandbox sandbox) => Size(sandbox.Store) - sandbox.InitialSize;

    /// <summary>
    /// The 409 response if the sandbox has already added its limit, else null. Checked before a change,
    /// so the limit is approximate: the change that crosses it is kept (a text import is at most 1 MB).
    /// </summary>
    public static IResult? Reached(Sandbox sandbox, SandboxSettings settings) =>
        AddedSoFar(sandbox) >= settings.ThoughtLimit ? LimitReached(settings) : null;

    /// <summary>The response once the limit is reached.</summary>
    private static IResult LimitReached(SandboxSettings settings) => Results.Json(new
    {
        error = $"This demo is limited to {settings.ThoughtLimit} added Thoughts, including relationships. Delete some content before adding more.",
        limit = settings.ThoughtLimit
    }, statusCode: StatusCodes.Status409Conflict);
}
