#nullable enable

using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;

namespace BrainSimulator.Modules;

// Learning by match / capture / compete / consolidate (prune comes later). Capture, strengthening and
// credit down the winning match tree are the recognition engine's (RecognitionAgents, phase 8); what stays
// here is which meanings lost and what each pattern stated.
//  - Capture: a new pattern starts weak and plastic, from a single presentation.
//  - Compete: patterns reading the same input compete by weight; only the winner's reading is acted on.
//    Losing costs nothing (the loser may be right elsewhere), and merely matching is not evidence.
//  - Strengthen: a winner whose reading succeeds moves halfway to 1.
//  - Consolidate: past ConsolidationWeight a pattern stops being plastic. Its weight is not fixed by this.
public sealed partial class ModuleInterpret
{
    /// <summary>
    /// The meanings of the readings that lost: those attached to rival matches, except any the
    /// winner means too. They are not acted on.
    /// </summary>
    private HashSet<Thought> LosingMeanings(IEnumerable<Thought> rivals, Thought winner)
    {
        var won = new HashSet<Thought>(winner.LinksTo.Where(link => link.LinkType == means).Select(link => link.To));
        return new HashSet<Thought>(rivals.Where(rival => !ReferenceEquals(rival, winner))
            .SelectMany(rival => rival.LinksTo.Where(link => link.LinkType == means).Select(link => link.To))
            .Where(meaning => !won.Contains(meaning)));
    }

    // Records the pattern that stated each fact (statedBy), so its evidence can be traced later.
    private void RecordSource(IEnumerable<Link> facts, Thought pattern)
    {
        Thought statedBy = theUKS.GetOrAddThought("statedBy", "LinkType");
        foreach (Link fact in facts) fact.AddLink(statedBy, pattern);
    }
}
