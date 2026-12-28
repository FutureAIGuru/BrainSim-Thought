import { sandbox, request as send } from './sandbox.js?v=20261105-resume';
import { createUKSGraph, selectRelationship } from './uks-graph.js?v=20261213-root';
import { dockLab } from './lab-dock.js?v=20261217-close';
import { createDemoComponents } from './demo-components.js?v=20261216-combo2';
import { createSizePanel } from './uks-size.js?v=20261228-size';
import { createUKSTree } from './uks-tree.js?v=20261214-tree2';
import { createWindow } from './lab-window.js?v=20261212-windows';

// Common guided-demo engine. A page supplies facts, steps, and its HTML layout.
// No chapter-specific content, graph rendering, or expansion state lives here.
// For step layout, start at STEP LAYOUT (showStep). For the component name
// dispatch, see createComponent in demo-components.js.
export async function startExperiment({
  facts,
  steps: labSteps,
  colors,
  query,
  sequence,
  initialFacts = [],
  layout,
  windows,
  seedIfMissing,
  seedGroups = [],
  seedText = [],
  tree: treeOptions = {},  // options for the UKS tree window (uks-tree.js): images, weightBars
  showSize = false  // a strip under the graph counting the whole UKS (uks-size.js); a step's prepare is a request it needs first
}) {
  // ?ex=4 (or Ex=4) opens the lab at that experiment, as if the ones before it were done.
  const startAt = Number.parseInt([...new URLSearchParams(location.search)].find(([name]) => name.toLowerCase() === 'ex')?.[1], 10);
  const $ = selector => document.querySelector(selector);
  // Panels first, so the graph is created in its final container.
  // The Thought Manager and help windows (lab-window.js) float above the
  // panels; the Panels menu lists them too, so they can be opened in any step.
  const dock = dockLab(layout);
  let size = null;  // the strip that counts the UKS, brought up to date after every request but the polls
  async function request(path, options = {}) {
    const data = await send(path, options);
    if (!options.automatic) size?.changed();
    return data;
  }
  // A step's component may show something else in a panel and name it (Lab 6: the program
  // where the graph was); a null title restores the panel's own.
  const panelTitles = { graph: 'Knowledge graph' };
  const panelTitle = (id, title) => dock?.getPanel(id)?.api.setTitle(title || panelTitles[id] || id);
  const created = new Map();
  const completed = new Set();
  const resolvedFacts = new Map();

  // Give every step access to the Thought Manager, including steps that reset
  // the choice list. Keep an explicitly placed editor where the author put it.
  const editor = { component: 'attribute-editor', label: 'Thought Manager…' };
  const steps = labSteps.map(step => {
    const choices = step.choices || [];
    return choices.some(choice => choice?.component === editor.component)
      ? step : { ...step, choices: [...choices, editor] };
  });

  // GRAPH ROOT PICKER
  const rootInput = $('#root');
  // An editable combo box: the arrow shows all roots, while typing filters them.
  // Native datalists only show matches for the current value (e.g. just Rover).
  const rootCombo = document.createElement('div');
  rootCombo.className = 'root-combo';
  const rootChooser = document.createElement('button');
  rootChooser.type = 'button';
  rootChooser.textContent = '▾';
  rootChooser.setAttribute('aria-label', 'Choose graph root');
  rootChooser.setAttribute('aria-haspopup', 'listbox');
  rootChooser.setAttribute('aria-expanded', 'false');
  const rootMenu = document.createElement('div');
  rootMenu.id = 'graph-root-choices';
  rootMenu.className = 'root-choices';
  rootMenu.hidden = true;
  rootMenu.setAttribute('role', 'listbox');
  rootMenu.setAttribute('aria-label', 'Graph roots');
  rootInput.before(rootCombo);
  rootCombo.append(rootInput, rootChooser, rootMenu);
  rootInput.removeAttribute('list');
  rootInput.setAttribute('role', 'combobox');
  rootInput.setAttribute('aria-controls', rootMenu.id);
  rootInput.setAttribute('aria-expanded', 'false');
  rootInput.setAttribute('aria-autocomplete', 'list');
  let rootLabels = [], rootIndex = -1;
  function closeRootMenu() {
    rootMenu.hidden = true;
    rootChooser.setAttribute('aria-expanded', 'false');
    rootInput.setAttribute('aria-expanded', 'false');
    rootInput.removeAttribute('aria-activedescendant');
    rootIndex = -1;
  }
  function showRootMenu(filter='') {
    const matches=rootLabels.filter(label=>label.toLowerCase().includes(filter.toLowerCase()));
    rootIndex=-1;rootInput.removeAttribute('aria-activedescendant');
    rootMenu.replaceChildren(...matches.map((label,index)=>{
      const option=document.createElement('button');option.type='button';option.textContent=label;
      option.id=`graph-root-choice-${index}`;option.setAttribute('role','option');option.setAttribute('aria-selected','false');option.tabIndex=-1;
      // A committed menu choice is enough to display the new root.
      option.onclick=()=>{setRootLabel(label);closeRootMenu();rootInput.focus();rootInput.form.requestSubmit();};
      return option;
    }));
    if(!matches.length){const empty=document.createElement('span');empty.textContent='No matching suggestions. You can still type a name.';rootMenu.append(empty);}
    rootMenu.hidden=false;rootChooser.setAttribute('aria-expanded','true');rootInput.setAttribute('aria-expanded','true');
  }
  rootChooser.onclick=()=>rootMenu.hidden?showRootMenu():closeRootMenu();
  rootInput.addEventListener('input',()=>showRootMenu(rootInput.value));
  rootInput.addEventListener('keydown',event=>{
    if(event.isComposing)return;
    if(event.key==='Escape'){closeRootMenu();return;}
    if(event.key==='Enter'&&!rootMenu.hidden){
      event.preventDefault();const option=rootMenu.querySelectorAll('button')[rootIndex];
      if(option)option.click();else {closeRootMenu();rootInput.form.requestSubmit();}
      return;
    }
    if(!['ArrowDown','ArrowUp'].includes(event.key))return;
    event.preventDefault();if(rootMenu.hidden)showRootMenu();
    const options=[...rootMenu.querySelectorAll('button')];if(!options.length)return;
    rootIndex=rootIndex<0 ? (event.key==='ArrowDown'?0:options.length-1) : (rootIndex+(event.key==='ArrowDown'?1:-1)+options.length)%options.length;
    options.forEach((option,index)=>option.setAttribute('aria-selected',String(index===rootIndex)));
    rootInput.setAttribute('aria-activedescendant',options[rootIndex].id);options[rootIndex].scrollIntoView({block:'nearest'});
  });
  document.addEventListener('pointerdown',event=>{if(!rootCombo.contains(event.target))closeRootMenu();});
  rootCombo.addEventListener('focusout',event=>{if(!rootCombo.contains(event.relatedTarget))closeRootMenu();});
  let step = 0, graph, queryPanel, busy = true, refreshTask = null;
  let uksTree = null, treeWindow = null;
  const refreshTree = (options = {}) => treeWindow?.isOpen() ? uksTree.refresh(options) : undefined;
  const parameters = new URLSearchParams(location.search);
  function setRootLabel(label) {
    if (rootInput.options && ![...rootInput.options].some(option => option.value === label)) {
      const option = document.createElement('option'); option.value = label; option.textContent = label; rootInput.append(option);
    }
    rootInput.value = label;
    lastRoot = label;
  }
  // A graph with no single root (a focused view, or several roots) leaves the Root field
  // empty; code that needs a root to start from uses the last one shown.
  let lastRoot = rootInput.value;
  const rootValue = () => rootInput.value.trim() || lastRoot;
  function showRoot(label) {
    if (label != null) { setRootLabel(label); sandbox.updateRoot(label); return; }
    rootInput.value = '';
    rootInput.placeholder = 'none';
  }
  if (parameters.get('root')) setRootLabel(parameters.get('root'));
  let stateReady=false, savedState=null, saveTimer;
  const stateKey=()=>`uks-demo-state:1:${sandbox.id}:${location.pathname}`;
  function saveState() {
    if(!stateReady || !sandbox.available || !graph)return;
    try {
      sessionStorage.setItem(stateKey(),JSON.stringify({version:1,step,completed:[...completed],
        urlRoot:new URL(location.href).searchParams.get('root'),facts:[...resolvedFacts],
        panel:queryPanel?.getState(),graph:graph.getState(),
        scrolls:Object.fromEntries(['.action-zone','.prompt-content','.invitation','#query-results'].map(selector=>[selector,$(selector)?.scrollTop||0]))}));
    } catch { /* Storage can be disabled or full; the demo still works. */ }
  }
  function scheduleSave() {clearTimeout(saveTimer);saveTimer=setTimeout(saveState,100);}


  function notation(index, input = false, path = new Set()) {
    if (path.has(index) || !facts[index]) throw new Error('A fact has a missing or circular sourceFact reference.');
    const next = new Set(path).add(index), fact = facts[index];
    const source = fact.sourceFact === undefined ? fact.source : notation(fact.sourceFact, input, next);
    return input ? `[${source}->${fact.relationshipType}->${fact.target}]`
      : `[${source} → ${fact.relationshipType} → ${targetText(fact)}]`;
  }
  function targetText(fact) {
    return fact.target.startsWith('"') ? JSON.parse(fact.target) : fact.target;
  }
  function feedback(text, error = false) {
    $('#feedback').textContent = text;
    $('#feedback').classList.toggle('error', error);
  }
  // Empty hover text means empty space; do not fall back to the last edited fact.
  function inspect(text = '') { $('#selection').textContent = text; }
  function controls() {
    const unavailable = busy || !graph || !sandbox.available;
    queryPanel?.setBusy(unavailable);
    rootChooser.disabled=unavailable;
    $('#reset-content').disabled = busy;
    document.querySelectorAll('#choices button, #load-root').forEach(button => {
      button.disabled = unavailable || button.dataset.unavailable === 'true';
    });
    $('#back').disabled = busy || step === 0;
    const lastStep = step === steps.length - 1;
    $('#next').textContent = lastStep ? 'More demos' : 'Next →';
    $('#next').disabled = busy || (!lastStep && (unavailable || !completed.has(step)));
    $('#next').title = lastStep ? 'Explore more demos' : completed.has(step) ? 'Next experiment' : 'Add, remove, or explore something first';
    document.querySelectorAll('.progress button').forEach((button, index) => {
      button.disabled = busy || index > 0 && !completed.has(index - 1);
    });
  }
  function actionIcon(remove) {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('viewBox', '0 0 24 24'); svg.setAttribute('class', 'action-icon'); svg.setAttribute('aria-hidden', 'true');
    const path = document.createElementNS(svg.namespaceURI, 'path');
    path.setAttribute('d', remove ? 'M5 12h14' : 'M12 5v14M5 12h14');
    path.setAttribute('fill', 'none'); path.setAttribute('stroke', 'currentColor');
    path.setAttribute('stroke-width', '1.7'); path.setAttribute('stroke-linecap', 'round');
    svg.append(path); return svg;
  }
  // STEP LAYOUT: interpret one entry from the Lab page's steps array.
  // The Lab HTML supplies the page regions. This function fills the prompt,
  // the ordered action list (#choices), and the progress buttons.
  function showStep() {
    const actionZone = $('.action-zone') || $('#choices');
    const current = steps[step];
    const scrollTop = actionZone.scrollTop;

    // 1. Select the panel mode and fill the step's visible text.
    queryPanel?.showStep(current.query || current.sequence);
    $('#step-number').textContent = `Experiment ${step + 1} of ${steps.length}`;
    // These fields are trusted author-written HTML from the experiment page.
    // UKS labels, user input, feedback and results continue to use textContent.
    $('#prompt-title').innerHTML = current.title || '';
    $('#prompt-copy').innerHTML = current.copy || '';
    $('#try-this').innerHTML = current.try || '';

    // 2. Assemble choices in order, replaying earlier steps through this one.
    // A number refers to facts[index]. A component object names a shared UI
    // control. An explicit id lets a later choice replace that control in place.
    const choiceKey = entry => typeof entry === 'number'
      ? `fact:${entry}`
      : entry.id || `component:${entry.component}`;
    const offeredChoices = new Map();
    for (const item of steps.slice(0, step + 1)) {
      // Start a fresh list when requested. The stored UKS facts stay intact.
      if (item.inheritChoices === false) offeredChoices.clear();
      for (const entry of item.choices || []) {
        offeredChoices.set(choiceKey(entry), entry);
      }
      // removeChoices accepts a fact index, component name, or component id.
      for (const entry of item.removeChoices || []) {
        const key = typeof entry === 'number' ? `fact:${entry}` : entry;
        offeredChoices.delete(key);
        offeredChoices.delete(`component:${key}`);
      }
    }

    // 3. Mount each choice in the action pane. This is the dispatch: objects
    // go to demo-components.js, while numbers create preset Relationship buttons.
    const choices = [...offeredChoices.values()];
    $('#choices').replaceChildren(...choices.map(entry => {
      if (typeof entry !== 'number') {
        if (queryPanel?.createComponent) return queryPanel.createComponent(entry);
        const pending = document.createElement('div');
        pending.textContent = 'Loading…';
        return pending;
      }

      const index = entry;
      const fact = facts[index];
      const added = created.has(index);
      const button = document.createElement('button');
      button.className = 'choice' + (added ? ' added' : '');
      const verb = fact.assertOnly ? 'Assert' : added ? 'Delete' : 'Add';
      button.setAttribute('aria-label', `${verb}: ${fact.caption}`);
      button.title = `${verb} this Relationship`;
      const label = document.createElement('span');
      label.textContent = fact.caption;
      button.append(label, actionIcon(added && !fact.assertOnly));

      // Stored facts toggle between Add and Delete. An assertOnly preset sends
      // the assertion again each time, so the UKS can resolve competing facts.
      button.onclick = () => run(async () => {
        const removing = !fact.assertOnly && created.has(index);
        try {
          if (removing) {
            // === WEB SERVICE: DELETE /api/thoughts — remove this preset Relationship by its label. ===
            try {
              await request('/api/thoughts?' + new URLSearchParams({label: created.get(index)}), { method: 'DELETE' });
            } catch (error) {
              if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error;
            }
          } else {
            await addFact(index, { reassert: fact.assertOnly });
          }
        } finally {
          await synchronize({ show: !removing && !query && !sequence, fit: true });
          showStep();
        }
        // Fact edits refresh the current query; they never change its selected Thought.
        await queryPanel?.refresh();
        // The root may have been created by this first fact (e.g. fresh Rover).
        // Show it without changing the independent Attributes of selection.
        if (query && (!graph.getState().roots.length || !graph.getState().customRoot)) {
          try { await graph.loadThoughts([rootValue()],{expand:true}); }
          catch (error) { if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error; }
        }
        inspect();
        feedback(`${fact.assertOnly ? 'Asserted' : removing ? 'Removed' : 'Added'}: ${fact.caption}.`);
      });
      return button;
    }));

    // 4. Restore the pane's scroll position and update step navigation.
    actionZone.scrollTop = scrollTop;
    $('.progress').replaceChildren(...steps.map((_, index) => {
      const button = document.createElement('button');
      button.className = index <= step ? 'active' : '';
      button.setAttribute('aria-label', `Experiment ${index + 1}`);
      if (index === step) button.setAttribute('aria-current', 'step');
      button.onclick = () => moveStep(index);
      return button;
    }));
    controls();
  }

  // STEP NAVIGATION AND ACTIONS
  function moveStep(index) {
    if (busy || index < 0 || index >= steps.length || index > 0 && !completed.has(index - 1)) return;
    return run(async () => {
      const fresh = index !== step && steps[index].freshUKS;
      // clearGraph: entering the step empties the graph view (the UKS is unchanged).
      const clear = index !== step && steps[index].clearGraph;
      if (fresh) await sandbox.startFresh(fresh.root, fresh.demo);
      step = index;
      if (fresh) {
        created.clear();
        resolvedFacts.clear();
        for (const finished of completed) if (finished >= index) completed.delete(finished);
        queryPanel = createDemoComponents({request,graph,perform:run,feedback,onSubject,onStoreChange,windows,query,sequence,facts,steps,panelTitle});
      }
      ($('.action-zone') || $('#choices')).scrollTop = 0;
      showStep();
      feedback('');
      if (fresh) {
        for (const index of fresh.facts) await addFact(index);
        await graph.loadRoot(fresh.root);
        await synchronize({ fit: true });
        showStep();
      }
      if (clear && !fresh) await graph.loadThoughts([]);
      await queryPanel?.activate();
      size?.changed();
      return false;
    });
  }
  const onSubject = () => { inspect(); feedback(''); showStep(); };
  // Thought Manager changed the UKS: preset buttons show it at once
  // (Add becomes Delete), not at the next automatic refresh.
  const onStoreChange = async () => { await synchronize(); showStep(); };
  async function run(action) {
    if (refreshTask) await refreshTask;
    if (busy || !graph) return false;
    const actionStep = step;
    busy = true; controls();
    try { if (await action() !== false) completed.add(actionStep); }
    catch (error) { feedback(error.message, true); }
    finally { busy = false; controls(); saveState(); refreshTree(); }
  }

  // PRESET FACTS: match the Lab's declarations to actual stored Relationships.
  function findFact(index, data) {
    const fact = facts[index];
    const actual = resolvedFacts.get(index);
    const exact = actual?.id && data.links.find(link => !link.structural && link.id === actual.id);
    if (exact) return exact;
    const target = data.nodes.find(node => node.id === actual?.targetId || node.label === (actual?.target || targetText(fact)))?.id;
    return data.links.find(link => !link.structural && link.source === data.root && link.type === (actual?.relationshipType || fact.relationshipType) && link.target === target);
  }
  async function addFact(index, { path = new Set(), reassert = false } = {}) {
    if (!reassert && created.has(index)) return;
    if (path.has(index)) throw new Error('A fact has circular prerequisites.');
    const next = new Set(path).add(index), fact = facts[index];
    const prerequisites = [...(fact.requires || []), ...(fact.sourceFact === undefined ? [] : [fact.sourceFact])];
    for (const prerequisite of new Set(prerequisites)) await addFact(prerequisite, { path: next });
    const source = fact.sourceFact === undefined ? fact.source : notation(fact.sourceFact, true);
    // === WEB SERVICE: POST /api/statements — parse and store a preset fact; return the actual Relationship and endpoint handles. ===
    const actual = await request('/api/statements', { method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ source, relationshipType: fact.relationshipType, target: fact.target }) });
    resolvedFacts.set(index, {...actual, definition:JSON.stringify([fact.source,fact.sourceFact,fact.relationshipType,fact.target])});
    const data = await graph.readThought(actual.sourceId, { expand: true });
    const link = findFact(index, data);
    if (!link) throw new Error(`The relationship ${notation(index)} was stored, but its connection could not be displayed.`);
    created.set(index, link.id);
  }
  // Check actual UKS membership, so reloads and edits from another tab update
  // choice buttons. The graph component handles its own exploration/refresh.
  async function synchronize({ automatic = false, show = false, fit = false } = {}) {
    const cache = new Map(), found = new Map(), checked = new Set(), path = new Set();
    async function resolve(index) {
      if (checked.has(index)) return;
      if (path.has(index)) throw new Error('A fact has a circular sourceFact reference.');
      path.add(index);
      const fact = facts[index];
      if (fact.sourceFact !== undefined) await resolve(fact.sourceFact);
      if (fact.sourceFact === undefined || found.has(fact.sourceFact)) {
        const label = fact.sourceFact === undefined ? resolvedFacts.get(index)?.sourceId || fact.source : found.get(fact.sourceFact).link.id;
        const query = { label, expand: true };
        const key = JSON.stringify(query);
        if (!cache.has(key)) {
          try { cache.set(key, await graph.readThought(label, { expand: true }, automatic)); }
          catch (error) { if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error; cache.set(key, null); }
        }
        const data = cache.get(key), link = data && findFact(index, data);
        if (link) found.set(index, { data, link });
      }
      path.delete(index); checked.add(index);
    }
    for (let index = 0; index < facts.length; index++) await resolve(index);
    created.clear(); for (const [index, { link }] of found) created.set(index, link.id);
    await graph.refresh({ automatic });
    // A step with a fresh UKS keeps the graph focused on its visible presets,
    // plus any setup facts it names in graphFacts (e.g. to connect them).
    const current = steps[step];
    const seeds = [...found].filter(([index]) => !current.freshUKS || current.choices.includes(index) || current.graphFacts?.includes(index))
      .map(([, { data, link }]) => selectRelationship(data, link));
    // Keep the focused event sequence when a location preset records a move.
    const { expandRoots, showSequenceValues } = graph.getState();
    const showingEvents = expandRoots && showSequenceValues &&
      current.choices.some(choice => choice?.component === 'event-history');
    graph.setPresets(seeds, new Map([...created].map(([index, id]) => [id, notation(index)])), { show: show && !showingEvents, fit });
  }
  function updateGraphControls({ nodes, nodeCount }) {
    $('#counts').textContent = `${nodeCount} visible`;
    const labels = new Set([rootValue(), 'Thought', ...(query?.subjects || []), ...(query?.exceptionSubjects || []), ...facts.flatMap(fact => fact.sourceFact === undefined ? [fact.source, targetText(fact)] : [targetText(fact)]), ...nodes.filter(node => !node.isRelationship).map(node => node.label)]);
    rootLabels=[...labels].filter(Boolean).sort((a,b)=>a.localeCompare(b));
    $('#root-options').replaceChildren(...rootLabels.map(label => { const option = document.createElement('option'); option.value = label; return option; }));
  }

  // PAGE CONTROLS: navigation, graph toolbar, and Reset Content.
  updateGraphControls({nodes:[],nodeCount:0});
  $('#quit').onclick = () => { window.top.location.href = 'https://futureaisociety.org/demos'; };
  $('#back').onclick = () => moveStep(step - 1);
  $('#next').onclick = () => {
    if (step === steps.length - 1) window.top.location.href = 'https://futureaisociety.org/demos';
    else moveStep(step + 1);
  };
  $('#fit').onclick = () => graph?.fit();
  $('#reset-content').onclick = async () => {
    if (refreshTask) await refreshTask;
    if (busy) return;
    busy = true; controls();
    try {
      const creation = new URL('/api/sandboxes', location.origin);
      const demo = sandbox.demo || parameters.get('demo') || document.body.dataset.demo;
      if (demo) creation.searchParams.set('demo', demo);
      // === WEB SERVICE: POST /api/sandboxes — Reset Content creates a fresh UKS, optionally initialized from the selected XML demo. ===
      const response = await fetch(creation, {method:'POST',cache:'no-store'});
      const data = await response.json();
      if (!response.ok) throw new Error(data.error || data.detail || 'Could not reset the demo.');
      const url = new URL(location.pathname, location.origin);
      if (demo) url.searchParams.set('demo', demo);
      url.searchParams.set('session', data.id);
      url.searchParams.set('root', rootInput.defaultValue || rootInput.options?.[0]?.value || 'Thought');
      location.assign(url);
    } catch (error) { feedback(error.message, true); }
    finally { busy = false; controls(); }
  };
  $('#root-form').onsubmit = event => { event.preventDefault(); run(async () => {
    closeRootMenu();
    await graph.loadRoot(rootInput.value);
    feedback(`Showing root: ${rootInput.value.trim()}.`);
  }); };
  // STARTUP: restore the saved step, create the graph, seed missing facts,
  // then mount the shared panels once their service and graph are available.
  controls();
  try {
    if (!await sandbox.ready) throw sandbox.error;
    try {
      const stored=JSON.parse(sessionStorage.getItem(stateKey())||'null');
      if(stored?.version===1 && Number.isInteger(stored.step) && stored.step>=0 && stored.step<steps.length &&
          stored.urlRoot===new URL(location.href).searchParams.get('root')) {
        savedState=stored;step=stored.step;
        for (const entry of Array.isArray(stored.facts) ? stored.facts : []) {
          if (!Array.isArray(entry) || !facts[entry[0]] || !entry[1]) continue;
          const fact = facts[entry[0]];
          if (entry[1].definition === JSON.stringify([fact.source,fact.sourceFact,fact.relationshipType,fact.target])) resolvedFacts.set(entry[0],entry[1]);
        }
        for(const index of Array.isArray(stored.completed)?stored.completed:[])if(Number.isInteger(index)&&index>=0&&index<steps.length)completed.add(index);
      }
    } catch { /* Ignore unavailable storage and outdated/invalid state. */ }
    showStep();
    graph = await createUKSGraph($('#graph'), {
      request, root: rootValue(), colors, alwaysShowSequenceValues:!!sequence, help: {button: $('#help'), place: windows?.graphHelp}, perform: run, onInspect: inspect,
      onRoot: showRoot,
      onChange: updateGraphControls, onError: error => feedback(error.message, true),
      onDrag: () => { completed.add(step); controls(); scheduleSave(); }
    });
    // THE UKS TREE (uks-tree.js): the UKS as an outline, like the desktop UKS dialog, in a
    // window the Panels menu opens. It rereads what is open after each change and on the poll.
    const treeContent = document.createElement('div');
    treeContent.className = 'tree-window';
    uksTree = createUKSTree(treeContent, { ...treeOptions, request, root: 'Thought', storageKey: `${sandbox.id}:${location.pathname}`,
      onError: error => feedback(error.message, true) });
    treeWindow = createWindow({ id: 'uks-tree', title: 'UKS tree', content: treeContent, width: 460,
      place: { panel: 'graph', corner: 'top-right', x: 16, y: 16 }, onOpen: () => uksTree.refresh() });
    // Keep seeded knowledge out of the initial query/sequence view. In particular,
    // an uncreated root such as Rover must not fall back to showing every preset.
    if (query || sequence) await graph.loadThoughts([]);
    let seed = false;
    if (seedIfMissing) {
      try { await graph.readThought(seedIfMissing); }
      catch (error) { if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error; seed = true; }
    }
    if (seed) for (const index of initialFacts) await addFact(index);
    for (const group of seedGroups) {
      try { await graph.readThought(group.thought); }
      catch (error) {
        if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error;
        for (const index of group.facts) await addFact(index);
      }
    }
    // seedText: [{ thought, file }] imports a UKS text file from wwwroot when its Thought is missing.
    for (const seed of seedText) {
      try { await graph.readThought(seed.thought); }
      catch (error) {
        if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error;
        const response = await fetch(seed.file, { cache: 'no-store' });
        if (!response.ok) throw new Error(`Could not load ${seed.file}.`);
        // === WEB SERVICE: POST /api/text-import — merge the lab's knowledge file into the sandbox. ===
        await request('/api/text-import', { method: 'POST', headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ content: await response.text() }) });
      }
    }
    queryPanel = createDemoComponents({request,graph,perform:run,feedback,onSubject,onStoreChange,windows,query,sequence,facts,steps,panelTitle});
    await synchronize({ fit: true });
    // Query demos show their graph root immediately; attribute results still wait
    // for a selection. Sequence demos wait until the user chooses a sequence.
    try {
      const fresh = steps[step].freshUKS;
      if (sequence) await graph.loadThoughts([]);
      else await graph.loadRoot(rootValue(), { showPresets: !query && !fresh });
    }
    catch (error) { if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error; }
    showStep(); feedback('');
    if(savedState) {
      if(savedState.panel && queryPanel) {await queryPanel.restoreState(savedState.panel);showStep();}
      // Older query pages saved an explicitly empty graph at startup. Do not
      // restore that blank state over the root we have just loaded.
      if(savedState.graph && (!query || savedState.graph.roots?.length)) await graph.restoreState(savedState.graph);
      inspect();
      for(const [selector,top] of Object.entries(savedState.scrolls||{}))if($(selector)&&Number.isFinite(top))$(selector).scrollTop=top;
    }
  } catch (error) { feedback(error.message, true); }
  finally { busy = false; controls(); }
  if (queryPanel) await run(() => queryPanel.activate());
  // ?ex=4 (read at the start: sandbox.js rewrites the address once the root is known).
  const target = startAt - 1;
  if (Number.isInteger(target) && target > 0 && target < steps.length && target !== step) {
    for (let index = 0; index < target; index++) completed.add(index);
    await moveStep(target);
  }
  if (showSize) { size = createSizePanel({ request: send, sandbox, prepare: () => steps[step].prepare }); size.changed(); }
  stateReady=sandbox.available && !!graph;
  saveState();
  document.addEventListener('input',scheduleSave);
  document.addEventListener('change',scheduleSave);
  document.addEventListener('scroll',event=>{
    if(event.target?.matches?.('.action-zone,.prompt-content,.invitation,#query-results'))scheduleSave();
  },{capture:true,passive:true});
  window.addEventListener('pagehide',saveState);
  // Native select menus close when their controls are disabled/recreated.
  // Poll quietly and defer updates while the user is choosing or editing.
  // Floating windows (Thought Manager, help) are not modal and don't pause it.
  const interacting = () => document.activeElement?.matches('select,input,textarea');
  let needsStepRender = false;
  const timer = setInterval(async () => {
    if (busy || !graph || !sandbox.available || document.hidden || interacting()) return;
    busy = true;
    refreshTask = (async () => {
      const membership = JSON.stringify([...created]);
      await synchronize({ automatic: true });
      if (!interacting()) await queryPanel?.refresh({automatic:true});
      await refreshTree({ automatic: true });
      needsStepRender ||= membership !== JSON.stringify([...created]);
      if (needsStepRender && !interacting()) { showStep(); needsStepRender = false; }
    })();
    try { await refreshTask; }
    catch (error) { feedback(error.message, true); }
    finally { refreshTask = null; busy = false; if (!interacting()) controls(); }
  }, 4000);
  return { graph, stopRefreshing: () => clearInterval(timer) };
}
