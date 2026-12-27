#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Misspellings: a spelling with no exact match is looked up approximately (the same letters jumbled,
// or one missing or extra); the close words are readings of it, before a new word (ResolveReadings). A
// clear one the sentence takes is read in its place and the reply says so; a doubtful one is asked
// about, and the answer decides; one no reading takes is not asked about.
public sealed partial class ModuleInterpret
{
    private const float SureCorrection = 0.85f;
    private const float PossibleCorrection = 0.65f;

    // Spellings read as other words while reading the current input, for the reply.
    private readonly List<(string Typed, Thought Word)> corrections = new();
    // This session's answers to "Did you mean...?": accepted corrections, and spellings that are words.
    private readonly Dictionary<string, Thought> acceptedCorrections = new();
    private readonly HashSet<string> notMisspelled = new();
    // The question asked about a doubtful spelling, while the system waits for yes or no.
    private (string Sentence, string Typed, Thought Suggestion)? pendingCorrection;

    /// <summary>The last answer is a yes/no question ("Did you mean ...?") waiting for its reply.</summary>
    public bool AsksYesOrNo => pendingCorrection is not null || pendingQuestion is not null;

    private sealed class UncertainSpellingException(string typed, Thought suggestion)
        : FormatException($"\"{typed}\" may be a misspelling.")
    {
        public string Typed { get; } = typed;
        public Thought Suggestion { get; } = suggestion;
    }

    // The words a spelling with no exact match may be a misspelling of, closest first (none if it was said
    // not to be one; the accepted one if it was): candidates at PossibleCorrection or above. Which one, if
    // any, is the sentence's to decide (ResolveReadings).
    private List<(Thought word, float confidence)> CloseReadings(Piece piece) =>
        notMisspelled.Contains(piece.Spelling) ? [] :
        acceptedCorrections.TryGetValue(piece.Spelling, out Thought? accepted) ? [(accepted, 1f)] :
        CloseWords(piece).Where(candidate => candidate.confidence >= PossibleCorrection).ToList();

    // The words a spelling may be a misspelling of, most likely first, one per base word. Regular plurals
    // are not stored, so a misspelled plural ("anaimals") is also looked up by its singular as the plural
    // rules give it ("anaimal", by the inflection stage), and a word close to that stands for its regular
    // plural (the rule form, read as the word + plural).
    private List<(Thought word, float confidence)> CloseWords(Piece piece)
    {
        var close = ModuleWord.FindWordsCloseTo(theUKS, piece.Spelling);
        if (piece.Start is not null && piece.End is not null)
            foreach (string stem in PluralStems(piece.Start, piece.End, piece.Spelling).Select(guess => guess.stem))
                foreach (var (word, confidence) in ModuleWord.FindWordsCloseTo(theUKS, stem))
                    if (RegularPlural(word) is Thought form) close.Add((form, confidence));
        // A word of no class yet (one only a reply says, or heard and not yet read) is no sure word to correct to.
        return close
            .Where(candidate => unknownWordType is null || !(BaseWordOf(candidate.word, out _) ?? candidate.word).HasAncestor(unknownWordType))
            .OrderByDescending(candidate => candidate.confidence)
            .DistinctBy(candidate => BaseWordOf(candidate.word, out _) ?? candidate.word)
            .ToList();
    }

    // The note added to a reply when a spelling was read as another word.
    private string CorrectionNote() => corrections.Count == 0 ? "" :
        " " + Reply("correctionsState", ("listPart", string.Join(", ", corrections.Select(correction =>
            Reply("correctionState", ("typedPart", correction.Typed), ("wordPart", Spelling(correction.Word)))))));

    /// <summary>
    /// Takes an input as the answer to "Did you mean...?" if it is one: a lone word meaning
    /// affirmative or negative. Yes reads the sentence again with the suggested word; no reads it
    /// with the spelling as a word of its own. Anything else is not an answer.
    /// </summary>
    private bool TryToAnswerCorrection(string input, bool rememberUnknownWords, out string report)
    {
        report = "";
        if (pendingCorrection is not var (sentence, typed, suggestion)) return false;
        pendingCorrection = null;
        string[] tokens = input.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(token => token.Trim('.', ',', '!', '?').ToLowerInvariant()).Where(token => token.Length > 0).ToArray();
        if (tokens.Length != 1) return false;
        string? reply = ModuleWord.FindWordsBySpelling(theUKS, tokens[0]).FirstOrDefault()?
            .GetTargetOfFirstLinkOfType(means)?.Label.ToLowerInvariant();
        if (reply == "affirmative") acceptedCorrections[typed] = suggestion;
        else if (reply == "negative") notMisspelled.Add(typed);
        else return false;
        report = Input(sentence, rememberUnknownWords);
        return true;
    }
}
