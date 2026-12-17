// Dockable panels for the guided labs (Dockview, external/dockview-core-*.js).
//
// A lab page keeps its usual markup: an <aside> with the experiment text,
// actions, Try this and navigation (docked under Try this), and a .workspace with the graph. dockLab()
// moves those regions into Dockview panels that the reader can resize, move,
// stack as tabs, maximize, close and reopen. The elements keep their IDs and
// stay in the document even while their panel is closed (they wait, hidden, in
// the original <main>), so the lab engine finds them as before.
//
// The chapter name and progress bar move into a thin bar above the panels,
// with a Panels menu (reopens closed panels) and Reset layout. The reader's
// arrangement is saved per page in sessionStorage: it lasts while the tab is
// open (steps, reloads), and nothing stays on the device after it closes.
//
// Narrow screens (phones) keep the stacked page: panels that small aren't
// usable, and the page already has a layout for them.
//
// STARTING LAYOUT: a lab page states it in startExperiment({ layout }):
//   layout: {
//     leftWidth: 0.30,       // the left column's share of the page width
//     left: [['experiment', 0.36], ['actions', 0.40], ['tryThis']],
//     right: [['graph']]
//   }
// Each column lists its rows top to bottom as [panel, share of the height];
// the last row (or a row without a share) takes what is left. A row naming
// several panels, [['experiment', 'tryThis'], 0.5], stacks them as tabs, the
// first one showing. Panels: experiment, actions, tryThis, graph. A panel not
// listed starts closed (the Panels menu reopens it). Reset layout returns to
// this layout. Editing it in the page replaces a layout the tab had saved.
// A third column goes between them: middle: [['actions']], with middleWidth
// (its share of the page width, default 0.30); the right column takes the rest.

import { allWindows, windowComponent, useDock, resetWindows } from './lab-window.js?v=20261212-windows';

const NARROW = '(max-width: 700px)';
const DEFAULT_LAYOUT = { leftWidth: 0.30, left: [['experiment', 0.36], ['actions', 0.40], ['tryThis']], right: [['graph']] };
const STORE_VERSION = 2;  // 2: layouts saved with the graph's overlay renderer are dropped

const ICON_MAX = '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><rect x="2.5" y="2.5" width="11" height="11" rx="1.5"/></svg>';
const ICON_CLOSE = '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" aria-hidden="true"><path d="M4 4l8 8M12 4l-8 8"/></svg>';
const ICON_RESTORE = '<svg viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6" aria-hidden="true"><rect x="2.5" y="5.5" width="8" height="8" rx="1.2"/><path d="M5.5 5.5V3.8c0-.7.6-1.3 1.3-1.3h5.9c.7 0 1.3.6 1.3 1.3v5.9c0 .7-.6 1.3-1.3 1.3H10.5"/></svg>';

// Returns the Dockview API, or null when the page stays undocked.
// WINDOWS (lab-window.js: Thought Manager, help) float above the panels; the
// Panels menu lists them too. They aren't restored after a reload.
export function dockLab(layout = DEFAULT_LAYOUT) {
  const DV = window['dockview-core'];
  const main = document.querySelector('main'), aside = main?.querySelector('aside');
  const workspace = main?.querySelector('.workspace');
  if (!DV || !aside || !workspace || matchMedia(NARROW).matches) return null;
  const $ = selector => aside.querySelector(selector);

  // PANEL CONTENTS: each panel's element is built once and survives closing.
  function pane(className, ...nodes) {
    const element = document.createElement('div');
    element.className = 'dock-pane ' + className;
    element.append(...nodes.filter(Boolean));
    return element;
  }
  workspace.classList.add('dock-pane');
  const panels = {
    experiment: { title: 'Experiment', element: pane('experiment-pane', $('#step-number'), $('.prompt-content')) },
    // The status line ("Added: ...") reports what the actions did, so it sits under them.
    actions: { title: 'Actions', element: pane('actions-pane', $('.action-zone'), $('#feedback')) },
    // Back / Quit / Next sit under Try this: the reader finishes the step there.
    tryThis: { title: 'Try this', element: pane('try-pane', $('.invitation'), $('nav')) },
    // The graph stays in its panel's own content area. Dockview's 'always'
    // renderer (an overlay that follows the panel) made it flicker between the
    // old and new size while a sash was dragged.
    graph: { title: 'Knowledge graph', element: workspace },
  };

  // LAB BAR: chapter, progress, Reset Content, Panels menu, Reset layout.
  const bar = document.createElement('header');
  bar.className = 'labbar';
  const tools = document.createElement('div');
  tools.className = 'dock-tools';
  tools.innerHTML = `<button type="button" class="panels-button" aria-haspopup="true" aria-expanded="false">Panels ▾</button>
    <button type="button" class="reset-layout" title="Put every panel back where the lab started">Reset layout</button>
    <div class="panels-menu" role="menu" hidden></div>`;
  // Reset Content resets the whole lab, not the graph, so it sits in the lab bar next to Panels.
  const resetContent = document.getElementById('reset-content');
  if (resetContent) tools.prepend(resetContent);
  bar.append(...[$('.chapter'), $('.progress'), tools].filter(Boolean));
  const host = document.createElement('div');
  host.id = 'dock';
  main.before(bar, host);
  main.style.display = 'none';  // CSS gives main display:grid, which outranks [hidden]
  // Every panel's contents start in the hidden <main>, so the lab engine finds
  // them by ID even for a panel the layout leaves closed.
  for (const { element } of Object.values(panels)) main.append(element);
  document.body.classList.add('docked');

  // DOCKVIEW: a panel shows its element; closing it puts the element back in
  // the hidden <main>.
  // Dockview takes a tab hidden behind another out of the document, so a
  // hidden panel's contents also wait in <main> until the panel shows again.
  function createComponent({ name }) {
    if (!panels[name]) return windowComponent(name);
    const element = document.createElement('div');
    element.className = 'dock-panel-host';
    element.dataset.panel = name;  // floating windows can be placed from a panel
    const content = panels[name].element;
    let subscription;
    return {
      element,
      init({ api: panel }) {
        const place = () => (panel.isVisible ? element : main).append(content);
        place();
        subscription = panel.onDidVisibilityChange(place);
      },
      dispose() { subscription?.dispose(); main.append(content); }
    };
  }
  function createRightHeaderActionComponent() {
    const element = document.createElement('div');
    element.className = 'dock-header-actions';
    const button = document.createElement('button');
    button.type = 'button'; button.className = 'dock-maximize';
    // Close: the panel showing in this group (the Panels menu or Reset layout brings it back).
    const close = document.createElement('button');
    close.type = 'button'; close.className = 'dock-maximize dock-close'; close.innerHTML = ICON_CLOSE;
    element.append(button, close);
    const subscriptions = [];
    return {
      element,
      init({ api: group, group: view, containerApi }) {
        const update = () => {
          const maximized = group.isMaximized();
          button.hidden = group.location.type !== 'grid';
          button.innerHTML = maximized ? ICON_RESTORE : ICON_MAX;
          button.title = maximized ? 'Restore (Esc)' : 'Maximize';
          button.setAttribute('aria-label', button.title);
          nameClose();
        };
        // Its tooltip names the panel showing now (tabs change, and a lab can retitle a panel).
        const nameClose = () => {
          const title = view.activePanel?.title;
          close.title = title ? `Close ${title}` : 'Close';
          close.setAttribute('aria-label', close.title);
        };
        close.addEventListener('pointerenter', nameClose);
        close.addEventListener('focus', nameClose);
        close.onclick = event => {
          event.stopPropagation();
          if (group.isMaximized()) group.exitMaximized();
          view.activePanel?.api.close();
        };
        button.onclick = event => { event.stopPropagation(); group.isMaximized() ? group.exitMaximized() : group.maximize(); };
        subscriptions.push(containerApi.onDidMaximizedGroupChange(update), group.onDidLocationChange(update));
        update();
      },
      dispose() { subscriptions.forEach(subscription => subscription.dispose()); }
    };
  }
  const theme = { name: 'uksLab', className: 'uks-dock', colorScheme: 'dark', gap: 6,
    dndOverlayMounting: 'absolute', dndPanelOverlay: 'group', dndOverlayBorder: '2px solid #58adfe' };
  // A floating window (lab-window.js) is moved by its tab bar, like the panels,
  // rather than by a separate title bar above it.
  const api = DV.createDockview(host, { theme, createComponent, createRightHeaderActionComponent, disableTabsOverflowList: true,
    floatingGroupDragHandle: 'header' });

  function addPanel(id, options = {}) {
    return api.addPanel({ id, component: id, title: panels[id].title, ...options });
  }

  // THE PAGE'S LAYOUT, as columns of rows: { names: [panel, tab, ...], share }.
  const listed = new Set();
  function rows(column = []) {
    return column.map(row => {
      const [names, share] = Array.isArray(row) ? row : [row];
      const known = [names].flat().filter(name => {
        if (!panels[name]) { console.warn(`Layout: there is no panel named "${name}". Panels: ${Object.keys(panels).join(', ')}.`); return false; }
        if (listed.has(name)) { console.warn(`Layout: "${name}" is listed twice.`); return false; }
        listed.add(name); return true;
      });
      return { names: known, share: Number.isFinite(share) ? share : null };
    }).filter(row => row.names.length);
  }
  const columns = { left: rows(layout.left), middle: rows(layout.middle), right: rows(layout.right) };
  const leftWidth = Number.isFinite(layout.leftWidth) ? layout.leftWidth : DEFAULT_LAYOUT.leftWidth;
  const middleWidth = Number.isFinite(layout.middleWidth) ? layout.middleWidth : 0.30;

  function pageLayout() {
    api.clear();
    const width = host.clientWidth, height = host.clientHeight;
    const widths = [[columns.left, leftWidth], [columns.middle, middleWidth], [columns.right, null]]
      .filter(([column]) => column.length);
    const built = widths.map(([column]) => column);
    // First each column's top panel, side by side; then the rows below them.
    built.forEach((column, index) => addPanel(column[0].names[0],
      index ? { position: { referencePanel: built[index - 1][0].names[0], direction: 'right' } } : {}));
    for (const column of built) column.forEach((row, index) => {
      if (index) addPanel(row.names[0], { position: { referencePanel: column[index - 1].names[0], direction: 'below' } });
      for (const tab of row.names.slice(1)) addPanel(tab, { position: { referencePanel: row.names[0], direction: 'within' }, inactive: true });
    });
    // Each new panel splits its neighbor's space, so sizes are set at the end.
    // Every column but the last gets its width; the last takes what is left.
    widths.slice(0, -1).forEach(([column, share]) =>
      api.getPanel(column[0].names[0]).group.api.setSize({ width: Math.round(width * share) }));
    for (const column of built) for (const row of column.slice(0, -1))
      if (row.share) api.getPanel(row.names[0]).group.api.setSize({ height: Math.round(height * row.share) });
  }
  // A reopened panel goes back to its column (under the lowest open panel
  // there), or beside what is open if that column is empty.
  function showPanel(id) {
    const existing = api.getPanel(id);
    if (existing) { existing.api.setActive(); return; }
    const side = ['right', 'middle'].find(name => columns[name].some(row => row.names.includes(id))) || 'left';
    const open = names => names.map(name => api.getPanel(name)).filter(Boolean);
    const inColumn = open(columns[side].flatMap(row => row.names));
    const anywhere = open(Object.keys(panels));
    if (inColumn.length) addPanel(id, { position: { referencePanel: inColumn.at(-1).id, direction: 'below' } });
    else if (anywhere.length) addPanel(id, { position: { referencePanel: anywhere[0].id, direction: side === 'left' ? 'left' : 'right' } });
    else addPanel(id);
  }

  useDock(api, host);

  // SAVED LAYOUT: per page and tab; an outdated or broken one falls back to the default.
  // The key includes the page's layout, so editing it takes effect at once.
  const storeKey = `uks-lab-layout:${STORE_VERSION}:${location.pathname}:${hash(JSON.stringify([columns, leftWidth, middleWidth]))}`;
  let restored = false;
  try {
    const saved = JSON.parse(sessionStorage.getItem(storeKey) || 'null');
    if (saved) {
      // Windows start closed: a saved window would come back without its content.
      api.fromJSON({ ...saved, floatingGroups: [] });
      for (const panel of api.panels.filter(panel => !panels[panel.id])) panel.api.close();
      restored = api.panels.length > 0;
    }
  } catch { restored = false; }
  if (!restored) pageLayout();

  // MAXIMIZE: the header button, Esc, or double-clicking a title bar.
  document.addEventListener('keydown', event => {
    // A window handles its own Esc (it closes) and stops it there.
    if (event.key === 'Escape' && api.hasMaximizedGroup()) api.exitMaximizedGroup();
  });
  host.addEventListener('dblclick', event => {
    if (!event.target.closest('.dv-tabs-and-actions-container') || event.target.closest('button')) return;
    const group = api.activeGroup?.api;
    if (group?.location.type === 'grid') group.isMaximized() ? group.exitMaximized() : group.maximize();
  });

  // PANELS MENU and RESET LAYOUT
  const menu = tools.querySelector('.panels-menu'), menuButton = tools.querySelector('.panels-button');
  function renderMenu() {
    menu.replaceChildren(...Object.entries(panels).map(([id, { title }]) => {
      const label = document.createElement('label'), box = document.createElement('input');
      box.type = 'checkbox'; box.checked = !!api.getPanel(id);
      box.onchange = () => { if (box.checked) showPanel(id); else api.getPanel(id)?.api.close(); };
      label.append(box, title);
      return label;
    }));
    for (const window of allWindows()) {
      const label = document.createElement('label'), box = document.createElement('input');
      label.className = 'window-item';
      box.type = 'checkbox'; box.checked = window.isOpen();
      box.onchange = () => { if (box.checked) window.open(); else window.close(); closeMenu(); };
      label.append(box, window.title);
      menu.append(label);
    }
    const hint = document.createElement('p');
    hint.className = 'hint'; hint.textContent = 'Closed panels come back here.';
    menu.append(hint);
  }
  function closeMenu() { menu.hidden = true; menuButton.setAttribute('aria-expanded', 'false'); }
  menuButton.onclick = event => {
    event.stopPropagation();
    if (menu.hidden) renderMenu();  // a window may have been made, opened or closed since
    menu.hidden = !menu.hidden;
    menuButton.setAttribute('aria-expanded', String(!menu.hidden));
  };
  document.addEventListener('pointerdown', event => { if (!menu.hidden && !tools.contains(event.target)) closeMenu(); });
  tools.querySelector('.reset-layout').onclick = () => {
    try { sessionStorage.removeItem(storeKey); } catch { /* storage may be unavailable */ }
    resetWindows();
    pageLayout();
    renderMenu();
  };
  api.onDidLayoutChange(() => {
    try { sessionStorage.setItem(storeKey, JSON.stringify(api.toJSON())); } catch { /* storage may be unavailable */ }
    renderMenu();
  });
  renderMenu();
  return api;
}

// A short, stable fingerprint of a string (not for security).
function hash(text) {
  let value = 0;
  for (const char of text) value = (value * 31 + char.codePointAt(0)) | 0;
  return (value >>> 0).toString(36);
}
