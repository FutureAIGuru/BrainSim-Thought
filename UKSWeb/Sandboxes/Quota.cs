// The per-sandbox Thought limit. This is a rule of the web host; the UKS library has no quotas.
namespace UKSWeb;

public static class Quota
{
    /// <summary>What the limit counts: Thoughts, links and sequence elements.</summary>
    public static int Size(UKS.UKS store) => store.ThoughtCount() + store.LinkCount() + store.SequenceElementCount();

    /// <summary>How much the sandbox has added to the content it started with.</summary>
    public static int AddedSoFar(Sandbox sandbox) => Size(sandbox.Store) - sandbox.InitialSize;
}
