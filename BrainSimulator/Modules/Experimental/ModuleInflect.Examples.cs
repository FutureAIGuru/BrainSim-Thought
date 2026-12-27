#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

/// <summary>
/// Learning a rule from examples, apart from the hand-written rules of Inflections.txt: each example is stored
/// as [w:dog→hasPlural→w:dogs], with both words spelled, and the sequence bubbler (SequenceAgents) writes what
/// they have in common as a template on the word class. Only the examples entered here are compared: the
/// vocabulary's stored forms are the exceptions, so they would always outvote the regular words.
/// </summary>
public sealed partial class ModuleInflect
{
    // Every example entered. One removed since (or undone) is still here, so that undoing the removal brings it back.
    private readonly List<Link> entered = new();

    private List<Link> Examples(Thought linkType) =>
        entered.Where(link => link.LinkType == linkType && link.From!.LinksTo.Contains(link)).ToList();

    /// <summary>The relationships examples can be given for (hasPlural, hasPastTense, ...).</summary>
    public List<string> ExampleRelationships()
    {
        if (spelled is null) Initialize();
        return hasInflection?.Descendants.Where(linkType => ExampleClass(linkType) is not null)
            .Select(linkType => linkType.Label).Distinct().Order().ToList() ?? [];
    }

    /// <summary>Stores an example (dog, hasPlural, dogs), bubbles the examples so far, and says what is known now.</summary>
    public string AddExample(string word, string relationship, string form)
    {
        if (Problem(relationship, out Thought? linkType, out Thought? wordClass, word, form) is string problem) return problem;
        theUKS.ChangeUndoably($"example {word} {relationship} {form}", () =>
        {
            Thought source = Word(word, wordClass!);
            Thought target = Word(form, wordForm!);
            // Entered again with another form, an example is corrected.
            foreach (Link old in Examples(linkType!).Where(link => link.From == source && link.To != target))
            {
                source.RemoveLink(old);
                ForgetForm(old.To!);
            }
            Link link = source.AddLink(linkType!, target)!;
            if (!entered.Contains(link)) entered.Add(link);
            theUKS.BubbleSharedSequences(wordClass!, Examples(linkType!));
        });
        return $"Stored: {word} → {form}\n\n{DescribeTemplate(linkType!, wordClass!)}";

        // A word is found by its spelling, or made with it.
        Thought Word(string spelling, Thought parent)
        {
            Thought found = ModuleWord.RememberSpelling(theUKS, Clean(spelling), out bool isNew);
            if (!isNew) return found;
            found.AddParent(parent);
            found.RemoveParent(wordRoot!);
            return found;
        }
    }

    /// <summary>
    /// The word's form and the word it could be a form of. A stored form is an exception and comes first; the
    /// template learned from the examples makes any other. The rules of Inflections.txt are not used.
    /// </summary>
    public string UseExamples(string word, string relationship)
    {
        if (Problem(relationship, out Thought? linkType, out Thought? wordClass, word) is string problem) return problem;
        string spelling = Clean(word);
        string form = StoredForm(spelling, linkType!) is string stored ? $"{stored}  (stored)"
            : FromTemplate(spelling, backward: false) is string made ? $"{made}  (template)" : "no template fits";
        return $"{spelling} → {relationship} → {form}\n{Backward()} → {relationship} → {spelling}";

        string Backward()
        {
            foreach (Thought known in ModuleWord.FindWordsBySpelling(theUKS, spelling))
                if (known.LinksFrom.FirstOrDefault(link => link.LinkType == linkType && link.From!.HasAncestor(wordRoot!)) is Link link)
                    return $"{Spelling(link.From!)}  (stored)";
            if (FromTemplate(spelling, backward: true) is not string source) return "nothing";
            // Forward again: "mouses" is no form of a word that has one of its own.
            return StoredForm(source, linkType!) is string own && own != spelling
                ? $"not {source}, which has \"{own}\"" : $"{source}  (template)";
        }

        string? FromTemplate(string from, bool backward) =>
            theUKS.ApplyBubbledSequence(linkType!, wordClass!, Letters(from), backward) is IReadOnlyList<Thought> letters
                ? string.Concat(letters.Select(Character)) : null;
    }

    /// <summary>
    /// Removes the examples the template makes anyway (dogs, cats): their forms no longer need to be stored.
    /// </summary>
    public string RemoveRegularExamples(string relationship)
    {
        if (Problem(relationship, out Thought? linkType, out Thought? wordClass) is string problem) return problem;
        List<string> removed = new();
        theUKS.ChangeUndoably("remove regular examples", () =>
        {
            foreach (Link example in Examples(linkType!))
            {
                string form = Spelling(example.To!);
                if (theUKS.ApplyBubbledSequence(linkType!, wordClass!, Letters(Spelling(example.From!))) is not IReadOnlyList<Thought> letters ||
                    string.Concat(letters.Select(Character)) != form) continue;
                example.From!.RemoveLink(example);
                ForgetForm(example.To!);
                removed.Add(form);
            }
        });
        return (removed.Count == 0 ? "Nothing to remove: the template makes none of the examples."
            : $"No longer stored: {string.Join(", ", removed)}") + $"\n\n{DescribeTemplate(linkType!, wordClass!)}";
    }

    /// <summary>Forgets the examples and the template of a relationship, to start over. The base words stay.</summary>
    public string ForgetExamples(string relationship)
    {
        if (Problem(relationship, out Thought? linkType, out Thought? wordClass) is string problem) return problem;
        theUKS.ChangeUndoably("forget examples", () =>
        {
            foreach (Link example in Examples(linkType!))
            {
                example.From!.RemoveLink(example);
                ForgetForm(example.To!);
            }
            if (theUKS.GetBubbledSequence(linkType!, wordClass!) is Link template)
            {
                Thought from = template.From!, to = template.To!;
                from.Delete();
                to.Delete();
            }
        });
        return "Forgotten. " + DescribeTemplate(linkType!, wordClass!);
    }

    // The template as it is stored, in the notation of the text files.
    private string DescribeTemplate(Thought linkType, Thought wordClass)
    {
        if (theUKS.GetBubbledSequence(linkType, wordClass) is not Link template)
            return "No template: it takes two examples showing the same change, and 60% of the examples.";
        Thought from = template.From!, to = template.To!;
        var text = new StringBuilder("Template:\n");
        foreach (Thought end in new[] { from, to })
            text.AppendLine($"  [{end.Label}→spelled→{end.GetTargetOfFirstLinkOfType(spelled!)}]");
        text.AppendLine($"  [{from.Label}→{linkType.Label}→{to.Label}]");
        foreach (Link link in to.LinksFrom)
            if (link.LinkType == linkType && link.From != from)
                text.AppendLine($"  [{link.From!.Label}→{linkType.Label}→{to.Label}]   {link.Weight:P0} of the examples");
        text.Append("Evidence: " + string.Join(", ", from.LinksTo.Where(link => link.LinkType?.Label == "evidence").Select(link => link.To!.Label)));
        return text.ToString();
    }

    // What is wrong with an input, or null; with the relationship and the class of the words that have it.
    private string? Problem(string relationship, out Thought? linkType, out Thought? wordClass, params string[] words)
    {
        if (spelled is null) Initialize();
        linkType = theUKS.Labeled(relationship.Trim());
        wordClass = linkType is null ? null : ExampleClass(linkType);
        if (wordClass is null) return $"\"{relationship}\" is not an inflection of a word class.";
        foreach (string word in words)
            if (Clean(word).Length == 0 || !Clean(word).All(char.IsLetter)) return "Type one word in each field.";
        return null;
    }

    // The class of the words an inflection is of ([plural→inflects→noun]).
    private Thought? ExampleClass(Thought linkType) =>
        linkType.GetTargetOfFirstLinkOfType(marksInflection!) is Thought inflection ? ClassesInflected(inflection).FirstOrDefault() : null;

    private string? StoredForm(string spelling, Thought linkType)
    {
        foreach (Thought word in ModuleWord.FindWordsBySpelling(theUKS, spelling))
            if (word.LinksTo.FirstOrDefault(link => link.LinkType == linkType) is Link link) return Spelling(link.To!);
        return null;
    }

    // A form nothing else uses goes, spelling and all; one that is a word of its own stays.
    private void ForgetForm(Thought form)
    {
        if (!IsBaseWord(form) && !BasesOf(form).Any()) form.Delete();
    }

    private static string Clean(string word) => word.Trim().ToLowerInvariant();
}
