// Components for Lab 6, Experiment 5: say anything, teach it, and see the UKS change.
//   { component: 'talk-input', examples: 'lab6-examples.json' }   a conversation, and examples that play themselves
//   { component: 'talk-knowledge', title }   in the graph's panel: the templates and rules learned, and the UKS tree
import { useStyles, element, button, stillMotion, meaningText, sequence, createCover, yesOrNo } from './uks-language-parts.js?v=20261228-any';
import { createUKSTree } from './uks-tree.js?v=20261214-tree2';

export const talkNames = new Set(['talk-input', 'talk-knowledge']);
const css = new URL('./uks-talk.css?v=20261228-talk', import.meta.url).href;
const LINE_MS = 1100;  // between an example's lines

export function createTalkPanel({ request, perform, feedback, panelTitle = () => {} }) {
  useStyles(css);
  const { cover, show, startStep } = createCover('talk-cover', panelTitle);
  const learned = element('section', 'talk-learned'), treeHost = element('div', 'talk-tree');
  const rules = [];  // relationships taught by an answer with a reason; one replaces the same one told before
  cover.append(learned, element('h2', '', 'The UKS'), treeHost);
  let tree = null, talk = null, templatesShown = new Set();
  showLearned([]);

  function showLearned(templates) {
    learned.replaceChildren(element('h2', '', 'What it has learned'));
    if (!templates.length && !rules.length) learned.append(element('p', 'hint', 'Templates and rules you teach it appear here.'));
    for (const template of templates) {
      const node = element('div', templatesShown.has(template.template) ? 'learned-item' : 'learned-item new');
      const head = button('', () => perform(async () => { await showRoot(template.template); return false; }));
      head.append(element('strong', '', template.template), element('small', '', `trusted ${Math.round(template.weight * 100)}%`));
      node.append(head, sequence(template.sequence));
      for (const meaning of template.means) node.append(element('div', 'lab-meaning', `means ${learnedMeaning(meaning, template.sequence)}`));
      learned.append(node);
    }
    for (const { rule, isNew } of rules) {
      const node = element('div', isNew ? 'learned-item new' : 'learned-item');
      const head = button('', () => perform(async () => { await showRoot(rule.from); return false; }));
      head.append(element('strong', '', 'a rule'));
      node.append(head, element('div', 'lab-meaning', meaningText(rule.text)));
      learned.append(node);
    }
    templatesShown = new Set(templates.map(template => template.template));
    learned.querySelector('.new')?.scrollIntoView({ block: 'nearest' });
  }
  // A learned template repeats a class (two noun phrases), so its places are numbered as they come.
  function learnedMeaning(meaning, labels) {
    const wildcards = labels.filter(label => label.startsWith('??'));
    for (const [index, label] of [...wildcards.entries()].reverse()) meaning = meaning.replaceAll(label, `‹${label.split('.')[1]} ${index + 1}›`);
    return meaningText(meaning, true);
  }

  async function showRoot(root) {
    if (!tree) tree = createUKSTree(treeHost, { request, root, weightBars: true, onError: error => feedback(error.message, true) });
    else await tree.setRoot(root);
    await tree.refresh();
  }
  // The Thought an input was about: the first part of what it stored, found or meant.
  function subjectOf(result) {
    if (result.learned.length) return result.learned[0].from;
    const fresh = result.templates.find(template => !templatesShown.has(template.template));
    if (fresh) return fresh.template;
    const sentence = result.sentences.at(-1), text = (sentence?.results[0] || sentence?.meanings[0])?.from;
    const subject = text?.replace(/^\[+/, '').split('→')[0];
    return subject && !subject.startsWith('??') ? subject : null;
  }

  // THE CONVERSATION. Made once and kept.
  function talkInput(spec) {
    if (talk) return talk.host;
    const host = element('div', 'lab-actions'), transcript = element('div', 'talk-lines');
    transcript.setAttribute('aria-live', 'polite');
    const field = (placeholder, label) => {
      const form = element('form', 'lab-form'), text = Object.assign(element('input'), { type: 'text', maxLength: 300, autocomplete: 'off', spellcheck: false, placeholder });
      text.setAttribute('aria-label', label);
      const submit = element('button', '', label); submit.type = 'submit';
      form.append(text, submit);
      return { form, text };
    };
    const say = field('Type a statement or question', 'Enter'), add = field('', 'Add it');
    const answers = yesOrNo(word => perform(() => speak(word, true)));
    const addPart = element('div', 'talk-add'), addHint = element('p', 'hint');
    addPart.append(addHint, answers, add.form); addPart.hidden = true;
    const examples = element('div', 'talk-examples');
    host.append(transcript, say.form, addPart, element('h3', '', 'Examples'), examples);
    let playing = 0, list = [];
    const played = new Set();

    say.form.onsubmit = event => { event.preventDefault(); playing++; const text = say.text.value.trim(); if (text) perform(async () => { await speak(text, false); say.text.value = ''; return true; }); };
    add.form.onsubmit = event => { event.preventDefault(); playing++; const text = add.text.value.trim(); if (text) perform(async () => { await speak(text, true); add.text.value = ''; return true; }); };

    async function speak(text, isAdded) {
      feedback('');
      // === WEB SERVICE: POST /api/language — add: it explains, corrects or answers what was said before. ===
      const result = await request('/api/language', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ text, add: isAdded }) });
      const line = element('div', 'talk-line');
      line.append(element('p', isAdded ? 'you added' : 'you', text), element('p', 'uks', result.answer));
      const meanings = result.sentences.at(-1)?.meanings || [];
      if (meanings.length) line.append(element('p', 'lab-meaning', meanings.map(meaning => meaningText(meaning.text)).join(' ')));
      transcript.append(line);
      transcript.scrollTop = transcript.scrollHeight;
      showWaiting(result);
      const subject = subjectOf(result);
      for (const item of rules) item.isNew = false;
      for (const rule of result.learned) {
        const known = rules.findIndex(item => item.rule.text === rule.text);
        if (known >= 0) rules.splice(known, 1);
        rules.push({ rule, isNew: true });
      }
      showLearned(result.templates);
      if (subject) await showRoot(subject); else await tree?.refresh();
      return result;
    }
    function showWaiting({ waitsFor }) {
      addPart.hidden = false;
      addPart.classList.toggle('waiting', !!waitsFor);
      answers.hidden = waitsFor !== 'yesOrNo';
      addHint.textContent = waitsFor === 'explanation' ? 'Type the same thing in words it knows, and it learns a template.'
        : waitsFor === 'yesOrNo' ? 'Answer yes or no. You can give a reason: “Yes, because …”' : 'Was that wrong? Correct it here.';
      add.text.placeholder = waitsFor === 'explanation' ? 'Type it another way' : waitsFor === 'yesOrNo' ? 'Yes, because …' : 'No, …';
    }

    // An example says its lines one after another. An added line is skipped if nothing waits for it (it was taught before).
    // Its button clears the conversation: a new session. The UKS keeps what it was told.
    // One that builds on another (after: its title) plays that first, unless it has been played.
    async function playExample(example, run = ++playing) {
      const earlier = list.find(other => other.title === example.after);
      if (earlier && !played.has(earlier)) await playExample(earlier, run);
      if (run !== playing) return;
      let waitsFor = null;
      transcript.append(element('h4', '', example.title));
      for (const line of example.lines) {
        if (run !== playing) return;
        if (line.add && !waitsFor) continue;
        const box = line.add ? add : say;
        if (line.add) addPart.hidden = false;
        box.text.value = line.add || line.say;
        if (!stillMotion()) await new Promise(resolve => setTimeout(resolve, LINE_MS));
        if (run !== playing) return;
        let isSaid = false;
        await perform(async () => { ({ waitsFor } = await speak(line.add || line.say, !!line.add)); isSaid = true; return true; });
        box.text.value = '';
        if (!isSaid) return;  // an error (shown), or something else was being done
      }
      played.add(example);
    }

    talk = {
      host, stop() { playing++; },
      async start() {
        if (examples.childElementCount) return;
        list = await (await fetch(spec.examples, { cache: 'no-store' })).json();
        for (const example of list) {
          const node = button('', () => { transcript.replaceChildren(); playExample(example); });
          node.append(element('strong', '', example.title), element('small', '', example.about));
          examples.append(node);
        }
      }
    };
    return host;
  }

  return {
    showStep() { startStep(() => talk?.stop()); },
    createComponent(spec) { return spec.component === 'talk-knowledge' ? show(spec.title) : talkInput(spec); },
    async activate() { if (cover.isConnected) await talk?.start(); return false; },
    async refresh(options = {}) { if (cover.isConnected) await tree?.refresh(options); },
    setBusy() {}
  };
}
