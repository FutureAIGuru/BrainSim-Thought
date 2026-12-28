// Learning (Lab 5): the agents that find classes, and hearing words while attending to something.
using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;
using UKS.Agents;

namespace UKSWeb;

/// <summary>A phrase heard while something is attended.</summary>
/// <param name="Phrase">What is said: <c>Good dog.</c></param>
/// <param name="Attending">The label of the Thought attended, a descendant of <c>Object</c>.</param>
/// <param name="Language">The language it is said in, or null: only that language's words can lose weight by not being said.</param>
public record HeardPhrase(string? Phrase, string? Attending, string? Language);

/// <summary>What a phrase did.</summary>
/// <param name="Words">The words heard, as Thoughts (<c>w:dog</c>).</param>
/// <param name="Attended">What was attended: the Thought and its classes.</param>
/// <param name="Changes">How many <c>means</c> links were made, changed or removed.</param>
public record HearingResult(string[] Words, string[] Attended, int Changes);

/// <summary>A word and something it may mean.</summary>
/// <param name="Word">The word's ID (<c>w:dog</c>).</param>
/// <param name="Text">The word as written.</param>
/// <param name="Meaning">The label of what it may mean.</param>
/// <param name="Weight">How strongly, 0 to 1.</param>
/// <param name="Languages">The languages it was heard in.</param>
public record WordMeaning(string Word, string Text, string Meaning, float Weight, string[] Languages);

/// <summary>The Thoughts an agent made or changed.</summary>
public record AgentResult(string[] Thoughts);

public static partial class LearningEndpoints
{
    private const int MaxPhraseLength = 200;

    /// <summary>Groups Thoughts sharing attributes into unnamed classes (<see cref="ClassAgents.CreateClasses"/>).</summary>
    [ProducesResponseType<AgentResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult CreateClasses(Sandbox sandbox, SandboxSettings settings) =>
        Run(sandbox, settings, store => store.CreateClasses());

    /// <summary>Moves attributes most members of a class share up to the class (<see cref="ClassAgents.BubbleAttributes"/>).</summary>
    [ProducesResponseType<AgentResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult BubbleAttributes(Sandbox sandbox, SandboxSettings settings) =>
        Run(sandbox, settings, store => store.BubbleAttributes());

    private static IResult Run(Sandbox sandbox, SandboxSettings settings, Func<UKS.UKS, IReadOnlyList<Thought>> agent)
    {
        lock (sandbox.Sync)
        {
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            var thoughts = agent(sandbox.Store).Select(thought => thought.Label).ToArray();
            if (thoughts.Length > 0) sandbox.MarkChanged();
            return Results.Ok(new AgentResult(thoughts));
        }
    }

    /// <summary>
    /// Hears a phrase while attending to something: each word is associated with the Thought attended and with
    /// its classes (<see cref="PlasticityAgents.Associate"/>). The phrase itself is not stored.
    /// </summary>
    [ProducesResponseType<HearingResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult Hear(HeardPhrase input, Sandbox sandbox, SandboxSettings settings)
    {
        if (input.Phrase?.Length > MaxPhraseLength)
            return Results.BadRequest(new ApiError($"A phrase can be at most {MaxPhraseLength} characters."));
        var spellings = WordPattern().Matches(input.Phrase ?? "").Select(match => match.Value.ToLowerInvariant()).Distinct().ToList();
        if (spellings.Count == 0) return Results.BadRequest(new ApiError("Say at least one word."));
        var store = sandbox.Store;
        lock (sandbox.Sync)
        {
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            if (store.Labeled(input.Attending?.Trim() ?? "") is not Thought thing || !thing.HasAncestor("Object"))
                return Results.BadRequest(new ApiError("Choose something to look at first."));
            Thought? language = null;
            if (!string.IsNullOrWhiteSpace(input.Language))
            {
                language = store.Labeled(input.Language.Trim());
                if (language?.HasAncestor("language") != true)
                    return Results.BadRequest(new ApiError($"'{input.Language}' is not a language I know of."));
            }
            store.GetOrAddThought("means", "LinkType");
            var wordRoot = store.GetOrAddThought("word", "Abstract")!;

            var words = new List<Thought>();
            foreach (var spelling in spellings)
            {
                var word = store.GetOrAddThought("w:" + spelling, wordRoot)!;
                if (language is not null) word.AddLink("usedInLanguage", language);
                words.Add(word);
            }
            // Object itself and the roots above it say nothing about the thing.
            var attended = thing.AncestorsWithSelf().Where(thought => thought.HasAncestor("Object") && thought.Label != "Object").ToList();
            var vocabulary = language is null ? null
                : wordRoot.Children.Where(word => word.HasLink("usedInLanguage", language) is not null).ToList();
            int changes = store.Associate(words, "means", attended, vocabulary);
            sandbox.MarkChanged();
            return Results.Ok(new HearingResult(words.Select(word => word.Label).ToArray(),
                attended.Select(thought => thought.Label).ToArray(), changes));
        }
    }

    /// <summary>Every word heard and what it may mean, the strongest first.</summary>
    [ProducesResponseType<WordMeaning[]>(StatusCodes.Status200OK)]
    internal static IResult GetMeanings(Sandbox sandbox)
    {
        var meanings = new List<WordMeaning>();
        lock (sandbox.Sync)
        {
            foreach (var word in sandbox.Store.Labeled("word")?.Children ?? [])
            {
                var languages = word.LinksTo.Where(link => link.LinkType?.Label == "usedInLanguage").Select(link => link.To!.Label).ToArray();
                foreach (var link in word.LinksTo)
                    if (link.LinkType?.Label == "means" && link.To is not null)
                        meanings.Add(new WordMeaning(word.Label, word.Label.StartsWith("w:") ? word.Label[2..] : word.Label,
                            link.To.Label, link.Weight, languages));
            }
        }
        return Results.Ok(meanings.OrderByDescending(meaning => meaning.Weight).ThenBy(meaning => meaning.Text, StringComparer.Ordinal).ToArray());
    }

    [GeneratedRegex(@"[\p{L}\p{Nd}]+")]
    private static partial Regex WordPattern();
}
