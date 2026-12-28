// How big the UKS is: a strip along the bottom of the graph's panel, whatever that panel shows.
//   const size = createSizePanel({ request, sandbox, prepare: () => '/api/...' });  size.changed();
// prepare names a request that loads what the step needs (a language), so the counts are right before it is used.
const css = new URL('./uks-size.css?v=20261228-size', import.meta.url).href;
const WAIT_MS = 250;  // several requests in a row are counted once

export function createSizePanel({ request, sandbox, prepare = () => null }) {
  document.head.append(Object.assign(document.createElement('link'), { rel: 'stylesheet', href: css }));
  const strip = document.createElement('div');
  strip.className = 'uks-size'; strip.setAttribute('aria-label', 'Size of the whole UKS');
  const number = caption => {
    const node = document.createElement('span'), value = document.createElement('strong');
    value.textContent = '–'; node.append(value, ` ${caption}`); strip.append(node);
    return value;
  };
  strip.append(Object.assign(document.createElement('b'), { textContent: 'The entire UKS' }));
  const nodes = number('Nodes'), relationships = number('Relationships'), megabytes = number('MB');
  megabytes.parentNode.title = 'About how much memory it takes';
  document.querySelector('.workspace')?.append(strip);

  let timer = null, prepared = null;
  async function show() {
    timer = null;
    try {
      const path = prepare(), key = `${sandbox.id} ${path}`;
      if (path && prepared !== key) { prepared = key; await request(path); }
      // === WEB SERVICE: GET /api/size — how many Thoughts and Relationships the sandbox's UKS holds, and about how many MB. ===
      const size = await request('/api/size', { automatic: true });
      nodes.textContent = size.nodes.toLocaleString();
      relationships.textContent = size.relationships.toLocaleString();
      megabytes.textContent = size.megabytes.toFixed(1);
    } catch { /* The page reports a lost sandbox itself; the last counts stay. */ }
  }
  return { changed() { timer ??= setTimeout(show, WAIT_MS); } };
}
