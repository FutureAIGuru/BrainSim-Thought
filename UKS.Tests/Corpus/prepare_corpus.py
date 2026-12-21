"""A sentence file for UKS.Tests/InterpretCorpusExperiment.cs from TinyStories (Eldan and Li, 2023; the text files
at huggingface.co/datasets/roneneldan/TinyStories): one sentence per line, no quotations, at most 12 words.
usage: python -I prepare_corpus.py <TinyStories text> <output> <number of sentences>
TinyStories is public domain; TinyStories300.txt beside this script was made from the start of TinyStories-valid.txt."""
import re, sys
src, out, limit = sys.argv[1], sys.argv[2], int(sys.argv[3])
text = open(src, encoding='utf-8', errors='replace').read()
stories = [s.strip() for s in text.split('<|endoftext|>')][1:]  # the first piece may start mid-story
kept = []
for story in stories:
    for sentence in re.split(r'(?<=[.!?])\s+', story.replace('\n', ' ')):
        sentence = sentence.strip()
        if not sentence or '"' in sentence or '\u201c' in sentence or "'" in sentence.replace("'s ", "").replace("n't", ""):
            continue
        if not re.fullmatch(r"[A-Za-z][A-Za-z ,'\-]*[.!?]", sentence) or len(sentence.split()) > 12:
            continue
        kept.append(sentence)
    if len(kept) >= limit: break
open(out, 'w', encoding='utf-8', newline='\n').write('\n'.join(kept[:limit]) + '\n')
print(len(kept[:limit]), 'sentences')
