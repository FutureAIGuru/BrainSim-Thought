// IFRAME ACCESSIBILITY MESSAGE: send immediately when this shared script runs.
// This confirms that the embedded page can run JavaScript, not that its UKS,
// graph, or other content has finished loading. The parent hides its loading link.
if (window.parent !== window) {
    const parentOrigin = document.referrer && new URL(document.referrer).origin === location.origin
        ? location.origin
        : 'https://futureaisociety.org';
    window.parent.postMessage({ type: 'uks-demo-ready' }, parentOrigin);
}

// Keep demo identity in the address bar; the UI only exposes the XML selector.
export const sandbox = {
    id: null,
    available: false,
    idleTimeoutMs: 30 * 60 * 1000,
    demo: null,
    persistenceFile: null,
    error: null,
    ready: null,
    pageUrl(path, root) {
        const url = new URL(path, location.origin);
        if (this.demo) url.searchParams.set('demo', this.demo);
        if (this.id) url.searchParams.set('session', this.id);
        if (root) url.searchParams.set('root', root);
        return url.href;
    },
    updateRoot(root) {
        if (this.id) {
            history.replaceState(null, '', this.pageUrl(location.pathname, root));
            try { sessionStorage.setItem(activeKey(this.demo), JSON.stringify({ id: this.id, root })); } catch { }
        }
    },
    async startFresh(root) {
        // === WEB SERVICE: POST /api/sandboxes — open a clean UKS for the next experiment. ===
        const data = await jsonRequest('/api/sandboxes', { method: 'POST' });
        this.id = data.id;
        this.demo = data.demo;
        this.idleTimeoutMs = data.idleTimeoutMinutes * 60 * 1000;
        this.persistenceFile = data.persistenceFile || null;
        demoSelect.value = this.demo || '';
        this.updateRoot(root);
    }
};

const activeKey = (demo) => `uks-active-demo:${location.pathname}:${demo || ''}`;
const activeSessionKey = activeKey(new URLSearchParams(location.search).get('demo'));
const status = document.querySelector('#sandbox-status');
const demoSelect = document.querySelector('#demo-select');
const inactivityNote = document.querySelector('#inactivity-note');

function currentRoot() {
    return (document.querySelector('#root') || document.querySelector('#children-form [name="label"]'))?.value.trim() || 'Thought';
}

function message(text, error = false) {
    status.textContent = text;
    status.classList.toggle('error', error);
}

function updateControls() {
    for (const control of document.querySelectorAll('#add-form input, #add-form button, #children-list .delete-button'))
        control.disabled = !sandbox.available;
}

async function jsonRequest(url, options = {}) {
    // === WEB SERVICE: HTTP TRANSPORT — perform the actual network request; method, endpoint, and payload come from the caller. ===
    const response = await fetch(url, { cache: 'no-store', ...options });
    const data = await response.json();
    if (!response.ok) {
        const error = new Error(data.error || data.detail || data.title || 'The request failed.');
        error.status = response.status;
        error.code = data.code;
        throw error;
    }
    return data;
}

// SHARED WEB SERVICE WRAPPER: most page code calls request(), not fetch().
// It waits for initialization, adds ?session=..., and handles expired sessions.
// The actual HTTP fetch is in jsonRequest() above. Search WEB SERVICE for call sites.
export async function request(path, options = {}) {
    if (!await sandbox.ready) throw sandbox.error;
    if (!sandbox.available) throw sandbox.error;
    const { automatic = false, ...fetchOptions } = options;
    const url = new URL(path, location.origin);
    url.searchParams.set('session', sandbox.id);
    const headers = new Headers(fetchOptions.headers);
    if (automatic) headers.set('X-Sandbox-Poll', '1');
    try {
        // === WEB SERVICE: FORWARD REQUEST — send the caller's endpoint with the session ID and optional background-poll header. ===
        return await jsonRequest(url, { ...fetchOptions, headers });
    } catch (error) {
        if (error.code === 'sandbox_unavailable') {
            sandbox.available = false;
            sandbox.error = error;
            demoSelect.value = '__choose';
            updateControls();
            message(error.message, true);
        }
        throw error;
    }
}

async function initialize() {
    updateControls();
    message('Loading demo…');
    const parameters = new URLSearchParams(location.search);
    // === WEB SERVICE: GET /api/demos — retrieve the available XML demo names for the dropdown. ===
    const demos = await jsonRequest('/api/demos');
    for (const demo of demos) {
        const option = document.createElement('option');
        option.value = demo.id;
        option.textContent = demo.label;
        demoSelect.append(option);
    }
    demoSelect.disabled = false;
    let data, remembered;
    if (!parameters.has('session')) {
        try { remembered = JSON.parse(sessionStorage.getItem(activeSessionKey) || 'null'); } catch { }
        if (typeof remembered?.id === 'string') {
            // === WEB SERVICE: GET /api/sandbox — check whether the tab's remembered UKS session still exists. ===
            try { data = await jsonRequest('/api/sandbox?session=' + encodeURIComponent(remembered.id)); }
            catch (error) { if (error.code !== 'sandbox_unavailable') throw error; remembered = null; }
        }
    }
    if (parameters.has('session')) {
        sandbox.id = parameters.get('session');
        // === WEB SERVICE: GET /api/sandbox — open the existing UKS session identified by the address-bar URL. ===
        data = await jsonRequest('/api/sandbox?session=' + encodeURIComponent(sandbox.id));
    } else if (!data) {
        const query = new URLSearchParams();
        if (parameters.get('demo')) query.set('demo', parameters.get('demo'));
        // === WEB SERVICE: POST /api/sandboxes — create a UKS session with standard or XML-preloaded content. ===
        data = await jsonRequest('/api/sandboxes?' + query, { method: 'POST' });
    }
    sandbox.id = data.id;
    sandbox.demo = data.demo;
    sandbox.idleTimeoutMs = data.idleTimeoutMinutes * 60 * 1000;
    sandbox.persistenceFile = data.persistenceFile || null;
    sandbox.available = true;
    if (sandbox.persistenceFile) {
        const defaultOption = demoSelect.querySelector('option[value=""]');
        if (defaultOption) defaultOption.textContent = sandbox.persistenceFile;
    }
    demoSelect.value = sandbox.demo || '';
    sandbox.updateRoot(parameters.get('root') || (typeof remembered?.root === 'string' ? remembered.root : null) || currentRoot());
    updateControls();
    if (inactivityNote) {
        if (data.idleTimeoutMinutes > 0) {
            inactivityNote.hidden = false;
            inactivityNote.textContent = `Edits are deleted after ${data.idleTimeoutMinutes} minutes of inactivity or a server restart.`;
        } else {
            inactivityNote.hidden = true;
            inactivityNote.textContent = '';
        }
    }
    message('');
    return true;
}

demoSelect.addEventListener('change', () => {
    if (demoSelect.value === '__choose') return;
    demoSelect.disabled = true;
    // An explicit XML selection always creates a fresh sandbox.
    try { sessionStorage.removeItem(activeKey(demoSelect.value)); } catch { }
    const url = new URL(location.pathname, location.origin);
    if (demoSelect.value) url.searchParams.set('demo', demoSelect.value);
    url.searchParams.set('root', 'Thought');
    location.assign(url);
});

sandbox.ready = initialize().catch(error => {
    sandbox.id = null;
    sandbox.available = false;
    sandbox.error = error;
    demoSelect.value = '__choose';
    updateControls();
    message(error.message, true);
    return false;
});

// Ctrl+S / Cmd+S saves the persistent sandbox to disk when configured.
let saveNoticeTimer = null;
document.addEventListener('keydown', event => {
    if (!(event.ctrlKey || event.metaKey) || event.key.toLowerCase() !== 's') return;
    if (!sandbox.available || !sandbox.persistenceFile) return;
    event.preventDefault();
    message(`Saving ${sandbox.persistenceFile}…`);
    request('/api/sandbox/save', { method: 'POST' })
        .then(result => {
            message(`Saved ${result.file || sandbox.persistenceFile}`);
            clearTimeout(saveNoticeTimer);
            saveNoticeTimer = setTimeout(() => { if (status.textContent.startsWith('Saved ')) message(''); }, 3000);
        })
        .catch(error => message(error.message, true));
});
let lastActivityPing = performance.now();
function recordActivity(event) {
    if (!event.isTrusted || !sandbox.available || document.hidden || sandbox.idleTimeoutMs <= 0) return;
    const now = performance.now();
    const interval = Math.max(100, Math.min(30000, sandbox.idleTimeoutMs / 3));
    if (now - lastActivityPing < interval) return;
    lastActivityPing = now;
    // === WEB SERVICE: GET /api/sandbox — record real user activity, periodically, so an active demo does not expire. ===
    request('/api/sandbox').catch(() => { });
}
for (const type of ['pointerdown', 'pointermove', 'keydown', 'wheel'])
    document.addEventListener(type, event => {
        if (type !== 'pointermove' || event.buttons) recordActivity(event);
    }, { passive: true });