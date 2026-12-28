// Components for Lab 6, Experiment 2: a sentence becomes a meaning, and a meaning becomes a sentence.
// demo-components.js routes these names here; a page lists them in steps[].choices.
//
//   { component: 'language-lesson', sentences: 'lab6-sentences.json' }
//       sentences with blanks (combo boxes: pick a word or type one) in a chosen language, and the answer
//   { component: 'language-figure', title }
//       in the graph's panel: the figure (input language, templates and classes, meanings, output language),
//       animated with what POST /api/language returned, and the Thought the sentence was about as a UKS tree
import { createComboBox } from './combo-box.js';
import { yesOrNo } from './uks-language-parts.js?v=20261228-any';
import { createUKSTree } from './uks-tree.js?v=20261228-details';

export const languageNames = new Set(['language-lesson', 'language-figure']);

const css = new URL('./uks-language.css?v=20261228-article', import.meta.url).href;
const MOVE_MS = 450;   // along an arrow
const REST_MS = 200;   // at a box
const SVG = 'http://www.w3.org/2000/svg';

export function createLanguagePanel({ request, perform, feedback, panelTitle = () => {} }) {
  if (!document.querySelector(`link[href="${css}"]`))
    document.head.append(Object.assign(document.createElement('link'), { rel: 'stylesheet', href: css }));
  document.querySelector('.language-cover')?.remove();  // an earlier panel's (a step with a fresh UKS makes new panels)

  const element = (tag, className, text) => {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  };
  const drawn = (tag, attributes, text) => {
    const node = document.createElementNS(SVG, tag);
    for (const [name, value] of Object.entries(attributes)) node.setAttribute(name, value);
    if (text !== undefined) node.textContent = text;
    return node;
  };
  // A relationship as the figure writes it: [dog → is-a → ?]. The type without its .? (ask) or .! (tell),
  // and an open part (??, ??.color) as a question mark.
  const open = part => part.startsWith('??') ? '?' : part;
  const relationshipText = ({ from, type, to }) => `[${open(from)} → ${type.replace(/\.[?!]$/, '')}${to ? ` → ${open(to)}` : ''}]`;
  const capitalized = text => text.replace(/\p{L}/u, letter => letter.toUpperCase());

  let figure = null, lesson = null, shown = new Set();

  // THE FIGURE
  function languageFigure(spec) {
    if (!figure) figure = createFigure();
    document.querySelector('.workspace')?.append(figure.cover);
    panelTitle('graph', spec.title);
    const host = element('div'); host.hidden = true;
    return host;
  }

  function createFigure() {
    const cover = element('div', 'language-cover');
    const svg = drawn('svg', { viewBox: '0 0 800 470', class: 'language-figure', role: 'img', 'aria-label': 'How a sentence becomes a meaning and a meaning becomes a sentence' });
    const marker = drawn('marker', { id: 'language-arrow', viewBox: '0 0 10 10', refX: 8, refY: 5, markerWidth: 6, markerHeight: 6, orient: 'auto-start-reverse' });
    marker.append(drawn('path', { d: 'M0 0L10 5L0 10z', class: 'arrow-head' }));
    const definitions = drawn('defs', {}); definitions.append(marker); svg.append(definitions);

    const box = (id, title, x, y, width, height) => {
      const group = drawn('g', { class: `figure-box ${id}` });
      group.append(drawn('rect', { x, y, width, height, rx: 12 }), drawn('text', { x: x + width / 2, y: y + 28, class: 'box-title' }, title));
      const detail = drawn('text', { x: x + width / 2, y: y + 52, class: 'box-detail' }), more = drawn('text', { x: x + width / 2, y: y + 70, class: 'box-detail' });
      group.append(detail, more); svg.append(group);
      return { group, detail, more };
    };
    const boxes = {
      input: box('input', 'Input language', 40, 12, 210, 66), output: box('output', 'Output language', 550, 12, 210, 66),
      templates: box('templates', 'Templates & classes', 250, 175, 300, 84), meanings: box('meanings', 'Meanings', 275, 385, 250, 66)
    };
    const arrow = (id, d, labelX, labelY, anchor) => {
      const path = drawn('path', { d, class: 'figure-arrow', 'marker-end': 'url(#language-arrow)' });
      const label = drawn('text', { x: labelX, y: labelY, class: `arrow-label ${id}`, 'text-anchor': anchor });
      svg.append(path, label);
      return { path, label };
    };
    const arrows = {
      heard: arrow('heard', 'M145 78 C145 165 180 217 246 217', 16, 125, 'start'), said: arrow('said', 'M550 217 C620 217 655 165 655 82', 784, 125, 'end'),
      asked: arrow('asked', 'M345 259 L345 381', 333, 325, 'end'), found: arrow('found', 'M455 385 L455 263', 467, 325, 'start')
    };
    const token = drawn('circle', { r: 8, class: 'figure-token', visibility: 'hidden' }); svg.append(token);

    const below = element('div', 'language-below');
    const heading = element('h2'), treeHost = element('div', 'word-tree');
    below.append(heading, treeHost);
    cover.append(svg, below);
    below.hidden = true;
    let tree = null, treeRoot = null, playing = 0;

    const wait = ms => new Promise(resolve => setTimeout(resolve, ms));
    const still = matchMedia('(prefers-reduced-motion: reduce)');
    async function move({ path }, run) {
      if (still.matches) return;
      const length = path.getTotalLength(), start = performance.now();
      token.setAttribute('visibility', 'visible');
      for (let part = 0; part < 1 && run === playing;) {
        part = Math.min(1, (performance.now() - start) / MOVE_MS);
        const at = path.getPointAtLength(length * part);
        token.setAttribute('cx', at.x); token.setAttribute('cy', at.y);
        await new Promise(resolve => setTimeout(resolve, 16));  // not requestAnimationFrame: it stops in a hidden tab
      }
      token.setAttribute('visibility', 'hidden');
    }
    function light(name) { for (const [id, { group }] of Object.entries(boxes)) group.classList.toggle('lit', id === name); }
    const several = texts => texts.length > 1 ? `${texts[0]} …` : texts[0] || '';

    // Shows one sentence going around. A newer one takes over.
    async function play(sentence) {
      const run = ++playing;
      for (const { label } of Object.values(arrows)) label.textContent = '';
      for (const { detail, more } of Object.values(boxes)) { detail.textContent = ''; more.textContent = ''; }
      const steps = [
        ['input', null, () => { boxes.input.detail.textContent = lesson.languageName(sentence.language); arrows.heard.label.textContent = `“${sentence.text}”`; }],
        ['templates', 'heard', () => { boxes.templates.detail.textContent = sentence.reading ? `read by ${sentence.reading.template}` : 'no template reads this'; }]
      ];
      if (sentence.meanings.length)
        steps.push(['meanings', 'asked', () => {
          arrows.asked.label.textContent = several(sentence.meanings.map(relationshipText));
          boxes.meanings.detail.textContent = sentence.outcome === 'stated' ? 'stored in the UKS' : 'looked up in the UKS';
        }, () => { arrows.asked.label.textContent = several(sentence.meanings.map(relationshipText)); }]);
      if (sentence.outcome === 'asked' && sentence.results.length)
        steps.push(['templates', 'found', () => { boxes.templates.more.textContent = sentence.said.length ? `said by ${sentence.said[0].template}` : ''; },
          () => { arrows.found.label.textContent = several(sentence.results.map(relationshipText)); }]);
      steps.push(['output', 'said', () => { boxes.output.detail.textContent = lesson.languageName(sentence.answerLanguage); },
        () => { arrows.said.label.textContent = `“${sentence.answer.split('\n')[0]}”${sentence.answer.includes('\n') ? ' …' : ''}`; }]);
      for (const [name, along, arrive, leave] of steps) {
        leave?.();
        if (along) await move(arrows[along], run);
        if (run !== playing) return;
        light(name); arrive();
        if (!still.matches) await wait(REST_MS);
        if (run !== playing) return;
      }
      light(null);
    }

    // The Thought the sentence was about, in the UKS.
    async function showSubject(sentence) {
      const subject = (sentence.results[0] || sentence.meanings[0])?.from;
      if (!subject || subject.startsWith('[') || subject.startsWith('??')) return;
      below.hidden = false;
      heading.textContent = `What the UKS knows of ${subject}`;
      if (!tree) tree = createUKSTree(treeHost, { request, root: subject, controls: false, details: true, onError: error => feedback(error.message, true) });
      if (subject === treeRoot || !treeRoot) await tree.refresh(); else await tree.setRoot(subject);
      treeRoot = subject;
    }
    return { cover, play, showSubject, refresh: options => treeRoot && tree.refresh(options), stop: () => { playing++; } };
  }

  // THE LESSON. Made once and kept: a step shown again keeps what was said.
  function languageLesson(spec) {
    if (lesson) return lesson.host;
    const state = { data: null, say: 'EN', chosen: {} };
    const host = element('div', 'language-lesson');
    const part = (title, ...nodes) => { const section = element('section'); section.append(element('h3', '', title), ...nodes); return section; };
    const inputLanguage = element('div', 'language-choices');
    inputLanguage.setAttribute('role', 'group'); inputLanguage.setAttribute('aria-label', 'Input language');
    const sentences = element('div', 'language-sentences');
    const answer = element('p', 'language-answer'); answer.setAttribute('aria-live', 'polite');
    // For "Did you mean ...?", after which the sentence is read again.
    const answers = yesOrNo(word => perform(() => say(word, true))); answers.hidden = true;
    host.append(part('Input language', inputLanguage), part('Choose a sentence', sentences, answer, answers));

    const boxes = [];  // the combo boxes shown: { blank, box, shown, fit }
    const languageName = code => state.data?.languages[code] || '';
    function choice(caption, isChosen, onChoose) {
      const node = element('button', '', caption); node.type = 'button';
      node.setAttribute('aria-pressed', String(isChosen)); node.onclick = onChoose; return node;
    }
    function showControls() {
      const codes = Object.keys(state.data.languages);
      inputLanguage.replaceChildren(...codes.map(code => choice(languageName(code), code === state.say, () => changeLanguage(code))));
      boxes.length = 0;
      sentences.replaceChildren(...state.data.sentences.map(sentenceRow));
    }
    // What fills each blank, in the input language: a choice's text, or whatever was typed. A choice is said in the new
    // language; a name typed stays; anything else typed gives way to the first choice.
    const choicesFor = (blank, code) => Object.values(state.data.blanks[blank]).map(texts => texts[code]);
    function changeLanguage(code) {
      for (const [blank, text] of Object.entries(state.chosen)) {
        const index = choicesFor(blank, state.say).indexOf(text);
        if (index >= 0 || !/^\p{Lu}\S*$/u.test(text)) state.chosen[blank] = choicesFor(blank, code)[Math.max(index, 0)];
      }
      state.say = code;
      showControls();
    }
    // The fixed words before a blank, the last of them as the blank's text needs it: "is a" dog, "is an" animal.
    function fitted(words, text) {
      const forms = state.data.beforeVowel[state.say];
      return forms && /^[aeiou]/i.test(text) ? words.replace(/(\S+)(\s*)$/, (all, last, space) => (forms[last] ?? last) + space) : words;
    }
    // A sentence with a combo box for each blank, and the button that says it.
    function sentenceRow(sentence) {
      const row = element('form', 'language-sentence'), words = element('span', 'words');
      let before = null;  // the fixed words just before a blank
      sentence[state.say].split(/(\{\w+\})/).filter(Boolean).forEach((piece, index) => {
        const blank = piece.match(/^\{(\w+)\}$/)?.[1];
        if (!blank) { before = { node: element('span', 'fixed', index === 0 ? capitalized(piece) : piece), piece }; words.append(before.node); return; }
        const texts = choicesFor(blank, state.say), shown = text => index === 0 ? capitalized(text) : text;
        state.chosen[blank] ??= texts[0];
        const box = createComboBox({ label: blank, values: texts.map(shown), value: shown(state.chosen[blank]), onPick: () => choose(box.value) });
        // The same choice in every sentence: what is told is then what is asked about.
        const choose = typed => {
          const known = texts.find(text => text.toLowerCase() === typed.toLowerCase());
          // A color or a kind is no name, so a capital there would mislead.
          if (blank === 'color' || blank === 'class') typed = typed.toLowerCase();
          // "The barn" at the start of a sentence is "the barn" within one; a single word there may be a name.
          state.chosen[blank] = known ?? (index === 0 && /\s/.test(typed) ? typed[0].toLowerCase() + typed.slice(1) : typed);
          for (const other of boxes) {
            if (other.blank !== blank) continue;
            if (other.box !== box) other.box.value = other.shown(state.chosen[blank]);
            other.fit();
          }
        };
        box.input.maxLength = 40;
        box.input.addEventListener('input', () => choose(box.value));
        box.element.style.width = `calc(${Math.max(...texts.map(text => text.length)) + 1}ch + 46px)`;
        const lead = before; before = null;
        const fit = () => { if (lead && index > 1) lead.node.textContent = fitted(lead.piece, state.chosen[blank]); };
        fit();
        boxes.push({ blank, box, shown, fit });
        words.append(box.element);
      });
      const button = element('button', '', state.data.enter[state.say]); button.type = 'submit';
      row.append(words, button);
      row.onsubmit = event => {
        event.preventDefault();
        if ([...row.querySelectorAll('input')].some(input => !input.value.trim())) { feedback('Fill in every blank first.', true); return; }
        perform(() => say(textOf(sentence)));
      };
      return row;
    }
    const textOf = sentence => capitalized(sentence[state.say].replace(/([^{}]*)\{(\w+)\}/g, (_, words, blank) => fitted(words, state.chosen[blank]) + state.chosen[blank]));

    async function say(text, isAdded = false) {
      feedback('');
      // === WEB SERVICE: POST /api/language — read a sentence: its words, templates, meaning, results and answer as JSON. ===
      const result = await request('/api/language', { method: 'POST', headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ text, add: isAdded }) });
      answer.textContent = result.answer;
      answers.hidden = !(result.outcome === 'notSettled' && result.waitsFor === 'yesOrNo');
      const read = result.sentences.at(-1);
      if (!read) return;
      await figure?.showSubject(read);
      figure?.play(read);  // not awaited: the next sentence can be said while this one is still going around
    }
    async function start() {
      if (state.data) return;
      state.data = await (await fetch(spec.sentences, { cache: 'no-store' })).json();
      showControls();
    }
    lesson = { host, start, languageName };
    return host;
  }

  const factories = { 'language-lesson': languageLesson, 'language-figure': languageFigure };
  return {
    showStep() {
      shown = new Set();
      queueMicrotask(() => {
        if (!shown.has('language-figure') && figure?.cover.isConnected) { figure.stop(); figure.cover.remove(); panelTitle('graph', null); }
      });
    },
    createComponent(spec) { shown.add(spec.component); return factories[spec.component](spec); },
    async activate() { if (shown.has('language-lesson')) await lesson?.start(); return false; },
    async refresh(options = {}) { if (shown.has('language-figure')) await figure?.refresh(options); },
    setBusy() {}
  };
}
