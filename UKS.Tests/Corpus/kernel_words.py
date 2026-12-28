"""The most frequent lemmas of a text, as WordNet's morphy would read them: a kernel word list for
make_wordnet_words.py --words (a form before a lemma of the same spelling: "said" is say, "found" find).
usage: python -I kernel_words.py <text> <wordnet dict dir> <output> <number of words>"""
import re, sys
from collections import Counter
text_path, dict_dir, out_path, count = sys.argv[1], sys.argv[2], sys.argv[3], int(sys.argv[4])
lemmas, exc = {}, {}
for pos in ('noun', 'verb', 'adj', 'adv'):
    lemmas[pos] = {line.split()[0] for line in open(f'{dict_dir}/index.{pos}', encoding='utf-8') if not line.startswith('  ')}
    if True:
        try:
            for line in open(f'{dict_dir}/{pos}.exc', encoding='utf-8'):
                form, *bases = line.split(); exc.setdefault(form, []).extend(bases)
        except FileNotFoundError: pass
RULES = {'noun': [('s', ''), ('ses', 's'), ('xes', 'x'), ('zes', 'z'), ('ches', 'ch'), ('shes', 'sh'), ('men', 'man'), ('ies', 'y')],
         'verb': [('s', ''), ('ies', 'y'), ('es', 'e'), ('es', ''), ('ed', 'e'), ('ed', ''), ('ing', 'e'), ('ing', '')],
         'adj': [('er', ''), ('est', ''), ('er', 'e'), ('est', 'e')], 'adv': []}
def morphy(word):
    # A form before a lemma of the same spelling: said is say's past before WordNet's adjective said.
    if word in exc: return exc[word][0]
    if word.endswith(('ed', 'ing', 's')) and len(word) > 4 and reduce(word) != word: return reduce(word)
    return word if any(word in lemmas[p] for p in lemmas) else reduce(word)
def reduce(word):
    for pos, rules in RULES.items():
        for suffix, ending in rules:
            if word.endswith(suffix):
                base = word[:len(word) - len(suffix)] + ending
                if base in lemmas[pos]: return base
                if suffix in ('ed', 'ing') and len(base) > 2 and base[-1] == base[-2] and base[:-1] in lemmas[pos]: return base[:-1]
    return word
text = open(text_path, encoding='utf-8', errors='replace').read().replace('<|endoftext|>', ' ')
counts = Counter(morphy(w) for w in re.findall(r"[a-z]+", text.lower()) if len(w) > 1 or w in ('a', 'i'))
kernel = [w for w, _ in counts.most_common() if any(w in lemmas[p] for p in lemmas)][:count]
open(out_path, 'w', encoding='utf-8', newline='\n').write('\n'.join(kernel) + '\n')
print(len(kernel), 'kernel words; last ones:', kernel[-10:])
