// Language (Lab 5, Experiments 2-5): a sentence read by the sandbox's language agent, returned as data.
using Microsoft.AspNetCore.Mvc;
using UKS.Agents;

namespace UKSWeb;

/// <summary>Something said to the language agent.</summary>
/// <param name="Text">One sentence or several, in English, Spanish or French: <c>What are dogs?</c></param>
/// <param name="AnswerIn">The language to answer in: <c>EN</c>, <c>ES</c> or <c>FR</c>. Omit for the language it was said in.</param>
/// <param name="Add">It adds to the last input (an explanation, a correction, yes or no) instead of being read as new.</param>
public record LanguageInput(string? Text, string? AnswerIn = null, bool Add = false);

public static class LanguageEndpoints
{
    private const int MaxTextLength = 300;
    // The sentence records kept, and the room they may take beyond the sandbox's Thought limit.
    private const int SentencesKept = 20;
    private const int RoomPerSentence = 500;

    /// <summary>
    /// Reads what was said and answers it. The result has every stage as data: the words, the templates that matched, the
    /// winning reading as a tree, the meaning as relationships, what was found or stored, the answer and the templates that
    /// said it, and, for a sentence nothing read, how far each template got.
    /// </summary>
    /// <remarks>
    /// The sandbox's first use loads the vocabulary, rules and templates of the three languages into its UKS (about half a
    /// second). The newest 20 sentences are remembered; they don't count toward the Thought limit.
    /// </remarks>
    [ProducesResponseType<LanguageResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult Read(LanguageInput input, Sandbox sandbox, SandboxSettings settings)
    {
        string text = input.Text?.Trim() ?? "";
        if (text.Length == 0 && !input.Add) return Results.BadRequest(new ApiError("Say something first."));
        if (text.Length > MaxTextLength)
            return Results.BadRequest(new ApiError($"Say at most {MaxTextLength} characters at a time."));
        string? answerIn = string.IsNullOrWhiteSpace(input.AnswerIn) ? null : input.AnswerIn.Trim().ToUpperInvariant();
        if (answerIn is not (null or "EN" or "ES" or "FR"))
            return Results.BadRequest(new ApiError("Answers can be in EN, ES or FR."));
        lock (sandbox.Sync)
        {
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            var agent = sandbox.Language ??= Start(sandbox);
            var result = agent.Read(text, answerIn, input.Add);
            agent.ForgetOldSentences(SentencesKept);
            sandbox.MarkChanged();
            return Results.Ok(result);
        }
    }

    /// <summary>The words known in a language, in their base form, with their classes.</summary>
    /// <param name="language"><c>EN</c> (the default), <c>ES</c> or <c>FR</c>.</param>
    [ProducesResponseType<IReadOnlyList<KnownWord>>(StatusCodes.Status200OK)]
    internal static IResult GetWords(string? language, Sandbox sandbox)
    {
        lock (sandbox.Sync)
        {
            var agent = sandbox.Language ??= Start(sandbox);
            return Results.Ok(agent.KnownWords(string.IsNullOrWhiteSpace(language) ? "EN" : language.Trim().ToUpperInvariant()));
        }
    }

    /// <summary>
    /// How each word of a text is inflected: its base word, the modifier it adds (plural, pastTense), and whether an
    /// exception stored with the word or a rule says so, a rule as the two endings it exchanges, each a sequence of letters
    /// and wildcards.
    /// </summary>
    /// <param name="text">Up to 8 English words: <c>dogs chased feet</c></param>
    [ProducesResponseType<IReadOnlyList<InflectionResult>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    internal static IResult GetForms(string? text, Sandbox sandbox)
    {
        string[] words = (text ?? "").ToLowerInvariant().Split([' ', '.', ',', '?', '!'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is 0 or > 8 || words.Any(word => word.Length > 30 || !word.All(char.IsLetter)))
            return Results.BadRequest(new ApiError("Type from 1 to 8 words, letters only."));
        lock (sandbox.Sync)
        {
            if (sandbox.Inflection is null)
            {
                int before = Quota.Size(sandbox.Store);
                var agent = new InflectionAgent(sandbox.Store);
                if (sandbox.Language is not null) agent.KnowledgeFiles = [];  // the same files, already loaded
                agent.Initialize();
                sandbox.Allowance += Quota.Size(sandbox.Store) - before;
                sandbox.Inflection = agent;
                sandbox.MarkChanged();
            }
            return Results.Ok(words.Select(sandbox.Inflection.Read).ToList());
        }
    }

    private static LanguageAgent Start(Sandbox sandbox)
    {
        int before = Quota.Size(sandbox.Store);
        var agent = new LanguageAgent(sandbox.Store);
        agent.Initialize();
        sandbox.Allowance += Quota.Size(sandbox.Store) - before + SentencesKept * RoomPerSentence;
        return agent;
    }
}
