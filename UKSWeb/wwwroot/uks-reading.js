// Components for Lab 5, Experiment 4: any sentence, and how templates, each a sequence with wildcards, build its meaning.
// demo-components.js routes these names here; a page lists them in steps[].choices.
//
//   { component: 'reading-input', examples: ['Dogs are animals.', ...] }
//       a sentence to type, examples, and what came of the sentence
//   { component: 'reading-tree', title }
//       in the graph's panel: the words along the bottom and each template of the winning reading as a box over
//       the words it reads, each element of its sequence over what fills it, built from the bottom up from what
//       POST /api/language returned
import { useStyles, element, button, stillMotion, meaningText, elementText, sequence, slot, createCover, yesOrNo } from './uks-language-parts.js?v=20261228-any';

export const readingNames = new Set(['reading-input', 'reading-tree']);

const css = new URL('./uks-reading.css?v=20261228-sequence', import.meta.url).href;
const LEVEL_MS = 700;

export function createReadingPanel({ request, perform, feedback, panelTitle = () => {} }) {
  useStyles(css);
  const { cover, show: showCover, startStep } = createCover('reading-cover', panelTitle);
  let tree = null, input = null;

  // THE TREE
  function readingTree(spec) {
    if (!tree) tree = createTree();
    return showCover(spec.title);
  }

  function createTree() {
    const bar = element('div', 'reading-bar'), scroll = element('div', 'reading-scroll'), detail = element('div', 'reading-detail');
    detail.setAttribute('aria-live', 'polite');
    let boxes = [], levels = 0, level = 0, timer = null, chosen = null;
    const back = button('◀ Down', () => { stop(); showLevel(level - 1); }), next = button('Up ▶', () => { stop(); showLevel(level + 1); });
    const replay = button('Build it again', () => play());
    const count = element('span');
    bar.append(back, next, replay, count);
    cover.append(bar, scroll, detail);
    clear();

    function clear() {
      stop();
      boxes = []; levels = 0; chosen = null; bar.hidden = true; detail.replaceChildren();
      scroll.replaceChildren(element('p', 'reading-empty', 'Enter a sentence, and the templates that read it are built up here from its words.'));
    }
    function stop() { clearTimeout(timer); timer = null; }
    function showLevel(to) {
      level = Math.max(0, Math.min(levels, to));
      for (const { node, height } of boxes) node.classList.toggle('waiting', height > level);
      back.disabled = level === 0; next.disabled = level === levels;
      count.textContent = level === 0 ? 'the words' : `level ${level} of ${levels}`;
      const newest = boxes.filter(box => box.height === level);
      if (newest.length) choose(newest[0]);
    }
    function play() {
      stop();
      if (stillMotion()) { showLevel(levels); return; }
      showLevel(0);
      const step = () => { showLevel(level + 1); timer = level < levels ? setTimeout(step, LEVEL_MS) : null; };
      timer = setTimeout(step, LEVEL_MS);
    }
    function choose(box) {
      chosen?.node.classList.remove('chosen');
      chosen = box; box.node.classList.add('chosen');
      detail.replaceChildren(...box.describe());
    }

    // A template stands one level above the highest thing inside it. The words are level 0.
    function heightOf(reading) {
      let height = 0;
      for (const part of reading.parts) if (part.reading) height = Math.max(height, heightOf(part.reading));
      return height + 1;
    }

    function show(sentence) {
      clear();
      if (!sentence?.words.length) return;
      const words = sentence.words, grid = element('div', 'reading-grid');
      levels = sentence.reading ? heightOf(sentence.reading) : 0;
      grid.style.gridTemplateColumns = `repeat(${words.length}, minmax(74px, 130px))`;
      const wordRow = levels + 1;

      // Puts a box over its words, its stem reaching up to the element it fills in the box it is part of.
      function place(node, first, last, height, parentHeight, describe) {
        node.style.gridColumn = `${first + 1} / ${last + 2}`;
        node.style.gridRow = `${wordRow - parentHeight + 1} / ${wordRow - height + 1}`;
        grid.append(node);
        const box = { node, height, describe };
        const face = node.lastElementChild, pick = () => { stop(); choose(box); };
        face.tabIndex = 0; face.setAttribute('role', 'button');
        face.onclick = pick;
        face.onkeydown = event => { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); pick(); } };
        boxes.push(box);
      }
      function placeWord(index, isUsed, parentHeight) {
        const word = words[index], node = element('div', isUsed ? 'reading-word' : 'reading-word unused');
        const face = element('div', word.isNew ? 'face new' : 'face');
        face.append(element('strong', '', word.text), element('small', '', word.isNew ? 'a new word' : word.meaning ? meaningText(word.meaning) : ''));
        node.append(face);
        place(node, index, index, 0, parentHeight, () => {
          const lines = [element('h2', '', `“${word.text}”`)];
          lines.push(element('p', '', `The word ${word.word.replace(/^\w+:/, '')}${word.inflection ? `, ${word.inflection}` : ''}. ${word.isNew ? 'It was new: its class is a guess from the place it fills. ' : ''}Its classes: ${word.classes.filter(name => name !== 'unknownWordType').join(', ') || 'none'}.`));
          if (word.meaning) lines.push(element('p', '', `It means ${meaningText(word.meaning)}.`));
          return lines;
        });
      }
      const placed = new Set();
      function placeReading(reading, parentHeight) {
        const height = heightOf(reading), node = element('div', 'reading-template');
        // The template's sequence, each element in the columns of the words that fill it.
        const face = element('div', 'face'), slots = element('div', 'face-slots');
        for (const part of reading.parts) {
          const place = slot(part.element), from = part.reading?.first ?? part.word, to = part.reading?.last ?? part.word;
          if (from === null || from === undefined) continue;
          place.style.gridColumn = `${from - reading.first + 1} / ${to - reading.first + 2}`;
          slots.append(place);
        }
        face.append(element('strong', '', reading.template), element('small', '', reading.meaning ? meaningText(reading.meaning) : ''), slots);
        node.append(face);
        place(node, reading.first, reading.last, height, parentHeight, () => describeReading(reading, words));
        for (const part of reading.parts) {
          if (part.reading) placeReading(part.reading, height);
          else if (part.word !== null) { placed.add(part.word); placeWord(part.word, true, height); }
        }
      }
      if (sentence.reading) placeReading(sentence.reading, levels + 1);
      for (let index = 0; index < words.length; index++) if (!placed.has(index)) placeWord(index, false, 1);
      scroll.replaceChildren(grid);
      bar.hidden = !levels;
      if (levels) play();
    }

    // The template: a sequence, and what it means. Then what filled it here, and what that made.
    function describeReading(reading, words) {
      const pattern = element('p'), filled = element('p');
      pattern.append('The template is the sequence ', sequence(reading.parts.map(part => part.element)));
      for (const meaning of reading.means) pattern.append(' meaning ', element('span', 'lab-meaning', meaningText(meaning, true)));
      filled.append('Here ');
      reading.parts.forEach((part, index) => {
        const filler = part.reading ? part.reading.text : part.word !== null ? words[part.word].text : 'nothing';
        filled.append(index ? ', ' : '', element('em', '', elementText(part.element)), ` is “${filler}”`);
      });
      if (reading.meaning) filled.append(', so it means ', element('span', 'lab-meaning', meaningText(reading.meaning)));
      filled.append('.');
      const lines = [element('h2', '', reading.template), pattern, filled];
      const places = reading.classes.filter(name => name !== 'template');
      if (places.length) lines.push(element('p', '', `It is a ${places.join(' and a ')}, so it can fill any ${places.map(name => `?? ${name}`).join(' or ')}.`));
      return lines;
    }
    return { show, clear, stop };
  }

  // THE INPUT. Made once and kept: a step shown again keeps what was said.
  function readingInput(spec) {
    if (input) return input.host;
    const host = element('div', 'lab-actions reading-input'), form = element('form', 'lab-form');
    const text = Object.assign(element('input'), { type: 'text', maxLength: 300, autocomplete: 'off', spellcheck: false, placeholder: 'Type a sentence' });
    text.setAttribute('aria-label', 'A sentence');
    const read = element('button', '', 'Read it'); read.type = 'submit';
    form.append(text, read);
    const examples = element('div', 'reading-examples');
    for (const example of spec.examples || [])
      examples.append(button(example, () => { text.value = example; perform(() => say()); }));
    const outcome = element('div', 'reading-outcome'); outcome.setAttribute('aria-live', 'polite');

    const heading = title => element('h3', '', title);
    host.append(heading('Sentence'), form, outcome, heading('Or try one of these'), examples);
    form.onsubmit = event => { event.preventDefault(); perform(() => say()); };

    // answer: yes or no to "Did you mean ...?", after which the sentence is read again.
    async function say(answer = null) {
      const said = answer || text.value.trim();
      if (!said) return false;
      feedback('');
      // === WEB SERVICE: POST /api/language — read a sentence: its words, templates and meaning as JSON. ===
      const result = await request('/api/language', { method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ text: said, add: !!answer }) });
      const sentence = result.sentences.at(-1);
      showOutcome(result, sentence);
      tree?.show(sentence);
      return !!sentence?.reading;
    }

    function showOutcome(result, sentence) {
      outcome.replaceChildren();
      const line = (className, content) => outcome.append(element('p', className, content));
      line('answer', result.answer);
      if (result.outcome === 'notSettled' && result.waitsFor === 'yesOrNo') outcome.append(yesOrNo(answer => perform(() => say(answer))));
      if (!sentence) return;
      const fresh = sentence.words.filter(word => word.isNew).map(word => `“${word.text}”`);
      if (fresh.length) line('', `New to it: ${fresh.join(', ')}.${sentence.reading ? ' It guessed what kind of word from the place in the template.' : ''}`);
      if (sentence.meanings.length) {
        outcome.append(heading(sentence.outcome === 'asked' ? 'What it asks' : 'What it says'));
        for (const meaning of sentence.meanings) line('lab-meaning', meaningText(meaning.text));
      }
      if (sentence.outcome === 'asked' && sentence.results.length) {
        outcome.append(heading('What the UKS found'));
        for (const found of sentence.results) line('lab-meaning', meaningText(found.text));
      }
      if (sentence.reading) {
        const unused = sentence.matches.filter(match => !match.used);
        const more = element('details'), list = element('ul');
        more.append(element('summary', '', `${unused.length} other matches weren’t needed`), list);
        for (const match of unused) {
          const item = element('li', '', match.template);
          item.append(element('small', '', ` “${sentence.words.slice(match.first, match.last + 1).map(word => word.text).join(' ')}”`));
          list.append(item);
        }
        if (unused.length) outcome.append(more);
      } else if (sentence.attempts.length) {
        outcome.append(heading('The nearest it came'));
        for (const attempt of sentence.attempts.slice(0, 3)) {
          const got = attempt.read.map(part => `“${part.text}”`).join(' ') || 'nothing';
          const needed = attempt.needed ? `, then needed ${elementText(attempt.needed)}` : ', then ended';
          const at = attempt.stoppedAt === null ? '' : ` at “${sentence.words[attempt.stoppedAt]?.text}”`;
          line('attempt', `${attempt.template} read ${got}${needed}${at}.`);
        }
      }
    }
    input = { host };
    return host;
  }

  const factories = { 'reading-input': readingInput, 'reading-tree': readingTree };
  return {
    showStep() { startStep(() => tree?.stop()); },
    createComponent(spec) { return factories[spec.component](spec); },
    async activate() { return false; },
    async refresh() {},
    setBusy() {}
  };
}
