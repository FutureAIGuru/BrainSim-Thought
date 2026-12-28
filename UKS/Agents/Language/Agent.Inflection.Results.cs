#nullable enable

using UKS.Helpers;

namespace UKS.Agents;

/// <summary>What a spelling is, as data (<see cref="InflectionAgent.Read"/>): what the web service returns as JSON.</summary>
/// <param name="Text">The spelling.</param>
/// <param name="Readings">The known words it is or is a form of.</param>
/// <param name="Rejected">Readings a rule would give that something else blocks ("goed": go has went).</param>
/// <param name="Guesses">With no reading: the new words it could be a form of, the likeliest first.</param>
public sealed record InflectionResult(string Text, IReadOnlyList<InflectionReading> Readings,
    IReadOnlyList<InflectionReading> Rejected, IReadOnlyList<InflectionReading> Guesses);

/// <summary>A spelling as a base word and what modifies it.</summary>
/// <param name="Base">The base word as stored: a noun singular, a verb in the present singular (<c>chases</c>).</param>
/// <param name="Stem">What the rule starts from: the base word, but for a verb's tenses its plain form (<c>chase</c>).</param>
/// <param name="Classes">The base word's classes; none for a guess.</param>
/// <param name="Meaning">What the base word means, or null.</param>
/// <param name="Modifier">The inflection (<c>plural</c>), or null for the base word itself.</param>
/// <param name="Adds">What the modifier adds to the meaning (<c>was</c>), or null.</param>
/// <param name="How"><c>base</c>, <c>exception</c> (the form is stored with its word) or <c>rule</c>.</param>
/// <param name="Stored">For an exception, the relationship that stores it: <c>[w:foot→hasPlural→w:feet]</c>.</param>
/// <param name="Rules">The rule used, last, after the more general rules it is an exception to. For an exception or a rejected
/// reading, the rule it is instead of.</param>
/// <param name="ByRule">For an exception, what the rule would have made (<c>foots</c>); for a rejected reading, what the form is.</param>
/// <param name="Forms">The base word's other forms.</param>
public sealed record InflectionReading(string Base, string Stem, IReadOnlyList<string> Classes, string? Meaning, string? Modifier, string? Adds, string How,
    string? Stored, IReadOnlyList<RuleResult> Rules, string? ByRule, IReadOnlyList<FormResult> Forms);

/// <summary>A spelling rule: the end of the base word is exchanged for the end of the form.</summary>
/// <param name="Rule">Its label.</param>
/// <param name="BaseEnding">A sequence of letters (<c>y</c>) and wildcards (<c>??.consonant</c>); empty: nothing is taken away.</param>
/// <param name="FormEnding">What takes its place. The same wildcard is the same letter.</param>
public sealed record RuleResult(string Rule, IReadOnlyList<string> BaseEnding, IReadOnlyList<string> FormEnding);

/// <summary>A form of a base word.</summary>
/// <param name="How"><c>exception</c> or <c>rule</c>.</param>
/// <param name="Rule">The rule's label, or null.</param>
public sealed record FormResult(string Modifier, string Form, string How, string? Rule);

public sealed partial class InflectionAgent
{
    /// <summary>Everything a spelling can be: a known word, a form of one by exception or by rule, or a form of a new word.</summary>
    public InflectionResult Read(string text)
    {
        if (spelled is null) Initialize();
        string spelling = text.Trim().ToLowerInvariant();
        var readings = new List<InflectionReading>();
        foreach (Analysis analysis in Analyze(spelling))
            if (analysis.Base is not null) readings.Add(ReadingOf(spelling, analysis));
        var rejected = new List<InflectionReading>();
        foreach (Analysis analysis in Blocked(spelling))
        {
            // Only where another form takes its place, and the spelling isn't a form of the word anyway.
            if (analysis.Base is not Thought word || analysis.Inflection is null || !InflectionsOf(word).Contains(analysis.Inflection)) continue;
            if (readings.Any(reading => reading.Base == Spelling(word))) continue;
            rejected.Add(ReadingOf(spelling, analysis) with { ByRule = Forms(word, analysis.Inflection).First().form });
        }
        var guesses = new List<InflectionReading>();
        if (readings.Count == 0 && rejected.Count == 0)
            foreach (Analysis guess in Guesses(spelling))
                if (!guesses.Any(other => other.Modifier == guess.Inflection!.Label)) guesses.Add(ReadingOf(spelling, guess));
        return new InflectionResult(spelling, readings, rejected, guesses);
    }

    private InflectionReading ReadingOf(string spelling, Analysis analysis)
    {
        Thought? word = analysis.Base, inflection = analysis.Inflection;
        // An old-style verb's entry is its third person singular: the stored word itself, not a form (transitional).
        bool isEntry = word is not null && ReferenceEquals(inflection, thirdPersonSingular) && Spelling(word) == spelling;
        if (word is not null && word.HasAncestor(verb) && inflection is null && Spelling(word) != spelling) return PluralOfVerb(spelling, word);
        Link? stored = word is null || inflection is null || isEntry ? null : StoredLink(word, inflection, spelling);
        Thought? rule = null;
        // A closed class (is, has) takes only stored forms: no rule would have made one.
        string? byRule = inflection is null || isEntry || word?.HasProperty(closedClass) == true ? null : ApplyRules(analysis.Stem, inflection, out rule);
        return new InflectionReading(word is null ? analysis.Stem : Spelling(word), isEntry ? spelling : analysis.Stem,
            word?.Parents.Select(parent => parent.Label).ToList() ?? [],
            word?.GetTargetOfFirstLinkOfType("means")?.ToString(),
            isEntry ? null : inflection?.Label, inflection?.GetTargetOfFirstLinkOfType("addsMeaning")?.Label,
            inflection is null || isEntry ? "base" : stored is not null ? "exception" : "rule",
            stored?.ToString(), rule is null ? [] : RuleChain(rule), stored is null || byRule == spelling ? null : byRule,
            word is null ? [] : FormsOf(word));
    }

    // A verb is stored in the present singular, so its plain form is its plural ("dogs chase"): regular if the rule for the
    // third person singular, run backward, gives it (chases: chase), else an exception (is: are).
    private InflectionReading PluralOfVerb(string spelling, Thought word, bool withForms = true)
    {
        string entry = Spelling(word);
        bool isRegular = ApplyRules(spelling, thirdPersonSingular!, out Thought? rule) == entry;
        List<RuleResult> rules = [];
        if (isRegular)
            foreach (RuleResult step in RuleChain(rule!)) rules.Add(step with { BaseEnding = step.FormEnding, FormEnding = step.BaseEnding });
        return new InflectionReading(entry, entry, word.Parents.Select(parent => parent.Label).ToList(),
            word.GetTargetOfFirstLinkOfType("means")?.ToString(), plural!.Label, null, isRegular ? "rule" : "exception",
            isRegular ? null : StoredLink(word, plural, spelling)?.ToString(), rules, null, withForms ? FormsOf(word) : []);
    }

    private Link? StoredLink(Thought word, Thought inflection, string spelling) =>
        word.LinksTo.FirstOrDefault(link => link.LinkType?.HasAncestor(hasInflection) == true &&
            link.LinkType.GetTargetOfFirstLinkOfType(marksInflection!) == inflection && link.To is not null && Spelling(link.To) == spelling);

    // A rule after the more general rules it is an exception to.
    private List<RuleResult> RuleChain(Thought rule)
    {
        var chain = new List<RuleResult>();
        for (Thought? general = rule; general is not null && general != ruleRoot; general = general.Parents.FirstOrDefault())
            chain.Insert(0, new RuleResult(general.Label, EndingText(general, baseEnding), EndingText(general, formEnding)));
        return chain;
    }

    private List<string> EndingText(Thought rule, Thought? endingType) =>
        Ending(rule, endingType).Select(element => element.Label.StartsWith(UKS.CharacterPrefix) ? Character(element).ToString() : element.Label).ToList();

    private List<FormResult> FormsOf(Thought word)
    {
        var made = new List<FormResult>();
        bool isVerb = word.HasAncestor(verb);
        if (isVerb && StoredForms(word, plural).FirstOrDefault() is Thought plain)
        {
            InflectionReading reading = PluralOfVerb(Spelling(plain), word, withForms: false);
            made.Add(new FormResult(plural!.Label, Spelling(plain), reading.How, reading.Rules.LastOrDefault()?.Rule));
        }
        foreach (Thought inflection in InflectionsOf(word))
        {
            // Clitics ('s, n't) join a second word.
            if (inflection.HasAncestor("clitic")) continue;
            foreach (var (form, source) in Forms(word, inflection))
            {
                bool isRule = ruleRoot?.Descendants.Any(rule => rule.Label == source) == true;
                bool isStored = StoredLink(word, inflection, form) is not null;
                if (isRule || isStored) made.Add(new FormResult(inflection.Label, form, isStored ? "exception" : "rule", isRule ? source : null));
            }
        }
        return made;
    }
}
