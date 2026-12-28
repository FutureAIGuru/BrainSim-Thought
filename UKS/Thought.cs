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

namespace UKS;

/// <summary>
/// The single kind of element in a UKS. A Thought can stand for anything: an object, an attribute, a
/// word, an action. It has a label, links to other Thoughts (<see cref="LinksTo"/>), and a place in
/// the is-a hierarchy (<see cref="Parents"/>, <see cref="Children"/>), from which it inherits.
/// </summary>
/// <remarks>
/// Thoughts are compared by identity: two Thoughts are equal only if they are the same object. A label
/// finds a Thought (<see cref="UKS.Labeled"/>) but is never compared.
/// </remarks>
public partial class Thought
{
    /// <summary>The store this Thought belongs to; it never changes.</summary>
    public UKS Store { get; }

    /// <summary>
    /// Creates an unlabeled Thought in the store. It becomes a stored Thought when it is given a label;
    /// usually <see cref="UKS.GetOrAddThought"/> or <see cref="UKS.AddThought"/> is simpler.
    /// </summary>
    public Thought(UKS store)
    {
        Store = store ?? throw new ArgumentNullException(nameof(store));
        CreatedCycle = Store.Cycle;
    }

    /// <summary>Creates a copy of a Thought's label, weights and value, without its links.</summary>
    /// <param name="r">The Thought to copy; for a link, construct a <see cref="Link"/> instead.</param>
    public Thought(Thought r) : this(r.Store)
    {
        if (r is Link)
            return;
        Weight = r.Weight;
        MaxWeight = r.MaxWeight;
        IsPlastic = r.IsPlastic;
        Value = r.Value;
        Label = r.Label;
        
    }

    private string _label = "";

    /// <summary>
    /// The Thought's name, unique in its store and case-insensitive. Setting a label already in use
    /// appends a number, and a trailing * becomes the next free number (dog* gives dog0, dog1, ...).
    /// </summary>
    public string Label
    {
        get => _label;
        set
        {
            if (value == _label) return;
            bool wasUnlabeled = string.IsNullOrWhiteSpace(_label);
            string oldLabel = _label;
            Store.UnindexLabel(_label);
            _label = Store.IndexLabel(value, this);
            // A Thought is created when it is first labeled; an open transaction records it, or the relabel.
            if (wasUnlabeled && !string.IsNullOrWhiteSpace(_label))
                Store.Record(UKSTransaction.Change.ThoughtCreated, this);
            else if (!wasUnlabeled && oldLabel != _label)
                Store.Record(UKSTransaction.Change.ThoughtRelabeled, this, oldLabel);
            // A private pattern can become a stored Thought with existing links.
            if (wasUnlabeled && !string.IsNullOrWhiteSpace(_label) && _linksTo.Count != 0)
                foreach (var link in LinksTo)
                {
                    link.AddDefaultLabel();
                    link.LinkType?.AddDefaultLabel();
                    link.To?.AddDefaultLabel();
                }
        }
    }

    private readonly List<Link> _linksTo = new();   // links to "has", "is", is-a, many others
    private readonly List<Link> _linksFrom = new(); // links from
    private readonly List<Link> _linksAsType = new(); // links which use this Thought as their LinkType

    /// <summary>This Thought's own links (it is their source), as a copy that is safe to keep.</summary>
    public IReadOnlyList<Link> LinksTo
    {
        get { lock (_linksTo) return new List<Link>(_linksTo); }
    }

    /// <summary>The links that have this Thought as their target, as a copy that is safe to keep.</summary>
    public IReadOnlyList<Link> LinksFrom { get { lock (_linksFrom) { return new List<Link>(_linksFrom.AsReadOnly()); } } }

    /// <summary>The links that have this Thought as their type, as a copy that is safe to keep.</summary>
    public IReadOnlyList<Link> LinksAsType { get { lock (_linksAsType) return new List<Link>(_linksAsType); } }

    // LINK OPERATIONS

    private List<Link>? _mentionedIn;

    /// <summary>
    /// The stored links that hold a link this Thought is part of which is not itself stated: for Rover,
    /// [Fido→thinks→[Rover→is→hungry]]. Such a link is not among Rover's own links, since Rover is not said to be
    /// hungry. A remembered value ([Rover→was.located→yard] in Rover's events) counts, held by its sequence element.
    /// </summary>
    public IReadOnlyList<Link> MentionedIn
    {
        get
        {
            List<Link>? mentions = _mentionedIn;
            if (mentions is null) return [];
            lock (mentions) return mentions.ToList();
        }
    }

    internal void AddMention(Link holder)
    {
        List<Link> mentions = LazyInitializer.EnsureInitialized(ref _mentionedIn)!;
        lock (mentions) mentions.Add(holder);
    }

    internal void RemoveMention(Link holder)
    {
        List<Link>? mentions = _mentionedIn;
        if (mentions is null) return;
        lock (mentions) mentions.RemoveAll(link => ReferenceEquals(link, holder));
    }

    /// <summary>
    /// Adds the link [this → linkType → to] unless it already exists. An unknown label creates the
    /// Thought (under LinkType for the link type, else under Unknown). The target may be empty.
    /// </summary>
    /// <returns>The new or existing link, or null if the link type is empty.</returns>
    public Link? AddLink(ThoughtRef linkType, ThoughtRef to)
    {
        Thought? type = linkType.GetOrAdd(Store, "LinkType");
        if (type is null) return null;
        Thought? target = to.GetOrAdd(Store, "Unknown");

        Link? existing = HasLink(type, target);
        if (existing is not null)
            return existing;

        var r = new Link(Store)
        {
            LinkType = type,
            From = this,
            To = target,
            LastFiredCycle = Store.Cycle,
        };
        // Unlabeled prototypes can build a private pattern without indexing it.
        if (!string.IsNullOrEmpty(Label))
        {
            r.AddDefaultLabel();
            type.AddDefaultLabel();
            target?.AddDefaultLabel();
        }
        if (target is not null)
        {
            lock (_linksTo)
                lock (type._linksAsType)
                lock (target._linksFrom)
                {
                    LinksToWriteable.Add(r);
                    type._linksAsType.Add(r);
                    target.LinksFromWriteable.Add(r);
                }
        }
        else
        {
            lock (_linksTo)
            lock (type._linksAsType)
            {
                LinksToWriteable.Add(r);
                type._linksAsType.Add(r);
            }
        }
        if (target is Link || this is Link) UKS.AddMentions(r);
        Store.Record(UKSTransaction.Change.LinkAdded, r);
        return r;
    }

    /// <summary>
    /// This Thought's own link of the given type to the given target (to any target if it is empty), or
    /// null if there is none or a label is unknown. Inherited links are not included; see
    /// <see cref="UKS.GetAttributes"/>.
    /// </summary>
    public Link? HasLink(ThoughtRef linkType, ThoughtRef to = default)
    {
        Thought? type = linkType.Find(Store);
        Thought? target = to.Find(Store);
        if (type is null || (target is null && !to.IsEmpty)) return null;
        lock (_linksTo)
        {
            foreach (Link r in _linksTo)
            {
                if (ReferenceEquals(r.LinkType, type) && (target is null || Link.SameConnection(r.To, target)))
                    return r;
            }
        }
        return null;
    }

    /// <summary>
    /// The first of this Thought's links matching the given source, type and target, where an empty
    /// one matches anything; null if there is none, all three are empty, or a label is unknown.
    /// </summary>
    public Link? HasLink(ThoughtRef from, ThoughtRef linkType, ThoughtRef to)
    {
        if (from.IsEmpty && linkType.IsEmpty && to.IsEmpty) return null;
        Thought? source = from.Find(Store), type = linkType.Find(Store), target = to.Find(Store);
        if ((source is null && !from.IsEmpty) || (type is null && !linkType.IsEmpty) ||
            (target is null && !to.IsEmpty)) return null;
        foreach (Link r in LinksTo)
            if ((source is null || Link.SameConnection(r.From, source)) &&
                (type is null || ReferenceEquals(r.LinkType, type)) &&
                (target is null || Link.SameConnection(r.To, target))) return r;
        return null;
    }

    /// <summary>
    /// Removes the link [this → linkType → to], if present. An empty target means a link with no target;
    /// an unknown label removes nothing.
    /// </summary>
    public void RemoveLink(ThoughtRef linkType, ThoughtRef to)
    {
        Thought? type = linkType.Require(Store);
        Thought? target = to.Require(Store);
        if (type is null || (target is null && !to.IsEmpty)) return;
        RemoveLink(new Link(Store) { From = this, LinkType = type, To = target });
    }

    /// <summary>
    /// Removes a stored link. <paramref name="r"/> may be an unstored copy: the link with the same source,
    /// type and target is removed.
    /// </summary>
    public void RemoveLink(Link r)
    {
        if (r is null) return;
        if (r.LinkType is null) return;

        Link? storedLink = r;
        if (r.From is not null)
        {
            lock (r.From._linksTo)
                storedLink = r.From._linksTo.Find(candidate => Link.SameConnection(candidate, r));
        }
        if (storedLink is null) return;

        if (storedLink.From is not null)
            lock (storedLink.From._linksTo)
                storedLink.From._linksTo.Remove(storedLink);
        lock (storedLink.LinkType!._linksAsType)
            storedLink.LinkType._linksAsType.Remove(storedLink);
        if (storedLink.To is not null)
            lock (storedLink.To._linksFrom)
                storedLink.To._linksFrom.Remove(storedLink);

        storedLink.Store.Record(UKSTransaction.Change.LinkRemoved, storedLink);
        storedLink.Delete();
        if (storedLink.To is Link || storedLink.From is Link) Store.RemoveMentions(storedLink);
    }

    /// <summary>The direct parents: targets of this Thought's is-a links.</summary>
    public IReadOnlyList<Thought> Parents
    {
        get
        {
            if (Store.IsAType is not Thought isA) return [];
            var parents = new List<Thought>();
            AddParentsTo(parents, isA);
            return parents;
        }
    }

    // Parents and the ancestor checks are asked thousands of times for each thing recognized, so they are written as
    // loops over one list: they made most of the garbage of reading a sentence.
    private void AddParentsTo(List<Thought> parents, Thought isA)
    {
        lock (_linksTo)
            foreach (Link link in _linksTo)
                if (link.LinkType == isA && link.To is Thought parent && !parents.Contains(parent)) parents.Add(parent);
    }

    // This Thought and every ancestor, nearest first, each once.
    private List<Thought> SelfAndAncestors()
    {
        var reached = new List<Thought> { this };
        if (Store.IsAType is Thought isA)
            for (int next = 0; next < reached.Count; next++) reached[next].AddParentsTo(reached, isA);
        return reached;
    }

    /// <summary>The direct children: sources of is-a links to this Thought.</summary>
    public IReadOnlyList<Thought> Children
    {
        get
        {
            if (Store.IsAType is not Thought isA) return [];
            lock (_linksFrom) return _linksFrom.Where(x => x.LinkType == isA).Select(x => x.From).OfType<Thought>().ToList();
        }
    }

    /// <summary>
    /// Makes this Thought a child of the parent (an is-a link) unless it already is.
    /// An unknown label creates the parent under Unknown.
    /// </summary>
    /// <returns>The is-a link, or null if the parent is empty.</returns>
    public Link? AddParent(ThoughtRef parent)
    {
        // is-a is found, never created: creating a Thought adds its parent, which would come back here.
        if (Store.Labeled("is-a") is not Thought isA) return null;
        Thought? t = parent.GetOrAdd(Store, "Unknown");
        return t is null ? null : AddLink(isA, t);
    }

    /// <summary>Removes the is-a link to the parent, if present; an unknown label removes nothing.</summary>
    public void RemoveParent(ThoughtRef parent) => RemoveLink("is-a", parent);

    /// <summary>Every ancestor (parents, their parents, ...), nearest first, each once; not this Thought.</summary>
    public IEnumerable<Thought> Ancestors
    {
        get
        {
            if (Store.IsAType is not Thought isA) yield break;
            var reached = new List<Thought>();
            AddParentsTo(reached, isA);
            for (int next = 0; next < reached.Count; next++)
            {
                yield return reached[next];
                reached[next].AddParentsTo(reached, isA);
            }
        }
    }

    /// <summary>Every descendant (children, their children, ...), nearest first, each once; not this Thought.</summary>
    public IEnumerable<Thought> Descendants
    {
        get
        {
            var queue = new Queue<Thought>(Children);
            var seen = new HashSet<Thought>();

            while (queue.Count > 0)
            {
                var child = queue.Dequeue();
                if (child is null || !seen.Add(child)) continue;

                yield return child;

                foreach (var gc in child.Children)
                    queue.Enqueue(gc);
            }
        }
    }

    /// <summary>
    /// True if <paramref name="ancestor"/> is this Thought or one of its ancestors. An unknown label is
    /// never an ancestor.
    /// </summary>
    public bool HasAncestor(ThoughtRef ancestor)
    {
        Thought? t = ancestor.Find(Store);
        return t is not null && (t == this || SelfAndAncestors().Contains(t));
    }

    /// <summary>
    /// Adds a hasProperty link to the property unless this Thought already has it, directly or by
    /// inheritance. An unknown label creates the property under Unknown.
    /// </summary>
    /// <returns>The property, or null if it is empty.</returns>
    public Thought? AddProperty(ThoughtRef property)
    {
        Thought? t = property.GetOrAdd(Store, "Unknown");
        if (t is not null && !HasProperty(t))
            AddLink("hasProperty", t);
        return t;
    }

    /// <summary>True if this Thought or one of its ancestors has a hasProperty link to the property.</summary>
    public bool HasProperty(ThoughtRef property)
    {
        Thought? t = property.Find(Store);
        if (t is null || Store.HasPropertyType is not Thought hasProperty) return false;
        foreach (Thought thought in SelfAndAncestors())
            lock (thought._linksTo)
                foreach (Link link in thought._linksTo)
                    if (link.LinkType == hasProperty && link.To == t) return true;
        return false;
    }

    private float _weight = 1;

    /// <summary>
    /// Strength or confidence, 1 by default. A query multiplies the weights along an inheritance path and
    /// orders its results by weight; repeating a statement strengthens its link.
    /// </summary>
    public float Weight
    {
        get => _weight;
        set => _weight = value;
    }

    private float _maxWeight = 1;

    /// <summary>An upper limit on <see cref="Weight"/> for learning code to respect; the store saves it but does not use it.</summary>
    public float MaxWeight
    {
        get => _maxWeight;
        set => _maxWeight = value;
    }

    /// <summary>
    /// True if learning may still change this Thought's weight. The store saves the flag but does not act
    /// on it; structural Thoughts and links are not plastic.
    /// </summary>
    public bool IsPlastic { get; set; }

    private object? _value;

    /// <summary>Any object attached to the Thought. Only a string value is saved to a file.</summary>
    public object? Value
    {
        get => _value;
        set { _value = value; }
    }

    /// <summary>
    /// Fires the Thought: records the cycle, extends a finite time to live, and raises <see cref="UKS.ThoughtFired"/>.
    /// </summary>
    public void Fire()
    {
        if (Store.SuppressFiring)
            return;
            
        LastFiredCycle = Store.Cycle;
        if (TimeToLive != Forever) TimeToLive += 20 * UKS.CyclesPerSecond;
        Store.RaiseThoughtFired(this);
    }

    /// <summary>The <see cref="UKS.Cycle"/> at which this Thought last fired; 0 if it never has.</summary>
    public long LastFiredCycle;

    /// <summary>True if this Thought fired within the last <paramref name="cycles"/> cycles.</summary>
    public bool FiredWithin(long cycles) => LastFiredCycle != 0 && Store.Cycle - LastFiredCycle < cycles;

    /// <summary>The <see cref="UKS.Cycle"/> at which this Thought was created.</summary>
    public long CreatedCycle { get; }

    /// <summary>A <see cref="TimeToLive"/> of -1: the Thought never expires.</summary>
    public const long Forever = -1;

    private long _timeToLive = Forever;

    /// <summary>
    /// Cycles left before this Thought (or link) is deleted, counted down by <see cref="UKS.AdvanceCycle"/>.
    /// <see cref="Forever"/> (the default) means it never expires; firing extends a finite time.
    /// </summary>
    public long TimeToLive
    {
        get => _timeToLive;
        set
        {
            _timeToLive = value < 0 ? Forever : value;
            Store.TrackMortality(this);
        }
    }

    /// <summary>
    /// Removes this Thought from its store with all its links. Its children move to its parents (a
    /// wildcard child is deleted instead), and sequences only it refers to are deleted. Deleting a link removes it
    /// from its source.
    /// </summary>
    public void Delete()
    {
        // A Link is also a Thought. If it is still installed in the graph, detach
        // it first; RemoveLink calls back here after the detachment is complete.
        if (this is Link link && link.From is not null)
        {
            bool isAttached;
            lock (link.From._linksTo)
                isAttached = link.From._linksTo.Any(candidate => ReferenceEquals(candidate, link));
            if (isAttached)
            {
                link.From.RemoveLink(link);
                return;
            }
        }

        List<Thought> replacementParents = this is Link ? new() : Parents.ToList();
        List<Thought> childrenToReparent = this is Link ? new() : Children.ToList();

        if (this is not Link) Store.ReplaceDeletedSequenceValues(this);
        // LinksAsType, LinksTo and LinksFrom copy each list under its lock: other threads may be adding links.
        foreach (Link typedLink in LinksAsType)
            typedLink.From?.RemoveLink(typedLink);

        foreach (Link r in LinksTo
            .Where(candidate => candidate.To is SeqElement seq && ReferenceEquals(seq.FRST, seq))
            .ToList())
        {
            // A record on a sequence that refers to its own first element doesn't own the sequence.
            if (r.To is SeqElement sequence && !UKS.IsRecordedOn(sequence, r))
                Store.DeleteSequence(sequence);
        }

        foreach (Link r in LinksTo)
            RemoveLink(r);

        foreach (Link r in LinksFrom)
            (r.From ?? this).RemoveLink(r);

        Store.DeleteMentions(this);

        foreach (Thought child in childrenToReparent)
        {
            // A class-specific wildcard has no meaning after its class is
            // deleted. Promoting it to the class's parent turns an internal
            // matcher into an ordinary sibling, so remove it instead.
            if (child.HasProperty("isWildcard"))
            {
                child.Delete();
                continue;
            }

            foreach (Thought parent in replacementParents)
                if (!ReferenceEquals(child, parent) && !ReferenceEquals(parent, this))
                    child.AddParent(parent);

            if (child.Parents.Count == 0 && Store.Labeled("Unknown") is Thought unknown)
                child.AddParent(unknown);
        }

        Store.TrackMortality(this, forget: true);
        Store.UnindexLabel(Label);
        lock (Store.AtomicThoughts)
            Store.AtomicThoughts.Remove(this);
        if (this is not Link) Store.Record(UKSTransaction.Change.ThoughtDeleted, this, Label);
    }

    /// <summary>The label, followed by _V: and the value if there is one.</summary>
    public override string ToString()
    {
        string retVal = Label.Trim();
        if (Value is not null)
            retVal += "_V:" + Value.ToString();

        return retVal;
    }

    /// <summary>Unsafe writeable list of outgoing links.</summary>
    internal List<Link> LinksToWriteable { get => _linksTo; }

    /// <summary>Unsafe writeable list of incoming links.</summary>
    internal List<Link> LinksFromWriteable { get => _linksFrom; }

    internal List<Link> LinksAsTypeWriteable { get => _linksAsType; }

    // A label the store made up (NextGeneratedLabel), as opposed to a name.
    internal bool HasGeneratedLabel => Label.StartsWith("unl_", StringComparison.OrdinalIgnoreCase);

    // One cycle passes: true when the time to live has run out.
    internal bool CountDown()
    {
        if (_timeToLive == Forever) return false;
        if (_timeToLive > 0) _timeToLive--;
        return _timeToLive == 0;
    }

    /// <summary>
    /// Assigns a default label to a link thought when missing.
    /// </summary>
    internal Thought AddDefaultLabel()
    {
        if (string.IsNullOrWhiteSpace(Label))
            Label = Store.NextGeneratedLabel();
        return this;
    }

    // The targets of this Thought's own "is" and "hasAttribute" links (not inherited).
    internal List<Thought> DirectAttributes()
    {
        Thought? isType = Store.Labeled("is"), hasAttribute = Store.Labeled("hasAttribute");
        return LinksTo.Where(link => link.To is not null && link.LinkType is not null &&
                (link.LinkType == isType || link.LinkType == hasAttribute))
            .Select(link => link.To!).ToList();
    }

    // The closure from this Thought (the root), breadth first over links and is-a children: what a
    // file writes for the root.
    // With withMentions, then also what only mentions them ([Lily→wants→[Lily→plays]]: the playing, on no Thought's own links).
    internal IEnumerable<Thought> EnumerateSubThoughts(bool withMentions = false)
    {
        Thought? isA = Store.IsAType;
        // This is graph traversal, so distinct objects must remain distinct even
        // when Thought.Equals considers them structurally equivalent. In
        // particular, anonymous sequence values may be equal links that still
        // require separate persistence entries.
        var visited = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        var q = new Queue<Thought>();

        void EnqueueIfNew(Thought? t)
        {
            if (t is null) return;
            if (visited.Add(t))
                q.Enqueue(t);
        }

        EnqueueIfNew(this);
        foreach (var isaLink in this.LinksTo.Where(x => x.LinkType == isA))
            yield return isaLink;

        var holders = new List<Link>();
        while (q.Count > 0 || holders.Count > 0)
        {
            if (q.Count == 0)
            {
                foreach (Link holder in holders) EnqueueIfNew(holder);
                holders.Clear();
                continue;
            }
            var t = q.Dequeue();
            if (t is null) continue;
            if (withMentions) holders.AddRange(t.MentionedIn);

            if (t is Link lnk)
            {
                yield return lnk;
                EnqueueIfNew(lnk.LinkType);
                EnqueueIfNew(lnk.To);
            }

            if (t is SeqElement s)
            {
                for (SeqElement? e = s; e is not null; e = e.NXT) EnqueueIfNew(e);
            }
            foreach (var isaLink in t.LinksFrom.Where(x => x.LinkType == isA))
            {
                EnqueueIfNew(isaLink);
                EnqueueIfNew(isaLink.From);
            }
            foreach (var link in t.LinksTo.Where(x => x.LinkType != isA))
            {
                EnqueueIfNew(link);
                EnqueueIfNew(link.To);
            }
        }
    }
}
