
#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Reference: a noun phrase that describesReferent ("the black dog", "brown dogs", "the cat in the
// kitchen") means the thing its description picks out, not its class, so reading it says nothing
// about dogs in general. Recognition only records the description, as a descriptor Link
// [head -> oneDescribedAs/kindDescribedAs -> description]; nothing is searched or made until the
// winning reading is executed, so a losing reading leaves no trace.
//  - "the" with a singular (oneDescribedAs): an existing thing of the class that satisfies the
//    description, named or not (Fido, if Fido is the brown dog). More than one: ask which. None: a
//    new instance is made in a statement; a question has no answer.
//  - "the" with a plural (groupDescribedAs): one group of things of the class, found or made like
//    one thing ("the dogs' feet"). A group has no members and no count; what is said of it is said
//    of each member ("the dogs' feet were cold": the group's feet, not dogs' in general).
//  - "a", or a bare plural (kindDescribedAs): a kind, an anonymous subclass with the description,
//    found or made.
//  - A role that namesReferent (the possessive's owner) makes a definite noun phrase filling it a
//    referent even with no description: "the dog's bowls" are owned by one dog, "the dogs' bowls" by
//    a group of dogs, each with at least one bowl.
//  - A description whose type has an inverse (owned-by: owns) is stored the other way round, by the
//    UKS ([fido->owns->collar0]); if the owner already has a relationship to the class (a dog has
//    feet), that relationship is used instead ([dogs0->has->foot0]).
//  - A description that the class itself satisfies tells nothing apart: if dogs are brown, "the
//    brown dog" is just the dog.
//  - An existential's noun phrase (introducedRole: "There was a little girl") introduces a new thing,
//    even said with "a": introducedAs, one new instance; introducedGroupAs, a new group. So does a phrase
//    naming what it describes with "a" ("a boy named Tim"); the new thing is named when made (Name).
// Context that might settle which of several is meant is not considered yet.
public sealed partial class ModuleInterpret
{
    private sealed class UnclearReferentException(string message) : FormatException(message);

    private bool IsReferentDescriptor(Thought? meaning) =>
        meaning is Link { LinkType: Thought type } && theUKS.Labeled("referentDescriptor") is Thought descriptor && type.HasAncestor(descriptor);

    // A descriptor that introduces a new thing (introducedAs, introducedGroupAs).
    private bool IsIntroduction(Thought? meaning) =>
        IsReferentDescriptor(meaning) && ((Link)meaning!).LinkType!.Label is "introducedAs" or "introducedGroupAs";

    /// <summary>
    /// A value filling an existential's noun phrase (introducedRole) as a new thing: a descriptor's outermost
    /// layer, which decides how it is found, becomes an introduction; a bare class ("There was a girl") a
    /// descriptor with no description. A plural is a new group.
    /// </summary>
    private Thought Introduced(Thought value, bool isPlural)
    {
        Thought type = theUKS.GetOrAddThought(isPlural ? "introducedGroupAs" : "introducedAs", "referentDescriptor")!;
        if (IsReferentDescriptor(value)) return new Link(((Link)value).From, type, ((Link)value).To);
        return value is Link ? value : new Link(value, type, null);
    }

    // "a ball", "a red ball" in a question ("Does Lucy have a red ball?": a role that seeksReferent): any such thing.
    private Thought Sought(Thought value)
    {
        Thought type = theUKS.GetOrAddThought("soughtAs", "referentDescriptor")!;
        if (IsReferentDescriptor(value)) return new Link(((Link)value).From, type, ((Link)value).To);
        return value is Link ? value : new Link(value, type, null);
    }

    private bool IsSought(Thought? meaning) => IsReferentDescriptor(meaning) && ((Link)meaning!).LinkType!.Label == "soughtAs";

    // What a question finds of the kind sought that fits its description. If nothing, what was denied of the kind, or of what
    // fits, answers it ("No, Lucy does not have a ball.").
    private List<Link> AnyFitting(Thought from, Thought type, Link sought)
    {
        var fitting = new List<Link>();
        if (Description(sought, question: true, out Thought? kindOf) is not { } described || kindOf is null) return fitting;
        var constraints = described.Select(part => (Type: Ordinary(part.Type), part.Target, part.Reversed)).ToList();
        // "a ball" may be answered as it is asked ("A dog has a tail."), with the rules and reasons that bear on it.
        if (described.Count == 0)
        {
            fitting = Execute([new Link(from, type, kindOf)]);
            if (fitting.Count > 0 || refutation is not null) return fitting;
        }
        Link? denied = null;
        foreach (Link found in Execute([new Link(from, type, theUKS.GetOrAddThought($"??.{kindOf.Label}"))]))
        {
            if (found.To is not Thought thing) continue;
            bool fits = Satisfies(thing, kindOf, constraints);
            if (!found.LinkType!.HasAncestor("not") || type.HasAncestor("not")) { if (fits) fitting.Add(found); }
            else if (ReferenceEquals(thing, kindOf) || fits && constraints.Count > 0) denied ??= found;
        }
        if (fitting.Count == 0 && !IsOpen(from)) refutation ??= denied;
        return fitting;
    }

    // One thing, not a kind or a group: made as one from a description, or with no kinds or members and no common noun ("beagle").
    private bool IsOneThing(Thought thing)
    {
        if (thing is Link || IsOpen(thing) || HasOwnProperty(thing, theUKS.GetOrAddThought("isAnonymousClass", "Property")!) ||
            HasOwnProperty(thing, theUKS.GetOrAddThought("isGroup", "Property")!)) return false;
        if (HasOwnProperty(thing, theUKS.GetOrAddThought("isInstance", "Property")!)) return true;
        if (thing.Children.Any()) return false;
        foreach (Link meaning in thing.LinksFrom)
            if (meaning.LinkType == means && meaning.From?.HasAncestor("commonNoun") == true) return false;
        return true;
    }

    // Whether a word filling an element in a match is plural.
    private bool IsPluralIn(SeqElement element, SeqElement start, SeqElement last, Thought match)
    {
        for (SeqElement? word = start; word is not null && word != last.NXT; word = word.NXT)
            if (Fills(word, element, match) && ReferenceEquals(InflectionOf(word), plural)) return true;
        return false;
    }

    // An introduced thing (an existential's meaning): made, named, and its class and description are what was stated.
    private IEnumerable<Link> Introduce(Link introduction)
    {
        if (Referent(introduction, question: false) is not Thought made) return [];
        return made.LinksTo.Where(link => link.LinkType == isA).Concat(DescriptionOf(made, introduction)).ToList();
    }

    /// <summary>
    /// A describing phrase's meanings, as one descriptor: its head (the class, or a descriptor of an
    /// inner phrase) and the description about that head. Whether it picks out one thing or a kind
    /// depends on its words: a first word that isDefinite, and a head that is not plural, pick out one.
    /// </summary>
    private List<Thought> DescribedReferent(List<Thought> meanings, Thought match, SeqElement pattern, SeqElement start, SeqElement last)
    {
        Thought? head = meanings.FirstOrDefault(meaning => meaning is not Link || IsReferentDescriptor(meaning));
        // A description is about the head as its source ("the dog chasing the cat") or as its target ("the cat Fido chased").
        List<Link> descriptions = meanings.OfType<Link>().Where(meaning => !IsReferentDescriptor(meaning) &&
            (ReferenceEquals(meaning.From, head) || ReferenceEquals(meaning.To, head))).ToList();
        if (head is null || descriptions.Count == 0) return meanings;

        // The element the head comes from, and whether any word filling it is plural.
        Thought? headValue = TemplateOf(match).LinksTo.FirstOrDefault(link => link.LinkType == means && link.To is not Link)?.To;
        SeqElement? headElement = pattern;
        while (headElement is not null && !ReferenceEquals(headElement.VLU, headValue)) headElement = headElement.NXT;
        bool isPlural = false;
        for (SeqElement? word = start; word is not null && word != last.NXT; word = word.NXT)
            isPlural |= headElement is not null && Fills(word, headElement, match) &&
                ReferenceEquals(InflectionOf(word), plural);
        // Definite: the first word ("the black dog"), or a word of this phrase's own ("Fido's collar").
        bool definite = start.VLU.HasProperty("isDefinite");
        for (SeqElement? element = pattern; element is not null && !definite; element = element.NXT)
            for (SeqElement? word = start; word is not null && word != last.NXT && !definite; word = word.NXT)
                definite = IsDefiniteIn(word, element) && Fills(word, element, match);
        // "a boy named Tim" is one new boy, not a kind of boy.
        bool named = !definite && descriptions.Any(description => description.LinkType is Thought type && Ordinary(type).Label == "namedAs");
        Thought type = theUKS.GetOrAddThought(named ? (isPlural ? "introducedGroupAs" : "introducedAs") :
            !definite ? "kindDescribedAs" : isPlural ? "groupDescribedAs" : "oneDescribedAs", "referentDescriptor");
        // "the cat with the collar": a description whose type describesAs another says that one (the cat has a collar).
        for (int i = 0; i < descriptions.Count; i++)
            if (descriptions[i].LinkType is Thought said && Unmooded(said).GetTargetOfFirstLinkOfType("describesAs") is Thought describedAs)
                descriptions[i] = new Link(descriptions[i].From, theUKS.GetOrAddThought(describedAs.Label + ".!")!, descriptions[i].To);
        // Each further description is a layer around the first (Description reads them all).
        Thought descriptor = head;
        foreach (Link description in descriptions) descriptor = new Link(descriptor, type, NamedReferent(description, match, pattern, start, last));
        var result = new List<Thought> { descriptor };
        result.AddRange(meanings.Where(meaning => !ReferenceEquals(meaning, head) && !descriptions.Contains(meaning)));
        return result;
    }

    // Whether a word is definite where it stands: itself (w:the), or as the class it fills there ("Fido's": a
    // possessiveMarker). "That" is definite as a demonstrative ("that dog"), not as a relative pronoun ("a dog that barks").
    private bool IsDefiniteIn(SeqElement word, SeqElement element)
    {
        if (HasOwnProperty(word.VLU, theUKS.GetOrAddThought("isDefinite", "Property")!)) return true;
        foreach (Thought wordClass in ElementClasses(element.VLU))
            if (wordClass.HasProperty("isDefinite")) return true;
        return !element.VLU.HasProperty(isWildcard) && word.VLU.HasProperty("isDefinite");
    }

    /// <summary>
    /// A description whose target fills a role that namesReferent, said with a definite word ("the
    /// dog's"): the target becomes a descriptor with no description of its own, one thing, or a group
    /// if a word filling the role is plural. Otherwise the description as it is.
    /// </summary>
    private Link NamedReferent(Link description, Thought match, SeqElement pattern, SeqElement start, SeqElement last)
    {
        if (description.To is null or Link) return description;
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
        {
            if (!element.VLU.HasProperty("namesReferent")) continue;
            SeqElement? first = null;
            bool isPlural = false;
            for (SeqElement? word = start; word is not null && word != last.NXT; word = word.NXT)
                if (Fills(word, element, match))
                {
                    first ??= word;
                    isPlural |= ReferenceEquals(InflectionOf(word), plural);
                }
            if (first is null || !first.VLU.HasProperty("isDefinite")) continue;
            Thought type = theUKS.GetOrAddThought(isPlural ? "groupDescribedAs" : "oneDescribedAs", "referentDescriptor");
            return new Link(description.From, description.LinkType, new Link(description.To, type, null));
        }
        return description;
    }

    /// <summary>
    /// One way to read what a descriptor picks out (phase 7c): an existing thing the description fits (a
    /// query result, weight 1), or none, to be made (the weak default, newReferentReading's weight).
    /// </summary>
    private sealed record ReferentReading(Thought? Existing, float Weight);

    /// <summary>
    /// The Thought a descriptor picks out. Its readings (ReferentReadings) are what a query for the
    /// description finds and, in a statement, a new one; the strongest is taken, made if it is the new one.
    /// A descriptor nested in the head ("the black dog in the kitchen") adds its description; the outermost
    /// decides how it is found.
    /// </summary>
    /// <returns>The referent, or null in a question when nothing fits.</returns>
    /// <exception cref="UnclearReferentException">Several existing things fit equally.</exception>
    private Thought? Referent(Link descriptor, bool question)
    {
        if (Description(descriptor, question, out Thought? kindOf) is not { } described || kindOf is null) return null;
        var constraints = described.Select(part => (Type: Ordinary(part.Type), part.Target, part.Reversed)).ToList();
        bool kind = descriptor.LinkType == theUKS.Labeled("kindDescribedAs");
        bool isGroup = descriptor.LinkType == theUKS.Labeled("groupDescribedAs") || descriptor.LinkType == theUKS.Labeled("introducedGroupAs");
        // Introduced: always a new one in a statement, named if its description names it; a question can't introduce.
        if (IsIntroduction(descriptor))
        {
            if (question) return null;
            List<(Thought Type, Thought? Target, bool Reversed)> names = constraints.Where(part => part.Type.Label == "namedAs").ToList();
            Thought introduced = Described(kindOf, theUKS.GetOrAddThought(isGroup ? "isGroup" : "isInstance", "Property")!,
                constraints.Except(names).ToList());
            // Named as something known ("I have a dog named Fido"), it is that thing (merged), or a second one of the name.
            foreach (var (_, word, _) in names)
                if (Name(introduced, word!) is { To: Thought named } naming && naming.LinkType == means) introduced = named;
            if (!isGroup) RememberInstance(introduced);
            return introduced;
        }

        List<ReferentReading> readings = ReferentReadings(kindOf, constraints, kind, isGroup, question);
        if (readings.Count == 0) return null;
        float strongest = readings.Max(reading => reading.Weight);
        List<ReferentReading> taken = readings.Where(reading => reading.Weight == strongest).ToList();
        List<Thought> existing = taken.Select(reading => reading.Existing).OfType<Thought>().ToList();
        if (existing.Count > 1)
            throw new UnclearReferentException(isGroup ? Reply("unclearGroupState", ("kindPart", PluralName(kindOf)))
                : Reply("unclearReferentState", ("kindPart", Name(kindOf)), ("listPart", Joined("orState", existing.Select(Name)))));
        Thought isInstance = theUKS.GetOrAddThought("isInstance", "Property");
        if (existing.Count == 1)
        {
            if (HasOwnProperty(existing[0], isInstance)) RememberInstance(existing[0]);
            return existing[0];
        }
        Thought made = theUKS.GetOrAddThought(kind ? "isAnonymousClass" : isGroup ? "isGroup" : "isInstance", "Property");
        Thought newThing = Described(kindOf, made, constraints);
        if (!kind && !isGroup) RememberInstance(newThing);
        return newThing;
    }

    /// <summary>
    /// The readings of a description: the things a query for it finds (each at weight 1), and in a
    /// statement a new one at the weight of newReferentReading (BasicWords-like data: weaker than any found
    /// thing, so it is taken only when nothing is found). The class itself, if it fits, is the one reading
    /// ("the brown dog" when dogs are brown: nothing to tell apart). A kind is found among the class's
    /// anonymous classes; one thing or a group among its other descendants.
    /// </summary>
    private List<ReferentReading> ReferentReadings(Thought kindOf, List<(Thought Type, Thought? Target, bool Reversed)> constraints, bool kind, bool isGroup, bool question)
    {
        // The class satisfies the description, so it tells nothing apart: a kind is the class; one thing is the one already
        // meant ("the cat with the collar" when cats have collars), else a new one; a question with none is about the class.
        bool fitsTheClass = constraints.Count > 0 && Satisfies(kindOf, kindOf, constraints);
        if (fitsTheClass && kind) return [new ReferentReading(kindOf, 1)];
        if (fitsTheClass && !isGroup && !constraints.Any(constraint => IsInverted(constraint.Type)) && InstanceOf(kindOf) is Thought meant)
            return [new ReferentReading(meant, 1)];

        Thought anonymousClass = theUKS.GetOrAddThought("isAnonymousClass", "Property");
        Thought group = theUKS.GetOrAddThought("isGroup", "Property");
        IEnumerable<Thought> found = kind
            ? kindOf.Children.Where(child => HasOwnProperty(child, anonymousClass) && Satisfies(child, kindOf, constraints)).Take(1)
            : kindOf.Descendants.Where(thought => thought is not Link && !thought.Children.Any() &&
                !HasOwnProperty(thought, anonymousClass) && HasOwnProperty(thought, group) == isGroup && Satisfies(thought, kindOf, constraints)).Distinct();
        var readings = found.Select(thought => new ReferentReading(thought, 1)).ToList();
        if (!question) readings.Add(new ReferentReading(null, NewReferentWeight));
        else if (readings.Count == 0 && fitsTheClass) readings.Add(new ReferentReading(kindOf, 1));
        return readings;
    }

    // Whether a thing of a kind fits a description.
    private bool Satisfies(Thought thing, Thought kindOf, List<(Thought Type, Thought? Target, bool Reversed)> constraints)
    {
        List<Link> attributes = theUKS.GetAttributes(thing).ToList();
        // A description with the thing as its target ("the cat Fido chased"): the source's stored relationship.
        return constraints.All(constraint => constraint.Reversed
            ? theUKS.GetAttributes(constraint.Target!).Any(attribute => attribute.LinkType == constraint.Type && attribute.To == thing)
            : IsInverted(constraint.Type)
            ? StoredDescription(thing, kindOf, constraint.Type, constraint.Target) is not null
            : attributes.Any(attribute => attribute.LinkType == constraint.Type && attribute.To == constraint.Target));
    }

    // How strongly an unknown description is read as something new: the weight of newReferentReading.
    private float NewReferentWeight => theUKS.Labeled("newReferentReading")?.Weight ?? 0.3f;

    // A description type the UKS stores the other way round (owned-by: [fido->owns->collar0]).
    private static bool IsInverted(Thought type) => type.GetTargetOfFirstLinkOfType("inverseOf") is not null;

    /// <summary>
    /// The relationship an owner has with a thing of a class it is said to own: one the owner already
    /// has with the class or an ancestor of it (a dog has feet: has, its number dropped), else the
    /// inverse of the type said (owned-by: owns).
    /// </summary>
    private Thought Possession(Thought owner, Thought kindOf, Thought type)
    {
        Link? known = theUKS.GetAttributes(owner).FirstOrDefault(attribute => attribute.To is Thought target &&
            target is not Link && attribute.LinkType is Thought linkType && !linkType.HasProperty(isWildcard) &&
            kindOf.HasAncestor(target) && !ReferenceEquals(target, kindOf.Store.Labeled("Thought")));
        Thought? knownType = known?.LinkType;
        // "has.4": the relationship without its number.
        if (knownType is not null && knownType.Parents.FirstOrDefault(parent => knownType.Label.StartsWith(parent.Label + ".", StringComparison.OrdinalIgnoreCase)) is Thought plainType)
            knownType = plainType;
        return knownType ?? type.GetTargetOfFirstLinkOfType("inverseOf")!;
    }

    // The stored link saying that a thing has a description (inverted: from the owner).
    private Link? StoredDescription(Thought thing, Thought kindOf, Thought type, Thought? target) =>
        IsInverted(type) && target is not null
            // "Lucy's ball" is also the one "Lucy has a red ball" told of.
            ? theUKS.GetLink(target, Possession(target, kindOf, type), thing) ?? theUKS.GetLink(target, theUKS.Labeled("has"), thing)
            : theUKS.GetLink(thing, type, target);

    // A class's name in the plural ("dogs"), else its name.
    private string PluralName(Thought kindOf) =>
        kindOf.LinksFrom.FirstOrDefault(link => link.LinkType == means && link.From.HasAncestor(wordRoot))?.From is Thought word &&
        FormsOf(word, plural).FirstOrDefault() is Thought form ? Spelling(form) : Name(kindOf);

    /// <summary>
    /// What a descriptor says, outermost first: each description's relationship type as written (is.!)
    /// and its resolved target (none if it has none: "a dog that barks"), and the class it is all about (kindOf).
    /// </summary>
    /// <returns>Null if a target cannot be resolved or there is no class.</returns>
    private List<(Thought Type, Thought? Target, bool Reversed)>? Description(Link descriptor, bool question, out Thought? kindOf)
    {
        var described = new List<(Thought Type, Thought? Target, bool Reversed)>();
        Thought? current = descriptor;
        kindOf = null;
        while (IsReferentDescriptor(current))
        {
            Link layer = (Link)current!;
            // A referent named with no description of its own ("the dog's").
            if (layer.To is null) { current = layer.From; continue; }
            if (layer.To is not Link { LinkType: Thought type } description) return null;
            // The head as the description's target ("the cat Fido chased"): its source is what is resolved.
            bool reversed = description.To is not null && ReferenceEquals(description.To, layer.From) && !ReferenceEquals(description.From, layer.From);
            Thought? operand = reversed ? description.From : description.To;
            Thought? target = operand is null ? null : Resolved(operand, question);
            if (operand is not null && target is null) return null;
            described.Add((type, target, reversed));
            current = layer.From;
        }
        if (current is null or Link) return null;
        kindOf = current;
        return described;
    }

    private Thought Ordinary(Thought type) => type.HasProperty(setRelationship) ? theUKS.GetPlainLinkType(type) ?? type : type;

    // A statement that something is-a a described kind ("Rover is a small dog").
    private bool IsJoiningAKind(Link action) =>
        action.LinkType is Thought type && type.HasProperty(setRelationship) && Ordinary(type) == isA &&
        IsReferentDescriptor(action.To) && ((Link)action.To).LinkType == theUKS.Labeled("kindDescribedAs");

    /// <summary>
    /// "Rover is a small dog": Rover is-a dog and is small. No subclass is made for the kind; an agent
    /// may later gather members with attributes in common into one (the UKS CreateClasses agent).
    /// </summary>
    private List<Link> JoinKind(Thought member, Link kind)
    {
        var results = new List<Link>();
        if (Description(kind, question: false, out Thought? kindOf) is not { } described || kindOf is null) return results;
        results.AddRange(theUKS.ApplyTestOrSetAction(new Link(member, theUKS.GetOrAddThought("is-a.!"), kindOf)));
        foreach (var (type, target, reversed) in described)
        {
            // "Rover is a dog Fido chased": the description's source holds the relationship.
            Thought source = reversed ? target! : member;
            Thought? about = reversed ? member : target;
            results.AddRange(type.HasProperty(setRelationship)
                ? theUKS.ApplyTestOrSetAction(new Link(source, type, about))
                : theUKS.AddStatement(source, type, about) is Link stated ? new[] { stated } : Array.Empty<Link>());
        }
        return results;
    }

    // When the winning reading is itself a describing phrase (the input is "The hungry dog"), the thing
    // it describes is found or introduced, and its description is what was stated.
    private IEnumerable<Link> Introduced(Thought covering) =>
        TemplateOf(covering).HasProperty("describesReferent") &&
        covering.LinksTo.FirstOrDefault(link => link.LinkType == means && IsReferentDescriptor(link.To))?.To is Link descriptor &&
        Referent(descriptor, question: false) is Thought referent
            ? DescriptionOf(referent, descriptor).ToList() : Enumerable.Empty<Link>();

    // The stored relationships of a referent that its descriptor describes ([dog0->is->hungry]).
    private IEnumerable<Link> DescriptionOf(Thought referent, Link descriptor) =>
        (Description(descriptor, question: false, out Thought? kindOf) ?? new())
            .Select(part => part.Reversed ? theUKS.GetLink(part.Target!, Ordinary(part.Type), referent)
                : StoredDescription(referent, kindOf ?? referent, Ordinary(part.Type), part.Target)).OfType<Link>();

    // A new unnamed child of a class (an instance, a group, or an anonymous subclass) with the description.
    private Thought Described(Thought kindOf, Thought property, List<(Thought Type, Thought? Target, bool Reversed)> constraints)
    {
        Thought made = theUKS.GetOrAddThought(kindOf.Label + "*", kindOf);
        made.AddProperty(property);
        foreach (var (type, target, reversed) in constraints)
            if (reversed) theUKS.AddStatement(target!, type, made);
            else if (IsInverted(type) && target is not null) theUKS.AddStatement(target, Possession(target, kindOf, type), made);
            else theUKS.AddStatement(made, type, target);
        return made;
    }

    private static bool HasOwnProperty(Thought thought, Thought property) =>
        thought.LinksTo.Any(link => link.LinkType?.Label == "hasProperty" && link.To == property);

    // A Thought as the user would name it: the spelling of a word that means it, else its label.
    private string Name(Thought thought) =>
        thought.LinksFrom.FirstOrDefault(link => link.LinkType == means && link.From.HasAncestor(wordRoot))?.From is Thought word
            ? Spelling(word) : thought.Label;

    // A referent this module made has no word of its own; it is said by its class and description.
    private bool IsMadeReferent(Thought concept) =>
        !concept.LinksFrom.Any(link => link.LinkType == means) &&
        (HasOwnProperty(concept, theUKS.GetOrAddThought("isInstance", "Property")) ||
         HasOwnProperty(concept, theUKS.GetOrAddThought("isGroup", "Property")) ||
         HasOwnProperty(concept, theUKS.GetOrAddThought("isAnonymousClass", "Property")));

    /// <summary>
    /// Expresses a made referent with a describing phrase run in reverse: the head is its class, and
    /// the description one of its own facts, the first a phrase can say (the one it was made with,
    /// not one stated of it later: "Fido's collar", not "the red collar"). An instance takes "the";
    /// a kind takes "a"; a group takes "the" and its noun is plural. A phrase containing its own class
    /// is used only where that is not its head ("Fido's collar": the owner is a noun phrase), else
    /// saying the head would never end. Its owner's relationship to it, stored on the owner
    /// ([fido->owns->collar0], [dogs0->has->foot0]), is said as the possessive says it (owned-by).
    /// </summary>
    private IEnumerable<List<Thought>> ExpressReferent(Thought phraseClass, Thought concept)
    {
        if (concept.Parents.FirstOrDefault() is not Thought kindOf) yield break;
        bool isGroup = HasOwnProperty(concept, theUKS.GetOrAddThought("isGroup", "Property"));
        // "Lucy has a red ball" introduces the ball, though it is one thing.
        bool isPossessed = factSaid is not null && ReferenceEquals(factSaid.To, concept) && !isGroup && factSaid.LinkType!.HasAncestor("has");
        Thought? articleChoice = theUKS.Labeled(isPossessed ? "a" : isGroup || HasOwnProperty(concept, theUKS.GetOrAddThought("isInstance", "Property")) ? "the" : "a");
        Thought? Slot(Thought phrase) => phrase.LinksTo.FirstOrDefault(link => link.LinkType == means && link.To is not Link)?.To;
        // Phrases with an article first: "the black dog", "a black dog", before "black dog".
        var phrases = phraseClass.Children.Where(InLanguage).Where(phrase => phrase.HasProperty("describesReferent") &&
            phrase.GetTargetOfFirstLinkOfType(hasWords) is SeqElement pattern &&
            (!ContainsItsClass(pattern, phraseClass) || Slot(phrase)?.HasAncestor(phraseClass) == false))
            .OrderBy(phrase => !HasArticleElement((SeqElement)phrase.GetTargetOfFirstLinkOfType(hasWords))).ToList();
        // Its owner's link, as the type whose inverse it is: [collar0->owned-by->fido].
        Thought? ownedBy = theUKS.Labeled("owned-by");
        var owned = ownedBy is null ? new List<Link>() : concept.LinksFrom
            .Where(link => link.LinkType is Thought type && type != isA && link.From is not Link &&
                !(isPossessed && ReferenceEquals(link.From, factSaid!.From)) &&  // not "A dog has a dog's tail"
                (ReferenceEquals(type, Possession(link.From, kindOf, ownedBy)) || ReferenceEquals(type, theUKS.Labeled("has")) && IsParticular(link.From)))
            .Select(link => new Link(concept, ownedBy, SaidBack(link.From))).ToList();  // my cat: "your cat"
        // A word no fact binds (the possessive marker) is a free choice, tried after phrases without one.
        List<Link> descriptions = concept.LinksTo.Where(link => link.LinkType != isA && link.LinkType?.Label != "hasProperty").ToList();
        // Asked about as "the ball", the subject is said so. What is said of it doesn't describe it too: "The ball is red", not "The red
        // ball is red"; nor does another description take the place of the one it was made with.
        bool byClass = isAnswer && calledByClass.Contains(concept) && ReferenceEquals(factSaid?.From, concept);
        if (isAnswer && factSaid is not null && ReferenceEquals(factSaid.From, concept) &&
            HasOwnProperty(concept, theUKS.GetOrAddThought("isInstance", "Property")!))
        {
            if (owned.Count == 0 && ReferenceEquals(descriptions.FirstOrDefault()?.To, factSaid.To)) byClass = true;
            descriptions.RemoveAll(link => ReferenceEquals(link.To, factSaid.To));
        }
        if (byClass) { owned.Clear(); descriptions.Clear(); }
        foreach (Link fact in owned.Concat(descriptions).ToList())
        foreach (bool allowChoices in new[] { false, true })
        foreach (Thought phrase in phrases)
        {
            var pattern = (SeqElement)phrase.GetTargetOfFirstLinkOfType(hasWords);
            Thought? slot = Slot(phrase);
            Link? description = phrase.LinksTo.Where(link => link.LinkType == means).Select(link => link.To).OfType<Link>()
                .FirstOrDefault(meaning => ReferenceEquals(meaning.From, slot));
            if (slot is null || description is null) continue;
            {
                if (sentenceStage is null || theUKS.BindMeaning(sentenceStage, phrase, description, new Link(kindOf, fact.LinkType, fact.To))
                    is not Dictionary<Thought, Thought> bindings) continue;
                Thought? Bound(Thought value) => bindings.TryGetValue(value, out Thought? bound) ? bound :
                    articleChoice is not null && IsArticleElement(value) ? articleChoice : null;
                foreach (List<Thought> words in ExpressTemplate(pattern, phrase, Bound, allowChoices))
                    if (InNumber(words, kindOf, isGroup)) yield return words;
            }
        }

        // Last, its class with the article alone ("the dogs": a group named with no description).
        foreach (Thought phrase in phraseClass.Children.Where(InLanguage).Where(phrase => !phrase.HasProperty("describesReferent") &&
            phrase.GetTargetOfFirstLinkOfType(hasWords) is SeqElement pattern && HasArticleElement(pattern) &&
            !ContainsItsClass(pattern, phraseClass) && Slot(phrase) is not null))
        {
            Thought slot = Slot(phrase)!;
            Thought? Bound(Thought value) => ReferenceEquals(value, slot) ? kindOf : IsArticleElement(value) ? articleChoice : null;
            foreach (List<Thought> words in ExpressTemplate((SeqElement)phrase.GetTargetOfFirstLinkOfType(hasWords), phrase, Bound, allowChoices: false))
                if (InNumber(words, kindOf, isGroup)) yield return words;
        }
    }

    // A group is said in the plural, one thing or a kind in the singular.
    private bool InNumber(List<Thought> words, Thought kindOf, bool isGroup) =>
        words.Any(word => ExpressesClass(word, kindOf) && ReferenceEquals(InflectionOfForm(word), plural) == isGroup);

    // Whether a word (or a form of one) means a class.
    private bool ExpressesClass(Thought word, Thought kindOf) =>
        (BaseWordOf(word, out _) ?? word).LinksTo.Any(link => link.LinkType == means && ReferenceEquals(link.To, kindOf));
}
