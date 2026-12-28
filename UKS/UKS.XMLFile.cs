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
using System.ComponentModel;
using System.Diagnostics;
using System.Xml.Serialization;

namespace UKS;

// XML files: the whole store saved and loaded (SaveXml, LoadXml), and Copy, which goes through the
// same snapshot. Thoughts are flattened into sThought records whose links refer to each other by index.
public partial class UKS
{
    /// <summary>
    /// Saves the store to an XML file: labels, links, weights and string values (not firing or time to live).
    /// </summary>
    /// <param name="path">The file; empty to reuse <see cref="FileName"/>.</param>
    /// <returns>True if the file was written.</returns>
    public bool SaveXml(string path = "")
    {
        //if you don't pass in a file name, it uses the previous name
        if (!String.IsNullOrEmpty(path)) { fileName = path; }
        return WriteSaveSnapshot(CaptureSaveSnapshot(), fileName);
    }

    /// <summary>Replaces the store's content with an XML file written by <see cref="SaveXml"/>.</summary>
    /// <param name="path">The file; empty to reuse <see cref="FileName"/>.</param>
    /// <returns>True if the file was read.</returns>
    public bool LoadXml(string path = "")
    {
        //stash the current BrainSim configuration
        var contentToRestore = ExtractPortionOfUKS(Labeled("BrainSim"));

        Stream file;
        if (!String.IsNullOrEmpty(path)) { fileName = path; }
        try
        {
            file = File.Open(fileName, FileMode.Open, FileAccess.Read, FileShare.Read);  // several stores may load one file at once
        }
        catch (Exception e)
        {
            Debug.WriteLine("Could not open file because: " + e.Message);
            return false;
        }

        XmlSerializer reader1 = new(UKSTemp.GetType());
        try
        {
            UKSTemp = (List<sThought>?)reader1.Deserialize(file) ?? new();
        }
        catch (Exception e)
        {
            file.Close();
            Debug.WriteLine("Network file load failed, a blank network will be opened. \r\n\r\n" + e.InnerException);
            return false;
        }
        file.Close();

        DeFormatContentAfterLoading();
        ApplyPostXmlLoadCompatibility(contentToRestore);
        return true;
    }

    /// <summary>
    /// An independent copy of this store's saved content (what <see cref="SaveXml"/> would write),
    /// e.g. to try a change and inspect the result without touching the original. Like a saved file,
    /// it keeps labels, links, weights and string values, but not firing or time to live.
    /// </summary>
    public UKS Copy()
    {
        UKS copy = new();
        copy.RestoreFromUkTempSnapshot(CaptureSaveSnapshot());
        return copy;
    }

    /// <summary>The file last saved or loaded (<see cref="SaveXml"/>, <see cref="LoadXml"/>).</summary>
    public string FileName { get => fileName; }

    private string fileName = "";

    // A flattened copy of the UKS used while saving and loading XML: circular references are
    // broken by storing indexes into this list (sThought) instead of Thought references.
    private List<sThought> UKSTemp = new();

    // One Thought as written to an XML file, with its links' Thoughts replaced by indexes (so the file has
    // no circular references). Public only because XmlSerializer requires it; not part of the API, so it
    // has no doc comment and the documentation leaves it out (Doxyfile: HIDE_UNDOC_CLASSES).
    public class sThought
    {
        public int index;
        public string label = "";
        [DefaultValue(-1)]
        public int source = -1;
        [DefaultValue(-1)]
        public int linkType = -1;
        [DefaultValue(-1)]
        public int target = -1;
        [DefaultValue(1)]
        public float weight = 1;
        [DefaultValue(1)]
        public float maxWeight = 1;
        [DefaultValue(false)]
        public bool isPlastic;
        // A link only inside another (Fido thinks Rover is hungry), not itself stated: it must not be a fact once loaded.
        [DefaultValue(false)]
        public bool isMentioned;
        [DefaultValue(null)]
        public object? V;
        public override string ToString()
        {
            return $"{index}, {label}";
        }
    }

    /// <summary>
    /// The first half of <see cref="SaveXml"/>: flattens the UKS into the list that
    /// is written to the XML file. This is the only part that reads the UKS, so a caller that
    /// must keep other threads out of the UKS while saving only needs to do so for this call.
    /// </summary>
    internal List<sThought> CaptureSaveSnapshot()
    {
        UKSTemp.Clear();
        uksTempIndex.Clear();
        try
        {
            if (Labeled("BrainSim") is Thought brainSim)
                FormatContentForSaving(brainSim);
            if (Labeled("Thought") is Thought thoughtRoot)
            {
                FormatContentForSaving(thoughtRoot);
                // What only mentions Thoughts last, so that the order of the rest (and of links once loaded) doesn't
                // depend on it.
                FormatContentForSaving(thoughtRoot, withMentions: true);
            }
            return UKSTemp;
        }
        finally
        {
            UKSTemp = new();
            uksTempIndex.Clear();
        }
    }

    /// <summary>
    /// The second half of <see cref="SaveXml"/>: writes a snapshot from
    /// <see cref="CaptureSaveSnapshot"/> to <paramref name="path"/>. It does not touch the UKS.
    /// </summary>
    internal static bool WriteSaveSnapshot(List<sThought> snapshot, string path)
    {
        if (!CanWriteToFile(path, out string message))
        {
            Debug.WriteLine("Could not save file because: " + message);
            return false;
        }

        string tempFilePath = Path.GetTempFileName();
        Stream file = File.Create(tempFilePath);
        file.Position = 0;
        try
        {
            XmlSerializer writer = new XmlSerializer(snapshot.GetType());
            writer.Serialize(file, snapshot);
            file.Close();
            File.Copy(tempFilePath, path, overwrite: true);
        }
        catch (Exception e)
        {
            if (e.InnerException is not null)
                Debug.WriteLine("Xml file write failed because: " + e.InnerException.Message);
            else
                Debug.WriteLine("Xml file write failed because: " + e.Message);
            return false;
        }
        finally
        {
            file.Close();
            // the copy is done (or failed): don't leave a full-size copy behind on every save
            try { File.Delete(tempFilePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return true;
    }

    //label -> position in UKSTemp while saving. Looking entries up here instead of
    //scanning UKSTemp keeps saving linear in the number of Thoughts and Links.
    private readonly Dictionary<string, int> uksTempIndex = new(StringComparer.Ordinal);

    //gets the index of a Thought in the output array
    //and creates an entry if it's not already there.
    private int GetIndex(Thought? t)
    {
        if (t is null) return -1;
        t.AddDefaultLabel();
        if (!uksTempIndex.TryGetValue(t.Label, out int index))
        {
            sThought st = new()
            {
                index = UKSTemp.Count,
                label = t.Label,
                weight = t.Weight,
                maxWeight = t.MaxWeight,
                isPlastic = t.IsPlastic,
                V = t.Value,
            };
            if (t is Link lnk)
            {
                st.isMentioned = !lnk.IsStored;
                st.source = GetIndex(lnk.From);
                st.linkType = GetIndex(lnk.LinkType);
                st.target = GetIndex(lnk.To);
            }
            index = UKSTemp.Count;
            UKSTemp.Add(st);
            uksTempIndex.TryAdd(st.label, index);
        }
        return index;
    }

    private void FormatContentForSaving(Thought? root, bool withMentions = false)
    {
        if (root is null) return;
        GetIndex(root);
        foreach (var t in root.EnumerateSubThoughts(withMentions))
            GetIndex(t);
    }

    /// <summary>
    /// Checks whether the specified file can be opened for writing.
    /// </summary>
    /// <param name="fileName">Path to test for write access.</param>
    /// <param name="message">Outputs the error message if access fails.</param>
    /// <returns><see langword="true"/> if the file is writable; otherwise <see langword="false"/>.</returns>
    internal static bool CanWriteToFile(string fileName, out string message)
    {
        FileStream file1;
        message = "";
        if (File.Exists(fileName))
        {
            try
            {
                file1 = File.Open(fileName, FileMode.Open);
                file1.Close();
                return true;
            }
            catch (Exception e)
            {
                message = e.Message;
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Deserializes UKS XML into the temporary thought list without mutating a UKS instance.
    /// Used by test fixtures to cache Algorithm.xml across many test cases.
    /// </summary>
    internal static List<sThought> DeserializeUkTempFromXmlFile(string path)
    {
        using Stream file = File.Open(path, FileMode.Open, FileAccess.Read);
        XmlSerializer reader = new(typeof(List<sThought>));
        return (List<sThought>?)reader.Deserialize(file) ?? new();
    }

    /// <summary>
    /// Rehydrates a UKS from a cached snapshot (caller must pass a deep copy per test).
    /// </summary>
    internal void RestoreFromUkTempSnapshot(List<sThought> snapshot)
    {
        UKSTemp = snapshot;
        DeFormatContentAfterLoading();
        ApplyPostXmlLoadCompatibility();
    }

    /// <summary>
    /// Same result as WriteTheLink, but fast for big files: WriteTheLink scans the whole
    /// link-type and target lists (e.g. every is-a link), which made loading quadratic.
    /// A link already wired by this load is skipped; one its source doesn't have yet is
    /// appended directly; anything else takes the full WriteTheLink path.
    /// </summary>
    private static void WireLoadedLink(Link lnk, HashSet<Link> wired)
    {
        if (!wired.Add(lnk))
            return;
        Thought from = lnk.From!, linkType = lnk.LinkType!;
        // Same locks, in the same order, as WriteTheLink.
        lock (from.LinksToWriteable)
            lock (linkType.LinksAsTypeWriteable)
            {
                if (from.LinksToWriteable.Any(existing => Link.SameConnection(existing, lnk)))
                {
                    WriteTheLink(lnk);
                    return;
                }
                from.LinksToWriteable.Add(lnk);
                linkType.LinksAsTypeWriteable.Add(lnk);
                if (lnk.To is Thought to)
                    lock (to.LinksFromWriteable)
                        to.LinksFromWriteable.Add(lnk);
            }
    }

    private void ApplyPostXmlLoadCompatibility(List<string>? brainSimContentToRestore = null)
    {
        //EVERYTHING below is for compatibility with older xml files.

        AddBrainSimConfigSectionIfNeeded();

        if (Labeled("BrainSim") is null && brainSimContentToRestore is not null)
        {
            MergeStringListIntoUKS(brainSimContentToRestore);
        }

        //more hacks for compatibility old file formatting
        //this does nothought on updated file content
        AddStatement("inheritable", "is-a", "Property");
        // Supply the negation capability to marker Thoughts in older saved knowledge.
        Thought? isNegative = GetOrAddThought("isNegative", "Property");
        foreach (string markerLabel in new[] { "NOT", "NO" })
            Labeled(markerLabel)?.AddLink("hasProperty", isNegative);
        // Entailment between relationship types came later (UKS.Entailment.cs).
        AddEntailmentKnowledge();
        if (Labeled("has-child") is Thought hasChild)
        {
            Thought? inverseOf = Labeled("inverseOf");
            Thought? isAChild = Labeled("is-a");
            Thought? hasProperty = Labeled("hasProperty");
            Thought? isTransitive = Labeled("isTransitive");
            Thought? inheritable = Labeled("inheritable");
            if (inverseOf is not null && isAChild is not null)
                hasChild.AddLink(inverseOf, isAChild);
            if (hasProperty is not null && isTransitive is not null)
                hasChild.RemoveLink(hasProperty, isTransitive);
            if (hasProperty is not null && inheritable is not null)
                hasChild.RemoveLink(hasProperty, inheritable);
        }
        if (Labeled("is-a") is Thought isA)
        {
            Thought? hasProperty = Labeled("hasProperty");
            Thought? inheritable = Labeled("inheritable");
            Thought? isTransitive = Labeled("isTransitive");
            Thought? inverseOf = Labeled("inverseOf");
            Thought? hasChildLink = Labeled("has-child");
            if (hasProperty is not null && inheritable is not null)
                isA.AddLink(hasProperty, inheritable);
            if (hasProperty is not null && isTransitive is not null)
                isA.AddLink(hasProperty, isTransitive);
            if (inverseOf is not null && hasChildLink is not null)
                isA.RemoveLink(inverseOf, hasChildLink);
            if (hasProperty is not null)
                isA.RemoveLink(hasProperty, default);
        }
        // has was once inheritable too; it is only transitive (GetAttributes: Mary has the fingers her hand
        // has, not its color).
        if (Labeled("has") is Thought has)
        {
            Thought? hasProperty = Labeled("hasProperty");
            Thought? inheritable = Labeled("inheritable");
            if (hasProperty is not null && inheritable is not null)
                has.RemoveLink(hasProperty, inheritable);
        }
    }

    private List<string> ExtractPortionOfUKS(Thought? root)
    {
        List<string> uksContent = new List<string>();
        if (root is null) return uksContent;
        foreach (var descendant in root.Descendants)
        {
            foreach (var r in descendant.LinksTo)
            {
                uksContent.Add(r.ToString());
            }
        }
        return uksContent;
    }

    private void MergeStringListIntoUKS(List<string> contentToRestore)
    {
        AddThought("BrainSim");
        foreach (string s in contentToRestore)
        {
            if (string.IsNullOrWhiteSpace(s)) continue;
            ProcessSingleLine(s.Trim());
        }
    }

    private void DeFormatContentAfterLoading()
    {
        Reset();
        // Allocate all Thoughts before wiring links by their saved indices.
        //allocate all the thoughts
        foreach (sThought st in UKSTemp)
        {
            if (st.source == -1 || st.linkType == -1)
            {
                Thought t = new(this)
                {
                    Label = st.label,
                    Weight = st.weight,
                    MaxWeight = st.maxWeight,
                    IsPlastic = st.isPlastic,
                    Value = st.V,
                };
                AtomicThoughts.Add(t);
            }
            else //this must be a link
            {
                Link l = new(this)
                {
                    Label = st.label,
                    Weight = st.weight,
                    MaxWeight = st.maxWeight,
                    IsPlastic = st.isPlastic,
                    Value = st.V,
                };
            }
        }
        //add contents of links
        // Links wired so far, compared like the Contains checks in WriteTheLink.
        HashSet<Link> wired = new();
        foreach (sThought st in UKSTemp)
        {
            if (st.source == -1 || st.linkType == -1)
            {
            }
            else //this must be a link
            {
                Thought? from = Labeled(UKSTemp[st.source].label);
                Thought? linkType = Labeled(UKSTemp[st.linkType].label);
                Thought? to = st.target != -1 ? Labeled(UKSTemp[st.target].label) : null;
                if (Labeled(st.label) is not Link theLink)
                    continue;
                theLink.To = to;
                theLink.From = from;
                theLink.LinkType = linkType;
                theLink.Weight = st.weight;
                theLink.MaxWeight = st.maxWeight;
                theLink.IsPlastic = st.isPlastic;
                theLink.Value = st.V;
                if (theLink.From is null || theLink.LinkType is null || st.isMentioned)
                    continue;
                // Wire the deserialized link itself. Creating another Link here
                // separates its endpoints from the IF/property metadata attached by label,
                // and can turn a saved condition into an unconditional assertion.
                WireLoadedLink(theLink, wired);
                // AtomicThoughts compares by reference, so Add skips a link already present
                // (a linear Any() scan here made loading quadratic in the file size).
                AtomicThoughts.Add(theLink);
                if (linkType is not null && linkType == VluType)
                    PromoteToSeqElement(theLink.From);
            }
        }
 
        // Demonstrated operations are retained by their exemplars, not asserted
        // on their subjects. Restore that distinction after every link is wired.
        foreach (Link operation in AtomicThoughts.SelectMany(thought => thought.LinksTo)
            .Where(link => ReferenceEquals(link.LinkType, Labeled("demonstrates")))
            .Select(link => link.To).OfType<Link>().ToList())
        {
            if (operation.From is null || operation.To is null || operation.LinkType is null ||
                (!operation.LinkType.HasProperty("setRelationship") && !operation.LinkType.HasProperty("isPossible"))) continue;
            lock (operation.From.LinksToWriteable)
                operation.From.LinksToWriteable.RemoveAll(link => ReferenceEquals(link, operation));
            lock (operation.To.LinksFromWriteable)
                operation.To.LinksFromWriteable.RemoveAll(link => ReferenceEquals(link, operation));
            lock (operation.LinkType.LinksAsTypeWriteable)
                operation.LinkType.LinksAsTypeWriteable.RemoveAll(link => ReferenceEquals(link, operation));
        }
        AddAllMentions();

    }
}
