/*
 * Brain Simulator Thought
 *
 * Copyright (c) 2026 Charles Simon
 *
 * This file is part of Brain Simulator Thought and is licensed under
 * the MIT License. You may use, copy, modify, merge, publish, distribute,
 * sublicense, and/or sell copies of this software under the terms of
 * the MIT License.
 *
 * See the LICENSE file in the project root for full license information.
 */

using UKS.Helpers;

namespace UKS.Agents;

/// <summary>
/// Recognition: one engine for every stage (RECOGNITION.md). A stage is data: the template set it uses
/// (usesTemplates, a class whose descendants have patterns), how a template links its pattern
/// (patternLink: spelled for a word, hasWords for a sentence template), optionally a boundary element
/// (boundedBy: c:sp between words), what a template yields (resultLink: none means the template itself,
/// as a word is what its spelling recognizes), what else it may stand for, weighted (alternativeLink: 's
/// stands for the possessive marker, is or has), and the property of templates that attach to what precedes
/// them inside a run (attachedBy: "Fido's" is fido + 's). Recognizing an input sequence records every match on the
/// input itself, as links: its first input element startsMatch the template, and that link endsAt the last input
/// element; the endsAt link is the match, holding its weighted results (yields). The walk a match was read with is
/// recorded as fills links, from each input element or inner match to the pattern element it fills, each tagged
/// inMatch the match (RecordWalk); a match's parts are the inner matches among them. The engine knows no language:
/// it reads only structure and properties.
/// </summary>
public static class RecognitionAgents
{
    private static readonly string[] StageLinks =
        ["usesTemplates", "patternLink", "boundedBy", "resultLink", "alternativeLink", "attachedBy", "rewriteLink", "reentersStage", "headedBy", "modifierClass",
         "valueLink", "modifierLink", "restrictedBy", "guessedValue", "guessableAs", "closedProperty", "contextLink",
         "spanningClass", "clauseClass", "joinedBy"];

    private static readonly string[] MatchLinks = ["startsMatch", "endsAt", "yields", "rewrittenAs", "hasHead", "fills", "inMatch"];

    /// <summary>
    /// Creates the recognition vocabulary: recognitionStage, the stage link types and the link types a match is
    /// recorded with.
    /// </summary>
    public static void EnsureRecognitionStructure(this UKS store)
    {
        // Made if missing, never given another parent: a host may keep them elsewhere (ModuleInterpret: fills and
        // inMatch among its reading links).
        if (store.Labeled("recognitionStage") is null) store.GetOrAddThought("recognitionStage", "Abstract");
        // The link types: a stage's (stageLink) and a match record's (matchLink), under recognitionLink.
        if (store.Labeled("recognitionLink") is null) store.GetOrAddThought("recognitionLink", "LinkType");
        foreach (var (group, linkTypes) in new[] { ("stageLink", StageLinks), ("matchLink", MatchLinks) })
        {
            if (store.Labeled(group) is null) store.GetOrAddThought(group, "recognitionLink");
            foreach (string linkType in linkTypes)
                if (store.Labeled(linkType) is null) store.GetOrAddThought(linkType, group);
        }
    }

    /// <summary>
    /// Defines a stage as data (or returns the one already so labeled, its links replaced).
    /// </summary>
    /// <param name="label">The stage's label.</param>
    /// <param name="templates">The template set: the descendants of this class that have a pattern.</param>
    /// <param name="patternLink">The link type from a template to its pattern sequence.</param>
    /// <param name="boundary">Optional: the element (or class of elements) that bounds a template's match.</param>
    /// <param name="resultLink">Optional: the link type from a template to what it yields; else the template itself.</param>
    /// <param name="alternativeLink">
    /// Optional: the link type from a template to what it stands for, weighted; a template that has such links
    /// yields those instead.
    /// </param>
    /// <param name="attachedBy">
    /// Optional, for a bounded stage: the property of templates that attach to the template matched before them
    /// inside one run; a run no template matches whole is then read as a host and an attached template.
    /// </param>
    /// <param name="rewriteLink">
    /// Optional: a template's pattern is matched at the end of a span (RecognizeSpan), and what precedes it,
    /// followed by the template's rewrite (this link's sequence, its wildcards bound as in the pattern), is
    /// looked up whole by <paramref name="reentersStage"/>: "ponies" is "po" + "nies" (yAfterConsonant: base
    /// ending ??.consonant y), so the stem "pony".
    /// </param>
    /// <param name="reentersStage">The stage a rewritten span is looked up by (with rewriteLink).</param>
    /// <param name="headRole">
    /// Optional, for a walked stage: the role of a pattern element that heads its template. A match then
    /// also fills an element of its head's class: "is not" (headed by "is") stands where a copula does.
    /// </param>
    /// <param name="modifierClass">
    /// Optional: the class of what modifies an input element (ModuleInterpret: inflection). A pattern
    /// element's parent of that class is a modifier it requires (??.actionVerb.presentParticiple), not a
    /// class its input must be of.
    /// </param>
    /// <param name="values">
    /// Optional, for a walked stage, how its input elements are read: the link type to what else an element
    /// could be, weighted (ValueLink; tried after its own value, strongest first); the link type to the
    /// modifier it is read with (ModifierLink; on the element for its own value, on the link for another);
    /// the link type from a modifier to the class it modifies (RestrictedBy); and guessing: a value of
    /// GuessedValue is one whose class is not known yet, so it fits an element only if every class the
    /// element names is GuessableAs and none has the ClosedProperty (articles and auxiliaries are not
    /// guessed), and its modifier, if it restricts the class, allows one of them ("horses" as a new noun's
    /// plural fills only a noun's place).
    /// </param>
    public static Thought DefineRecognitionStage(this UKS store, string label, Thought templates, Thought patternLink,
        Thought? boundary = null, Thought? resultLink = null, Thought? alternativeLink = null, Thought? attachedBy = null,
        Thought? rewriteLink = null, Thought? reentersStage = null, Thought? headRole = null, Thought? modifierClass = null,
        StageValues? values = null, StagePasses? passes = null)
    {
        ArgumentNullException.ThrowIfNull(templates);
        ArgumentNullException.ThrowIfNull(patternLink);
        store.EnsureRecognitionStructure();
        Thought stage = store.GetOrAddThought(label, "recognitionStage")!;
        foreach (string linkType in StageLinks)
            foreach (Link old in stage.LinksTo.Where(link => link.LinkType?.Label == linkType).ToList())
                stage.RemoveLink(old);
        stage.AddLink("usesTemplates", templates);
        stage.AddLink("patternLink", patternLink);
        if (boundary is not null) stage.AddLink("boundedBy", boundary);
        if (resultLink is not null) stage.AddLink("resultLink", resultLink);
        if (alternativeLink is not null) stage.AddLink("alternativeLink", alternativeLink);
        if (attachedBy is not null) stage.AddLink("attachedBy", attachedBy);
        if (rewriteLink is not null) stage.AddLink("rewriteLink", rewriteLink);
        if (reentersStage is not null) stage.AddLink("reentersStage", reentersStage);
        if (headRole is not null) stage.AddLink("headedBy", headRole);
        if (modifierClass is not null) stage.AddLink("modifierClass", modifierClass);
        if (values?.ValueLink is not null) stage.AddLink("valueLink", values.ValueLink);
  
        if (values?.ModifierLink is not null) stage.AddLink("modifierLink", values.ModifierLink);
        if (values?.RestrictedBy is not null) stage.AddLink("restrictedBy", values.RestrictedBy);
        if (values?.GuessedValue is not null) stage.AddLink("guessedValue", values.GuessedValue);
        if (values?.GuessableAs is not null) stage.AddLink("guessableAs", values.GuessableAs);
        if (values?.ClosedProperty is not null) stage.AddLink("closedProperty", values.ClosedProperty);
        if (values?.ContextLink is not null) stage.AddLink("contextLink", values.ContextLink);
        if (passes?.SpanningClass is not null) stage.AddLink("spanningClass", passes.SpanningClass);
        foreach (Thought clauseClass in passes?.ClauseClasses ?? []) stage.AddLink("clauseClass", clauseClass);
        if (passes?.JoinedBy is not null) stage.AddLink("joinedBy", passes.JoinedBy);
        return stage;
    }

    /// <summary>
    /// How a walked stage spans its input (DefineRecognitionStage, passes): a template directly under
    /// SpanningClass reads the whole input (a sentence template: from the first word to the last). If nothing
    /// covers the input, a second pass lets a template of a ClauseClass span instead from the first element,
    /// or one right after an element whose value has the JoinedBy property, to the last, or one right before
    /// such an element ("Fido is green | and | Fido is hungry").
    /// </summary>
    public sealed record StagePasses(Thought? SpanningClass = null, IReadOnlyList<Thought>? ClauseClasses = null, Thought? JoinedBy = null);

    /// <summary>
    /// How a walked stage reads its input elements (DefineRecognitionStage, values). ContextLink: what a template
    /// or a value belongs to (inLanguage: english, french); a template in a context takes only values and inner
    /// matches in no context or in the same one, so every language's templates read the input in parallel and
    /// only those whose words it has survive; a rewriting stage's rules are taken in a context (Produce).
    /// </summary>
    public sealed record StageValues(Thought? ValueLink = null, Thought? ModifierLink = null, Thought? RestrictedBy = null,
        Thought? GuessedValue = null, Thought? GuessableAs = null, Thought? ClosedProperty = null, Thought? ContextLink = null);

    // A stage as read from its links.
    private sealed record Stage(Thought Templates, Thought PatternLink, Thought? Boundary, Thought? ResultLink,
        Thought? AlternativeLink, Thought? AttachedBy, Thought? RewriteLink, Thought? ReentersStage, Thought? HeadRole,
        Thought? ModifierClass, StageValues Values, StagePasses Passes);

    private static Stage Read(Thought stage) => new(
        stage.GetTargetOfFirstLinkOfType("usesTemplates")
            ?? throw new ArgumentException("A stage names its templates (usesTemplates).", nameof(stage)),
        stage.GetTargetOfFirstLinkOfType("patternLink")
            ?? throw new ArgumentException("A stage names its pattern link (patternLink).", nameof(stage)),
        stage.GetTargetOfFirstLinkOfType("boundedBy"),
        stage.GetTargetOfFirstLinkOfType("resultLink"),
        stage.GetTargetOfFirstLinkOfType("alternativeLink"),
        stage.GetTargetOfFirstLinkOfType("attachedBy"),
        stage.GetTargetOfFirstLinkOfType("rewriteLink"),
        stage.GetTargetOfFirstLinkOfType("reentersStage"),
        stage.GetTargetOfFirstLinkOfType("headedBy"),
        stage.GetTargetOfFirstLinkOfType("modifierClass"),
        new StageValues(stage.GetTargetOfFirstLinkOfType("valueLink"), stage.GetTargetOfFirstLinkOfType("modifierLink"),
            stage.GetTargetOfFirstLinkOfType("restrictedBy"), stage.GetTargetOfFirstLinkOfType("guessedValue"),
            stage.GetTargetOfFirstLinkOfType("guessableAs"), stage.GetTargetOfFirstLinkOfType("closedProperty"),
            stage.GetTargetOfFirstLinkOfType("contextLink")),
        new StagePasses(stage.GetTargetOfFirstLinkOfType("spanningClass"),
            stage.LinksTo.Where(link => link.LinkType?.Label == "clauseClass" && link.To is not null).Select(link => link.To!).ToList(),
            stage.GetTargetOfFirstLinkOfType("joinedBy")));

    /// <summary>
    /// Recognizes an input sequence with a stage: every match of every template in the stage's set is
    /// recorded. Matches an earlier reading left on the input (input sequences are shared when identical)
    /// are removed first. In a bounded stage, each run of elements between boundaries is looked up whole by
    /// the UKS activation search, never by walking every template; where templates attach (attachedBy), the
    /// end of a run that such a template spells is looked up too, and the rest of the run before it.
    /// Otherwise the activation search finds the templates matching from each element (TemplatesAt, since
    /// 2026-12-23; until then templates were walked): a pattern element takes the input element itself (a
    /// literal: that value; a wildcard: a value of all its classes, an inflection class read with the value) or
    /// a match recorded there whose template, or its head, is of the element's class, until nothing new is found.
    /// What the search can't know (the template's language, WalkRules.Accepts) is checked on each step of a walk
    /// it finds.
    /// </summary>
    /// <param name="rules">For a walked stage: what the host still decides (WalkRules).</param>
    /// <param name="lookForClauses">For a walked stage with clause classes: whether the clause pass may run.</param>
    /// <returns>The matches, by the input element they start at, in input order.</returns>
    public static IReadOnlyList<Thought> Recognize(this UKS store, Thought stage, SeqElement first, WalkRules? rules = null,
        bool lookForClauses = true)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(first);
        store.EnsureRecognitionStructure();
        Stage data = Read(stage);
        ClearMatches(first, null, data);
        if (data.Boundary is not null) RecognizeRuns(store, first, data);
        else
        {
            RecognizeByTemplates(store, first, data, rules ?? new WalkRules(), lookForClauses);
            if (SearchComparison is not null) CompareWalkWithSearch(store, first, data, rules ?? new WalkRules());
        }
        var matches = new List<Thought>();
        for (SeqElement? element = first; element is not null; element = element.NXT)
            matches.AddRange(MatchesAt(element));
        return matches;
    }

    /// <summary>
    /// The runs of a bounded stage's input between its boundaries, each with the matches covering the whole
    /// run (none if nothing recognized it), in input order.
    /// </summary>
    public static IReadOnlyList<(SeqElement Start, SeqElement End, IReadOnlyList<Thought> Matches)> Runs(this UKS store,
        Thought stage, SeqElement first)
    {
        ArgumentNullException.ThrowIfNull(stage);
        Stage data = Read(stage);
        Thought boundary = data.Boundary
            ?? throw new ArgumentException("Only a bounded stage has runs (boundedBy).", nameof(stage));
        var runs = new List<(SeqElement, SeqElement, IReadOnlyList<Thought>)>();
        foreach (var (start, end) in RunsBetween(first, boundary))
            runs.Add((start, end, Covering(start, end, data)));
        return runs;
    }

    /// <summary>
    /// What a bounded stage recognized, piece by piece, in input order: each run matched whole is one piece;
    /// a run matched only as a host followed by an attached template (attachedBy) is two, the host's (with no
    /// matches if nothing recognized it: "Spot's" with Spot not known) and the attached template's; any other
    /// run is one piece with no matches. Run counts the runs, so pieces of one run share it.
    /// </summary>
    public static IReadOnlyList<(SeqElement Start, SeqElement End, IReadOnlyList<Thought> Matches, int Run)> Pieces(
        this UKS store, Thought stage, SeqElement first)
    {
        ArgumentNullException.ThrowIfNull(stage);
        Stage data = Read(stage);
        if (data.Boundary is null) throw new ArgumentException("Only a bounded stage has pieces (boundedBy).", nameof(stage));
        var pieces = new List<(SeqElement, SeqElement, IReadOnlyList<Thought>, int)>();
        int run = 0;
        foreach (var (start, end) in RunsBetween(first, data.Boundary))
        {
            IReadOnlyList<Thought> whole = Covering(start, end, data);
            (SeqElement before, SeqElement attached, IReadOnlyList<Thought> matches)? split = whole.Count > 0 || data.AttachedBy is null
                ? null : Attachments(start, end, data).Cast<(SeqElement, SeqElement, IReadOnlyList<Thought>)?>().FirstOrDefault();
            if (split is var (before, attached, matches))
            {
                pieces.Add((start, before, Covering(start, before, data), run));
                pieces.Add((attached, end, matches, run));
            }
            else pieces.Add((start, end, whole, run));
            run++;
        }
        return pieces;
    }

    /// <summary>
    /// Recognizes one span of an input with a rewriting stage (rewriteLink): each template whose pattern ends the
    /// span, with the rest of the span followed by the template's rewrite spelling what the reentered stage
    /// recognizes ("dogs": sDefault's pattern s, the rest "dog", recognized as w:dog), is recorded as a match of
    /// the whole span, yielding the template's results (resultLink, inherited) and rewrittenAs what was
    /// recognized. Nothing is stored for a rewrite nothing recognizes. Matches of this stage an earlier
    /// reading left on the span are removed first.
    /// </summary>
    /// <returns>The matches of the span.</returns>
    public static IReadOnlyList<Thought> RecognizeSpan(this UKS store, Thought stage, SeqElement start, SeqElement end)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        store.EnsureRecognitionStructure();
        Stage data = Read(stage);
        if (data.RewriteLink is null || data.ReentersStage is null)
            throw new ArgumentException("Only a rewriting stage recognizes a span (rewriteLink, reentersStage).", nameof(stage));
        ClearMatches(start, end, data);
        foreach (Rewrite rewrite in Rewrites(store, data, start, end).Where(rewrite => rewrite.Recognized.Count > 0))
            RecordMatch(store, start, rewrite.Template, end, data, rewrite.Recognized);
        return Covering(start, end, data);
    }

    /// <summary>
    /// One way a rewriting stage's template reads a span: the template, what it yields (resultLink, inherited),
    /// the rewritten values (the rest of the span followed by the rewrite), and what the reentered stage
    /// recognizes in them (none: a new word, if one is guessed).
    /// </summary>
    public sealed record Rewrite(Thought Template, IReadOnlyList<Thought> Results, IReadOnlyList<Thought> Values, IReadOnlyList<Thought> Recognized);

    /// <summary>
    /// Every way a rewriting stage's templates read a span, recognized or not, the more specific template
    /// first: a template before its ancestors, then the one whose pattern is longer ("horses": sAfterS before
    /// sDefault). Nothing is recorded.
    /// </summary>
    public static IReadOnlyList<Rewrite> Rewrites(this UKS store, Thought stage, SeqElement start, SeqElement end, Thought? context = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(end);
        Stage data = Read(stage);
        if (data.RewriteLink is null || data.ReentersStage is null)
            throw new ArgumentException("Only a rewriting stage rewrites a span (rewriteLink, reentersStage).", nameof(stage));
        return Rewrites(store, data, start, end, context);
    }

    private static List<Rewrite> Rewrites(UKS store, Stage data, SeqElement start, SeqElement end, Thought? context = null)
    {
        Stage host = Read(data.ReentersStage!);
        var letters = new List<Thought>();
        for (SeqElement element = start; ; element = element.NXT!)
        {
            if (element.VLU is Thought value) letters.Add(value);
            if (ReferenceEquals(element, end)) break;
        }
        var found = new List<(Rewrite rewrite, int length)>();
        foreach (Thought template in data.Templates.Descendants.Distinct().ToList())
        {
            if (template.GetTargetOfFirstLinkOfType(data.PatternLink) is not SeqElement pattern || !InContext(template, context, data)) continue;
            var bindings = new Dictionary<Thought, Thought>();
            List<Thought> patternValues = Values(store, pattern);
            if (MatchEnd(letters, patternValues, bindings) is not List<Thought> rest) continue;
            List<Thought> rewrite = template.GetTargetOfFirstLinkOfType(data.RewriteLink!) is SeqElement head ? Values(store, head) : [];
            if (Filled(rest, rewrite, bindings) is not List<Thought> rewritten || rewritten.Count == 0) continue;
            List<Thought> results = data.ResultLink is null ? [template] : Inherited(store, template, data.ResultLink).Select(result => result.Item1).ToList();
            var candidate = (new Rewrite(template, results, rewritten, Spelled(store, rewritten, host)), patternValues.Count);
            int before = found.FindIndex(other => MoreSpecific(candidate, other));
            found.Insert(before < 0 ? found.Count : before, candidate);
        }
        return found.Select(entry => entry.rewrite).ToList();

        static bool MoreSpecific((Rewrite rewrite, int length) one, (Rewrite rewrite, int length) other) =>
            !ReferenceEquals(one.rewrite.Template, other.rewrite.Template) && !other.rewrite.Template.HasAncestor(one.rewrite.Template) &&
            (one.rewrite.Template.HasAncestor(other.rewrite.Template) || one.length > other.length);
    }

    /// <summary>What a rewriting stage produces forward (Produce): the template that rewrote, and the values.</summary>
    public sealed record Produced(Thought Template, IReadOnlyList<Thought> Values);

    /// <summary>
    /// A rewriting stage run forward (generation, and the check that a reading is what generation would
    /// say): from the top of the template tree, at each level the template yielding the result (resultLink,
    /// inherited) whose rewrite ends the values (absent: it ends any) is taken, of siblings both matching the
    /// one with the longer rewrite, until none below matches: a child is an exception to its parent, so the
    /// deepest wins. Its rewrite is replaced by its pattern, wildcards bound as in the rewrite ("pony": y
    /// after the consonant n becomes "n i e s", by yAfterConsonant under sDefault). Null if no template
    /// yields the result.
    /// </summary>
    public static Produced? Produce(this UKS store, Thought stage, IReadOnlyList<Thought> values, Thought result, Thought? context = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(result);
        Stage data = Read(stage);
        if (data.RewriteLink is null)
            throw new ArgumentException("Only a rewriting stage produces (rewriteLink).", nameof(stage));
        List<Thought> input = values.ToList();
        (Thought template, List<Thought> rest, Dictionary<Thought, Thought> bindings)? chosen = null;
        IEnumerable<Thought> candidates = data.Templates.Children;
        while (true)
        {
            (Thought template, List<Thought> rest, Dictionary<Thought, Thought> bindings, int length)? next = null;
            foreach (Thought candidate in candidates)
            {
                if (data.ResultLink is not null && !Inherited(store, candidate, data.ResultLink).Any(entry => ReferenceEquals(entry.Item1, result)))
                    continue;
                if (!InContext(candidate, context, data)) continue;
                List<Thought> rewrite = candidate.GetTargetOfFirstLinkOfType(data.RewriteLink) is SeqElement head ? Values(store, head) : [];
                var bindings = new Dictionary<Thought, Thought>();
                List<Thought>? rest = rewrite.Count == 0 ? input : MatchEnd(input, rewrite, bindings);
                if (rest is null || next is not null && rewrite.Count <= next.Value.length) continue;
                next = (candidate, rest, bindings, rewrite.Count);
            }
            if (next is not var (template, restOf, bound, _)) break;
            chosen = (template, restOf, bound);
            candidates = template.Children;
        }
        if (chosen is not var (rule, kept, binding)) return null;
        List<Thought> pattern = rule.GetTargetOfFirstLinkOfType(data.PatternLink) is SeqElement first ? Values(store, first) : [];
        return Filled(kept, pattern, binding) is List<Thought> produced ? new Produced(rule, produced) : null;
    }

    /// <summary>What a rewriting stage's match recognized in its rewritten span (w:dog for "dogs").</summary>
    public static IReadOnlyList<Thought> RewrittenAs(Thought match) =>
        match.LinksTo.Where(link => link.LinkType?.Label == "rewrittenAs" && link.To is not null).Select(link => link.To!).ToList();

    /// <summary>
    /// The matches recorded as starting at an input element, template by template in the order first recorded: each
    /// is the link [[element → startsMatch → template] → endsAt → last element].
    /// </summary>
    public static IEnumerable<Thought> MatchesAt(SeqElement element)
    {
        var matches = new List<Thought>();
        foreach (Link span in element.LinksTo)
        {
            if (span.LinkType?.Label != "startsMatch" || span.To is null) continue;
            foreach (Link end in span.LinksTo)
                if (end.LinkType?.Label == "endsAt" && end.To is not null) matches.Add(end);
        }
        return matches;
    }

    // The link a match hangs on, [first element → startsMatch → template], if the Thought is a match.
    private static Link? SpanOf(Thought match) =>
        match is Link { From: Link span } end && end.LinkType?.Label == "endsAt" && span.LinkType?.Label == "startsMatch" ? span : null;

    /// <summary>The template a match is of.</summary>
    public static Thought? TemplateOf(Thought match) => SpanOf(match)?.To;

    /// <summary>The first input element a match covers.</summary>
    public static SeqElement? StartOf(Thought match) => SpanOf(match)?.From as SeqElement;

    /// <summary>The last input element a match covers.</summary>
    public static SeqElement? EndOf(Thought match) => SpanOf(match) is null ? null : ((Link)match).To as SeqElement;

    /// <summary>
    /// The templates the activation search finds starting at an input element and matched to their last element, each
    /// with the input element its match ends at and its walk: for each pattern element, what filled it (an input
    /// element, or a match recorded on the input) and the last input element that covers. The caller loops over the
    /// start elements. The search options should hold allowWildcards; for matches to fill elements, they link spanLink
    /// to startsMatch and spanEndLink to endsAt (a match's template stands for it, so ??.nounPhrase takes a match of a
    /// nounPhrase template). Only templates under templateClass count, if given (the search also finds other
    /// sequences, the input's own among them), and only walks each of whose steps accepts allows, if given (the
    /// template, the pattern element, its filler and the value taken: what the search doesn't know, such as the
    /// template's language). Each step of a walk gives the value taken too.
    /// </summary>
    public static List<(Thought Template, SeqElement End, IReadOnlyList<(SeqElement Element, Thought Value, Thought Filler, SeqElement Last)> Walk)> TemplatesAt(
        this UKS store, SeqElement start, Thought searchOptions, Thought? templateClass = null,
        Func<Thought, SeqElement, Thought, Thought, bool>? accepts = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(searchOptions);
        var found = new List<(Thought, SeqElement, IReadOnlyList<(SeqElement, Thought, Thought, SeqElement)>)>();
        var results = store.FindPatternSpansByActivation(start, searchOptions);
        foreach (var (pattern, end, steps) in results)
        {
            SeqElement head = pattern.FRST ?? pattern;
            foreach (Link link in head.LinksFrom)
            {
                if (link.LinkType?.Label != "hasWords" || link.From is not Thought template) continue;
                if (templateClass is not null && !template.HasAncestor(templateClass)) continue;
                bool allowed = true;
                if (accepts is not null)
                    foreach (var (element, value, filler, _) in steps)
                        if (!accepts(template, element, filler, value)) allowed = false;
                if (allowed) found.Add((template, end, steps));
            }
        }
        return found;
    }

    /// <summary>Whether a Thought is a recorded match.</summary>
    public static bool IsMatch(Thought thought) => SpanOf(thought) is not null;

    /// <summary>
    /// Changes whenever a match is recorded or removed anywhere, so a host may remember what it worked out from the
    /// matches until it changes.
    /// </summary>
    public static int MatchVersion { get; private set; }

    /// <summary>What a match yields, strongest first (stable for equal weights).</summary>
    public static IReadOnlyList<(Thought Result, float Weight)> ResultsOf(Thought match) =>
        match.LinksTo.Where(link => link.LinkType?.Label == "yields" && link.To is not null)
            .Select(link => (link.To!, link.Weight)).OrderByDescending(result => result.Weight).ToList();

    // A stage's matches from one element to another.
    private static IReadOnlyList<Thought> Covering(SeqElement start, SeqElement end, Stage stage) =>
        MatchesAt(start).Where(match => ReferenceEquals(EndOf(match), end) && TemplateOf(match)?.HasAncestor(stage.Templates) == true).ToList();

    #region Bounded stages

    private static void RecognizeRuns(UKS store, SeqElement first, Stage stage)
    {
        HashSet<Thought> attachedStarts = stage.AttachedBy is null ? [] : AttachedStarts(store, stage);
        foreach (var (start, end) in RunsBetween(first, stage.Boundary!))
        {
            Lookup(store, start, end, stage, null);
            if (stage.AttachedBy is null) continue;
            // The end of the run an attached template spells ("'s" in "fido's"), and the host before it.
            SeqElement before = start;
            for (SeqElement? element = start.NXT; element is not null && !ReferenceEquals(before, end); before = element, element = element.NXT)
                if (element.VLU is Thought value && attachedStarts.Contains(value) && Lookup(store, element, end, stage, stage.AttachedBy))
                    Lookup(store, start, before, stage, null);
        }
    }

    // Records each template whose pattern is exactly the elements from start to end (only templates with the
    // property, if given); true if any was found.
    private static bool Lookup(UKS store, SeqElement start, SeqElement end, Stage stage, Thought? property)
    {
        var values = new List<Thought?>();
        for (SeqElement element = start; ; element = element.NXT!)
        {
            values.Add(element.VLU);
            if (ReferenceEquals(element, end)) break;
        }
        bool found = false;
        foreach (var (head, confidence) in store.FindSequencesByActivation(start, "ExactSequenceSearch", last: end))
        {
            if (confidence < 1 || !store.EnumerateSequenceElements(head).Select(element => element.VLU).SequenceEqual(values))
                continue;
            foreach (Thought template in store.GetReferringThoughts(head, stage.PatternLink)
                .Where(owner => owner.HasAncestor(stage.Templates) && (property is null || owner.HasProperty(property))))
            {
                RecordMatch(store, start, template, end, stage);
                found = true;
            }
        }
        return found;
    }

    // The templates of a stage whose pattern is exactly these values.
    private static List<Thought> Spelled(UKS store, List<Thought> values, Stage stage)
    {
        var found = new List<Thought>();
        foreach (var (head, confidence) in store.FindSequencesByActivation(values, "ExactSequenceSearch"))
            if (confidence >= 1 && store.EnumerateSequenceElements(head).Select(element => element.VLU).SequenceEqual(values))
                found.AddRange(store.GetReferringThoughts(head, stage.PatternLink)
                    .Where(owner => owner.HasAncestor(stage.Templates) && !found.Contains(owner)));
        return found;
    }

    private static List<Thought> Values(UKS store, SeqElement head) =>
        store.EnumerateSequenceElements(head).Select(element => element.VLU).OfType<Thought>().ToList();

    // Binds a pattern to the end of a sequence of values, last element first: a literal must be that value; a
    // wildcard takes a value of its classes, and the same value wherever it recurs (bindings).
    // Returns what precedes the pattern, or null if the values don't end so.
    private static List<Thought>? MatchEnd(List<Thought> values, List<Thought> pattern, Dictionary<Thought, Thought> bindings)
    {
        if (pattern.Count == 0 || pattern.Count > values.Count) return null;
        int offset = values.Count - pattern.Count;
        for (int i = pattern.Count - 1; i >= 0; i--)
            if (!Accepts(pattern[i], values[offset + i], bindings)) return null;
        return values.Take(offset).ToList();
    }

    private static bool Accepts(Thought element, Thought value, Dictionary<Thought, Thought> bindings)
    {
        if (!UKS.IsWildcard(element)) return ReferenceEquals(element, value);
        if (bindings.TryGetValue(element, out Thought? bound)) return ReferenceEquals(bound, value);
        if (!element.Parents.Where(parent => !UKS.IsWildcard(parent)).All(parent => value.HasAncestor(parent))) return false;
        bindings[element] = value;
        return true;
    }

    // What precedes a pattern followed by a rewrite, its wildcards replaced by the values they were bound to;
    // null if one is unbound.
    private static List<Thought>? Filled(List<Thought> rest, List<Thought> rewrite, Dictionary<Thought, Thought> bindings)
    {
        var values = new List<Thought>(rest);
        foreach (Thought element in rewrite)
        {
            if (!UKS.IsWildcard(element)) values.Add(element);
            else if (bindings.TryGetValue(element, out Thought? value)) values.Add(value);
            else return null;
        }
        return values;
    }

    // The first values of the patterns of the templates that attach: only there can one start inside a run.
    private static HashSet<Thought> AttachedStarts(UKS store, Stage stage) =>
        stage.AttachedBy!.LinksFrom.Where(link => link.LinkType?.Label == "hasProperty" && link.From is not null)
            .SelectMany(link => link.From!.Descendants.Prepend(link.From!))
            .Select(template => template.GetTargetOfFirstLinkOfType(stage.PatternLink) as SeqElement)
            .Select(pattern => store.EnumerateSequenceElements(pattern).FirstOrDefault()?.VLU)
            .OfType<Thought>().ToHashSet();

    // Within a run: each place an attached template's match ends it, with the element before that place,
    // earliest (longest attached template) first.
    private static IEnumerable<(SeqElement Before, SeqElement Attached, IReadOnlyList<Thought> Matches)> Attachments(
        SeqElement start, SeqElement end, Stage stage)
    {
        for (SeqElement before = start; !ReferenceEquals(before, end) && before.NXT is SeqElement element; before = element)
        {
            List<Thought> attached = Covering(element, end, stage).Where(match => TemplateOf(match)?.HasProperty(stage.AttachedBy!) == true).ToList();
            if (attached.Count > 0) yield return (before, element, attached);
        }
    }

    // The runs of elements between boundaries (a boundary is the element, or of its class).
    private static IEnumerable<(SeqElement Start, SeqElement End)> RunsBetween(SeqElement first, Thought boundary)
    {
        for (SeqElement? start = first; start is not null;)
        {
            if (IsBoundary(start, boundary)) { start = start.NXT; continue; }
            SeqElement end = start;
            while (end.NXT is SeqElement next && !IsBoundary(next, boundary)) end = next;
            yield return (start, end);
            start = end.NXT;
        }
    }

    private static bool IsBoundary(SeqElement element, Thought boundary) =>
        element.VLU is Thought value && (ReferenceEquals(value, boundary) || value.HasAncestor(boundary));

    #endregion

    #region Walking templates

    // Walks every template from every input element until nothing new is found, the stronger templates
    // first. A spanning template reads the whole input (StagePasses), or, once nothing covers it, a clause
    // of it. A lone guessed element (a guess no other match starts at, read only by one-element templates)
    // is not read alone until nothing else is found: a longer match may cover it (and then it is not read
    // alone at all); one right after a joining element (a clause's start) before the clause pass, the rest
    // after it.
    private static void RecognizeByTemplates(UKS store, SeqElement first, Stage stage, WalkRules rules, bool lookForClauses)
    {
        List<(Thought template, SeqElement pattern)> templates = stage.Templates.Descendants.Distinct()
            .Select(template => (template, pattern: template.GetTargetOfFirstLinkOfType(stage.PatternLink) as SeqElement))
            .Where(entry => entry.pattern is not null && rules.Reads?.Invoke(entry.template) != false).Select(entry => (entry.template, entry.pattern!))
            .OrderByDescending(entry => entry.template.Weight).ToList();
        var reads = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        var patterns = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance);
        foreach (var (template, pattern) in templates)
        {
            reads.Add(template);
            patterns.Add(pattern.FRST ?? pattern);
        }
        Thought options = SearchOptionsOf(store, stage);
        // No template changes while an input is recognized: the search reads its options, wildcards and seeds once, and
        // starts only the templates the host reads (WalkRules.Reads).
        store.BeginSearchSession(options, patterns);
        try { RecognizeBySearching(store, first, stage, rules, lookForClauses, templates, reads, options); }
        finally { store.EndSearchSession(); }
    }

    private static void RecognizeBySearching(UKS store, SeqElement first, Stage stage, WalkRules rules, bool lookForClauses,
        List<(Thought template, SeqElement pattern)> templates, HashSet<Thought> reads, Thought options)
    {
        HashSet<SeqElement> clauseStarts = ClauseStarts(first, stage);
        bool allowLoneGuesses = false, allowLoneGuessesAtClauseStarts = false, allowClauses = false;
        bool added;
        do
        {
            added = false;
            bool deferred = false, deferredAtClauseStart = false;
            for (SeqElement? start = first; start is not null; start = start.NXT)
            {
                // Every template the search finds from here: each distinct end, with a walk.
                // Every template the search finds from here: each distinct end, with every walk found for it.
                var found = new List<(Thought template, List<WalkStep> walk)>();
                var walksOf = new Dictionary<(Thought, SeqElement), List<IReadOnlyList<WalkStep>>>();
                foreach (var (template, walk) in SearchFrom(store, start, options, stage, rules, reads))
                {
                    bool spans = Spans(template, stage);
                    if (spans && !ReferenceEquals(start, first) && !(allowClauses && clauseStarts.Contains(start) && IsClause(template, stage)))
                        continue;
                    SeqElement end = walk[^1].Last;
                    if (spans && end.NXT is SeqElement after && !(allowClauses && (Joins(after, stage) || StartsJoiningMatch(after, stage)) && IsClause(template, stage)))
                        continue;
                    if (walksOf.TryGetValue((template, end), out var walks)) walks.Add(walk);
                    else
                    {
                        walksOf[(template, end)] = [walk];
                        found.Add((template, walk));
                    }
                }
                if (found.Count > 0 && !ReferenceEquals(start, first) && IsLoneGuess(start, found, stage))
                {
                    bool atClauseStart = clauseStarts.Contains(start);
                    if (IsInAMatch(first, start)) found.Clear();
                    else if (!allowLoneGuesses && !(allowLoneGuessesAtClauseStarts && atClauseStart))
                    {
                        deferred = true;
                        deferredAtClauseStart |= atClauseStart;
                        found.Clear();
                    }
                }
                foreach (var (template, walk) in found)
                {
                    SeqElement end = walk[^1].Last;
                    added |= RecordMatch(store, start, template, end, stage);
                    // The host binds the match's meaning at once, from one of its walks (its inner matches were
                    // recorded, and bound, before it); a match found again may have a better walk now (an inner
                    // reading recorded since).
                    if (rules.Bind is not null && MatchOf(start, template, end) is Thought match) rules.Bind(match, walksOf[(template, end)]);
                }
            }
            if (added) allowLoneGuesses = false;
            else if (deferredAtClauseStart && !allowLoneGuessesAtClauseStarts) allowLoneGuessesAtClauseStarts = added = true;
            else if (lookForClauses && !allowClauses && stage.Passes.ClauseClasses?.Count > 0 && HasJoining(first, stage) && !IsCovered(first, stage, rules))
            {
                allowClauses = added = true;
                // The phrases read so far may join clauses too ("One day" before "a dog barked").
                clauseStarts = ClauseStarts(first, stage);
            }
            else if (deferred && !allowLoneGuesses) allowLoneGuesses = added = true;
        } while (added);
    }

    // The match of a template from an input element to another, if recorded.
    private static Thought? MatchOf(SeqElement start, Thought template, SeqElement end)
    {
        foreach (Thought match in MatchesAt(start))
            if (ReferenceEquals(TemplateOf(match), template) && ReferenceEquals(EndOf(match), end)) return match;
        return null;
    }

    // The templates the activation search finds from an input element (TemplatesAt), each with its walk as walk
    // steps; what the search doesn't know is checked on each step (StepAccepted). The heads of the matches recorded
    // so far are found first: the search reads them (hasHead).
    private static List<(Thought Template, List<WalkStep> Walk)> SearchFrom(UKS store, SeqElement start, Thought options, Stage stage,
        WalkRules rules, HashSet<Thought> reads)
    {
        for (SeqElement? element = start; element is not null; element = element.NXT)
            foreach (Thought match in MatchesAt(element)) Head(match, stage, rules);
        var walks = new List<(Thought, List<WalkStep>)>();
        var found = store.TemplatesAt(start, options, stage.Templates,
            (template, element, filler, value) => StepAccepted(template, element, filler, value, stage, rules));
        foreach (var (template, _, steps) in found)
        {
            if (!reads.Contains(template)) continue;
            var walk = new List<WalkStep>();
            foreach (var (element, _, filler, last) in steps)
            {
                if (filler is SeqElement word) walk.Add(new WalkStep(element, word, last, null));
                else if (StartOf(filler) is SeqElement first) walk.Add(new WalkStep(element, first, last, filler));
            }
            if (walk.Count == steps.Count) walks.Add((template, walk));
        }
        return walks;
    }

    // What the search doesn't know: a value in the template's language (or none), and the host's own rules for a word
    // it takes (WalkRules.Accepts; not for a match, as in the walk).
    private static bool StepAccepted(Thought template, SeqElement element, Thought filler, Thought value, Stage stage, WalkRules rules)
    {
        if (!SameContext(value, template, stage)) return false;
        if (filler is SeqElement word && rules.Accepts?.Invoke(template, element, word, value) == false) return false;
        return true;
    }

    /// <summary>
    /// A diagnostic (design review phase 3, step e): when set, after a walked stage has recognized an input, the
    /// activation search (TemplatesAt) is run from each input element with the recorded matches as fillers, and each
    /// template whose ends differ from the walk's is reported: one line per template and start.
    /// </summary>
    public static Action<string>? SearchComparison { get; set; }

    private static void CompareWalkWithSearch(UKS store, SeqElement first, Stage stage, WalkRules rules)
    {
        bool Accepts(Thought template, SeqElement element, Thought filler, Thought value) =>
            StepAccepted(template, element, filler, value, stage, rules);
        Thought options = SearchOptionsOf(store, stage);
        var templates = new List<(Thought Template, SeqElement Pattern)>();
        foreach (Thought template in stage.Templates.Descendants.Distinct())
        {
            if (template.GetTargetOfFirstLinkOfType(stage.PatternLink) is not SeqElement pattern) continue;
            if (rules.Reads?.Invoke(template) == false) continue;
            templates.Add((template, pattern));
        }
        var words = new List<string>();
        for (SeqElement? element = first; element is not null; element = element.NXT) words.Add(element.VLU?.Label ?? "?");
        string input = string.Join(" ", words);
        // The walk finds a match's head when asked; the search reads it (hasHead), so every head is found first.
        for (SeqElement? start = first; start is not null; start = start.NXT)
            foreach (Thought match in MatchesAt(start)) Head(match, stage, rules);
        for (SeqElement? start = first; start is not null; start = start.NXT)
        {
            var searched = store.TemplatesAt(start, options, stage.Templates, Accepts);
            foreach (var (template, pattern) in templates)
            {
                var walkEnds = new List<SeqElement>();
                foreach (List<WalkStep> walk in WalksFrom(template, pattern, start, null, null, stage, rules))
                    if (!walkEnds.Contains(walk[^1].Last)) walkEnds.Add(walk[^1].Last);
                var searchEnds = new List<SeqElement>();
                foreach (var (found, end, _) in searched)
                    if (ReferenceEquals(found, template) && !searchEnds.Contains(end)) searchEnds.Add(end);
                var walkOnly = walkEnds.FindAll(end => !searchEnds.Contains(end));
                var searchOnly = searchEnds.FindAll(end => !walkEnds.Contains(end));
                if (walkOnly.Count == 0 && searchOnly.Count == 0) continue;
                SearchComparison?.Invoke($"{template.Label} at {start.VLU?.Label}: walk only [{Ends(walkOnly)}], search only [{Ends(searchOnly)}] | {input}");
            }
        }
    }

    private static string Ends(List<SeqElement> ends)
    {
        var labels = new List<string>();
        foreach (SeqElement end in ends) labels.Add(end.VLU?.Label ?? "?");
        return string.Join(", ", labels);
    }

    /// <summary>
    /// Makes ready what recognizing with a walked stage needs (its search options), so that reading the first input
    /// adds nothing to the store but the input.
    /// </summary>
    public static void PrepareStage(this UKS store, Thought stage) => SearchOptionsOf(store, Read(stage));

    // The search options a walked stage recognizes with, made once per store (outside the undo history): complete
    // matches from the start, wildcards, recorded matches as fillers (and their heads), and the stage's values:
    // other readings, modifiers, guesses.
    private static Thought SearchOptionsOf(UKS store, Stage stage)
    {
        if (store.Labeled("recognitionSearchOptions") is Thought made) return made;
        Thought options = null!;
        store.ChangeOutsideUndo(() => options = MakeSearchOptions(store, stage));
        return options;
    }

    private static Thought MakeSearchOptions(UKS store, Stage stage)
    {
        Thought options = store.GetOrAddThought("recognitionSearchOptions", "SearchOption")!;
        foreach (string property in new[] { "mustMatchFirst", "mustMatchLast", "allowWildcards", "allowTrailingInput" })
            options.AddLink("hasProperty", store.GetOrAddThought(property));
        options.AddLink("patternClass", stage.Templates);
        options.AddLink("spanLink", store.GetOrAddThought("startsMatch"));
        options.AddLink("spanEndLink", store.GetOrAddThought("endsAt"));
        if (stage.Values.GuessedValue is Thought guessed) options.AddLink("guessedValue", guessed);
        if (stage.Values.ValueLink is Thought valueLink) options.AddLink("valueLink", valueLink);
        if (stage.Values.ModifierLink is Thought modifierLink) options.AddLink("modifierLink", modifierLink);
        if (stage.ModifierClass is Thought modifierClass) options.AddLink("modifierClass", modifierClass);
        if (stage.HeadRole is not null) options.AddLink("headLink", store.GetOrAddThought("hasHead"));
        if (stage.Values.GuessableAs is Thought guessable) options.AddLink("guessableAs", guessable);
        if (stage.Values.ClosedProperty is Thought closed) options.AddLink("closedProperty", closed);
        if (stage.Values.RestrictedBy is Thought restrictedBy) options.AddLink("restrictedBy", restrictedBy);
        return options;
    }

    // A spanning template: directly under the stage's spanning class.
    private static bool Spans(Thought template, Stage stage) =>
        stage.Passes.SpanningClass is Thought spanning && template.Parents.Contains(spanning);

    private static bool IsClause(Thought template, Stage stage) =>
        stage.Passes.ClauseClasses?.Any(clauseClass => template.HasAncestor(clauseClass)) == true;

    private static bool Joins(SeqElement element, Stage stage) =>
        stage.Passes.JoinedBy is Thought joinedBy && element.VLU?.HasProperty(joinedBy) == true;

    // Whether the input has a joining element: one at the end ("Fido was in the yard yesterday") ends a
    // clause though no clause starts after it. A match of a joining template counts too ("One day").
    private static bool HasJoining(SeqElement first, Stage stage)
    {
        for (SeqElement? element = first; element is not null; element = element.NXT)
            if (Joins(element, stage) || JoiningMatchEnds(element, stage).Any()) return true;
        return false;
    }

    // Where a clause can start: the first element, and each one right after a joining element or right after
    // a recorded match of a template that joins clauses (a fixed phrase: "One day a dog barked").
    private static HashSet<SeqElement> ClauseStarts(SeqElement first, Stage stage)
    {
        var starts = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance) { first };
        for (SeqElement? element = first; element?.NXT is SeqElement next; element = next)
            if (Joins(element, stage)) starts.Add(next);
        for (SeqElement? element = first; element is not null; element = element.NXT)
            foreach (SeqElement end in JoiningMatchEnds(element, stage))
                if (end.NXT is SeqElement next) starts.Add(next);
        return starts;
    }

    // Whether a match of a template that joins clauses starts at an element: a clause may end right before it, as before
    // a joining element ("Fido is going to the yard | this afternoon").
    private static bool StartsJoiningMatch(SeqElement element, Stage stage) => JoiningMatchEnds(element, stage).Any();

    // The last elements of the matches starting at an element whose template joins clauses.
    private static IEnumerable<SeqElement> JoiningMatchEnds(SeqElement element, Stage stage) =>
        stage.Passes.JoinedBy is not Thought joinedBy ? [] :
            MatchesAt(element).Where(match => TemplateOf(match)?.HasProperty(joinedBy) == true)
                .Select(EndOf).OfType<SeqElement>();

    // Whether a match of the stage reads the input from its first element to its last, and settles it (WalkRules.Settles).
    private static bool IsCovered(SeqElement first, Stage stage, WalkRules rules)
    {
        SeqElement last = first;
        while (last.NXT is SeqElement next) last = next;
        foreach (Thought match in Covering(first, last, stage))
            if (rules.Settles?.Invoke(match) != false) return true;
        return false;
    }

    // A guess (StageValues.GuessedValue) no match starts at, read only by one-element templates.
    private static bool IsLoneGuess(SeqElement start, List<(Thought template, List<WalkStep> walk)> found, Stage stage) =>
        stage.Values.GuessedValue is Thought guessed && start.VLU?.HasAncestor(guessed) == true &&
        !MatchesAt(start).Any() && found.All(entry => entry.walk.Count == 1);

    // Whether a recorded match reads an element: one starting at or before it that ends at or after it.
    private static bool IsInAMatch(SeqElement first, SeqElement element)
    {
        for (SeqElement? start = first; start is not null; start = start.NXT)
        {
            if (MatchesAt(start).Any(match => EndOf(match) is SeqElement end && (ReferenceEquals(end, element) || Follows(end, element))))
                return true;
            if (ReferenceEquals(start, element)) return false;
        }
        return false;
    }

    /// <summary>
    /// One step of a walk: a pattern element filled by the input elements First..Last, either one element
    /// (Match null) or the recorded match Match, which starts at First.
    /// </summary>
    public sealed record WalkStep(SeqElement Element, SeqElement First, SeqElement Last, Thought? Match);

    /// <summary>
    /// What a host still decides in a walk, until it is data (RECOGNITION.md, phase 5): whether a pattern
    /// element that takes an input element (Takes) accepts it as well (template, pattern element, input
    /// element, the value taken), the classes a wildcard element names (by default ClassesOf), whether a
    /// recorded match fills an element of a class (by default FillsClass), and the order of the matches
    /// that may fill an element, already longest first (by default kept).
    /// </summary>
    public sealed class WalkRules
    {
        public Func<Thought, SeqElement, SeqElement, Thought, bool>? Accepts { get; init; }
        public Func<Thought, IEnumerable<Thought>>? ClassesOf { get; init; }
        public Func<Thought, Thought, bool>? FitsClass { get; init; }
        public Func<IOrderedEnumerable<Thought>, IEnumerable<Thought>>? Prefer { get; init; }
        // Whether recognition walks a template at all (a host may keep some templates for saying only, or read only
        // those of the input's language). Asked once per template and input.
        public Func<Thought, bool>? Reads { get; init; }
        // Called when a match is recorded or found again, with every walk the search found for it (a host binds its
        // meaning then).
        public Action<Thought, IReadOnlyList<IReadOnlyList<WalkStep>>>? Bind { get; init; }
        // Whether a match reading the whole input settles it, so no clauses are looked for (a host: one with a meaning).
        public Func<Thought, bool>? Settles { get; init; }
    }

    /// <summary>
    /// The ways a template of a stage can be walked from an input element, most preferred first: at each
    /// pattern element the input element itself if the element takes it, then each match recorded there
    /// that fills it, longest first. A walk ends where the pattern does (the input may go on); it never
    /// passes bound, if given; usable, if given, says which recorded matches may fill an element.
    /// </summary>
    public static IEnumerable<IReadOnlyList<WalkStep>> Walks(this UKS store, Thought stage, Thought template, SeqElement start,
        SeqElement? bound = null, Func<Thought, bool>? usable = null, WalkRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(start);
        Stage data = Read(stage);
        return template.GetTargetOfFirstLinkOfType(data.PatternLink) is SeqElement pattern
            ? WalksFrom(template, pattern, start, bound, usable, data, rules ?? new WalkRules()) : [];
    }

    /// <summary>
    /// How far a walk of a template got, for saying why it didn't match: its steps, the pattern element nothing
    /// filled (null if the pattern was walked to its end) and the input element it stopped at (null if the input
    /// ran out).
    /// </summary>
    public sealed record PartialWalk(IReadOnlyList<WalkStep> Steps, SeqElement? StoppedAt, SeqElement? Input);

    /// <summary>
    /// The walk of a template from an input element that reads furthest into the input (then gets furthest into
    /// the pattern), whether or not the template matches: a diagnostic, never used to read. Each (pattern element,
    /// input element) is tried once.
    /// </summary>
    public static PartialWalk FurthestWalk(this UKS store, Thought stage, Thought template, SeqElement start, WalkRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(start);
        Stage data = Read(stage);
        if (template.GetTargetOfFirstLinkOfType(data.PatternLink) is not SeqElement pattern) return new PartialWalk([], null, start);
        return FurthestFrom(template, pattern, start, data, rules ?? new WalkRules(), new Dictionary<(SeqElement, SeqElement?), PartialWalk>());
    }

    private static PartialWalk FurthestFrom(Thought template, SeqElement position, SeqElement? input, Stage stage, WalkRules rules,
        Dictionary<(SeqElement, SeqElement?), PartialWalk> tried)
    {
        if (tried.TryGetValue((position, input), out PartialWalk? known)) return known;
        var best = new PartialWalk([], position, input);
        tried[(position, input)] = best;  // a walk never returns to where it is (no cycles)
        if (input is not null)
            foreach (WalkStep step in StepsAt(template, position, input, null, null, stage, rules))
            {
                PartialWalk candidate;
                if (position.NXT is SeqElement next)
                {
                    PartialWalk rest = FurthestFrom(template, next, step.Last.NXT, stage, rules, tried);
                    candidate = rest with { Steps = [step, .. rest.Steps] };
                }
                else candidate = new PartialWalk([step], null, step.Last.NXT);
                if (IsFurther(candidate, best)) best = candidate;
            }
        tried[(position, input)] = best;
        return best;
    }

    // Whether one partial walk read further into the input than another, or as far and further into the pattern.
    private static bool IsFurther(PartialWalk one, PartialWalk other)
    {
        if (one.Steps.Count == 0) return false;
        if (other.Steps.Count == 0) return true;
        SeqElement oneLast = one.Steps[^1].Last, otherLast = other.Steps[^1].Last;
        if (!ReferenceEquals(oneLast, otherLast)) return Follows(oneLast, otherLast);
        return other.StoppedAt is not null && (one.StoppedAt is null || Follows(one.StoppedAt, other.StoppedAt));
    }

    private static IEnumerable<List<WalkStep>> WalksFrom(Thought template, SeqElement position, SeqElement? input, SeqElement? bound,
        Func<Thought, bool>? usable, Stage stage, WalkRules rules)
    {
        if (input is null) yield break;  // the input ran out before the pattern did
        foreach (WalkStep step in StepsAt(template, position, input, bound, usable, stage, rules))
        {
            if (position.NXT is not SeqElement next) { yield return [step]; continue; }
            if (ReferenceEquals(step.Last, bound)) continue;
            foreach (List<WalkStep> rest in WalksFrom(template, next, step.Last.NXT, bound, usable, stage, rules))
                yield return [step, .. rest];
        }
    }

    /// <summary>
    /// Whether a recorded match fills a pattern element of a class: its template is of that class, or the
    /// stage's templates are headed (headRole) and what fills its head element is (a word of the class, or
    /// a match that fills it): one phrase ("is not", "does chase") for every class its head can have. The
    /// head found is recorded on the match (hasHead): the first walk of its template over its words.
    /// </summary>
    public static bool FillsClass(this UKS store, Thought stage, Thought match, Thought wordClass, WalkRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(wordClass);
        return Fills(match, wordClass, Read(stage), rules ?? new WalkRules());
    }

    private static bool Fills(Thought match, Thought wordClass, Stage stage, WalkRules rules)
    {
        if (TemplateOf(match)?.HasAncestor(wordClass) == true) return true;
        return Head(match, stage, rules) switch
        {
            null => false,
            Link inner => Fills(inner, wordClass, stage, rules),
            SeqElement word => word.VLU?.HasAncestor(wordClass) == true,
            _ => false,
        };
    }

    [ThreadStatic] private static HashSet<Thought>? headsBeingFound;

    // What fills a match's head element (an input element or an inner match), if its template has one.
    private static Thought? Head(Thought match, Stage stage, WalkRules rules)
    {
        if (stage.HeadRole is not Thought headRole || TemplateOf(match) is not Thought template ||
            template.GetTargetOfFirstLinkOfType(stage.PatternLink) is not SeqElement pattern) return null;
        if (match.GetTargetOfFirstLinkOfType("hasHead") is Thought known) return known;
        // A host that binds matches when they are recorded records their heads then (from the search's walks).
        if (rules.Bind is not null) return null;
        bool headed = false;
        for (SeqElement? element = pattern; element is not null && !headed; element = element.NXT)
            headed = element.VLU?.HasAncestor(headRole) == true;
        if (!headed || EndOf(match) is not SeqElement end || StartOf(match) is not SeqElement start) return null;
        headsBeingFound ??= new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        if (!headsBeingFound.Add(match)) return null;  // no cycles: a match is never its own head
        try
        {
            WalkStep? head = WalksFrom(template, pattern, start, end, inner => !ReferenceEquals(inner, match), stage, rules)
                .FirstOrDefault(walk => ReferenceEquals(walk[^1].Last, end))?
                .FirstOrDefault(step => step.Element.VLU?.HasAncestor(headRole) == true);
            Thought? filler = head is null ? null : head.Match ?? head.First;
            if (filler is not null) match.AddLink("hasHead", filler);
            return filler;
        }
        finally { headsBeingFound.Remove(match); }
    }

    // The ways one pattern element can be filled at an input element: the element itself, then the matches
    // recorded there that fill it, longest first.
    private static IEnumerable<WalkStep> StepsAt(Thought template, SeqElement position, SeqElement input, SeqElement? bound,
        Func<Thought, bool>? usable, Stage stage, WalkRules rules)
    {
        if (position.VLU is not Thought expected) yield break;
        if (ValueTaken(expected, input, stage, template) is Thought value && HasRequiredModifiers(expected, input, value, stage) &&
            rules.Accepts?.Invoke(template, position, input, value) != false)
            yield return new WalkStep(position, input, input, null);
        if (!UKS.IsWildcard(expected)) yield break;
        List<Thought> classes = (rules.ClassesOf?.Invoke(expected) ?? ClassesOf(expected, stage)).ToList();
        if (classes.Count == 0) yield break;
        Func<Thought, Thought, bool> fits = rules.FitsClass ?? ((match, wordClass) => Fills(match, wordClass, stage, rules));
        IOrderedEnumerable<Thought> longestFirst = MatchesAt(input)
            .Where(match => EndOf(match) is SeqElement end && TemplateOf(match) is Thought inner && SameContext(inner, template, stage) &&
                classes.Any(wordClass => fits(match, wordClass)) &&
                (bound is null || ReferenceEquals(end, bound) || Follows(bound, end)) && (usable is null || usable(match)))
            .OrderBy(match => EndOf(match)!, LaterFirst);
        foreach (Thought match in rules.Prefer?.Invoke(longestFirst) ?? longestFirst)
            yield return new WalkStep(position, input, EndOf(match)!, match);
    }

    // Whether a pattern element takes an input element itself: a literal, that value; a wildcard, a value
    // of any of its classes.
    /// <summary>
    /// Whether a pattern element takes an input element itself: one of the element's values (ValueTaken)
    /// fits it, read with the modifiers the element requires.
    /// </summary>
    public static bool Takes(this UKS store, Thought stage, Thought element, SeqElement input, Thought? template = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(input);
        Stage data = Read(stage);
        return ValueTaken(element, input, data, template) is Thought value && HasRequiredModifiers(element, input, value, data);
    }

    /// <summary>
    /// The value of an input element a pattern element takes: of the input's values (its own, then what else
    /// it could be, strongest first), a literal takes itself; a wildcard the first of one of its classes, or
    /// a guessed value where guessing is allowed (StageValues); a wildcard naming no class takes the input's
    /// own value. Null if none fits. Required modifiers are not checked (Takes).
    /// </summary>
    public static Thought? ValueTaken(this UKS store, Thought stage, Thought element, SeqElement input, Thought? template = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(input);
        return ValueTaken(element, input, Read(stage), template);
    }

    // The value taken, of those in the template's context (a template given, StageValues.ContextLink).
    private static Thought? ValueTaken(Thought expected, SeqElement input, Stage stage, Thought? template = null)
    {
        IEnumerable<Thought> values = ValuesOf(input, stage).Where(value => template is null || SameContext(value, template, stage));
        if (!UKS.IsWildcard(expected)) return values.FirstOrDefault(value => ReferenceEquals(value, expected));
        List<Thought> classes = ClassesOf(expected, stage).ToList();
        if (classes.Count == 0) return input.VLU;
        return values.FirstOrDefault(value => Fits(expected, classes, input, value, stage));
    }

    /// <summary>What a template or value belongs to (StageValues.ContextLink: its language), if anything.</summary>
    public static Thought? ContextOf(this UKS store, Thought stage, Thought thing) => ContextOf(thing, Read(stage));

    private static Thought? ContextOf(Thought thing, Stage stage) =>
        stage.Values.ContextLink is Thought contextLink ? thing.GetTargetOfFirstLinkOfType(contextLink) : null;

    // Two things can be read together: either belongs to no context, or both to the same one.
    private static bool SameContext(Thought one, Thought other, Stage stage) =>
        ContextOf(one, stage) is not Thought first || ContextOf(other, stage) is not Thought second || ReferenceEquals(first, second);

    // A rule may be used in a context: no context asked, the rule in none, or in that one.
    private static bool InContext(Thought template, Thought? context, Stage stage) =>
        context is null || ContextOf(template, stage) is not Thought own || ReferenceEquals(own, context);

    /// <summary>What an input element can be: its own value, then what else it could be (ValueLink), strongest first.</summary>
    public static IEnumerable<Thought> ValuesOf(this UKS store, Thought stage, SeqElement input) => ValuesOf(input, Read(stage));

    private static IEnumerable<Thought> ValuesOf(SeqElement input, Stage stage)
    {
        if (input.VLU is Thought own) yield return own;
        if (stage.Values.ValueLink is not Thought valueLink) yield break;
        foreach (Link link in input.LinksTo.Where(link => ReferenceEquals(link.LinkType, valueLink) && link.To is not null)
            .OrderByDescending(link => link.Weight).ToList())
            yield return link.To!;
    }

    /// <summary>The modifier an input element is read with in one of its values (ModifierLink), if any.</summary>
    public static Thought? ModifierOf(this UKS store, Thought stage, SeqElement input, Thought value) => ModifierOf(input, value, Read(stage));

    private static Thought? ModifierOf(SeqElement input, Thought value, Stage stage)
    {
        if (stage.Values.ModifierLink is not Thought modifierLink) return null;
        Thought? holder = ReferenceEquals(value, input.VLU) ? input : stage.Values.ValueLink is Thought valueLink
            ? input.LinksTo.FirstOrDefault(link => ReferenceEquals(link.LinkType, valueLink) && ReferenceEquals(link.To, value)) : null;
        return holder?.GetTargetOfFirstLinkOfType(modifierLink);
    }

    // Whether a wildcard element takes one value: a value of one of its classes; or a guessed value, if every
    // class the element names (modifiers too) is guessable and none is closed, and its modifier, if it
    // restricts the class, allows one of the classes.
    private static bool Fits(Thought expected, List<Thought> classes, SeqElement input, Thought value, Stage stage)
    {
        StageValues values = stage.Values;
        if (values.GuessedValue is null || !value.HasAncestor(values.GuessedValue))
            return classes.Any(wordClass => value.HasAncestor(wordClass));
        List<Thought> named = expected.Parents.Where(parent => !UKS.IsWildcard(parent)).ToList();
        if (values.GuessableAs is null || !named.All(parent => parent.HasAncestor(values.GuessableAs)) ||
            values.ClosedProperty is not null && named.Any(parent => parent.HasProperty(values.ClosedProperty))) return false;
        Thought? restricted = values.RestrictedBy is null ? null : ModifierOf(input, value, stage)?.GetTargetOfFirstLinkOfType(values.RestrictedBy);
        return restricted is null || classes.Any(wordClass => wordClass.HasAncestor(restricted));
    }

    // Whether an input element, read as a value, carries every modifier the pattern element requires (its
    // parents of the stage's modifierClass: ??.actionVerb.presentParticiple takes "chasing", not "chases").
    private static bool HasRequiredModifiers(Thought expected, SeqElement input, Thought value, Stage stage)
    {
        if (stage.ModifierClass is not Thought modifierClass) return true;
        List<Thought> required = expected.Parents.Where(parent => !UKS.IsWildcard(parent) && parent.HasAncestor(modifierClass)).ToList();
        if (required.Count == 0) return true;
        // One spelling may be one value read several ways ("barked": past tense, or past participle after "has").
        return ModifiersOf(input, value, stage).Any(modifier => required.All(requirement => modifier.HasAncestor(requirement)));
    }

    // Every modifier an input element is read with in one value: its own, and each alternative reading of that value.
    private static IEnumerable<Thought> ModifiersOf(SeqElement input, Thought value, Stage stage)
    {
        if (stage.Values.ModifierLink is not Thought modifierLink) yield break;
        if (ReferenceEquals(value, input.VLU) && input.GetTargetOfFirstLinkOfType(modifierLink) is Thought own) yield return own;
        if (stage.Values.ValueLink is not Thought valueLink) yield break;
        foreach (Link link in input.LinksTo.Where(link => ReferenceEquals(link.LinkType, valueLink) && ReferenceEquals(link.To, value)))
            foreach (Link modifier in link.LinksTo)
                if (ReferenceEquals(modifier.LinkType, modifierLink) && modifier.To is not null) yield return modifier.To;
    }

    /// <summary>
    /// The classes a pattern element names: its parents other than wildcards (roles are wildcards) and the
    /// modifiers it requires (of the stage's modifierClass).
    /// </summary>
    public static IEnumerable<Thought> ClassesOf(this UKS store, Thought stage, Thought element) =>
        ClassesOf(element, Read(stage));

    private static IEnumerable<Thought> ClassesOf(Thought element, Stage stage) => element.Parents.Where(parent =>
        !UKS.IsWildcard(parent) && (stage.ModifierClass is null || !parent.HasAncestor(stage.ModifierClass)));

    // Input elements, later first (longest-first orderings).
    private static readonly IComparer<SeqElement> LaterFirst = Comparer<SeqElement>.Create((a, b) =>
        ReferenceEquals(a, b) ? 0 : Follows(a, b) ? -1 : 1);

    // Whether an input element comes after another, found by following NXT from the earlier one.
    private static bool Follows(SeqElement later, SeqElement earlier)
    {
        for (SeqElement? element = earlier.NXT; element is not null; element = element.NXT)
            if (ReferenceEquals(element, later)) return true;
        return false;
    }

    #endregion

    #region Match records

    // Records a match with its results, unless the same template already matches the same elements.
    // What it yields: what the template stands for (alternativeLink), weighted, if it stands for anything;
    // else its results (resultLink), or the template itself.
    private static bool RecordMatch(UKS store, SeqElement first, Thought template, SeqElement last, Stage stage,
        IReadOnlyList<Thought>? rewrittenAs = null)
    {
        if (MatchesAt(first).Any(match => ReferenceEquals(TemplateOf(match), template) && ReferenceEquals(EndOf(match), last)))
            return false;
        if (first.AddLink("startsMatch", template)?.AddLink("endsAt", last) is not Link match) return false;
        MatchVersion++;
        List<(Thought result, float weight)> results = LinkedBy(template, stage.AlternativeLink);
        if (results.Count == 0) results = stage.ResultLink is null ? [(template, template.Weight)] : Inherited(store, template, stage.ResultLink);
        foreach (var (result, weight) in results)
            if (match.AddLink("yields", result) is Link yields) yields.Weight = weight;
        foreach (Thought recognized in rewrittenAs ?? [])
            match.AddLink("rewrittenAs", recognized);
        return true;
    }

    private static List<(Thought, float)> LinkedBy(Thought template, Thought? linkType) => linkType is null ? [] :
        template.LinksTo.Where(link => ReferenceEquals(link.LinkType, linkType) && link.To is not null)
            .Select(link => (link.To!, link.Weight)).ToList();

    // A template's links of a type with what it inherits (the UKS's attributes: an ancestor's, unless overridden,
    // as [sAfterO->formsInflection.not->plural] overrides what sDefault forms).
    private static List<(Thought, float)> Inherited(UKS store, Thought template, Thought linkType) =>
        store.GetAttributes(template).Where(link => ReferenceEquals(link.LinkType, linkType) && link.To is not null)
            .Select(link => (link.To!, link.Weight)).ToList();

    /// <summary>
    /// Removes the matches of a stage's templates recorded on an input sequence, from first on: working data, once
    /// what was read is kept elsewhere.
    /// </summary>
    public static void ForgetMatches(this UKS store, Thought stage, SeqElement first)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(first);
        ClearMatches(first, null, Read(stage));
    }

    // Removes the matches of a stage's templates an earlier reading recorded on a (shared) input sequence: from
    // first on, or only those of the span from first to last.
    private static void ClearMatches(SeqElement first, SeqElement? last, Stage stage)
    {
        for (SeqElement? element = first; element is not null; element = last is null ? element.NXT : null)
            foreach (Thought match in MatchesAt(element))
            {
                bool ofTheStage = TemplateOf(match)?.HasAncestor(stage.Templates) == true;
                if (ofTheStage && (last is null || ReferenceEquals(EndOf(match), last))) RemoveMatch((Link)match);
            }
    }

    // Removes a match: what hangs on it (its results, meanings, head, the fills links of the walks it is a part of),
    // the tags of the walk it was read with, then the match, and the link from its first element to its template if
    // no other match of that template starts there. Its own links go first: removing a link deletes it, and a deleted
    // link that points to the first element of a sequence would take the sequence with it.
    private static void RemoveMatch(Link match)
    {
        foreach (Link own in match.LinksTo.ToList()) match.RemoveLink(own);
        foreach (Link tag in Tags(match)) Untag(tag);
        foreach (Link pointing in match.LinksFrom.ToList()) pointing.From?.RemoveLink(pointing);
        if (match.From is not Link span) return;
        span.RemoveLink(match);
        if (span.LinksTo.Count == 0) span.From?.RemoveLink(span);
        MatchVersion++;
    }

    // Removes a walk's tag from a fills link, and the fills link once no walk has it.
    private static void Untag(Link tag)
    {
        if (tag.From is not Link fills) return;
        fills.RemoveLink(tag);
        if (fills.LinksTo.Count == 0) fills.From?.RemoveLink(fills);
    }

    #endregion

    #region Learning (match / capture / compete / consolidate)

    /// <summary>A new template's weight, captured from one presentation (Capture).</summary>
    public const float CapturedWeight = 0.25f;

    /// <summary>The weight past which a template stops being plastic (Strengthen).</summary>
    public const float ConsolidationWeight = 0.8f;

    /// <summary>A new template, captured from a single presentation: weak and plastic.</summary>
    public static void Capture(Thought template)
    {
        ArgumentNullException.ThrowIfNull(template);
        template.Weight = CapturedWeight;
        template.IsPlastic = true;
    }

    /// <summary>
    /// A template whose reading succeeded moves halfway to certainty and consolidates once strong enough.
    /// Consolidation is never permanent: the weight can still change later.
    /// </summary>
    public static void Strengthen(Thought template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (template.Weight >= 1) return;
        template.Weight += (1 - template.Weight) / 2;
        if (template.IsPlastic && template.Weight >= ConsolidationWeight) template.IsPlastic = false;
    }

    /// <summary>
    /// Induces a template of a stage from one presentation: its pattern (the stage's patternLink: the
    /// sentence's words, a role element where an operand of a meaning was, the others literal) and its
    /// results (resultLink, else the stage's: the meanings, written in its elements), captured weak and plastic.
    /// A template induced before is replaced. Deciding which words stand for which operands is the host's.
    /// </summary>
    public static void Induce(this UKS store, Thought stage, Thought template, IReadOnlyList<Thought> pattern, IEnumerable<Thought> results,
        Thought? resultLink = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(results);
        Stage data = Read(stage);
        template.RemoveLinks(data.PatternLink);
        store.AddSequenceAndLink(template, data.PatternLink, pattern, allowCompression: false);
        if ((resultLink ?? data.ResultLink) is Thought linkType)
        {
            template.RemoveLinks(linkType);
            foreach (Thought result in results) template.AddLink(linkType, Stored(result));
        }
        Capture(template);
    }

    // A result as the text format stores it: a relationship stored as a link (its nested ones first), so a
    // pattern's operands know the patterns they are in, as those of a template written in a text file do.
    private static Thought Stored(Thought result) =>
        result is Link { From: Thought from, LinkType: Thought type } relationship && relationship.To is Thought to &&
        Stored(from).AddLink(Stored(type), Stored(to)) is Link stored ? stored : result;

    /// <summary>
    /// Records the walk a match was read with, on the input: each step's filler (the input element, or the inner
    /// match) fills the step's pattern element, the fills link tagged inMatch the match. A filler fills the same
    /// element in every match it is part of, so one fills link carries a tag per match. A walk recorded again
    /// replaces the one recorded before. The inner matches among the fillers are the match's parts (Parts).
    /// </summary>
    public static void RecordWalk(Thought match, IEnumerable<WalkStep> walk)
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(walk);
        var wanted = new List<(Thought Filler, SeqElement Element)>();
        foreach (WalkStep step in walk)
            if (!ReferenceEquals(step.Match, match)) wanted.Add((step.Match ?? step.First, step.Element));
        // The walk recorded before: a step this walk also takes stays, any other is untagged.
        List<Link> recorded = Tags(match);
        foreach (Link tag in recorded)
        {
            int kept = -1;
            if (tag.From is Link { From: Thought filler, To: SeqElement element })
                kept = wanted.FindIndex(entry => ReferenceEquals(entry.Filler, filler) && ReferenceEquals(entry.Element, element));
            if (kept >= 0) wanted.RemoveAt(kept);
            else Untag(tag);
        }
        foreach (var (filler, element) in wanted)
            filler.AddLink("fills", element)?.AddLink("inMatch", match);
    }

    /// <summary>
    /// The steps of the walk a match was recorded with (RecordWalk): each pattern element with what fills it there,
    /// an input element or an inner match, in pattern order.
    /// </summary>
    public static IReadOnlyList<(SeqElement Element, Thought Filler)> FillersOf(Thought match)
    {
        ArgumentNullException.ThrowIfNull(match);
        var fillers = new List<(SeqElement Element, Thought Filler)>();
        SeqElement? first = null;
        foreach (Link tag in Tags(match))
        {
            if (tag.From is not Link { From: Thought filler, To: SeqElement element }) continue;
            fillers.Add((element, filler));
            first ??= element.FRST;
        }
        // In pattern order: the pattern elements follow one another from the first.
        var ordered = new List<(SeqElement Element, Thought Filler)>();
        for (SeqElement? element = first; element is not null; element = element.NXT)
            foreach (var entry in fillers)
                if (ReferenceEquals(entry.Element, element)) ordered.Add(entry);
        return ordered;
    }

    // The tags (inMatch) on the fills links of a match's recorded walk.
    private static List<Link> Tags(Thought match)
    {
        var tags = new List<Link>();
        foreach (Link link in match.LinksFrom)
            if (link.LinkType?.Label == "inMatch") tags.Add(link);
        return tags;
    }

    /// <summary>The inner matches a match was read with (its recorded walk's fillers that are matches).</summary>
    public static IReadOnlyList<Thought> Parts(Thought match)
    {
        var parts = new List<Thought>();
        foreach (var (_, filler) in FillersOf(match))
            if (IsMatch(filler)) parts.Add(filler);
        return parts;
    }

    /// <summary>A match and every match under it (Parts, at any depth), the match first.</summary>
    public static IReadOnlyList<Thought> MatchTree(Thought match)
    {
        ArgumentNullException.ThrowIfNull(match);
        var tree = new List<Thought>();
        var seen = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Thought>([match]);
        while (pending.Count > 0)
        {
            Thought current = pending.Pop();
            if (!seen.Add(current)) continue;
            tree.Add(current);
            foreach (Thought part in Parts(current).Reverse())
                pending.Push(part);
        }
        return tree;
    }

    /// <summary>
    /// A winning reading succeeded: credit flows down its match tree, and each template that took part
    /// (the sentence template and the phrases inside it, each once) is strengthened. Losing readings are
    /// untouched: losing costs nothing, and merely matching is not evidence.
    /// </summary>
    /// <returns>The templates credited, the winner's first.</returns>
    public static IReadOnlyList<Thought> Credit(Thought match)
    {
        ArgumentNullException.ThrowIfNull(match);
        var credited = new List<Thought>();
        foreach (Thought part in MatchTree(match))
            if (TemplateOf(part) is Thought template && !credited.Contains(template))
                credited.Add(template);
        foreach (Thought template in credited) Strengthen(template);
        return credited;
    }

    #endregion

    #region Action (stage 3: meanings)

    /// <summary>
    /// The templates of an action stage a meaning fits, the most specific first: a template's pattern
    /// (patternLink) is a relationship pattern ([??->namedAs.!->??]); a wildcard operand takes anything of its
    /// classes, a nested pattern a nested relationship, another operand only itself; the type fits a type in
    /// the same mood (a write .!, a query .?, or neither) whose ordinary type is it or under it (hasPlural.!
    /// fits hasInflection.!). A template with no pattern acts on any meaning: the default. A template whose
    /// type is under another's comes first; then the stronger (weight), so the default, weakest, comes last.
    /// </summary>
    public static IReadOnlyList<Thought> MatchMeaning(this UKS store, Thought stage, Link meaning)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(meaning);
        Stage data = Read(stage);
        var found = new List<(Thought template, Thought? type)>();
        foreach (Thought template in data.Templates.Descendants.Distinct().ToList())
        {
            Thought? pattern = template.GetTargetOfFirstLinkOfType(data.PatternLink);
            if (pattern is null) { if (!template.Children.Any()) found.Add((template, null)); continue; }
            if (pattern is Link relationship && FitsMeaning(store, relationship, meaning)) found.Add((template, relationship.LinkType));
        }
        return found
            .OrderBy(entry => entry.type is null)
            .ThenByDescending(entry => entry.type is null ? 0 : found.Count(other => other.type is not null &&
                !ReferenceEquals(other.type, entry.type) && Plain(store, entry.type).HasAncestor(Plain(store, other.type))))
            .ThenByDescending(entry => entry.template.Weight)
            .Select(entry => entry.template).ToList();
    }

    private static bool FitsMeaning(UKS store, Thought? pattern, Thought? value)
    {
        if (pattern is null || value is null) return pattern is null && value is null;
        // A wildcard: the bare ?? takes anything; ??.clause anything of its classes (its parents beside ??).
        if (UKS.IsWildcard(pattern))
            return !pattern.Parents.Any(UKS.IsWildcard) || pattern.Parents.Where(parent => !UKS.IsWildcard(parent)).All(parent => value.HasAncestor(parent));
        if (pattern is Link relationship)
            return value is Link fact && FitsMeaning(store, relationship.From, fact.From) && FitsType(store, relationship.LinkType, fact.LinkType) &&
                FitsMeaning(store, relationship.To, fact.To);
        return ReferenceEquals(pattern, value);
    }

    // A pattern's type fits a meaning's type: the same mood, and the meaning's ordinary type is the pattern's or under it.
    private static bool FitsType(UKS store, Thought? pattern, Thought? type)
    {
        if (pattern is null || type is null) return pattern is null && type is null;
        foreach (string mood in new[] { "setRelationship", "isPossible" })
            if (pattern.HasProperty(mood) != type.HasProperty(mood)) return false;
        return Plain(store, type).HasAncestor(Plain(store, pattern));
    }

    private static Thought Plain(UKS store, Thought type) => store.GetPlainLinkType(type) ?? type;

    #endregion

    #region Generation (both stages reversed)

    /// <summary>One way a template says a meaning (Express): the template and the values in order.</summary>
    public sealed record Expression(Thought Template, IReadOnlyList<Thought> Values);

    /// <summary>
    /// The ways a walked stage's spanning templates (StagePasses.SpanningClass: the sentence templates) say a
    /// fact, in template order: each template allowed to say (says) with a meaning (meaningLink) that binds
    /// to the fact (BindMeaning), unfolded (Unfold) with the ways the host gives to fill each element, given
    /// what the meaning bound. Lazy: a caller stops at the first it accepts.
    /// </summary>
    public static IEnumerable<Expression> Express(this UKS store, Thought stage, Link fact, Thought meaningLink,
        Func<Thought, Func<Thought, Thought?>, IEnumerable<IReadOnlyList<Thought>>> unfold, Func<Thought, bool>? says = null)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(fact);
        ArgumentNullException.ThrowIfNull(meaningLink);
        ArgumentNullException.ThrowIfNull(unfold);
        Stage data = Read(stage);
        if (data.Passes.SpanningClass is not Thought spanning) yield break;
        foreach (Thought template in spanning.Children.ToList())
        {
            if (template.GetTargetOfFirstLinkOfType(data.PatternLink) is not SeqElement || says?.Invoke(template) == false) continue;
            foreach (Link meaning in template.LinksTo.Where(link => ReferenceEquals(link.LinkType, meaningLink) && link.To is Link).ToList())
            {
                if (BindMeaning(store, data, template, meaning.To!, fact) is not Dictionary<Thought, Thought> bindings) continue;
                Thought? Bound(Thought value) => bindings.TryGetValue(value, out Thought? bound) ? bound : null;
                foreach (IReadOnlyList<Thought> values in unfold(template, Bound))
                    yield return new Expression(template, values);
            }
        }
    }

    /// <summary>
    /// Binds a template's meaning pattern to a fact, by reference: an operand that is one of the template's
    /// pattern elements is bound to the fact's Thought there (the same one wherever it recurs); a relationship
    /// pattern binds part by part, nested ones too; any other operand is part of what the template says, so
    /// it must agree: a type, if it is the fact's type or the UKS's set action of it (has.! says has), anything
    /// else if it is the same Thought. Null if the pattern doesn't fit the fact.
    /// </summary>
    public static Dictionary<Thought, Thought>? BindMeaning(this UKS store, Thought stage, Thought template, Thought meaning, Thought fact)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(meaning);
        ArgumentNullException.ThrowIfNull(fact);
        return BindMeaning(store, Read(stage), template, meaning, fact);
    }

    /// <summary>
    /// BindMeaning, with operands that are not the template's elements bound too where isOpen says so: a meaning
    /// whose subject is left open for the template it is in ([subjectRole->is.!->brown] binds subjectRole to fido),
    /// so a nested template can be said in reverse. The open operands' bindings are in the result with the elements'.
    /// </summary>
    public static Dictionary<Thought, Thought>? BindMeaning(this UKS store, Thought stage, Thought template, Thought meaning, Thought fact,
        Func<Thought, bool> isOpen)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(meaning);
        ArgumentNullException.ThrowIfNull(fact);
        ArgumentNullException.ThrowIfNull(isOpen);
        return BindMeaning(store, Read(stage), template, meaning, fact, isOpen);
    }

    private static Dictionary<Thought, Thought>? BindMeaning(UKS store, Stage stage, Thought template, Thought meaning, Thought fact,
        Func<Thought, bool>? isOpen = null)
    {
        if (template.GetTargetOfFirstLinkOfType(stage.PatternLink) is not SeqElement pattern) return null;
        var elements = new HashSet<Thought>(Values(store, pattern), ReferenceEqualityComparer.Instance);
        var bindings = new Dictionary<Thought, Thought>(ReferenceEqualityComparer.Instance);
        return Unify(store, meaning, fact, elements, bindings, isType: false, isOpen) ? bindings : null;
    }

    private static bool Unify(UKS store, Thought? operand, Thought? value, HashSet<Thought> elements, Dictionary<Thought, Thought> bindings, bool isType,
        Func<Thought, bool>? isOpen = null)
    {
        if (operand is null || value is null) return operand is null && value is null;
        if (elements.Contains(operand) || isOpen?.Invoke(operand) == true)
        {
            if (bindings.TryGetValue(operand, out Thought? bound)) return ReferenceEquals(bound, value);
            bindings[operand] = value;
            return true;
        }
        if (operand is Link relationship && value is Link fact)
            return Unify(store, relationship.From, fact.From, elements, bindings, isType: false, isOpen) &&
                Unify(store, relationship.LinkType, fact.LinkType, elements, bindings, isType: true, isOpen) &&
                Unify(store, relationship.To, fact.To, elements, bindings, isType: false, isOpen);
        if (ReferenceEquals(operand, value)) return true;
        return isType && operand.HasProperty("setRelationship") && ReferenceEquals(store.GetPlainLinkType(operand), value);
    }

    /// <summary>
    /// A template's pattern unfolded into value sequences, in order of preference: for each pattern element,
    /// each way the host gives to fill it (a literal: itself; a bound element: words or phrases saying what it
    /// is bound to), followed by each way of filling the rest. Lazy: alternatives are made only as needed.
    /// </summary>
    public static IEnumerable<IReadOnlyList<Thought>> Unfold(this UKS store, Thought stage, Thought template,
        Func<SeqElement, IEnumerable<IReadOnlyList<Thought>>> ways)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(ways);
        return template.GetTargetOfFirstLinkOfType(Read(stage).PatternLink) is SeqElement pattern ? UnfoldFrom(pattern, ways) : [];
    }

    private static IEnumerable<List<Thought>> UnfoldFrom(SeqElement? element, Func<SeqElement, IEnumerable<IReadOnlyList<Thought>>> ways)
    {
        if (element is null)
        {
            yield return [];
            yield break;
        }
        foreach (IReadOnlyList<Thought> part in ways(element))
            foreach (List<Thought> rest in UnfoldFrom(element.NXT, ways))
                yield return [.. part, .. rest];
    }

    #endregion
}
