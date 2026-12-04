// Floating, non-modal windows built from <dialog> elements (Manage Attributes
// and the help windows). The page behind stays usable, so a change made in a
// window shows in the graph and results at once. A window is dragged by its
// heading (.help-heading), comes to the front when touched, and closes with
// its × button or Esc while focus is inside it.

let front = 3000;

export function showFloating(dialog, place) {
  if (!dialog.dataset.floating) {
    dialog.dataset.floating = 'true';
    dialog.classList.add('floating-window');
    dialog.addEventListener('pointerdown', () => raise(dialog), true);
    dialog.addEventListener('keydown', event => { if (event.key === 'Escape') { event.stopPropagation(); dialog.close(); } });
    dialog.addEventListener('pointerdown', event => startDrag(dialog, event));
  }
  if (!dialog.open) {
    dialog.show();
    // Place a window only the first time; afterwards it reopens where it was left.
    if (!dialog.dataset.placed) { place?.(dialog); dialog.dataset.placed = 'true'; }
    keepOnScreen(dialog);
  }
  raise(dialog);
}

// A first position measured from a corner of an area: { panel, corner:
// 'top-left' | 'top-right' | 'bottom-left' | 'bottom-right', x, y } in pixels
// in from that corner. panel names a docked panel ('experiment', 'actions',
// 'tryThis'), 'page' for the browser window, or 'graph'; for 'graph', no
// panel, or a panel closed or hidden behind another tab, the anchor passed in
// (the graph's drawing area) is used. showFloating then keeps the window on screen.
export function placeFrom(anchor, { panel, corner = 'top-left', x = 12, y = 12 } = {}) {
  return window => {
    const box = areaOf(panel) ?? anchor.getBoundingClientRect();
    window.style.left = (corner.endsWith('right') ? box.right - x - window.offsetWidth : box.left + x) + 'px';
    window.style.top = (corner.startsWith('bottom') ? box.bottom - y - window.offsetHeight : box.top + y) + 'px';
  };
}

function areaOf(panel) {
  if (!panel || panel === 'graph') return null;  // the anchor: the graph's drawing area, below its toolbar
  if (panel === 'page') return { left: 0, top: 0, right: innerWidth, bottom: innerHeight };
  // lab-dock.js marks each panel's content area with data-panel.
  const host = document.querySelector(`.dock-panel-host[data-panel="${CSS.escape(panel)}"]`);
  const box = host?.getBoundingClientRect();
  return box?.width && box?.height ? box : null;
}

// Reset layout: close the floating windows; each reopens at its first place.
export function resetFloating() {
  for (const dialog of document.querySelectorAll('dialog[data-floating]')) {
    delete dialog.dataset.placed;
    dialog.close();
  }
}

function raise(dialog) { dialog.style.zIndex = String(++front); }

function startDrag(dialog, event) {
  const handle = event.target.closest('.help-heading');
  if (!handle || !dialog.contains(handle) || event.target.closest('button,input,select,a') || event.button > 0) return;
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
  const left = Math.min(Math.max(box.left, 8 - box.width + 80), window.innerWidth - 80);
  const top = Math.min(Math.max(box.top, 8), window.innerHeight - 40);
  dialog.style.left = left + 'px';
  dialog.style.top = top + 'px';
}
