// Components for Lab 6 (language), Experiment 1: words learned by hearing them while looking at something.
// demo-components.js routes these names here; a page lists them in steps[].choices.
//
//   { component: 'word-lesson', things: ['O1', 'O2', 'O3'], lessons: 'lab6-lessons.json', images }
//       pictures to look at (each with the word that mainly means it), the class they share, a lesson in a
//       chosen language, a phrase of the visitor's own, and what a word means
//   { component: 'learning-trees', images, title, trees: [{ title, root, expand, linkTypes, thumbnails }] }
//       UKS trees with weight bars, in the graph's panel (thumbnails: false leaves the pictures out of one)
//
// images: a function from a picture's label (hasImage) to its URL.
import { createUKSTree } from './uks-tree.js?v=20261214-tree2';

export const wordNames = new Set(['word-lesson', 'learning-trees']);

const css = new URL('./uks-words.css?v=20261227-compact', import.meta.url).href;
const PHRASE_MS = 350;  // between phrases while a lesson plays

let stopEarlier = () => {};  // an earlier panel's lesson and trees (a step with a fresh UKS makes new panels)

export function createWordPanel({ request, perform, feedback, panelTitle = () => {} }) {
  stopEarlier();
  if (!document.querySelector(`link[href="${css}"]`))
    document.head.append(Object.assign(document.createElement('link'), { rel: 'stylesheet', href: css }));

  const element = (tag, className, text) => {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  };
  const button = (caption, onClick, className = 'choice') => {
    const node = element('button', className); node.type = 'button';
    node.append(element('span', '', caption)); node.onclick = onClick; return node;
  };
  const post = (path, body) => request(path, { method: 'POST',
    ...(body ? { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) } : {}) });

  let trees = [], lesson = null, cover = null, shown = new Set();
  stopEarlier = () => { lesson?.pause(); cover?.remove(); };
  const refreshTrees = options => Promise.all(trees.map(tree => tree.refresh(options)));

  // THE TREES, over the graph (this experiment has no use for it).
  function learningTrees(spec) {
    shown.add('learning-trees');
    if (!cover) {
      cover = element('div', 'word-trees');
      trees = spec.trees.map(({ title, root, expand, linkTypes, thumbnails = true }) => {
        const section = element('section'), body = element('div', 'word-tree');
        section.append(element('h2', '', title), body); cover.append(section);
        return createUKSTree(body, { request, root, expand, linkTypes, controls: false, weightBars: true, images: thumbnails ? spec.images : null,
          onError: error => feedback(error.message, true) });
      });
    }
    document.querySelector('.workspace')?.append(cover);
    panelTitle('graph', spec.title);
    const host = element('div'); host.hidden = true;
    return host;
  }

  // THE LESSON. Made once and kept: a step shown again keeps what was playing.
  function wordLesson(spec) {
    if (lesson) return lesson.host;
    const state = { looking: spec.things[0], language: null, next: 0, pass: 1, playing: false, timer: null, lessons: {}, meanings: [], family: null, pictures: {} };
    const host = element('div', 'word-lesson');

    // Looking: a card for each thing.
    const cards = element('div', 'word-cards');
    const cardOf = new Map(spec.things.map(thing => {
      const card = element('button', 'word-card'); card.type = 'button';
      const picture = element('img'); picture.alt = '';
      const name = element('strong'), label = element('small', '', thing);
      card.append(picture, name, label);
      card.onclick = () => { look(thing); if (!state.playing) feedback(`Looking at ${thing}.`); };
      cards.append(card);
      return [thing, { card, picture, name }];
    }));
    const heard = element('p', 'word-heard'); heard.setAttribute('aria-live', 'polite');
    const family = element('div', 'word-family');
    const find = button('Find what they have in common', () => perform(async () => {
      // === WEB SERVICE: POST /api/agents/create-classes, then /api/agents/bubble-attributes — the UKS agents. ===
      const { thoughts } = await post('/api/agents/create-classes');
      await post('/api/agents/bubble-attributes');
      feedback(thoughts.length ? `Made the class ${thoughts.join(', ')}.` : 'Nothing new in common.');
      await changed();
    }));

    find.classList.add('primary');

    // Hearing: the lesson, then a phrase of the visitor's own.
    const languages = element('div', 'word-languages'); languages.setAttribute('role', 'group'); languages.setAttribute('aria-label', 'Language');
    const progress = element('small', 'word-progress');
    const nextButton = button('Next phrase', () => perform(() => sayNext()));
    const playButton = button('Play the lesson', () => state.playing ? pause() : play());
    const controls = element('div', 'word-controls'); controls.append(playButton, nextButton);

    const own = element('form', 'word-form'), phrase = element('input');
    phrase.placeholder = 'Type something about the picture'; phrase.maxLength = 200; phrase.setAttribute('aria-label', 'Your own phrase');
    const say = element('button', '', 'Enter'); say.type = 'submit';
    own.append(phrase, say);
    own.onsubmit = event => {
      event.preventDefault();
      if (!phrase.value.trim()) return;
      pause();
      perform(async () => { await hear(phrase.value.trim()); phrase.value = ''; }).then(() => phrase.focus());
    };

    const part = (title, ...nodes) => { const section = element('section'); section.append(element('h3', '', title), ...nodes); return section; };
    host.append(part('Look', cards, heard, find, family), part('Listen', languages, controls, progress, own));

    function look(thing) {
      state.looking = thing;
      for (const [name, { card }] of cardOf) card.setAttribute('aria-pressed', String(name === thing));
      if (!state.playing) heard.textContent = '';
    }
    const phrases = () => (state.lessons[state.language] || []).flatMap(scene => scene.hear.map(text => ({ look: scene.look, text })));
    async function hear(text) {
      // === WEB SERVICE: POST /api/hear — associate each word with the thing looked at and its classes. ===
      await post('/api/hear', { phrase: text, attending: state.looking, language: state.language });
      heard.textContent = `“${text}”`;
      feedback('');
      await changed();
    }
    async function sayNext() {
      const list = phrases();
      if (state.next >= list.length) { state.next = 0; state.pass++; }
      const { look: thing, text } = list[state.next];
      look(thing);
      await hear(text);
      state.next++;
      showControls();
    }
    // The lesson over and over until it is stopped: one pass is seldom enough.
    // Playing goes on outside perform(), which disables every button: Pause must stay usable.
    async function play() {
      state.playing = true; showControls();
      try {
        do {
          await sayNext();
          await new Promise(resolve => { state.wake = resolve; state.timer = setTimeout(resolve, PHRASE_MS); });
        } while (state.playing);
      } catch (error) { feedback(error.message, true); }
      state.playing = false; showControls();
      await perform(async () => {});  // counts as done, and other windows reread the UKS
    }
    function pause() { state.playing = false; clearTimeout(state.timer); state.wake?.(); showControls(); }
    function showControls() {
      const total = phrases().length;
      playButton.firstChild.textContent = state.playing ? 'Stop' : state.next ? 'Go on' : 'Play the lesson';
      nextButton.hidden = state.playing;
      progress.textContent = total ? `Time ${state.pass} through: ${state.next} of ${total} phrases` : '';
      for (const choice of languages.children) choice.setAttribute('aria-pressed', String(choice.dataset.language === state.language));
    }

    // WHAT IS KNOWN NOW: the words' meanings, the class, the pictures.
    async function reread({ automatic = false } = {}) {
      const [meanings, objects] = await Promise.all([
        // === WEB SERVICE: GET /api/meanings — every word heard and what it may mean, the strongest first. ===
        request('/api/meanings', { automatic }),
        // === WEB SERVICE: GET /api/tree?depth=3 — the things seen and their class. ===
        request('/api/tree?id=Object&depth=3', { automatic })
      ]);
      state.meanings = meanings;
      state.family = null;
      const rows = [...objects.rows, ...Object.values(objects.levels || {}).flatMap(level => level.rows)];
      for (const row of rows) if (row.image && row.kind === 'child') state.pictures[row.id] = spec.images(row.image);
      for (const row of objects.rows) {
        const level = row.kind === 'child' && objects.levels?.[row.id];
        const members = level ? level.rows.filter(child => child.kind === 'child' && spec.things.includes(child.id)).map(child => child.id) : [];
        if (members.length) state.family = { id: row.id, members,
          attributes: level.rows.filter(child => child.kind === 'link' && !child.text.includes('→hasProperty→'))
            .map(child => child.text.slice(1, -1).split('→').slice(1).join(' ').replace('.', ' ')) };
      }
      showKnown();
    }
    // A word's strongest meaning, and the word that mainly means a thing. A tie means nothing yet.
    function meaningOf(text) {
      const [first, second] = state.meanings.filter(item => item.text === text);
      return first && (!second || first.weight - second.weight > .001) ? first : null;
    }
    const wordFor = thing => state.meanings.find(item => item.meaning === thing && meaningOf(item.text)?.meaning === thing &&
      (!item.languages.length || item.languages.includes(state.language)));
    function named(node, thing) {
      const known = wordFor(thing);
      node.textContent = known ? known.text : '?';
      node.title = known ? `“${known.text}” means ${thing}, weight ${known.weight.toFixed(2)}` : `No word mainly means ${thing} yet`;
    }
    // Without the class there is nothing for "dog" to mean, so finding it comes first: until then only that button works.
    // (data-unavailable keeps a control disabled when the page enables the others after an action.)
    function lock(isLocked) {
      for (const control of host.querySelectorAll('button, input')) {
        if (control === find) continue;
        control.dataset.unavailable = String(isLocked);
        control.disabled = isLocked;
      }
    }
    function showKnown() {
      for (const [thing, { picture, name }] of cardOf) {
        if (state.pictures[thing] && !picture.src.endsWith(state.pictures[thing])) picture.src = state.pictures[thing];
        named(name, thing);
      }
      find.hidden = !!state.family;
      lock(!state.family);
      family.hidden = !state.family;
      if (state.family) {
        const name = element('strong'); named(name, state.family.id);
        family.replaceChildren(name, element('span', '', `All three: ${state.family.attributes.join(', ')}`), element('small', '', state.family.id));
      }
    }
    async function changed() { await Promise.all([reread(), refreshTrees()]); }

    async function start() {
      if (!state.language) {
        state.lessons = await (await fetch(spec.lessons, { cache: 'no-store' })).json();
        state.language = Object.keys(state.lessons)[0];
        languages.replaceChildren(...Object.keys(state.lessons).map(language => {
          const choice = button(language, () => { pause(); state.language = language; state.next = 0; state.pass = 1; showControls(); showKnown(); }, '');
          choice.dataset.language = language;
          return choice;
        }));
      }
      look(state.looking); showControls();
      await reread();
    }
    lesson = { host, start, refresh: options => state.playing ? undefined : reread(options), pause };
    return host;
  }

  const factories = { 'word-lesson': wordLesson, 'learning-trees': learningTrees };
  return {
    showStep() {
      shown = new Set();
      // The page makes the step's components right after this: a step without them gets the graph back.
      queueMicrotask(() => {
        if (!shown.has('learning-trees') && cover?.isConnected) { cover.remove(); panelTitle('graph', null); }
        if (!shown.has('word-lesson')) lesson?.pause();
      });
    },
    createComponent(spec) { shown.add(spec.component); return factories[spec.component](spec); },
    async activate() { if (shown.has('word-lesson')) await lesson?.start(); await refreshTrees(); return false; },
    async refresh(options = {}) { if (shown.has('word-lesson')) await lesson?.refresh(options); await refreshTrees(options); },
    setBusy() {}
  };
}
