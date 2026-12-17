import { createWindow } from './lab-window.js?v=20261212-windows';
// Lab 5 components: actions (TYPE.? asks, TYPE.! writes), single instructions, a context block's
// cases, a program run step by step or in slow motion, the alphabetizer, and a program's source.
// demo-components.js routes these names here; a page lists them in steps[].choices.
//
//   { component: 'action-buttons', actions: [{ caption, action: '[Fido->is-a.?->??]' }], variable: 'a1' }
//   { component: 'instruction-buttons', instructions: [{ caption, instruction: 'movePointer' }], variable: 'a1' }
//   { component: 'context-cases', block: 'FollowWord_Responses' }
//   { component: 'program-blocks', task: 'FollowWord', variable: 'a1' }  the program as its instruction
//     and context blocks, read from the UKS, highlighted as a run goes
//   { component: 'runner-controls', task: 'FollowWord', intervalMs: 600 }
//   { component: 'word-order', task: 'Alphabetize', words: ['cat', 'car', ...] }
//   { component: 'program-source', file: 'lab5-algorithms.txt', from: '# Alphabetize', to: '', title }  (a window)
// Any of them may carry the step's graph:
//   graph: { show: ['[Fido->is-a->dog]', '[a1->REF->??]', 'cat'] }  exactly these relationships
//     and Thoughts (uks-graph.js showOnly; ?? matches anything); clicks expand as elsewhere
//   graph: { thoughts: [...] }  those Thoughts, expanded with sequence values
// Actions and runs refresh the graph.
export const algorithmNames = new Set(['action-buttons', 'instruction-buttons', 'context-cases', 'runner-controls',
  'word-order', 'program-source', 'program-blocks']);

export function createAlgorithmPanel({ request, graph, perform, feedback, panelTitle = () => {} }) {
  let components = [];
  const remembered = new Map(); // last output per component, kept when the step is redrawn
  let poller = null;

  const element = (tag, className, text) => {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text !== undefined) node.textContent = text;
    return node;
  };
  const results = name => {
    const node = element('div', 'component-results');
    node.setAttribute('role', 'region'); node.setAttribute('aria-label', name); node.setAttribute('aria-live', 'polite');
    node.tabIndex = 0; return node;
  };
  const button = (caption, onClick) => {
    const node = element('button', 'choice'); node.type = 'button';
    node.append(element('span', '', caption)); node.onclick = onClick; return node;
  };
  const keyOf = spec => spec.id || spec.component;
  const graphSpec = () => components.find(item => item.spec.graph)?.spec.graph;

  // The graph shows the step's Thoughts; after a change it rereads them (the first change may create them).
  async function showGraph() {
    const spec = graphSpec();
    if (!spec) return;
    if (spec.show) return graph.showOnly(spec.show);
    try { await graph.loadThoughts(spec.thoughts, { expand: true, sequenceValues: true }); }
    catch (error) { if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error; }
  }
  async function refreshGraph() {
    if (!graphSpec()) return;
    if (graphSpec().show || graph.getState().roots.length >= graphSpec().thoughts.length) await graph.refresh();
    else await showGraph();
  }
  async function changed() {
    await refreshGraph();
    for (const item of components) await item.refresh?.();
  }

  // === WEB SERVICE: GET /api/runner — what the sandbox's runner is doing. ===
  const runnerState = (automatic = false) => request('/api/runner', { automatic });
  const post = url => request(url, { method: 'POST' });

  function actionButtons(spec) {
    const host = element('div', 'algorithm-actions'), output = results('Action result');
    const pointer = element('p', 'algorithm-answer'), last = element('div');
    output.append(...(spec.variable ? [pointer] : []), last);
    // A yes/no question ([Fido->is-a.?->dog]) answers TRUE or FALSE; every link found shows its weight.
    const show = ({ action, isQuery, isYesNo, links, weights = [], error }) => {
      const heading = element('h3', '', action);
      const answer = element('p', 'algorithm-answer');
      const weighed = links?.map((link, index) => weights[index] === undefined ? link
        : `${link} (weight ${Number(weights[index].toFixed(2))})`).join(', ');
      answer.textContent = error ? error
        : isYesNo ? (links.length ? `TRUE: ${weighed}` : 'FALSE: the UKS has no such Relationship.')
        : isQuery ? (links.length ? `Answer: ${weighed}` : 'No answer: the UKS doesn’t know this.')
        : (links.length ? `Written: ${weighed}` : 'Nothing was written.');
      last.replaceChildren(heading, answer);
    };
    const refresh = async ({ automatic = false } = {}) => {
      if (spec.variable) pointer.textContent = await variableText(spec.variable, automatic);
    };
    for (const { caption, action } of spec.actions) {
      host.append(button(caption || action, () => perform(async () => {
        // === WEB SERVICE: POST /api/actions — carry out [a->TYPE.?->b] (ask) or [a->TYPE.!->b] (write); @ paths are followed. ===
        let result;
        try {
          result = await request('/api/actions', { method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ action }) });
        } catch (error) { if (error.status !== 400) throw error; result = { error: error.message }; }
        remembered.set(keyOf(spec), { action, ...result });
        show({ action, ...result });
        feedback('');
        await changed();
      })));
    }
    if (remembered.has(keyOf(spec))) show(remembered.get(keyOf(spec)));
    host.append(output);
    return { node: host, refresh };
  }

  // The value a variable points at, for example a1 → C (the first letter of cat).
  async function variableText(variable, automatic) {
    const parameters = new URLSearchParams({ labels: variable, include: 'linksTo' });
    // === WEB SERVICE: GET /api/thoughts?include=linksTo — read the variable's REF link. ===
    const { thoughts } = await request(`/api/thoughts?${parameters}`, { automatic });
    const ref = thoughts[0]?.linksTo?.find(link => link.relationshipType === 'REF');
    if (!ref) return `${variable} points at nothing yet.`;
    // A sequence element: name the value it holds.
    const element = await request(`/api/thoughts?${new URLSearchParams({ labels: ref.target, include: 'linksTo' })}`, { automatic });
    const value = element.thoughts[0]?.linksTo?.find(link => link.relationshipType === 'VLU')?.target;
    return `${variable} → REF → ${ref.target}${value ? `, which holds ${value}` : ''}`;
  }

  // Where each variable points, short: p1 → C (a letter), a1 → Fido.
  async function pointerText(variable, automatic) {
    const { thoughts } = await request(`/api/thoughts?${new URLSearchParams({ labels: variable, include: 'linksTo' })}`, { automatic });
    const ref = thoughts[0]?.linksTo?.find(link => link.relationshipType === 'REF');
    if (!ref) return `${variable} → nothing`;
    const element = await request(`/api/thoughts?${new URLSearchParams({ labels: ref.target, include: 'linksTo' })}`, { automatic });
    const value = element.thoughts[0]?.linksTo?.find(link => link.relationshipType === 'VLU')?.target;
    return `${variable} → ${value ? value.replace(/^c:/, '') : ref.target}`;
  }

  function instructionButtons(spec) {
    const host = element('div', 'algorithm-actions'), output = results('Instruction result');
    const status = element('p', 'algorithm-answer'), last = element('small');
    output.append(status, last);
    const refresh = async ({ automatic = false } = {}) => {
      if (spec.variable) status.textContent = await variableText(spec.variable, automatic);
      const previous = remembered.get(keyOf(spec));
      last.textContent = previous ? previous : '';
    };
    for (const { caption, instruction } of spec.instructions) {
      host.append(button(caption || instruction, () => perform(async () => {
        // === WEB SERVICE: POST /api/runner/execute — the runner executes this one instruction. ===
        const state = await post(`/api/runner/execute?${new URLSearchParams({ instruction })}`);
        remembered.set(keyOf(spec), `Executed ${state.lastWave[0] ?? instruction}` +
          (state.lastLinkWritten ? `, which wrote ${state.lastLinkWritten}.` : '; nothing was written.'));
        feedback('');
        await changed();
      })));
    }
    host.append(output);
    return { node: host, refresh };
  }

  function contextCases(spec) {
    const output = results('Context block');
    const refresh = async ({ automatic = false } = {}) => {
      // === WEB SERVICE: GET /api/runner/context — how each case of the block scores now. ===
      const { block, chosen, cases } = await request(`/api/runner/context?${new URLSearchParams({ block: spec.block })}`, { automatic });
      const heading = element('h3', '', `Context block ${block}`);
      const sections = cases.map(item => {
        const section = element('section', item.label === chosen ? 'chosen-case' : '');
        const title = element('div', 'case-title');
        title.append(element('strong', '', item.label), element('span', '', `score ${item.score}`));
        const tests = element('ul');
        for (const test of item.tests) {
          const row = element('li');
          row.append(element('span', '', test.test), element('small', '', `weight ${test.weight}`));
          tests.append(row);
        }
        const response = element('small', '', item.label === chosen ? `Chosen: runs ${item.response}` : `would run ${item.response}`);
        section.append(title, tests, response);
        return section;
      });
      const summary = element('p', 'algorithm-answer', chosen ? `The block would choose ${chosen}.` : 'No case scores above 0: nothing would run.');
      output.replaceChildren(heading, summary, ...sections);
    };
    return { node: output, refresh };
  }

  // THE PROGRAM AS BLOCKS (Chapter 10): instruction blocks (their instructions, then the block they
  // hand on to) and context blocks (cases, their tests and what each runs). During a run, what the
  // last wave executed is highlighted, and a context block shows its chosen case only in the wave
  // that evaluates it. Instruction labels are not shown: the instruction is.
  //   spec.variables: ['p1', 'p2', 'a2'] shown side by side (or spec.variable: 'a1')
  //   spec.window: { title, width } shows the blocks in a window; the panel gets "Show the program"
  //   spec.place: 'graph', title: the blocks cover the graph's panel, which takes the title
  //   spec.source: { file, from, to, title } adds "Show the source" (the program's text, a window)
  let blocksWindow = null;
  function programBlocks(spec) {
    const variables = spec.variables || (spec.variable ? [spec.variable] : []);
    const pointers = element('div', 'program-pointers');
    const list = element('div', 'program-block-list');
    const body = element('div', 'program-blocks');
    body.append(...(variables.length ? [pointers] : []), list);
    if (spec.source) {
      const source = element('button', 'choice program-source-button', 'Show the source'); source.type = 'button';
      source.onclick = () => openSource(spec.source);
      list.before(source);  // under the pointers, which stay at the top of a window
    }
    let host = body;
    if (spec.place === 'graph') {
      const workspace = document.querySelector('.workspace');
      let cover = workspace?.querySelector('.program-cover');
      if (workspace && !cover) {
        cover = element('div', 'program-cover program-blocks-window');
        workspace.append(cover);
      }
      if (cover) {
        cover.replaceChildren(body);
        panelTitle('graph', spec.title || spec.task);
        host = element('div'); host.hidden = true;
      }
    } else if (spec.window) {
      const id = `program-blocks-${spec.task}`;
      if (blocksWindow?.id !== id) {
        blocksWindow?.win.close();
        blocksWindow = { id, win: createWindow({ id, title: spec.window.title || spec.task, content: element('div', 'program-blocks-window'),
          width: spec.window.width || 520, place: spec.window.place || { panel: 'graph', corner: 'top-left', x: 16, y: 16 } }) };
      }
      blocksWindow.win.content.replaceChildren(body);
      host = element('div', 'program-source');
      const open = element('button', 'choice', 'Show the program'); open.type = 'button';
      open.onclick = () => blocksWindow.win.open();
      host.append(open);
    }
    let lastKey = '';
    const instructionBlock = (block, current) => {
      const card = element('section', 'program-block instruction-block' + (current.has(block.id) ? ' is-current' : ''));
      const head = element('div', 'block-head');
      head.append(element('span', 'block-kind', 'Instruction block'), element('strong', '', block.label));
      card.append(head);
      if (!block.steps.length) card.append(element('p', 'block-step block-end', 'No instructions: the program ends here.'));
      // One row at a time, the latest in the block that the wave reached: an instruction executing
      // in the same wave as the step after it fires highlights only that later step.
      const latest = block.steps.findLastIndex(step => current.has(step.id) || (step.kind === 'instruction' && current.has(step.valueId)));
      block.steps.forEach((step, index) => {
        const row = element('p', 'block-step' + (index === latest ? ' is-current' : ''));
        if (step.kind === 'instruction') row.append(element('code', '', step.text));
        else row.append(element('span', 'block-arrow', 'then →'), element('strong', '', step.text));
        card.append(row);
      });
      return card;
    };
    const contextBlock = (block, current) => {
      const evaluating = current.has(block.id);
      const card = element('section', 'program-block context-block' + (evaluating ? ' is-current' : ''));
      const head = element('div', 'block-head');
      head.append(element('span', 'block-kind', 'Context block'), element('strong', '', block.label));
      card.append(head);
      for (const item of block.cases) {
        const chosen = evaluating && item.label === block.chosen;
        const box = element('div', 'block-case' + (chosen ? ' is-chosen' : ''));
        const title = element('div', 'case-title');
        title.append(element('strong', '', `case ${item.label}`), element('span', 'case-score', `score ${item.score}`));
        if (chosen) title.append(element('span', 'chosen-badge', '◀ chosen'));
        box.append(title);
        for (const test of item.tests) {
          const row = element('p', 'block-step');
          row.append(element('code', '', test.test), element('span', 'test-weight', `weight ${test.weight > 0 ? '+' : ''}${test.weight}`));
          box.append(row);
        }
        const runs = element('p', 'block-step');
        runs.append(element('span', 'block-arrow', 'runs →'), element('strong', '', item.response));
        box.append(runs);
        card.append(box);
      }
      if (evaluating && !block.chosen) card.append(element('p', 'block-step block-end', 'No case scores above 0: nothing runs.'));
      return card;
    };
    const refresh = async ({ automatic = false } = {}) => {
      if (variables.length) {
        const texts = await Promise.all(variables.map(variable => pointerText(variable, automatic)));
        pointers.replaceChildren(...texts.map(text => element('span', 'program-pointer', text)));
      }
      // === WEB SERVICE: GET /api/runner/program — the program's blocks, and how its cases score now. ===
      const [program, state] = await Promise.all([
        request(`/api/runner/program?${new URLSearchParams({ task: spec.task })}`, { automatic }), runnerState(automatic)]);
      const ids = state.isRunning ? state.lastWaveIds : [];
      const key = JSON.stringify([program, ids]);
      if (key === lastKey) return;
      lastKey = key;
      const current = new Set(ids);
      list.replaceChildren(...program.blocks.map(block => block.kind === 'context' ? contextBlock(block, current) : instructionBlock(block, current)));
      // A long program (in a window) scrolls to what the run just executed.
      if (spec.window || spec.place) list.querySelector('.is-chosen, .block-step.is-current, .program-block.is-current')?.scrollIntoView({ block: 'nearest' });
    };
    return { node: host, refresh };
  }

  function describeRun(state) {
    const parts = [state.isRunning ? (state.isOnTimer ? 'Running' : 'Paused') : 'Not running',
      `${state.executedCount} executed`];
    if (state.stoppedAtLimit) parts.push('stopped: the sandbox is full');
    return parts.join(' · ');
  }

  // prepare: run before Start over (Alphabetize writes its two words); answer: what a finished run says.
  function runnerControls(spec, { prepare, answer } = {}) {
    const host = element('div', 'algorithm-actions'), output = results('Run');
    const status = element('p', 'algorithm-answer'), instruction = element('small'), written = element('small');
    output.append(status, instruction, element('br'), written);
    const show = state => {
      status.textContent = (!state.isRunning && state.executedCount && answer?.(state)) || describeRun(state);
      instruction.textContent = state.lastWave.length ? `Last wave executed: ${state.lastWave.join('  |  ')}` : '';
      written.textContent = state.lastLinkWritten ? `Last written: ${state.lastLinkWritten}` : '';
      graph.setPlayback(state.isRunning ? state.lastExecutedStep : null);
    };
    const refresh = async ({ automatic = false } = {}) => show(await runnerState(automatic));
    const follow = () => {
      clearInterval(poller);
      poller = setInterval(async () => {
        try {
          const state = await runnerState(true);
          show(state);
          await refreshGraph();
          for (const item of components) if (item.spec.component !== 'runner-controls') await item.refresh?.({ automatic: true });
          if (!state.isOnTimer) { clearInterval(poller); poller = null; if (!state.isRunning) feedback('The program has finished.'); }
        } catch (error) { clearInterval(poller); poller = null; feedback(error.message, true); }
      }, Math.max(spec.intervalMs || 600, 300));
    };
    // === WEB SERVICE: POST /api/runner/start — listen to the task and fire its first step. ===
    const start = async () => { await prepare?.(); return post(`/api/runner/start?${new URLSearchParams({ task: spec.task })}`); };
    host.append(
      button('Start over', () => perform(async () => { show(await start()); feedback(`${spec.task} is ready: its first step has fired.`); await changed(); })),
      button('Single step', () => perform(async () => {
        let state = await runnerState();
        // A finished run waits for Start over.
        if (!state.isRunning) { feedback(state.executedCount ? 'The program has finished. Click Start over to run it again.' : 'Click Start over first.'); return; }
        // === WEB SERVICE: POST /api/runner/run-once — execute one wave. ===
        state = await post('/api/runner/run-once');
        show(state); feedback(state.isRunning ? '' : 'The program has finished.');
        await changed();
      })),
      button('Run in slow motion', () => perform(async () => {
        let state = await runnerState();
        if (!state.isRunning) await start();
        // === WEB SERVICE: POST /api/runner/run-on-timer — one wave per interval until the run ends. ===
        show(await post(`/api/runner/run-on-timer?${new URLSearchParams({ intervalMs: spec.intervalMs || 600 })}`));
        feedback(''); follow();
      })),
      // === WEB SERVICE: POST /api/runner/stop — end the run. ===
      button('Stop', () => perform(async () => { clearInterval(poller); poller = null; show(await post('/api/runner/stop')); await changed(); })),
      output);
    return { node: host, refresh };
  }

  // [a→GT→b]: a comes after b; [a→EQ→b]: the same word. A typed word is w:word in the UKS.
  function orderSentence(link) {
    const match = /^\[(.+)→(GT|EQ)→(.+)\]$/.exec(link || '');
    if (!match) return 'The program wrote no answer.';
    const [first, second] = [match[1], match[3]].map(word => word.replace(/^w:/, ''));
    return match[2] === 'EQ' ? `${first} and ${second} are the same word.` : `${second} comes before ${first}.`;
  }

  // A typed word: letters a-z only (the alphabet the program walks), at most 20.
  const MAX_WORD = 20;
  function checkedWord(text, which) {
    const word = (text || '').trim().toLowerCase();
    if (!word) throw new Error(`Type a ${which} word.`);
    if (!/^[a-z]+$/.test(word)) throw new Error(`"${text.trim()}" can't be compared: use only the letters a to z, with no spaces, digits or punctuation.`);
    if (word.length > MAX_WORD) throw new Error(`"${word}" is too long: use at most ${MAX_WORD} letters.`);
    return word;
  }
  // The Thought to compare: a word the lab spelled (cat), else w:word, spelled now if it is new.
  async function spelledWord(word) {
    for (const label of [word, `w:${word}`]) {
      // === WEB SERVICE: GET /api/thoughts?include=linksTo — is the word known, with a spelling? ===
      const { thoughts } = await request(`/api/thoughts?${new URLSearchParams({ labels: label, include: 'linksTo' })}`);
      if (thoughts[0]?.linksTo?.some(link => link.relationshipType === 'spelled')) return label;
    }
    // === WEB SERVICE: POST /api/text-import — spell the new word as a sequence of letters. ===
    await request('/api/text-import', { method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ content: `[w:${word}->spelled->^${[...word].join(' ')}]` }) });
    return `w:${word}`;
  }

  function wordOrder(spec) {
    const host = element('div', 'algorithm-actions word-order'), output = results('Alphabetize');
    // Combo boxes: type any word, or pick one of the lab's from the ▾ list (all of them; typing
    // filters it). A native datalist shows only matches for what is already typed, so with "car"
    // in the box it hid the others. What is typed survives the step's redraws.
    const saved = remembered.get(`${keyOf(spec)}:words`) || [spec.words[0], spec.words[1]];
    const choose = (name, index) => {
      const label = element('label', '', name);
      const combo = element('div', 'word-combo');
      const input = element('input');
      Object.assign(input, { type: 'text', value: saved[index], autocomplete: 'off', spellcheck: false, maxLength: 40 });
      const menuId = `${keyOf(spec)}-words-${index}`;
      const arrow = element('button', '', '▾'); arrow.type = 'button'; arrow.tabIndex = -1;
      arrow.setAttribute('aria-label', `Choose the ${name.toLowerCase()}`);
      const menu = element('div', 'root-choices'); menu.id = menuId; menu.hidden = true; menu.setAttribute('role', 'listbox');
      input.setAttribute('role', 'combobox'); input.setAttribute('aria-controls', menuId);
      input.setAttribute('aria-expanded', 'false'); input.setAttribute('aria-autocomplete', 'list');
      const remember = () => {
        const words = remembered.get(`${keyOf(spec)}:words`) || [...saved];
        words[index] = input.value;
        remembered.set(`${keyOf(spec)}:words`, words);
      };
      const close = () => { menu.hidden = true; input.setAttribute('aria-expanded', 'false'); };
      const open = (filter = '') => {
        const typed = filter.trim().toLowerCase();
        const matches = spec.words.filter(word => word.includes(typed));
        // Nothing left to choose once the box holds the only match.
        if (matches.length === 1 && matches[0] === typed) matches.length = 0;
        menu.replaceChildren(...matches.map(word => {
          const option = element('button', '', word); option.type = 'button'; option.tabIndex = -1;
          option.setAttribute('role', 'option');
          // mousedown, not click: the input's blur would close the menu first.
          option.onmousedown = event => { event.preventDefault(); input.value = word; remember(); input.removeAttribute('aria-invalid'); close(); };
          return option;
        }));
        menu.hidden = !matches.length;
        input.setAttribute('aria-expanded', String(!menu.hidden));
      };
      arrow.onmousedown = event => { event.preventDefault(); input.focus(); menu.hidden ? open() : close(); };
      input.oninput = () => { input.removeAttribute('aria-invalid'); remember(); open(input.value); };
      input.onblur = close;
      input.onkeydown = event => {
        if (event.key === 'Escape') close();
        else if (event.key === 'ArrowDown' && menu.hidden) { event.preventDefault(); open(); }
      };
      combo.append(input, arrow, menu);
      label.append(combo); return [label, input];
    };
    const [firstLabel, first] = choose('First word', 0);
    const [secondLabel, second] = choose('Second word', 1);
    const status = element('p', 'algorithm-answer'), detail = element('small');
    output.append(status, detail);
    output.hidden = true;  // until there is an answer
    const show = (state, words) => {
      output.hidden = false;
      if (state.isRunning) { status.textContent = `Comparing… ${state.executedCount} executed`; detail.textContent = state.lastWave.join('  |  '); return; }
      status.textContent = orderSentence(state.lastLinkWritten);
      detail.textContent = state.lastLinkWritten ? `${state.lastLinkWritten} after ${state.executedCount} instructions (${words.join(', ')})` : '';
    };
    const previous = remembered.get(keyOf(spec));
    if (previous) show(previous.state, previous.words);
    // Both words are checked before anything is written; a new word is spelled in the UKS first.
    const writeInputs = async () => {
      const words = [[first, 'first'], [second, 'second']].map(([input, which]) => {
        try { return checkedWord(input.value, which); }
        catch (error) { input.setAttribute('aria-invalid', 'true'); input.focus(); throw error; }
      });
      [first.value, second.value] = words;
      remembered.set(`${keyOf(spec)}:words`, words);
      for (const [variable, word] of [['param1', words[0]], ['param2', words[1]]]) {
        const label = await spelledWord(word);
        // === WEB SERVICE: POST /api/actions — the inputs are written with REF.! (REF is exclusive). ===
        await request('/api/actions', { method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ action: `[${variable}->REF.!->${label}]` }) });
      }
      return words;
    };
    // spec.stepwise: Start over (with these words), Single step and slow motion, to watch the program.
    const stepper = spec.stepwise && runnerControls({ ...spec, intervalMs: spec.stepIntervalMs || 500 },
      { prepare: writeInputs, answer: state => /→(GT|EQ)→/.test(state.lastLinkWritten || '') ? orderSentence(state.lastLinkWritten) : null });
    host.append(firstLabel, secondLabel, button('Which comes first?', () => perform(async () => {
      const words = await writeInputs();
      await post(`/api/runner/start?${new URLSearchParams({ task: spec.task })}`);
      let state = await post(`/api/runner/run-on-timer?${new URLSearchParams({ intervalMs: spec.intervalMs || 50 })}`);
      while (state.isRunning) {
        show(state, words);
        await new Promise(resolve => setTimeout(resolve, 250));
        state = await runnerState();
      }
      remembered.set(keyOf(spec), { state, words });
      show(state, words);
      feedback('');
      await changed();
    })), output);
    if (stepper) host.append(stepper.node);
    return { node: host, refresh: stepper?.refresh };
  }

  // The program's text opens in a window of its own (lab-window.js), beside the graph,
  // so the reader can keep it in view while running the program. The step is redrawn
  // often (every store change), so the window is made once and kept; a step without
  // the component closes it (showStep).
  let sourceWindow = null;
  function programSource(spec) {
    const host = element('div', 'program-source');
    const open = element('button', 'choice', 'Show the program'); open.type = 'button';
    open.onclick = () => openSource(spec);
    host.append(open);
    return { node: host };
  }
  async function openSource(spec) {
    const key = `${spec.file}#${spec.from || ''}#${spec.to || ''}`;
    if (sourceWindow?.key !== key) {
      sourceWindow?.close();
      const content = element('div', 'program-source-window');
      content.append(element('pre'));
      sourceWindow = Object.assign(createWindow({ id: 'program-source', title: spec.title || 'The program', content,
        width: 560, place: { panel: 'graph', corner: 'top-left', x: 16, y: 16 } }), { key });
    }
    const win = sourceWindow, pre = win.content.querySelector('pre');
    if (!pre.textContent) {
      const text = await (await fetch(spec.file, { cache: 'no-store' })).text();
      const lines = text.replace(/\r/g, '').split('\n');
      const start = spec.from ? Math.max(0, lines.findIndex(line => line.startsWith(spec.from))) : 0;
      const end = spec.to ? lines.findIndex((line, index) => index > start && line.startsWith(spec.to)) : -1;
      pre.textContent = lines.slice(start, end < 0 ? undefined : end).join('\n').trim();
    }
    win.open();
  }

  const factories = { 'action-buttons': actionButtons, 'instruction-buttons': instructionButtons,
    'context-cases': contextCases, 'runner-controls': runnerControls, 'word-order': wordOrder, 'program-source': programSource,
    'program-blocks': programBlocks };

  return {
    showStep() {
      components = []; clearInterval(poller); poller = null; graph.setPlayback(null);
      // The page builds the step's components right after this: close the program's window
      // only if the step no longer has it.
      queueMicrotask(() => {
        const specs = components.map(item => item.spec);
        if (!specs.some(spec => spec.component === 'program-source' || spec.component === 'program-blocks' && spec.source)) sourceWindow?.close();
        if (!specs.some(spec => spec.component === 'program-blocks' && spec.window)) blocksWindow?.win.close();
        if (!specs.some(spec => spec.component === 'program-blocks' && spec.place === 'graph')) {
          const cover = document.querySelector('.workspace .program-cover');
          if (cover) { cover.remove(); panelTitle('graph', null); }
        }
      });
    },
    createComponent(spec) {
      const made = factories[spec.component](spec);
      components.push({ spec, ...made });
      return made.node;
    },
    async activate() { await showGraph(); for (const item of components) await item.refresh?.(); return false; },
    async refresh(options = {}) { for (const item of components) await item.refresh?.(options); },
    setBusy() {}
  };
}
