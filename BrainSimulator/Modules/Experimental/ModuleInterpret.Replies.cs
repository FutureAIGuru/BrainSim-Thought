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
// character sequence (writtenAs). Characters have no case, so a capital mark stands before an uppercase
// letter; a role (under replyRole) stands where a sentence, word or name is put in, bound by reference
// (Reply). The code only names the state and what fills its roles; the words are data (Replies.txt, or
// RepliesFR.txt for French), as a template's are.
public sealed partial class ModuleInterpret
{
    private Thought? writtenAs, capitalMark;

    // Stores each reply phrase (on reload, replacing what it said before).
    private void LoadReplies(string suffix)
    {
        Thought replyRoot = theUKS.GetOrAddThought("reply", "LanguageElement")!;
        Thought stateRoot = theUKS.GetOrAddThought("replyState", "Abstract")!;
        Thought roleRoot = theUKS.GetOrAddThought("replyRole", "Abstract")!;
        writtenAs = theUKS.GetOrAddThought("writtenAs", "LinkType")!;
        capitalMark = theUKS.GetOrAddThought("capitalMark", "character")!;
        foreach (string line in File.ReadLines(ContentFile("Replies", suffix)))
        {
            if (line.Trim().Length == 0 || line.TrimStart().StartsWith('#') || line.IndexOf('|') is not (> 0 and int bar)) continue;
            string state = line[..bar].Trim(), text = line[(bar + 1)..];
            Thought phrase = theUKS.GetOrAddThought(state[..^"State".Length] + "Reply" + suffix, replyRoot)!;
            phrase.RemoveLinks(writtenAs);
            phrase.RemoveLinks(means!);
            phrase.AddLink(means!, theUKS.GetOrAddThought(state, stateRoot)!);
            var written = new List<Thought>();
            for (int at = 0; at < text.Length; at++)
            {
                if (text[at] == '{')
                {
                    int end = text.IndexOf('}', at);
                    written.Add(theUKS.GetOrAddThought(text[(at + 1)..end], roleRoot)!);
                    at = end;
                    continue;
                }
                if (char.IsUpper(text[at])) written.Add(capitalMark);
                written.Add(theUKS.GetOrAddCharacter(text[at]));
            }
            theUKS.AddSequenceAndLink(phrase, writtenAs, written, allowCompression: false);
            MarkLanguage(phrase, suffix);
        }
    }

    /// <summary>
    /// The reply meaning a state, written out: each character as itself (uppercase after a capital mark),
    /// each role as what fills it here. The phrase is found by its meaning, never by its words.
    /// </summary>
    private string Reply(string state, params (string Role, string Text)[] fills)
    {
        Thought? phrase = theUKS.Labeled(state) is Thought meant && means is not null
            ? meant.LinksFrom.Where(link => link.LinkType == means).Select(link => link.From)
                .Where(thought => thought?.GetTargetOfFirstLinkOfType(writtenAs!) is not null)
                .OrderBy(thought => ReferenceEquals(LanguageOf(thought!), currentLanguage) ? 0 : 1).FirstOrDefault()
            : null;
        if (phrase?.GetTargetOfFirstLinkOfType(writtenAs!) is not Thought written) return state;
        var filled = fills.Where(fill => theUKS.Labeled(fill.Role) is not null)
            .ToDictionary(fill => theUKS.Labeled(fill.Role)!, fill => fill.Text, ReferenceEqualityComparer.Instance);
        var text = new StringBuilder();
        bool capital = false;
        foreach (Thought element in theUKS.FlattenSequence(written))
        {
            if (ReferenceEquals(element, capitalMark)) { capital = true; continue; }
            if (filled.TryGetValue(element, out string? fill)) { text.Append(fill); continue; }
            string label = element.Label;
            if (!label.StartsWith(UKS.UKS.CharacterPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            string character = label[UKS.UKS.CharacterPrefix.Length..];
            character = character.Equals("sp", StringComparison.OrdinalIgnoreCase) ? " " :
                character.Equals("dot", StringComparison.OrdinalIgnoreCase) ? "." : character;
            text.Append(capital ? character.ToUpperInvariant() : character.ToLowerInvariant());
            capital = false;
        }
        return text.ToString();
    }

    // Several things said as one: "a, b or c" would need a list phrase; for now "a or b or c".
    private string Joined(string state, IEnumerable<string> items)
    {
        List<string> list = items.ToList();
        return list.Count == 0 ? "" : list.Skip(1).Aggregate(list[0], (said, next) => Reply(state, ("firstPart", said), ("restPart", next)));
    }
}
