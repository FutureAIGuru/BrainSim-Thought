// Windows for the labs: Thought Manager and the help windows.
//
// createWindow({ id, title, content, place, width, anchor, onOpen }) returns
// { id, title, content, open(), close(), isOpen() }. On a docked lab page
// (lab-dock.js calls useDock) a window is a floating Dockview panel: it has the
// panels' title bar with its title and ×, the reader drags it by the title bar,
// and can drop it into the layout, stack it as a tab, or float it again. Where
// there is no dock (phones, graph.html) it is a non-modal <dialog> with the
// same title and ×, dragged by its heading. Either way the page behind stays
// usable, so a change made in a window shows in the graph and results at once.
//
// A window opens closed after a reload. It is first placed by `place`, either
// a corner of an area (the lab page's windows: {...} settings):
//   { panel, corner: 'top-left' | 'top-right' | 'bottom-left' | 'bottom-right', x, y }
// in pixels in from that corner, where panel names a docked panel
// ('experiment', 'actions', 'tryThis'), 'page' for the browser window, or
// 'graph'; for 'graph', no panel, or a panel closed or hidden behind another
// tab, the anchor element (default #graph, the graph's drawing area) is used;
// or a function ({ width, height }) => ({ left, top }) in page pixels.
// Afterwards it reopens where the reader left it, until Reset layout.
// onOpen runs each time open() is called, before the window shows (the
// Thought Manager rebuilds its fields from the current subject).
// Esc while focus is inside a window closes it.

const windows = new Map();
let dock = null;   // { api, host } while a lab page is docked
let front = 3000;  // stacking order of the <dialog> windows

export function createWindow({ id, title, content, place, width = 440, anchor, onOpen }) {
  content.classList.add('window-pane');
  content.addEventListener('keydown', event => {
    if (event.key === 'Escape') { event.stopPropagation(); win.close(); }
  });
  const win = {
    id, title, content, place, width, anchor,
    bounds: null,   // where a floating window was last left, in dock pixels
    dialog: null,   // the <dialog> holding it where there is no dock
    open() { onOpen?.(); dock ? openDocked(win) : openDialog(win); },
    close() {
      if (dock) dock.api.getPanel(id)?.api.close();
      else win.dialog?.close();
    },
    isOpen: () => dock ? !!dock.api.getPanel(id) : !!win.dialog?.open
  };
  // Built again (a new step or graph): the old one closes, its place is kept.
  const previous = windows.get(id);
  if (previous) { previous.close(); previous.dialog?.remove(); win.bounds = previous.bounds; }
  windows.set(id, win);
  return win;
}

// A help window: a title and editable HTML.
export function createHelpWindow(id, title, html, options = {}) {
  const content = document.createElement('div');
  content.id = id;
  content.className = 'help-window';
  content.innerHTML = html;
  return createWindow({ id, title, content, ...options });
}

export function allWindows() { return [...windows.values()]; }
export function windowNamed(id) { return windows.get(id); }

// lab-dock.js: windows open as floating panels of this dock from now on.
export function useDock(api, host) { dock = { api, host }; }

// Reset layout: close every window; each reopens at its first place.
export function resetWindows() {
  for (const win of windows.values()) {
    win.close();
    win.bounds = null;
    if (win.dialog) delete win.dialog.dataset.placed;
  }
}

// ---- Docked: a floating Dockview panel ----

function openDocked(win) {
  const { api, host } = dock;
  const existing = api.getPanel(win.id);
  if (existing) { existing.api.setActive(); return; }
  const hostBox = host.getBoundingClientRect();
  const bounds = win.bounds ?? firstBounds(win, hostBox);
  api.addPanel({ id: win.id, component: win.id, title: win.title,
    floating: { x: bounds.left, y: bounds.top, width: bounds.width, height: bounds.height } });
}

// The dock's content component for a window (lab-dock.js createComponent).
// While it floats, its bounds are remembered so it reopens where it was left.
export function windowComponent(id) {
  const win = windows.get(id);
  const element = document.createElement('div');
  element.className = 'dock-panel-host window-host';
  if (!win) return { element, init() {} };   // a window this page doesn't have (yet)
  let subscription;
  return {
    element,
    init({ api: panel, containerApi }) {
      element.append(win.content);
      const remember = () => {
        if (panel.group?.api.location.type !== 'floating') return;
        const box = element.closest('.dv-resize-container')?.getBoundingClientRect();
        const hostBox = dock.host.getBoundingClientRect();
        if (box?.width) win.bounds = { left: box.left - hostBox.left, top: box.top - hostBox.top, width: box.width, height: box.height };
      };
      subscription = containerApi.onDidLayoutChange(remember);
      requestAnimationFrame(() => win.content.querySelector('input,select,button,[tabindex]')?.focus({ preventScroll: true }));
    },
    dispose() { subscription?.dispose(); win.content.remove(); }
  };
}

const TITLE_BAR = 32;  // Dockview's tab bar (30) and the window's border

function firstBounds(win, hostBox) {
  const width = Math.min(win.width, hostBox.width - 16);
  const height = Math.min(measuredHeight(win.content, width) + TITLE_BAR, hostBox.height - 16);
  const at = typeof win.place === 'function'
    ? win.place({ width, height })
    : fromCorner(win.place, { width, height }, win.anchor);
  const left = Math.min(Math.max(at.left - hostBox.left, 0), hostBox.width - width);
  const top = Math.min(Math.max(at.top - hostBox.top, 0), hostBox.height - height);
  return { left, top, width, height };
}

// The content's natural height at a width, measured off screen.
function measuredHeight(content, width) {
  const probe = document.createElement('div');
  probe.className = 'window-probe';
  probe.style.width = width + 'px';
  const parent = content.parentNode, next = content.nextSibling;
  probe.append(content);
  document.body.append(probe);
  const height = content.scrollHeight;
  if (parent) parent.insertBefore(content, next); else content.remove();
  probe.remove();
  return height;
}

// A position measured from a corner of an area, in page pixels.
function fromCorner({ panel, corner = 'top-left', x = 12, y = 12 } = {}, size, anchor) {
  const box = areaOf(panel) ?? (anchor ?? document.querySelector('#graph'))?.getBoundingClientRect()
    ?? { left: 0, top: 0, right: innerWidth, bottom: innerHeight };
  return {
    left: corner.endsWith('right') ? box.right - x - size.width : box.left + x,
    top: corner.startsWith('bottom') ? box.bottom - y - size.height : box.top + y
  };
}

function areaOf(panel) {
  if (!panel || panel === 'graph') return null;
  if (panel === 'page') return { left: 0, top: 0, right: innerWidth, bottom: innerHeight };
  // lab-dock.js marks each panel's content area with data-panel.
  const host = document.querySelector(`.dock-panel-host[data-panel="${CSS.escape(panel)}"]`);
  const box = host?.getBoundingClientRect();
  return box?.width && box?.height ? box : null;
}

// ---- Undocked: a floating <dialog> ----

function openDialog(win) {
  let dialog = win.dialog;
  if (!dialog) {
    dialog = win.dialog = document.createElement('dialog');
    dialog.className = 'floating-window';
    dialog.setAttribute('aria-label', win.title);
    dialog.style.width = `min(${win.width}px, calc(100vw - 24px))`;
    const heading = document.createElement('div'), title = document.createElement('h2'), close = document.createElement('button');
    heading.className = 'help-heading';
    title.textContent = win.title;
    close.type = 'button'; close.className = 'window-close'; close.innerHTML = '&times;';
    close.setAttribute('aria-label', 'Close ' + win.title);
    close.onclick = () => dialog.close();
    heading.append(title, close);
    dialog.append(heading, win.content);
    dialog.addEventListener('pointerdown', () => raise(dialog), true);
    dialog.addEventListener('keydown', event => { if (event.key === 'Escape') { event.stopPropagation(); dialog.close(); } });
    dialog.addEventListener('pointerdown', event => startDrag(dialog, event));
    document.body.append(dialog);
  }
  if (!dialog.open) {
    dialog.show();
    if (!dialog.dataset.placed) {
      const size = { width: dialog.offsetWidth, height: dialog.offsetHeight };
      const at = typeof win.place === 'function' ? win.place(size) : fromCorner(win.place, size, win.anchor);
      dialog.style.left = at.left + 'px'; dialog.style.top = at.top + 'px';
      dialog.dataset.placed = 'true';
    }
    keepOnScreen(dialog);
  }
  raise(dialog);
}

function raise(dialog) { dialog.style.zIndex = String(++front); }

function startDrag(dialog, event) {
  const handle = event.target.closest('.help-heading');
  if (!handle || handle.parentElement !== dialog || event.target.closest('button,input,select,a') || event.button > 0) return;
  event.preventDefault();
  const box = dialog.getBoundingClientRect(), dx = event.clientX - box.left, dy = event.clientY - box.top;
  handle.setPointerCapture(event.pointerId);
  const move = moveEvent => {
    dialog.style.left = moveEvent.clientX - dx + 'px';
    dialog.style.top = moveEvent.clientY - dy + 'px';
    keepOnScreen(dialog);
  };
  const end = () => { handle.removeEventListener('pointermove', move); handle.removeEventListener('pointerup', end); handle.removeEventListener('pointercancel', end); };
  handle.addEventListener('pointermove', move);
  handle.addEventListener('pointerup', end);
  handle.addEventListener('pointercancel', end);
}

// The heading must stay reachable, so a window can always be dragged back.
function keepOnScreen(dialog) {
  const box = dialog.getBoundingClientRect();
  dialog.style.left = Math.min(Math.max(box.left, 8 - box.width + 80), innerWidth - 80) + 'px';
  dialog.style.top = Math.min(Math.max(box.top, 8), innerHeight - 40) + 'px';
}
