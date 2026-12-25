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
#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

/// <summary>
/// Sentence memory (step 1 of SENTENCE_MEMORY.md): every input, statement or question, understood or not, is
/// kept under Sentence as a full record: its characters and words (sequences of its own), every reading the
/// recognizer found on them (match records, fills), the reading that won and what came of it. What the matches meant
/// is needed only while the input is read, and goes after it (ForgetMatchMeanings). The record is written outside the undo history (UKS.ChangeOutsideUndo), so it stays whatever the
/// reading leads to; what the reading did to knowledge (facts, a word's guessed class, a learned verb, a
/// referent) is still undone unless the sentence is kept. Sentences fade: each input lowers every earlier
/// sentence's weight; nothing is deleted yet.
/// </summary>
public sealed partial class ModuleInterpret
{
    // Each input lowers every earlier sentence's weight by this; a sentence at ActiveSentence or more is active
    // (about 35 inputs). Only shown so far: nothing reads the weights, nothing is deleted.
    private const float SentenceDecay = 0.98f;
    private const float ActiveSentence = 0.5f;

    // While the input itself is read (not a soft-failure try or a teaching re-read), its record is written
    // outside the undo history.
    private bool recordingInput;
    // The reading that won the last input read (null if none did).
    private Thought? lastWinner;
    // Words the input's record made (outside the undo history, so not CreatedInCurrentChange).
    private readonly HashSet<Thought> madeWhileReading = new(ReferenceEqualityComparer.Instance);
    // The records of kept statements, newest last, for marking one undone (UndoLastInput).
    private readonly List<(string Text, Thought Record)> keptRecords = [];

    // What GetSequenceFromText guesses about the words it reads, made as knowledge after the record (undone with
    // the reading): words capitalized away from the start of a sentence, not known as anything but a guessed
    // noun, are names; a word with no meaning means the concept its spelling names (made if missing).
    private readonly List<Thought> namesHeard = [];
    private readonly List<(Thought Word, string Concept)> meaningsHeard = [];

    private void GuessFromTheText()
    {
        if (theUKS.Labeled("properNoun") is Thought properNoun)
            foreach (Thought word in namesHeard.Where(word => word.Label is not null &&
                word.Parents.All(parent => parent == unknownWordType || parent == noun)))
            {
                word.AddParent(properNoun);
                word.RemoveParent(unknownWordType!);
                word.RemoveParent(noun!);
            }
        foreach (var (word, concept) in meaningsHeard.Where(heard => heard.Word.Label is not null && heard.Word.GetTargetOfFirstLinkOfType(means) is null))
            word.AddLink(means!, theUKS.GetOrAddThought(concept)!);
        namesHeard.Clear();
        meaningsHeard.Clear();
    }

    // Made while this input was read: by its record, or by the change in progress.
    private bool MadeWhileReading(Thought thought) => theUKS.CreatedInCurrentChange(thought) || madeWhileReading.Contains(thought);

    // Writes part of the input's record: outside the undo history while the input itself is read.
    private void AsRecord(Action write)
    {
        if (recordingInput) theUKS.ChangeOutsideUndo(write);
        else write();
    }

    private T AsRecord<T>(Func<T> write)
    {
        T result = default!;
        AsRecord(() => { result = write(); });
        return result;
    }

    /// <summary>
    /// Completes an input's record, outside any transaction: what came of it (hadOutcome: stated, asked,
    /// statedNothing, notRead, or notSettled for a spelling asked about), the reading that won (wonBy); then
    /// every earlier sentence fades a little. Returns the report's line on sentence memory.
    /// </summary>
    private string Remember(Thought record, string text, ReadOutcome outcome, bool asked, Thought? winner, bool kept)
    {
        Thought outcomes = theUKS.GetOrAddThought("readingOutcome", "languageElement")!;
        string name = outcome switch
        {
            ReadOutcome.NotRead => "notRead",
            ReadOutcome.StatedNothing => "statedNothing",
            ReadOutcome.Understood => asked ? "asked" : "stated",
            _ => "notSettled",
        };
        record.AddLink(theUKS.GetOrAddThought("hadOutcome", "readingLink"), theUKS.GetOrAddThought(name, outcomes));
        if (winner is not null && winner.Label is not null) record.AddLink(theUKS.GetOrAddThought("wonBy", "readingLink"), winner);
        if (kept) keptRecords.Add((text, record));
        // Words made for readings no word of the record took (a spelling asked about stops the reading before
        // ResolveReadings forgets them) go, with the concepts made for them.
        HashSet<Thought> taken = new(SentenceWords(record), ReferenceEqualityComparer.Instance);
        // A word that became a form of one taken stays ("trust", the stem LearnVerb gave "trusts").
        foreach (Thought made in madeWhileReading.Where(made => made.Label is not null && made.HasAncestor(wordRoot!) && !taken.Contains(made) &&
                     !(wordForm is not null && made.HasAncestor(wordForm))).ToList())
            Forget(made);
        return FadeSentences(record);
    }

    /// <summary>
    /// Removes the means links of every match ([[[word→startsMatch→template]→endsAt→word]→means→fido]) once an input has
    /// been read and acted on: nothing reads them again, and there are so many that they hide what else points to a
    /// concept. A sentence's matches and the walks they were read with stay, so its meanings can be bound again
    /// (GetMeanings), and what it stated has its own link to it (readFrom). The meanings of words and templates stay.
    /// </summary>
    private void ForgetMatchMeanings()
    {
        if (means is null) return;
        foreach (Link meaning in means.LinksAsType)
            if (meaning.From is Link match && RecognitionAgents.IsMatch(match)) match.RemoveLink(meaning);
    }

    // Every sentence but the newest fades; the newest is at full weight. Returns a line for the report.
    private string FadeSentences(Thought newest)
    {
        if (theUKS.Labeled("Sentence") is not Thought sentences) return "";
        var all = sentences.Children.ToList();
        foreach (Thought sentence in all)
            sentence.Weight = ReferenceEquals(sentence, newest) ? 1 : sentence.Weight * SentenceDecay;
        return $"\n\nSentence memory: {all.Count(sentence => sentence.Weight >= ActiveSentence)} active of {all.Count} " +
            $"(each input fades earlier sentences by {SentenceDecay}; active at {ActiveSentence} or more; nothing is deleted)";
    }

    // A kept statement undone (UndoLastInput): its record stays, marked undone.
    private void MarkUndone(string? undone)
    {
        if (undone is null || keptRecords.Count == 0 || keptRecords[^1].Text != undone) return;
        keptRecords[^1].Record.AddProperty(theUKS.GetOrAddThought("undone", "Property")!);
        keptRecords.RemoveAt(keptRecords.Count - 1);
    }
}
