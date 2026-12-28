// The UKS tree: an expandable outline of the UKS, like the desktop UKS dialog (ModuleUKSDlg).
//
//   const tree = createUKSTree(container, { request, root: 'Thought', storageKey: 'lab5' });
//   tree.refresh({ automatic: true });   // reread what is shown, keeping what is open
//   tree.setRoot('Fido');
//
// Under a Thought it lists its links, then (with Reverse) the links that point at it, then
// its is-a children; under a link to a sequence, the sequence's values. A level is read
// from the server only when it is opened (GET /api/tree), as the dialog builds its tree.
//
// Options:
//   root        the first root (default 'Thought')
//   linkTypes   ['hasWords', 'means']: show only these link types, one facet of the UKS;
//               several trees with different facets can show the same Thoughts side by side.
//               The toolbar's "Only" field changes it (blank: every type).
//   children    false: leave out is-a children
//   controls    false: no toolbar (a facet a page sets up itself)
//   expand      how many levels are open at first (default 1: the root's). Opening and closing works as usual
//   weightBars  true: draw a bar for each weight that is being learned or isn't 1 (the toolbar has a checkbox)
//   images      a function from a picture's label (hasImage) to its URL: rows show it as a thumbnail,
//               a link its target's
//   details     start with Details on (is-a links and counts)
//   storageKey  remember the root, what is open and the checkboxes in sessionStorage
//               (for this tab only) under this key
//   onSelect(row)  a row was selected: { id, kind, text, weight }
//
// Mouse: click a row to select it and open or close it; the selected row's "root" button makes
// it the root (← goes back). Keyboard: ↑ ↓ move, → opens, ← closes (or goes to the parent), Enter opens or
// closes, Shift+Enter makes the row the root, Home and End.

const css = new URL('./uks-tree.css?v=20261227-bars', import.meta.url).href;
const SEPARATOR = '\u001f';  // between the IDs of a path; labels don't contain it

export function createUKSTree(container, {
  request, root = 'Thought', linkTypes = null, children = true, controls = true, storageKey = null,
  expand = 1, weightBars = false, details = false, images = null,
  onSelect = () => {}, onError = error => console.error(error)
} = {}) {
  if (!document.querySelector(`link[href="${css}"]`))
    document.head.append(Object.assign(document.createElement('link'), { rel: 'stylesheet', href: css }));

  // STATE: the root, the paths open under it, the checkboxes; kept per tab.
  const key = storageKey && `uks-tree:1:${storageKey}`;
  const saved = (() => { try { return key && JSON.parse(sessionStorage.getItem(key) || 'null'); } catch { return null; } })();
  const state = {
    root: saved?.root || root,
    expanded: new Set(Array.isArray(saved?.expanded) ? saved.expanded : []),
    // Rows closed by hand among those that are open at first.
    collapsed: new Set(Array.isArray(saved?.collapsed) ? saved.collapsed : []),
    options: { details, reverse: false, conditionals: false, weightBars, ...(saved?.options || {}) },
    back: Array.isArray(saved?.back) ? saved.back : [],
    linkTypes: Array.isArray(saved?.linkTypes) ? saved.linkTypes : linkTypes
  };
  let selected = null, signature = '', generation = 0;
  const save = () => {
    if (!key) return;
    try { sessionStorage.setItem(key, JSON.stringify({ root: state.root, expanded: [...state.expanded], collapsed: [...state.collapsed], options: state.options, back: state.back.slice(-20), linkTypes: state.linkTypes })); }
    catch { /* storage unavailable: the tree still works */ }
  };

  // DOM
  const element = document.createElement('div');
  element.className = 'uks-tree';
  const toolbar = document.createElement('form');
  toolbar.className = 'tree-toolbar';
  toolbar.hidden = !controls;
  toolbar.innerHTML = `
    <div class="tree-root-line">
      <button type="button" class="tree-back" title="Previous root" aria-label="Previous root">←</button>
      <label>Root <input class="tree-root-input" autocomplete="off" spellcheck="false"></label>
      <button type="submit">Show</button>
      <button type="button" class="tree-refresh" title="Reread the tree" aria-label="Refresh">⟳</button>
    </div>
    <div class="tree-options">
      <label><input type="checkbox" name="details"> Details</label>
      <label><input type="checkbox" name="reverse"> Reverse links</label>
      <label><input type="checkbox" name="conditionals"> Conditionals</label>
      <label><input type="checkbox" name="weightBars"> Weight bars</label>
      <label class="tree-types" title="Show only links of these types, separated by commas; blank for every type">Only
        <input name="linkTypes" placeholder="every link type" autocomplete="off" spellcheck="false"></label>
    </div>`;
  const rootInput = toolbar.querySelector('.tree-root-input'), backButton = toolbar.querySelector('.tree-back');
  const list = document.createElement('ul');
  list.className = 'tree-list'; list.setAttribute('role', 'tree');
  list.setAttribute('aria-label', 'UKS tree');
  const status = document.createElement('p');
  status.className = 'tree-status'; status.setAttribute('role', 'status');
  element.append(toolbar, list, status);
  container.append(element);

  const typesInput = toolbar.querySelector('input[name=linkTypes]');
  typesInput.value = state.linkTypes?.join(', ') || '';
  typesInput.onchange = () => {
    const types = typesInput.value.split(',').map(type => type.trim()).filter(Boolean);
    state.linkTypes = types.length ? types : null; save(); refresh();
  };
  typesInput.onkeydown = event => { if (event.key === 'Enter') { event.preventDefault(); typesInput.onchange(); } };
  for (const box of toolbar.querySelectorAll('input[type=checkbox]')) {
    box.checked = !!state.options[box.name];
    box.onchange = () => { state.options[box.name] = box.checked; save(); refresh(); };
  }
  toolbar.onsubmit = event => { event.preventDefault(); setRoot(rootInput.value); };
  backButton.onclick = () => { if (state.back.length) setRoot(state.back.pop(), { remember: false }); };
  toolbar.querySelector('.tree-refresh').onclick = () => refresh();

  // READING: one level per Thought; a refresh reads each ID once.
  // depth: read the levels below it too, in the same request.
  function readLevel(id, automatic, cache, depth = 1) {
    if (!cache.has(id)) {
      const parameters = new URLSearchParams({ id, details: state.options.details, reverse: state.options.reverse,
        conditionals: state.options.conditionals, children });
      if (state.linkTypes) parameters.set('linkTypes', state.linkTypes.join(','));
      if (depth > 1) parameters.set('depth', depth);
      // === WEB SERVICE: GET /api/tree — one level of the tree: a Thought's links, children, sequence values. ===
      cache.set(id, request(`/api/tree?${parameters}`, { automatic }));
    }
    return cache.get(id);
  }
  // Open: opened by hand, or one of the first levels and not closed by hand.
  const isOpen = (path, level) => state.expanded.has(path) || level < expand && !state.collapsed.has(path);
  // The open part of the tree: the root's level and every open row's, as nested data.
  async function readOpen(automatic) {
    const cache = new Map();
    async function open(row, path, depth) {
      const level = await readLevel(row.id, automatic, cache);
      const rows = await Promise.all(level.rows.map(async child => {
        const childPath = path + SEPARATOR + child.kind + ':' + child.id;
        return child.expandable && isOpen(childPath, depth) ? { ...child, path: childPath, open: await open(child, childPath, depth + 1) }
          : { ...child, path: childPath };
      }));
      return { rows, truncated: level.truncated };
    }
    const top = await readLevel(state.root, automatic, cache, expand);
    cache.set(top.thought.id, top);
    for (const [id, level] of Object.entries(top.levels || {})) cache.set(id, level);
    return { ...top.thought, path: top.thought.id, open: await open(top.thought, top.thought.id, 1) };
  }

  // DRAWING
  function weightText(row) {
    if (!state.options.details || state.options.weightBars && hasBar(row)) return '';
    return row.weight !== 1 ? `<${row.weight.toFixed(2)}> ` : '';
  }
  // A weight being learned, or one that isn't simply 1.
  const hasBar = row => row.isPlastic || row.weight !== 1;
  function weightBar(row) {
    const bar = document.createElement('span'), fill = document.createElement('span'), value = document.createElement('span');
    const weight = Math.max(0, Math.min(1, row.weight));
    bar.className = 'tree-bar ' + (weight >= .7 ? 'strong' : weight >= .3 ? 'medium' : 'weak');
    fill.style.width = `${weight * 100}%`;
    bar.append(fill);
    value.className = 'tree-weight'; value.textContent = row.weight.toFixed(2);
    return [bar, value];
  }
  function draw(tree) {
    const focusedPath = document.activeElement?.closest?.('.uks-tree li')?.dataset.path;
    const scroll = list.scrollTop;
    list.replaceChildren(item(tree, 1));
    const focus = (focusedPath && [...list.querySelectorAll('li')].find(li => li.dataset.path === focusedPath))
      || list.querySelector('li');
    for (const li of list.querySelectorAll('li')) li.tabIndex = li === focus ? 0 : -1;
    if (focusedPath && focus) focus.focus({ preventScroll: true });
    list.scrollTop = scroll;
  }
  function item(row, level) {
    const li = document.createElement('li');
    li.setAttribute('role', 'treeitem'); li.setAttribute('aria-level', level);
    li.dataset.path = row.path; li.dataset.id = row.id;
    li.className = `tree-${row.kind}`;
    if (row.path === selected) { li.classList.add('selected'); li.setAttribute('aria-selected', 'true'); }
    const line = document.createElement('div');
    line.className = 'tree-row';
    const toggle = document.createElement('span');
    toggle.className = 'tree-toggle'; toggle.setAttribute('aria-hidden', 'true');
    toggle.textContent = row.expandable ? (row.open ? '▾' : '▸') : '';
    const text = document.createElement('span');
    text.className = 'tree-text';
    text.textContent = weightText(row) + (row.kind === 'reverse' ? '← ' : '') + row.text;
    line.append(toggle);
    if (state.options.weightBars && hasBar(row)) line.append(...weightBar(row));
    if (row.image && images) {
      const picture = document.createElement('img');
      picture.className = 'tree-image'; picture.src = images(row.image); picture.alt = '';
      line.append(picture);
    }
    line.append(text);
    if (state.options.details && row.children !== undefined) {
      const counts = document.createElement('small');
      counts.className = 'tree-counts';
      counts.textContent = `children ${row.children} · links ${row.links} · refs ${row.refs}`;
      line.append(counts);
    }
    line.title = row.text;
    if (level > 1) {
      const makeRoot = document.createElement('button');
      makeRoot.type = 'button'; makeRoot.className = 'tree-make-root'; makeRoot.textContent = 'root';
      makeRoot.title = 'Make this the root'; makeRoot.tabIndex = -1;
      makeRoot.onclick = event => { event.stopPropagation(); setRoot(row.id); };
      line.append(makeRoot);
    }
    li.append(line);
    li._row = row;
    if (row.expandable) {
      li.setAttribute('aria-expanded', String(!!row.open));
      if (row.open) {
        const group = document.createElement('ul');
        group.setAttribute('role', 'group');
        for (const child of row.open.rows) group.append(item(child, level + 1));
        if (row.open.truncated) {
          const more = document.createElement('li');
          more.className = 'tree-more'; more.setAttribute('role', 'treeitem'); more.setAttribute('aria-level', level + 1);
          more.textContent = '… more not shown';
          group.append(more);
        }
        li.append(group);
      }
    }
    return li;
  }

  async function refresh({ automatic = false } = {}) {
    const version = ++generation;
    rootInput.value = state.root;
    backButton.disabled = !state.back.length;
    try {
      const tree = await readOpen(automatic);
      if (version !== generation) return;
      // The root is always open; an automatic refresh that changes nothing leaves the DOM alone.
      const next = JSON.stringify([tree, selected, state.options, state.linkTypes]);
      if (next !== signature || !automatic) { signature = next; draw({ ...tree, open: tree.open }); }
      status.textContent = '';
    } catch (error) {
      if (version !== generation) return;
      if (error.status === 404) { list.replaceChildren(); signature = ''; status.textContent = `There is no Thought named “${state.root}”.`; }
      else onError(error);
    }
  }
  function setRoot(label, { remember = true } = {}) {
    label = String(label ?? '').trim();
    if (!label) return;
    if (remember && label !== state.root) state.back.push(state.root);
    state.root = label; selected = null; save();
    return refresh();
  }

  // INTERACTION
  const rowOf = target => target.closest?.('li[role=treeitem]');
  const visible = () => [...list.querySelectorAll('li[role=treeitem]')].filter(li => !li.closest('li[aria-expanded=false] ul'));
  function toggle(li) {
    const row = li?._row;
    if (!row?.expandable || li.parentElement === list) return;  // the root stays open
    if (row.open) { state.expanded.delete(row.path); state.collapsed.add(row.path); }
    else { state.expanded.add(row.path); state.collapsed.delete(row.path); }
    save(); refresh();
  }
  function select(li) {
    if (!li?._row) return;
    selected = li._row.path;
    for (const other of list.querySelectorAll('li.selected')) { other.classList.remove('selected'); other.removeAttribute('aria-selected'); }
    li.classList.add('selected'); li.setAttribute('aria-selected', 'true');
    for (const other of list.querySelectorAll('li[tabindex="0"]')) other.tabIndex = -1;
    li.tabIndex = 0; li.focus({ preventScroll: true });
    const { id, kind, text, weight } = li._row;
    onSelect({ id, kind, text, weight });
  }
  list.addEventListener('click', event => {
    const li = rowOf(event.target);
    if (!li?._row) return;
    select(li);
    toggle(li);
  });
  list.addEventListener('keydown', event => {
    const li = rowOf(event.target);
    if (!li) return;
    const rows = visible(), index = rows.indexOf(li);
    const move = target => { if (target) { event.preventDefault(); select(target); target.scrollIntoView({ block: 'nearest' }); } };
    switch (event.key) {
      case 'ArrowDown': move(rows[index + 1]); break;
      case 'ArrowUp': move(rows[index - 1]); break;
      case 'Home': move(rows[0]); break;
      case 'End': move(rows.at(-1)); break;
      case 'ArrowRight':
        event.preventDefault();
        if (li.getAttribute('aria-expanded') === 'false') toggle(li); else move(rows[index + 1]);
        break;
      case 'ArrowLeft':
        event.preventDefault();
        if (li.getAttribute('aria-expanded') === 'true' && li.parentElement !== list) toggle(li);
        else move(rowOf(li.parentElement));
        break;
      case 'Enter':
        event.preventDefault();
        if (event.shiftKey) { if (li.parentElement !== list) setRoot(li._row.id); } else toggle(li);
        break;
    }
  });

  refresh();
  return { element, refresh, setRoot, getRoot: () => state.root };
}
