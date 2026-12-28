"""Builds UKSContent/WordNetWords.txt from WordNet 3.1 (index.*, data.*, *.exc).
usage: python -I make_wordnet_words.py <wordnet dict dir> <BasicWords.txt> <output> [--all] [--min-zipf N]
       [--words <list> [--meanings] [--count-nouns] [--action-verbs]]
--words: only the lemmas in a list (one per line, a kernel vocabulary), no wordfreq needed; the classes
WordNet gives BasicWords' own words are then left out (BasicWords chose them). --meanings: each common noun
also means a concept of its own spelling, placed under the nearest hypernym of its first (most frequent)
WordNet sense that the list or BasicWords also has ([w:tree->means->tree], [tree->is-a->plant]).
By default only lemmas whose spelling is common in everyday English: a Zipf frequency of at least
3.0 (about once per million words) by the wordfreq package (pip install wordfreq; its data is
CC BY-SA 4.0, credited in the output). The full list (77k entries) takes the UKS about 20 minutes
to load. (Before 2026-12-18 the lemmas in WordNet's sense-tagged corpus were taken: a sample of
1961 texts, which had pemmican and not lighter.)
A regular adverb is not stored: an adverb WordNet derives from an adjective (its pertainym) is
written as that adjective's stored adverbial form, and ModuleInflect removes it after the import if
the rules spell it the same (quickly); one they don't stays a stored form."""
import re, sys
from collections import defaultdict

dict_dir, basic_words, out_path = sys.argv[1:4]
include_all = '--all' in sys.argv[4:]
min_zipf = float(sys.argv[sys.argv.index('--min-zipf') + 1]) if '--min-zipf' in sys.argv else 3.0
word_list = sys.argv[sys.argv.index('--words') + 1] if '--words' in sys.argv else None
with_meanings = '--meanings' in sys.argv
# --count-nouns: a common noun is written as a countNoun (WordNet doesn't say which nouns are countable; most are,
# and ModuleInterpret learns a noun heard without a determiner to be a massNoun too), so answers can say "a food".
COMMON_NOUN = 'countNoun' if '--count-nouns' in sys.argv else 'commonNoun'
chosen_words = {line.strip() for line in open(word_list, encoding='utf-8') if line.strip()} if word_list else None
if not include_all and chosen_words is None:
    from wordfreq import zipf_frequency
POS = {'noun': 'n', 'verb': 'v', 'adj': 'a', 'adv': 'r'}
# --action-verbs: a verb is written as an actionVerb, the class ModuleInterpret's verb templates take (2026-12-22, KernelWords);
# its meaning is then the relationship named by its third person (wants.!), made when it is read.
CLASS = {'v': 'actionVerb' if '--action-verbs' in sys.argv else 'verb', 'a': 'adjective', 'r': 'adverb'}
word_re = re.compile(r'^[a-z]+$')

# Spellings BasicWords already has (its words and forms win), with what it says about them: each
# word's classes, the class tree (BasicWords and Inflections.txt beside it), and which words are
# forms of which (a verb's stem is the stored plural of its third-person entry).
known = set()
labels_spelled = defaultdict(list)   # spelling -> BasicWords labels
word_classes = defaultdict(set)      # w: label -> its is-a targets
class_parents = defaultdict(set)     # class -> its is-a targets
form_of = {}                         # form label -> (base label, link type)
for path in [basic_words, re.sub(r'BasicWords\.txt$', 'Inflections.txt', basic_words)]:
    for line in open(path, encoding='utf-8'):
        m = re.search(r'\[(w:[^\]-]+)->spelled->\^([^\]]+)\]', line)
        if m:
            spelling = m.group(2).replace(' ', '').lower()
            known.add(spelling)
            labels_spelled[spelling].append(m.group(1))
        m = re.match(r'\[([^\[\]]+)->is-a->([^\[\]]+)\]', line)
        if m: (word_classes if m.group(1).startswith('w:') else class_parents)[m.group(1)].add(m.group(2))
        m = re.match(r'\[(w:[^\[\]]+)->(has[A-Za-z]+)->(w:[^\[\]]+)\]', line)
        if m: form_of[m.group(3)] = (m.group(1), m.group(2))

def has_ancestor(wclass, ancestor, seen=None):
    if wclass == ancestor: return True
    seen = seen or set()
    if wclass in seen: return False
    seen.add(wclass)
    return any(has_ancestor(parent, ancestor, seen) for parent in class_parents.get(wclass, ()))

def already_has(label, wclass):
    if any(has_ancestor(c, wclass) for c in word_classes[label] if c != 'wordForm'): return True
    # A verb's stem (w:chase, the plural of w:chases) stands for the verb itself.
    base = form_of.get(label)
    return has_ancestor(wclass, 'verb') and base is not None and base[1] == 'hasPlural' and \
        any(has_ancestor(c, 'verb') for c in word_classes[base[0]])

# Lemmas per part of speech, and which nouns ever appear lowercase (else proper).
lemmas = {p: set() for p in POS.values()}
for name, p in POS.items():
    for line in open(f'{dict_dir}/index.{name}', encoding='utf-8'):
        if line.startswith('  '): continue
        fields = line.split()
        lemma = fields[0]
        if word_re.match(lemma) and len(lemma) > 1 and (include_all or (lemma in chosen_words if chosen_words is not None
                                                                         else zipf_frequency(lemma, 'en') >= min_zipf)):
            lemmas[p].add(lemma)
lowercase_noun = set()
for line in open(f'{dict_dir}/data.noun', encoding='utf-8'):
    if line.startswith('  '): continue
    fields = line.split(' ')
    count = int(fields[3], 16)
    for i in range(count):
        word = re.sub(r'\(.*\)$', '', fields[4 + 2 * i])
        if word.islower(): lowercase_noun.add(word)

# Adverbs WordNet derives from an adjective (pertainym pointers, "\\" in data.adv: quickly from
# quick). The pointer's last four hex digits are the source and target word numbers in their synsets.
def synset_words(fields):
    return [re.sub(r'\(.*\)$', '', fields[4 + 2 * i]).lower() for i in range(int(fields[3], 16))]
adjective_words = {}
for line in open(f'{dict_dir}/data.adj', encoding='utf-8'):
    if not line.startswith('  '): adjective_words[line[:8]] = synset_words(line.split(' '))
adverb_bases = defaultdict(set)    # adverb -> adjectives it is derived from
for line in open(f'{dict_dir}/data.adv', encoding='utf-8'):
    if line.startswith('  '): continue
    fields = line.split(' ')
    words = synset_words(fields)
    at = 4 + 2 * len(words)
    for i in range(int(fields[at])):
        symbol, offset, pos, numbers = fields[at + 1 + 4 * i: at + 5 + 4 * i]
        if symbol != '\\' or pos not in 'as' or offset not in adjective_words: continue
        source, target = int(numbers[:2], 16), int(numbers[2:], 16)
        targets = adjective_words[offset]
        for word in (words if source == 0 else [words[source - 1]]):
            for base in (targets if target == 0 else [targets[target - 1]]):
                if base != word: adverb_bases[word].add(base)

def spelled(word): return '^' + ' '.join(word)
BASIC_START = "# Classes WordNet gives words BasicWords defines (w:dog is also a verb). BEGIN"
BASIC_END = "# Classes WordNet gives words BasicWords defines. END"

# One entry per spelling, with an is-a link for each of its classes (w:good is-a adjective and
# is-a commonNoun): English is overwhelmingly ambiguous, and a word's classes are its parents.
def adjective_label(base):
    """The label of the adjective spelled base: WordNet's entry or BasicWords' word, if either has it."""
    if base in lemmas['a'] and base not in known: return f'w:{base}'
    return next((label for label in labels_spelled.get(base, []) if already_has(label, 'adjective')), None)
derived_adverbs = set()
lines = []
entries = {}
classes = defaultdict(list)
basic_lines = []   # classes WordNet gives words BasicWords defines (w:dog is also a verb)
for p in 'nvar':
    for lemma in sorted(lemmas[p]):
        wclass = CLASS.get(p) or (COMMON_NOUN if lemma in lowercase_noun else 'properNoun')
        if lemma in known:
            spelled_as = labels_spelled[lemma]
            if any(already_has(label, wclass) for label in spelled_as): continue
            bases = [label for label in spelled_as if word_classes[label] - {'wordForm'}]
            basic_lines.append(f'[{(bases or spelled_as)[0]}->is-a->{wclass}]')
            continue
        # A derived adverb is its adjective's form, not a word of its own (written below). WordNet
        # also derives comparative adverbs (quicker, fastest: "more quickly"); like the -er/-est
        # forms of the exception lists below, they are comparatives the rules spell: not written.
        if p == 'r' and any(adjective_label(base) for base in adverb_bases.get(lemma, ())):
            if lemma.endswith('er') or lemma.endswith('est'): continue
            derived_adverbs.add(lemma)
            continue
        classes[lemma].append(wclass)
for lemma in sorted(classes):
    label = f'w:{lemma}'
    for p in 'nvar':
        if lemma in lemmas[p]: entries[(lemma, p)] = label
    lines.extend(f'[{label}->is-a->{wclass}]' for wclass in classes[lemma])
    lines.append(f'[{label}->spelled->{spelled(lemma)}]')

# Irregular forms. The inflection must be clear from the spelling; a verb form that could be the
# past or the past participle (went/gone, swam/swum) is skipped. A form is labeled by its spelling,
# so a form that is also a word is the same Thought (w:better: an adjective, a verb, ..., and good's
# comparative).
exceptions = []
skipped = defaultdict(int)
def exception(form, base, p, link, tag, base_label=None):  # tag: unused, kept for reading
    base_label = base_label or entries.get((base, p))
    if base_label is None or not word_re.match(form): skipped['no entry'] += 1; return
    label = f'w:{form}'
    new_lines = [f'[{label}->is-a->wordForm]', f'[{base_label}->{link}->{label}]']
    if form not in classes and form not in known: new_lines.insert(1, f'[{label}->spelled->{spelled(form)}]')
    exceptions.extend(line for line in new_lines if line not in emitted)
    emitted.update(new_lines)
emitted = set()
for name, p in [('noun', 'n'), ('verb', 'v'), ('adj', 'a')]:
    for line in open(f'{dict_dir}/{name}.exc', encoding='utf-8'):
        form, *bases = line.split()
        for base in bases:
            if form == base: continue
            if p == 'n': exception(form, base, p, 'hasPlural', 'pl')
            elif p == 'a':
                if form.endswith('est') or form in ('best', 'worst', 'most', 'least'): exception(form, base, p, 'hasSuperlative', 'est')
                elif form.endswith('er') or form in ('better', 'worse', 'more', 'less'): exception(form, base, p, 'hasComparative', 'er')
                else: skipped['adjective, unclear'] += 1
            else:
                if form.endswith('ing'): exception(form, base, p, 'hasPresentParticiple', 'ing')
                elif form.endswith('s') and not form.endswith('ss'): exception(form, base, p, 'hasThirdPersonSingular', 's')
                else: skipped['verb, past or participle'] += 1
for adverb in sorted(derived_adverbs):
    for base in sorted(adverb_bases[adverb]):
        if adjective_label(base): exception(adverb, base, 'a', 'hasAdverbial', 'ly', adjective_label(base))

# Meanings (--meanings): a common noun's concept under the nearest hypernym of its first sense that is
# a concept here too (a listed noun's, or what a BasicWords noun means). Concepts are labeled by
# spelling; one a BasicWords word already means is that word's (w:animal means animal).
meaning_lines = []
concept_of = {}   # noun spelling -> concept label
if with_meanings:
    for spelling, labels in labels_spelled.items():
        for label in labels:
            if any(has_ancestor(c, 'noun') for c in word_classes[label]): concept_of.setdefault(spelling, spelling)
    nouns = [lemma for lemma in sorted(classes) if COMMON_NOUN in classes[lemma]]
    for lemma in nouns: concept_of[lemma] = lemma
    first_sense, synset_lemmas, hypernyms = {}, {}, {}
    for line in open(f'{dict_dir}/index.noun', encoding='utf-8'):
        if line.startswith('  '): continue
        fields = line.split()
        synset_count = int(fields[2]); pointer_count = int(fields[3])
        offsets = fields[6 + pointer_count:6 + pointer_count + synset_count]
        if offsets: first_sense[fields[0]] = offsets[0]
    for line in open(f'{dict_dir}/data.noun', encoding='utf-8'):
        if line.startswith('  '): continue
        fields = line.split(' ')
        words = [re.sub(r'\(.*\)$', '', fields[4 + 2 * i]).lower() for i in range(int(fields[3], 16))]
        synset_lemmas[fields[0]] = words
        at = 4 + 2 * len(words)
        hypernyms[fields[0]] = [fields[at + 2 + 4 * i] for i in range(int(fields[at]))
                                if fields[at + 1 + 4 * i] in ('@', '@i') and fields[at + 3 + 4 * i] == 'n']
    # WordNet's top abstractions say nothing a reader uses (box is-a whole), and some are UKS roots
    # (Object): a hypernym spelled so is passed over.
    too_general = {'entity', 'object', 'whole', 'thing', 'part', 'unit', 'matter', 'stuff', 'content', 'group',
                   'act', 'event', 'measure', 'abstraction', 'attribute', 'relation', 'state', 'good', 'being',
                   'physical_entity', 'causal_agent', 'cause', 'piece', 'portion', 'kind', 'sort', 'form', 'way', 'one',
                   'word', 'sentence', 'phrase', 'template', 'language', 'reply', 'number', 'set', 'item'}
    placed = 0
    for lemma in nouns:
        meaning_lines.append(f'[w:{lemma}->means->{lemma}]')
        frontier, seen, parent = list(hypernyms.get(first_sense.get(lemma, ''), [])), set(), None
        while frontier and parent is None:
            next_frontier = []
            for offset in frontier:
                if offset in seen: continue
                seen.add(offset)
                parent = next((concept_of[w] for w in synset_lemmas.get(offset, [])
                               if w in concept_of and w != lemma and concept_of[w] not in too_general), None)
                if parent: break
                next_frontier.extend(hypernyms.get(offset, []))
            frontier = next_frontier
        # None listed above it: its immediate hypernym's first word, a concept no word means yet (box, container).
        if parent is None:
            parent = next((w for offset in hypernyms.get(first_sense.get(lemma, ''), [])
                           for w in synset_lemmas.get(offset, [])[:1] if word_re.match(w) and w not in too_general and w != lemma), None)
        if parent:
            meaning_lines.append(f'[{lemma}->is-a->{parent}]'); placed += 1
    print('nouns given meanings', len(nouns), 'placed under a hypernym', placed)

with open(out_path, 'w', encoding='utf-8', newline='\n') as out:
    chosen = 'every lemma' if include_all else f'the lemmas listed in {word_list.replace(chr(92), "/").split("/")[-1]}' if chosen_words is not None else \
        f'the\n# lemmas common in everyday English: a Zipf frequency of at least {min_zipf} in the wordfreq package'
    out.write(f'# Vocabulary from WordNet 3.1 (generated by make_wordnet_words.py; do not edit by hand): {chosen}.\n')
    if chosen_words is not None:
        out.write('''# A kernel vocabulary: loaded by ModuleInterpret after BasicWords.txt (ExtraVocabularyFiles), so a
# word of the list has its class; ''' + ('''a common noun means a concept of its own spelling, placed under the
# nearest hypernym of its first WordNet sense that is also a concept here (w:tree means tree, tree is-a plant);
# other words are known in form only (no meaning yet).''' if with_meanings else 'no meanings.') + '''
#
''')
    else: out.write('''# Loaded by ModuleInflect after BasicWords.txt and Inflections.txt; not by ModuleInterpret.
''')
    out.write(('''# One entry per spelling, a parent per class (w:bark is-a commonNoun, is-a verb). Spellings BasicWords
# already has get no entry and no classes beyond BasicWords' own. A noun WordNet only ever capitalizes
# is a properNoun.''' if chosen_words is not None else '''# Spellings and word classes only: no meanings. One entry per spelling, a parent per class
# (w:bark is-a commonNoun, is-a verb). Spellings BasicWords already has get no entry of their own;
# the classes WordNet adds to them (w:dog is also a verb) are in the first section. A noun WordNet only ever capitalizes
# is a properNoun.''') + ''' Irregular forms come from WordNet's exception lists where the inflection is
# clear from the spelling (plurals, -ing, -er/-est); a verb form that may be the past or the past
# participle (swam, swum) is left out. An adverb WordNet derives from an adjective is that
# adjective's stored adverbial form ([w:quick->hasAdverbial->w:quickly]); ModuleInflect removes
# the ones the rules spell anyway after importing this file, so only irregular ones stay.
#
''' + ('''# Words chosen by frequency from wordfreq (Robyn Speer, https://github.com/rspeer/wordfreq), whose
# data is licensed CC BY-SA 4.0; only the choice of words, not their frequencies, is used here.
#
''' if chosen_words is None else '''''') + '''# WordNet license (from its data files; it must appear on all copies):
''')
    for line in open(f'{dict_dir}/data.noun', encoding='utf-8'):
        if not line.startswith('  '): break
        out.write(('# ' + line[2:].split(' ', 1)[1].rstrip()).rstrip() + '\n')
    out.write('\n')
    # Read on its own by the ambiguity experiment (ModuleInterpret), so it defines adverb itself.
    if chosen_words is None: out.write('\n'.join([BASIC_START, '[adverb->is-a->wordType]'] + basic_lines + [BASIC_END, '']) + '\n')
    else: out.write('[adverb->is-a->wordType]\n')
    out.write('\n'.join(lines + [''] + ['# Irregular forms'] + exceptions) + '\n')
    if meaning_lines: out.write('\n'.join(['', '# Meanings of common nouns'] + meaning_lines) + '\n')
print('BasicWords words given more classes', len(basic_lines), basic_lines)
print('words', len(classes), 'class links', sum(map(len, classes.values())),
      'proper', sum(1 for l in lines if 'properNoun' in l), 'exception lines', len(exceptions), dict(skipped))
