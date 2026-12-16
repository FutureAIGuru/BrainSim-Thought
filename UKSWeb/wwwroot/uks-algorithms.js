import { createWindow } from './lab-window.js?v=20261212-windows';
// Lab 5 components: actions (TYPE.? asks, TYPE.! writes), single instructions, a context block's
// cases, a program run step by step or in slow motion, the alphabetizer, and a program's source.
// demo-components.js routes these names here; a page lists them in steps[].choices.
//
//   { component: 'action-buttons', actions: [{ caption, action: '[Fido->is-a.?->??]' }], variable: 'a1' }
//   { component: 'instruction-buttons', instructions: [{ caption, instruction: 'movePointer' }], variable: 'a1' }
//   { component: 'context-cases', block: 'FollowWord_Responses' }
//   { component: 'runner-controls', task: 'FollowWord', intervalMs: 600 }
//   { component: 'word-order', task: 'Alphabetize', words: ['cat', 'car', ...] }
//   { component: 'program-source', file: 'lab5-algorithms.txt', from: '# Alphabetize', to: '', title }  (a window)
// Any of them may carry the step's graph:
//   graph: { show: ['[Fido->is-a->dog]', '[a1->REF->??]', 'cat'] }  exactly these relationships
//     and Thoughts (uks-graph.js showOnly; ?? matches anything); clicks expand as elsewhere
//   graph: { thoughts: [...] }  those Thoughts, expanded with sequence values
// Actions and runs refresh the graph.
export const algorithmNames = new Set(['action-buttons', 'instruction-buttons', 'context-cases', 'runner-controls',
  'word-order', 'program-source']);

export function createAlgorithmPanel({ request, graph, perform, feedback }) {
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

  function describeRun(state) {
    const parts = [state.isRunning ? (state.isOnTimer ? 'Running' : 'Paused') : 'Not running',
      `${state.executedCount} executed`];
    if (state.stoppedAtLimit) parts.push('stopped: the sandbox is full');
    return parts.join(' · ');
  }

  function runnerControls(spec) {
    const host = element('div', 'algorithm-actions'), output = results('Run');
    const status = element('p', 'algorithm-answer'), instruction = element('small'), written = element('small');
    output.append(status, instruction, element('br'), written);
    const show = state => {
      status.textContent = describeRun(state);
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
          if (!state.isOnTimer) { clearInterval(poller); poller = null; if (!state.isRunning) feedback('The program has finished.'); }
        } catch (error) { clearInterval(poller); poller = null; feedback(error.message, true); }
      }, Math.max(spec.intervalMs || 600, 300));
    };
    // === WEB SERVICE: POST /api/runner/start — listen to the task and fire its first step. ===
    const start = () => post(`/api/runner/start?${new URLSearchParams({ task: spec.task })}`);
    host.append(
      button('Start over', () => perform(async () => { show(await start()); feedback(`${spec.task} is ready: its first step has fired.`); await changed(); })),
      button('Single step', () => perform(async () => {
        let state = await runnerState();
        if (!state.isRunning) state = await start();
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
      button('Stop', () => perform(async () => { clearInterval(poller); poller = null; show(await post('/api/runner/stop')); })),
      output);
    return { node: host, refresh };
  }

  // [a→GT→b]: a comes after b; [a→EQ→b]: the same word.
  function orderSentence(link) {
    const match = /^\[(.+)→(GT|EQ)→(.+)\]$/.exec(link || '');
    if (!match) return 'The program wrote no answer.';
    return match[2] === 'EQ' ? `${match[1]} and ${match[3]} are the same word.` : `${match[3]} comes before ${match[1]}.`;
  }

  function wordOrder(spec) {
    const host = element('div', 'algorithm-actions word-order'), output = results('Alphabetize');
    const choose = (name, value) => {
      const label = element('label', '', name);
      const select = element('select');
      for (const word of spec.words) { const option = element('option', '', word); option.value = word; select.append(option); }
      select.value = value; label.append(select); return [label, select];
    };
    const saved = remembered.get(`${keyOf(spec)}:words`) || [spec.words[0], spec.words[1]];
    const [firstLabel, first] = choose('First word', saved[0]);
    const [secondLabel, second] = choose('Second word', saved[1]);
    const status = element('p', 'algorithm-answer'), detail = element('small');
    output.append(status, detail);
    const show = (state, words) => {
      if (state.isRunning) { status.textContent = `Comparing… ${state.executedCount} executed`; detail.textContent = state.lastWave.join('  |  '); return; }
      status.textContent = orderSentence(state.lastLinkWritten);
      detail.textContent = state.lastLinkWritten ? `${state.lastLinkWritten} after ${state.executedCount} instructions (${words.join(', ')})` : '';
    };
    const previous = remembered.get(keyOf(spec));
    if (previous) show(previous.state, previous.words);
    host.append(firstLabel, secondLabel, button('Which comes first?', () => perform(async () => {
      const words = [first.value, second.value];
      remembered.set(`${keyOf(spec)}:words`, words);
      for (const [variable, word] of [['param1', words[0]], ['param2', words[1]]]) {
        // === WEB SERVICE: POST /api/actions — the inputs are written with REF.! (REF is exclusive). ===
        await request('/api/actions', { method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ action: `[${variable}->REF.!->${word}]` }) });
      }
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
    })), output);
    return { node: host };
  }

  // The program's text opens in a window of its own (lab-window.js), beside the graph,
  // so the reader can keep it in view while running the program. The step is redrawn
  // often (every store change), so the window is made once and kept; a step without
  // the component closes it (showStep).
  let sourceWindow = null;
  function programSource(spec) {
    const host = element('div', 'program-source');
    const key = `${spec.file}#${spec.from || ''}#${spec.to || ''}`;
    if (sourceWindow?.key !== key) {
      sourceWindow?.close();
      const content = element('div', 'program-source-window');
      content.append(element('pre'));
      sourceWindow = Object.assign(createWindow({ id: 'program-source', title: spec.title || 'The program', content,
        width: 560, place: { panel: 'graph', corner: 'top-left', x: 16, y: 16 } }), { key });
    }
    const win = sourceWindow, pre = win.content.querySelector('pre');
    const open = element('button', 'choice', 'Show the program'); open.type = 'button';
    open.onclick = async () => {
      if (!pre.textContent) {
        const text = await (await fetch(spec.file, { cache: 'no-store' })).text();
        const lines = text.replace(/\r/g, '').split('\n');
        const start = spec.from ? Math.max(0, lines.findIndex(line => line.startsWith(spec.from))) : 0;
        const end = spec.to ? lines.findIndex((line, index) => index > start && line.startsWith(spec.to)) : -1;
        pre.textContent = lines.slice(start, end < 0 ? undefined : end).join('\n').trim();
      }
      win.open();
    };
    host.append(open);
    return { node: host };
  }

  const factories = { 'action-buttons': actionButtons, 'instruction-buttons': instructionButtons,
    'context-cases': contextCases, 'runner-controls': runnerControls, 'word-order': wordOrder, 'program-source': programSource };

  return {
    showStep() {
      components = []; clearInterval(poller); poller = null; graph.setPlayback(null);
      // The page builds the step's components right after this: close the program's window
      // only if the step no longer has it.
      queueMicrotask(() => { if (!components.some(item => item.spec.component === 'program-source')) sourceWindow?.close(); });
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
