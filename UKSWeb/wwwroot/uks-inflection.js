// Components for Lab 6, Experiment 3: words are stored in one form, and modifiers change them, by rule or by exception.
//   { component: 'inflection-input', examples: [{ title, words: [...] }] }   words to type or choose, and a word's other forms
//   { component: 'inflection-figure', title }   in the graph's panel: how the word was taken apart, from GET /api/language/forms
import { useStyles, element, button, stillMotion, meaningText, sequence, slot, createCover } from './uks-language-parts.js?v=20261228-any';

export const inflectionNames = new Set(['inflection-input', 'inflection-figure']);
const css = new URL('./uks-inflection.css?v=20261228-letters', import.meta.url).href;
const STAGE_MS = 650;

// pastTense → past tense
const spaced = name => name.replace(/([A-Z])/g, ' $1').toLowerCase();

export function createInflectionPanel({ request, perform, feedback, panelTitle = () => {} }) {
  useStyles(css);
  const { cover, show, startStep } = createCover('inflection-cover', panelTitle);
  const strip = element('div', 'word-strip'), work = element('div', 'word-work');
  cover.append(strip, work);
  work.append(element('p', 'cover-empty', 'Choose a word to see what is stored and what changed it.'));
  let input = null, timer = null;

  // THE FIGURE
  // Readings that differ only in their modifier (chased: past tense or past participle) are shown as one.
  function joined(readings) {
    const groups = [];
    for (const reading of readings) {
      const same = groups.find(group => group.base === reading.base && group.how === reading.how && group.byRule === reading.byRule &&
        group.rules.at(-1)?.rule === reading.rules.at(-1)?.rule);
      if (same) same.modifiers.push(reading.modifier); else groups.push({ ...reading, modifiers: [reading.modifier] });
    }
    return groups;
  }
  function kindsOf(word) {
    const kinds = joined(word.readings).map(reading => ({ ...reading, kind: 'known' }));
    if (kinds.length) return kinds;
    const rejected = joined(word.rejected).map(reading => ({ ...reading, kind: 'rejected' }));
    return rejected.length ? rejected : joined(word.guesses).map(reading => ({ ...reading, kind: 'guess' }));
  }
  const modifierText = reading => reading.modifiers.filter(Boolean).map(spaced).join(' or ');

  function showWords(words) {
    strip.replaceChildren(...words.map((word, index) => {
      const first = kindsOf(word)[0], node = button('', () => select(index));
      node.append(element('strong', '', word.text));
      const stored = element('span', 'stored', first?.kind === 'rejected' ? '—' : first?.base ?? word.text);
      node.append(stored);
      if (first?.kind === 'rejected') node.append(element('small', 'bad', 'not a form'));
      else if (first && modifierText(first)) node.append(element('small', first.how, `+ ${modifierText(first)}`));
      else node.append(element('small', '', first ? 'as stored' : 'a new word'));
      return node;
    }));
    const select = index => {
      [...strip.children].forEach((node, at) => node.setAttribute('aria-pressed', String(at === index)));
      showWork(words[index]);
    };
    // The word with the most to show first.
    select(Math.max(0, words.findIndex(word => kindsOf(word)[0]?.how !== 'base')));
  }

  function showWork(word) {
    const kinds = kindsOf(word);
    input?.showForms(kinds[0]);
    if (!kinds.length) {
      work.replaceChildren(element('p', 'cover-empty', `“${word.text}” isn’t known, and no rule could have made it from another word. It would be stored as it is.`));
      return;
    }
    const body = element('div', 'work-body'), tabs = element('div', 'work-tabs');
    const choose = index => {
      [...tabs.children].forEach((node, at) => node.setAttribute('aria-pressed', String(at === index)));
      body.replaceChildren(...stagesOf(word.text, kinds[index]));
      input?.showForms(kinds[index]);
      play(body);
    };
    kinds.forEach((reading, index) => tabs.append(button(`${reading.base}${modifierText(reading) ? ` + ${modifierText(reading)}` : ''}`, () => choose(index))));
    tabs.hidden = kinds.length < 2;
    work.replaceChildren(tabs, body);
    choose(0);
  }

  // Brings the parts in one at a time.
  function play(body) {
    clearTimeout(timer);
    if (stillMotion()) return;
    const waiting = [...body.children];
    waiting.forEach((node, index) => node.classList.toggle('waiting', index > 0));
    const next = () => {
      const node = body.querySelector(':scope > .waiting');
      if (!node) return;
      node.classList.remove('waiting');
      timer = setTimeout(next, STAGE_MS);
    };
    timer = setTimeout(next, STAGE_MS);
  }

  // A spelling as letters, with an ending's sequence over (or under) the letters it matches, column by column.
  function letters(text, ending, { below = false, columns, crossed = false } = {}) {
    const node = element('div', crossed ? 'letters crossed' : 'letters'), start = text.length - ending.length;
    node.style.gridTemplateColumns = `repeat(${columns}, 54px)`;
    [...text].forEach((letter, index) => {
      const tile = element('span', index >= start ? 'letter ending' : 'letter', letter);
      tile.style.gridColumn = index + 1; tile.style.gridRow = below ? 1 : 2;
      node.append(tile);
    });
    ending.forEach((label, index) => {
      const over = slot(label);
      over.style.gridColumn = start + index + 1; over.style.gridRow = below ? 2 : 1;
      node.append(over);
    });
    return node;
  }

  function stagesOf(text, reading) {
    const rule = reading.rules.at(-1), stages = [], columns = Math.max(text.length, reading.stem.length);
    const arrow = (caption, className = '') => {
      const node = element('div', `work-arrow ${className}`); node.append(element('b', '', '↓'), element('span', '', caption)); return node;
    };
    const usesRule = rule && reading.how === 'rule';
    stages.push(letters(text, usesRule ? rule.formEnding : [], { columns, crossed: reading.kind === 'rejected' }));

    if (reading.kind === 'rejected') {
      stages.push(arrow(`The rule ${rule?.rule || ''} would read this as ${reading.stem} + ${modifierText(reading)}`));
      stages.push(letters(reading.stem, rule?.baseEnding || [], { below: true, columns }));
      stages.push(element('p', 'verdict bad', `But ${reading.base} has an exception stored: ${reading.byRule}. An exception blocks the rule, so “${text}” is not a form of ${reading.base}.`));
      return stages;
    }
    if (reading.how === 'base') stages.push(element('p', 'verdict', 'This is the form that is stored. Nothing changes it.'));
    else if (reading.how === 'exception') {
      stages.push(arrow('an exception, stored with the word', 'exception'));
      const fact = element('p', 'lab-meaning', meaningText(reading.stored || ''));
      stages.push(fact);
      stages.push(letters(reading.base, [], { columns }));
      if (reading.byRule) {
        const instead = element('p', 'verdict');
        instead.append('Without it, the rule would have made ', element('s', '', reading.byRule), '.');
        stages.push(instead);
      }
    } else {
      stages.push(arrow(`by the rule ${rule.rule}`, 'rule'));
      stages.push(letters(reading.stem, rule.baseEnding, { below: true, columns }));
      if (reading.stem !== reading.base) stages.push(element('p', 'verdict', `${reading.stem} is the plain form of ${reading.base}, the present singular that is stored.`));
    }

    const result = element('div', 'work-result');
    result.append(element('strong', 'stored', reading.base));
    if (modifierText(reading)) result.append(element('span', '', '+'), element('strong', reading.how, modifierText(reading)));
    if (reading.meaning) {
      result.append(element('span', '', 'means'), element('span', 'lab-meaning', meaningText(reading.meaning)));
      if (reading.adds) result.append(element('span', '', 'with'), element('span', 'lab-meaning', meaningText(reading.adds)), element('span', '', 'added'));
    } else if (reading.kind === 'guess') result.append(element('span', '', '— a word it has never heard, taken apart by rule alone'));
    stages.push(result);
    if (usesRule) stages.push(ruleChain(reading.rules));
    return stages;
  }

  // The rule used, under the general ones it is an exception to.
  function ruleChain(rules) {
    const node = element('div', 'rule-chain');
    node.append(element('h3', '', rules.length > 1 ? 'The rule, and the more general rules it is an exception to' : 'The rule'));
    rules.forEach((rule, index) => {
      const row = element('div', index === rules.length - 1 ? 'rule-row used' : 'rule-row');
      row.style.marginLeft = `${index * 18}px`;
      row.append(element('strong', '', rule.rule), sequence(rule.baseEnding, { anything: !rule.baseEnding.length }), element('span', '', '→'),
        sequence(rule.formEnding, { anything: !rule.baseEnding.length }));
      node.append(row);
    });
    return node;
  }

  // THE INPUT. Made once and kept.
  function inflectionInput(spec) {
    if (input) return input.host;
    const host = element('div', 'lab-actions'), form = element('form', 'lab-form');
    const text = Object.assign(element('input'), { type: 'text', maxLength: 120, autocomplete: 'off', spellcheck: false, placeholder: 'Type a word, or a few' });
    text.setAttribute('aria-label', 'Words');
    const submit = element('button', '', 'Take apart'); submit.type = 'submit';
    form.append(text, submit);
    const forms = element('div', 'word-forms');
    host.append(element('h3', '', 'Word'), form);
    for (const { title, words } of spec.examples || []) {
      const list = element('div', 'word-buttons');
      list.append(...words.map(word => button(word, () => { text.value = word; perform(() => read()); })));
      host.append(element('h4', '', title), list);
    }
    host.append(forms);
    form.onsubmit = event => { event.preventDefault(); perform(() => read()); };

    async function read() {
      const said = text.value.trim();
      if (!said) return false;
      feedback('');
      // === WEB SERVICE: GET /api/language/forms — each word's base, modifier, and the rule or exception that made it. ===
      const words = await request(`/api/language/forms?text=${encodeURIComponent(said)}`);
      showWords(words);
      return true;
    }
    function showForms(reading) {
      forms.replaceChildren();
      if (!reading?.forms.length) return;
      const table = element('table');
      for (const made of reading.forms) {
        const row = element('tr'), cell = element('td');
        cell.append(button(made.form, () => { text.value = made.form; perform(() => read()); }));
        row.append(element('th', '', spaced(made.modifier)), cell, element('td', made.how, made.how === 'rule' ? `rule ${made.rule}` : 'exception'));
        table.append(row);
      }
      forms.append(element('h3', '', `Every form of ${reading.base}`), table,
        element('p', 'hint', 'Only the word and its exceptions are stored. The rules make the rest when they are needed.'));
    }
    input = { host, showForms };
    return host;
  }

  return {
    showStep() { startStep(() => clearTimeout(timer)); },
    createComponent(spec) { return spec.component === 'inflection-figure' ? show(spec.title) : inflectionInput(spec); },
    async activate() { return false; }, async refresh() {}, setBusy() {}
  };
}
