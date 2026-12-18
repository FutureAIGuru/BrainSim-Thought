#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UKS;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Replies (RECOGNITION.md, phase 7): what the interpreter says about its own state ("I don't understand.",
// "OK.", "Did you mean ...?") is a phrase under reply that means a state (under replyState), written as a
// sequence of words (writtenAs): one element per written word or punctuation mark, its first value the word.
// A word written in a form the rules make ("don't": do + its negative contraction) is its word with the
// inflection as a second value, spelled by the rules when said. Marks are further values: capitalMark (a
// capital first letter), allCapitalsMark ("OK"), joinMark (no space before it: "know." "(I'm"). A role (under
// replyRole) stands where a sentence, word or name is put in, bound by reference (Reply). A word the
// vocabulary doesn't have yet is made as a spelled word of no class (unknownWordType), as a word heard and not
// yet read is. The code only names the state and what fills its roles; the words are data (Replies.txt, or
// RepliesFR.txt for French), as a template's are.
public sealed partial class ModuleInterpret
{
    private Thought? writtenAs, capitalMark, allCapitalsMark, joinMark;

    // Stores each reply phrase (on reload, replacing what it said before).
    private void LoadReplies(string suffix)
    {
        Thought replyRoot = theUKS.GetOrAddThought("reply", "replies")!;
        Thought stateRoot = theUKS.GetOrAddThought("replyState", "replies")!;
        Thought roleRoot = theUKS.GetOrAddThought("replyRole", "replies")!;
        writtenAs = theUKS.GetOrAddThought("writtenAs", "LinkType")!;
        capitalMark = theUKS.GetOrAddThought("capitalMark", "character")!;
        allCapitalsMark = theUKS.GetOrAddThought("allCapitalsMark", "character")!;
        joinMark = theUKS.GetOrAddThought("joinMark", "character")!;
        Thought language = LanguageThought(suffix);
        (List<(Thought Word, string Spelling)> Words, Dictionary<Thought, List<string>> Endings)? vocabulary = null;
        // Words recur ("I", "the"): each spelling is looked up once.
        var resolved = new Dictionary<string, (Thought Word, Thought? Inflection)>();
        foreach (string line in File.ReadLines(ContentFile("Replies", suffix)))
        {
            if (line.Trim().Length == 0 || line.TrimStart().StartsWith('#') || line.IndexOf('|') is not (> 0 and int bar)) continue;
            string state = line[..bar].Trim(), text = line[(bar + 1)..];
            Thought phrase = theUKS.GetOrAddThought(state[..^"State".Length] + "Reply" + suffix, replyRoot)!;
            var before = phrase.GetTargetOfFirstLinkOfType(writtenAs) as SeqElement;
            phrase.RemoveLinks(writtenAs);
            phrase.RemoveLinks(means!);
            phrase.AddLink(means!, theUKS.GetOrAddThought(state, stateRoot)!);
            var values = new List<Thought>();
            var marks = new List<List<Thought>>();
            foreach (var (token, joined) in ReplyTokens(text))
            {
                var more = new List<Thought>();
                if (token.StartsWith('{')) values.Add(theUKS.GetOrAddThought(token[1..^1], roleRoot)!);
                else
                {
                    if (token.Length > 1 && token.Any(char.IsLetter) && !token.Any(char.IsLower)) more.Add(allCapitalsMark);
                    else if (char.IsUpper(token[0])) more.Add(capitalMark);
                    string spelling = token.ToLowerInvariant();
                    if (!resolved.TryGetValue(spelling, out var reading)) resolved[spelling] = reading = ReplyWord(spelling, language, ref vocabulary);
                    var (word, inflection) = reading;
                    values.Add(word);
                    if (inflection is not null) more.Add(inflection);
                }
                if (joined) more.Add(joinMark);
                marks.Add(more);
            }
            if (values.Count == 0) continue;
            SeqElement? written = theUKS.AddSequenceAndLink(phrase, writtenAs, values, allowCompression: false);
            SeqElement? element = written;
            foreach (List<Thought> more in marks)
            {
                foreach (Thought mark in more) element?.AddLink(vlu!, mark);
                element = element?.NXT;
            }
            // A saved network's reply was written letter by letter before: that sequence goes.
            if (before is not null && !ReferenceEquals(before, written)) theUKS.DeleteSequence(before);
            MarkLanguage(phrase, suffix);
        }
    }

    // A reply's text as written words, punctuation marks and {roles}, each with whether it is written against
    // the one before it (no space between).
    private static IEnumerable<(string Token, bool Joined)> ReplyTokens(string text)
    {
        bool space = true;
        for (int at = 0; at < text.Length;)
        {
            char character = text[at];
            if (char.IsWhiteSpace(character)) { space = true; at++; continue; }
            int end = at + 1;
            if (character == '{') end = text.IndexOf('}', at) + 1;
            else if (char.IsLetterOrDigit(character))
                // A word goes on through an apostrophe or hyphen inside it ("don't", "j'ai", "celle-ci").
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) ||
                    (text[end] is '\'' or '-' && end + 1 < text.Length && char.IsLetter(text[end + 1])))) end++;
            yield return (text[at..end], !space);
            space = false;
            at = end;
        }
    }

    /// <summary>
    /// The word a reply writes a spelling with: the word spelled so (one of the reply's language first); else a
    /// known word and an inflection whose rules spell it so (the forward check reading uses: "don't" is w:do and
    /// its negative contraction); else a new word of no class yet, as one heard and not yet read is.
    /// </summary>
    private (Thought Word, Thought? Inflection) ReplyWord(string spelling, Thought language,
        ref (List<(Thought Word, string Spelling)> Words, Dictionary<Thought, List<string>> Endings)? vocabulary)
    {
        List<Thought> spelledSo = ModuleWord.FindWordsBySpelling(theUKS, spelling).ToList();
        if (spelledSo.Count > 0)
            return (spelledSo.OrderBy(word => ReferenceEquals(LanguageOf(word), language) ? 0 : LanguageOf(word) is null ? 1 : 2).First(), null);
        vocabulary ??= (wordRoot?.Descendants.Where(word => word.GetTargetOfFirstLinkOfType(spelled!) is not null &&
            !word.HasAncestor(unknownWordType!)).Select(word => (word, Spelling(word))).ToList() ?? [], RuleEndings());
        // Only an inflection one of whose rules writes the ending the spelling has; a derivation makes another
        // word ("only" is not on + ly), so only a form of the word itself counts.
        // What is left once the ending is taken off is the word, but for a letter a rule changes or adds
        // ("cit" of "cities": city; "stopp" of "stopped": stop).
        foreach (var (inflection, endings) in vocabulary.Value.Endings)
        {
            if (inflection.HasAncestor("derivation")) continue;
            foreach (string stem in endings.Where(ending => ending.Length < spelling.Length && spelling.EndsWith(ending, StringComparison.Ordinal))
                .Select(ending => spelling[..^ending.Length]).Distinct())
                foreach (var (word, known) in vocabulary.Value.Words)
                    if (Math.Abs(known.Length - stem.Length) <= 1 && known.StartsWith(stem[..^1], StringComparison.Ordinal) &&
                        stem.StartsWith(known[..^1], StringComparison.Ordinal) &&
                        Produced(known, inflection, LanguageOf(word) ?? language)?.Spelling == spelling) return (word, inflection);
        }
        Thought made = NewWord(spelling);
        MarkUnknown(made);
        return (made, null);
    }

    // The endings each inflection's rules write, as their literal tail ("??.sibilant e s" ends in "es"): a
    // spelling can be a rule's form only if it ends so.
    private Dictionary<Thought, List<string>> RuleEndings()
    {
        var endings = new Dictionary<Thought, List<string>>(ReferenceEqualityComparer.Instance);
        if (theUKS.Labeled("inflectionRule") is not Thought rules || theUKS.Labeled("formEnding") is not Thought formEnding ||
            theUKS.Labeled("formsInflection") is not Thought forms) return endings;
        foreach (Thought rule in rules.Descendants)
        {
            if (rule.GetTargetOfFirstLinkOfType(formEnding) is not SeqElement ending) continue;
            string tail = string.Concat(theUKS.EnumerateSequenceElements(ending).Select(element => element.VLU).Reverse()
                .TakeWhile(value => value.Label.StartsWith(UKS.UKS.CharacterPrefix, StringComparison.OrdinalIgnoreCase))
                .Reverse().Select(CharacterText)).ToLowerInvariant();
            foreach (Thought inflection in rule.AncestorsWithSelf().SelectMany(formed => formed.LinksTo)
                .Where(link => link.LinkType == forms && link.To is not null).Select(link => link.To))
            {
                if (!endings.TryGetValue(inflection, out List<string>? list)) endings[inflection] = list = [];
                list.Add(tail);
            }
        }
        return endings;
    }

    /// <summary>
    /// The reply meaning a state, written out: each word by its spelling (one with an inflection as the rules
    /// spell it), capitalized as marked, a space before each but those joined to the one before; each role as
    /// what fills it here. The phrase is found by its meaning, never by its words.
    /// </summary>
    private string Reply(string state, params (string Role, string Text)[] fills)
    {
        Thought? phrase = theUKS.Labeled(state) is Thought meant && means is not null
            ? meant.LinksFrom.Where(link => link.LinkType == means).Select(link => link.From)
                .Where(thought => thought?.GetTargetOfFirstLinkOfType(writtenAs!) is not null)
                .OrderBy(thought => ReferenceEquals(LanguageOf(thought!), currentLanguage) ? 0 : 1).FirstOrDefault()
            : null;
        if (phrase?.GetTargetOfFirstLinkOfType(writtenAs!) is not SeqElement written) return state;
        var filled = fills.Where(fill => theUKS.Labeled(fill.Role) is not null)
            .ToDictionary(fill => theUKS.Labeled(fill.Role)!, fill => fill.Text, ReferenceEqualityComparer.Instance);
        var text = new StringBuilder();
        foreach (SeqElement element in theUKS.EnumerateSequenceElements(written))
        {
            List<Thought> values = element.LinksTo.Where(link => link.LinkType == vlu && link.To is not null).Select(link => link.To).ToList();
            if (values.Count == 0) continue;
            Thought value = values[0];
            string part;
            if (filled.TryGetValue(value, out string? fill)) part = fill;
            else if (value.HasAncestor(theUKS.Labeled("replyRole"))) part = "";
            else
            {
                part = WrittenWord(value, values.Skip(1).FirstOrDefault(other => inflectionRoot is not null && other.HasAncestor(inflectionRoot)));
                part = values.Contains(allCapitalsMark!) ? part.ToUpperInvariant() : values.Contains(capitalMark!) ? Capitalized(part) : part;
            }
            if (text.Length > 0 && !values.Contains(joinMark!)) text.Append(' ');
            text.Append(part);
        }
        return text.ToString();
    }

    // A reply's word as written: its spelling, or with an inflection, its stored form's or the one the rules make.
    private string WrittenWord(Thought word, Thought? inflection) =>
        inflection is null ? Spelling(word) :
        StoredFormsOf(word, inflection).FirstOrDefault() is Thought form ? Spelling(form) :
        Produced(Spelling(word), inflection, LanguageOf(word) ?? currentLanguage)?.Spelling ?? Spelling(word);

    // Several things said as one: "a, b or c" would need a list phrase; for now "a or b or c".
    private string Joined(string state, IEnumerable<string> items)
    {
        List<string> list = items.ToList();
        return list.Count == 0 ? "" : list.Skip(1).Aggregate(list[0], (said, next) => Reply(state, ("firstPart", said), ("restPart", next)));
    }
}
