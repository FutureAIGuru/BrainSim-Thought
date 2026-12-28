// A growing UKS graph, for a demo video (growing-graph.html).
//
// It starts with one Thought and adds statements written in the UKS text
// notation ([from->type->to], nested statements, ^sequences), parsed here, in
// the page: it needs no server and every run is the same, so a take can be
// recorded again. A nested statement becomes a Thought of its own (a Link is a
// Thought), and a sequence is a chain of elements (FRST, NXT, VLU), so words
// spelled with the same letters share the letter Thoughts.
//
// After the scripted part, a burst adds about 130 concepts with spellings and
// a few facts each, to show the store at a size that is no longer a toy.
//
// URL parameters: ?speed=2 (faster), ?fly=0 (start with the mouse camera),
// ?clean=1 (no titles or key help), ?captions=0, ?labels=0.
// Keys: Space pause, F fly, L labels, C captions, H titles, + / - speed, R restart.

const { default: SpriteText } = await import('./external/three-spritetext-1.10.0.mjs');
const THREE = await import('./external/three.module.min.js');

const params = new URLSearchParams(location.search);
let speed = Number(params.get('speed')) || 1;
let flying = params.get('fly') === '1';  // the fly camera still blanks the view: off until fixed
let showLabels = params.get('labels') !== '0';
let paused = false;
if (params.get('clean') === '1') document.body.classList.add('clean');
const captionBox = document.getElementById('caption');
if (params.get('captions') === '0') captionBox.style.opacity = 0;

// ---------------------------------------------------------------- the script
const SCRIPT = [
  { heading: 'One Thought', hold: 2600 },
  { heading: 'Classes', lines: [
    '[Object->is-a->Thought]', '[Abstract->is-a->Thought]', '[Action->is-a->Thought]',
    '[animal->is-a->Object]', '[dog->is-a->animal]', '[cat->is-a->animal]', '[bird->is-a->animal]'] },
  { heading: 'Individuals', lines: ['[Fido->is-a->dog]', '[Rover->is-a->dog]', '[Felix->is-a->cat]', '[Tweety->is-a->bird]'] },
  { heading: 'Colors', lines: [
    '[color->is-a->Abstract]', '[red->is-a->color]', '[orange->is-a->color]', '[yellow->is-a->color]',
    '[green->is-a->color]', '[blue->is-a->color]', '[purple->is-a->color]', '[brown->is-a->color]',
    '[black->is-a->color]', '[white->is-a->color]'] },
  { heading: 'Properties', lines: ['[Fido->is->brown]', '[Rover->is->white]', '[Felix->is->black]', '[Tweety->is->yellow]'] },
  { heading: 'Parts and counts, inherited by every member', lines: [
    '[bodyPart->is-a->Object]', '[leg->is-a->bodyPart]', '[tail->is-a->bodyPart]', '[wing->is-a->bodyPart]',
    '[dog->has.4->leg]', '[dog->has->tail]', '[bird->has.2->leg]', '[bird->has.2->wing]', '[bird->can->fly]'] },
  { heading: 'Actions', lines: ['[chases->is-a->Action]', '[eats->is-a->Action]', '[dog->chases->cat]', '[cat->chases->bird]', '[Fido->chases->Felix]'] },
  { heading: 'Places, and a remembered past', lines: [
    '[location->is-a->Abstract]', '[yard->is-a->location]', '[doghouse->is-a->location]', '[outside->is-a->location]',
    '[Fido->was.located->doghouse]', '[Fido->located->yard]', '[Felix->located->outside]'] },
  { heading: 'Words are spelled by sequences that share their letters', lines: [
    '[w:dog->spelled->^d o g]', '[w:dog->means->dog]', '[w:cat->spelled->^c a t]', '[w:cat->means->cat]',
    '[w:cart->spelled->^c a r t]', '[w:fido->spelled->^f i d o]', '[w:fido->means->Fido]',
    '[w:dot->spelled->^d o t]', '[w:act->spelled->^a c t]'] },
  { heading: 'A rule: statements about statements', lines: [
    '[weather->is-a->Abstract]',
    '[[Fido->is->wet]->IF->[[Fido->located->outside]->AND->[weather->is->raining]]]'] },
  { heading: 'A sentence, and what it means', lines: [
    '[Sentence->is-a->Abstract]', '[SentenceIn1->is-a->Sentence]',
    '[SentenceIn1->hasWords->^w:fido w:chases w:the w:cat]', '[SentenceIn1->means->[Fido->chases->Felix]]'] },
  { heading: 'A melody', lines: [
    '[music->is-a->Abstract]', '[note->is-a->music]', '[C4->is-a->note]', '[E4->is-a->note]', '[G4->is-a->note]', '[C5->is-a->note]',
    '[tune1->is-a->music]', '[tune1->notes->^C4 E4 G4 C5 G4 E4 C4]'] },
  { heading: 'A program', lines: [
    '[Task->is-a->Action]', '[Alphabetize->is-a->Task]',
    '[Alphabetize->steps->^compare advance decide answer]', '[[w:car->before->w:cart]->answers->Alphabetize]'] },
];

// The burst: categories (under a parent) and their words, with a few facts each.
const CATEGORIES = {
  mammal: ['animal', 'horse cow sheep goat pig mouse rabbit fox wolf bear lion tiger whale bat deer'],
  fish: ['animal', 'salmon trout shark tuna cod carp'],
  insect: ['animal', 'ant bee wasp beetle moth fly'],
  songbird: ['bird', 'robin sparrow finch wren'],
  food: ['Object', 'apple bread cheese rice soup cake grape lemon onion carrot pepper honey'],
  plant: ['Object', 'oak pine rose tulip fern grass moss ivy maple cactus'],
  vehicle: ['Object', 'car truck bus train boat plane bike tram ship van'],
  tool: ['Object', 'hammer saw drill wrench knife spoon rake shovel axe needle'],
  furniture: ['Object', 'chair table bed sofa desk shelf lamp stool'],
  instrument: ['music', 'piano violin drum flute guitar harp horn'],
  place: ['location', 'park beach forest river city farm school market garden kitchen'],
  emotion: ['Abstract', 'joy anger fear love pride hope'],
  profession: ['Object', 'doctor farmer pilot baker teacher painter'],
};
const COLOR_NAMES = ['red', 'orange', 'yellow', 'green', 'blue', 'purple', 'brown', 'black', 'white'];
const PARTS = { vehicle: 'wheel', plant: 'leaf', tool: 'handle', furniture: 'leg', instrument: 'string', fish: 'fin', songbird: 'feather', insect: 'wing' };

function burstLines() {
  let seed = 7;
  const random = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
  const pick = list => list[Math.floor(random() * list.length)];
  const words = Object.entries(CATEGORIES).flatMap(([category, [, list]]) => list.split(' ').map(word => ({ word, category })));
  for (let i = words.length - 1; i > 0; i--) { const j = Math.floor(random() * (i + 1)); [words[i], words[j]] = [words[j], words[i]]; }
  const introduced = new Set(), seen = { food: [], place: [], tool: [] };
  return words.map(({ word, category }) => {
    const lines = [];
    if (!introduced.has(category)) { introduced.add(category); lines.push(`[${category}->is-a->${CATEGORIES[category][0]}]`); }
    const part = PARTS[category];
    if (part && !introduced.has(part)) { introduced.add(part); lines.push(`[${part}->is-a->${part === 'leg' || part === 'wing' ? 'bodyPart' : 'Object'}]`); }
    lines.push(`[${word}->is-a->${category}]`, `[w:${word}->spelled->^${[...word].join(' ')}]`, `[w:${word}->means->${word}]`);
    const animal = ['mammal', 'fish', 'insect', 'songbird'].includes(category);
    if (random() < 0.45 && category !== 'emotion' && category !== 'place') lines.push(`[${word}->is->${pick(COLOR_NAMES)}]`);
    if (part && random() < 0.6) lines.push(`[${word}->has${category === 'vehicle' ? '.4' : ''}->${part}]`);
    if (animal && seen.food.length && random() < 0.6) lines.push(`[${word}->eats->${pick(seen.food)}]`);
    if (animal && seen.place.length && random() < 0.4) lines.push(`[${word}->located->${pick(seen.place)}]`);
    if (category === 'mammal' && random() < 0.5) lines.push(`[${word}->has.4->leg]`);
    if (category === 'profession' && seen.tool.length) lines.push(`[${word}->uses->${pick(seen.tool)}]`);
    if (seen[category]) seen[category].push(word);
    return lines;
  });
}

// ------------------------------------------------------------------ the store
const nodes = [], links = [];
const byKey = new Map();
let serial = 0;

const TOP = new Set(['thought', 'object', 'abstract', 'action']);
const COLOR_VALUES = { red: '#ff4d4d', orange: '#ff9f1a', yellow: '#ffe14d', green: '#3ddc84', blue: '#4d8dff', purple: '#b36bff',
  brown: '#b0703a', black: '#4a4658', white: '#f4f4f4', pink: '#ff7ac8', gray: '#9a9aa8' };
const LINK_COLORS = { 'is-a': '#8d9bb5', is: '#ff7ac8', has: '#ffa94d', can: '#ffa94d', chases: '#ff5252', eats: '#ff8f5a',
  located: '#3ddc84', was: '#d9b23a', spelled: '#22d3ee', hasWords: '#22d3ee', notes: '#22d3ee', steps: '#22d3ee',
  means: '#ffe14d', IF: '#e056fd', AND: '#e056fd', uses: '#54a0ff', before: '#54a0ff', answers: '#e056fd' };
let nextHue = 200;

function node(label, kind = 'thought') {
  const key = kind === 'thought' ? label.toLowerCase() : `${kind}#${++serial}`;
  let found = byKey.get(key);
  if (found) return found;
  found = { id: key, label, kind, born: performance.now(), fresh: true };
  if (key === 'thought') { found.color = '#ffd166'; found.r = 6; }
  else if (kind === 'element') { found.color = '#6c7fa8'; found.r = 0.9; found.label = ''; }
  else if (kind === 'sequence') { found.color = '#22d3ee'; found.r = 1.5; found.label = ''; }
  else if (kind === 'link') { found.color = '#e056fd'; found.r = 1.6; }
  else if (label.startsWith('c:')) { found.color = '#48dbfb'; found.r = 2.2; found.label = label.slice(2); }
  else if (label.startsWith('w:')) { found.color = '#a3e635'; found.r = 1.7; }
  else { found.color = '#b8a9d9'; found.r = 2.4; }
  byKey.set(key, found);
  nodes.push(found);
  return found;
}

// A class takes a hue of its own under the top classes; what is under it, a lighter shade.
function setParent(child, parent) {
  if (child.parent || child.kind !== 'thought') return;
  child.parent = parent;
  if (parent.id === 'color') child.color = COLOR_VALUES[child.id] || child.color;
  else if (TOP.has(parent.id)) {
    child.hue = nextHue; nextHue = (nextHue + 137.5) % 360;
    child.light = 62; child.r = TOP.has(child.id) ? 4.5 : 3.4;
    child.color = `hsl(${Math.round(child.hue)}, 80%, ${child.light}%)`;
  } else if (parent.hue !== undefined) {
    // Siblings get neighboring shades of their parent's hue.
    parent.childCount = (parent.childCount || 0) + 1;
    child.hue = (parent.hue + ((parent.childCount * 37) % 80) - 40 + 360) % 360; child.light = Math.min(parent.light + 6, 80);
    child.color = `hsl(${Math.round(child.hue)}, 78%, ${child.light}%)`;
  }
  if (child.mesh) child.mesh.material = material(child.color);
}

function link(source, target, type, options = {}) {
  const base = type.split('.')[0];
  const color = options.structural ? '#3c4a6b' : LINK_COLORS[type] || LINK_COLORS[base] || '#a29bfe';
  const made = { source, target, type, color, born: performance.now(), structural: !!options.structural,
    short: !!options.short, part: !!options.part, label: !options.structural && type };
  links.push(made);
  // A new Thought starts beside the one it is linked to, not at the center.
  for (const [a, b] of [[source, target], [target, source]])
    if (a.fresh && a.x === undefined && b.x !== undefined) {
      const spread = 12;
      a.x = b.x + (Math.random() - .5) * spread; a.y = b.y + (Math.random() - .5) * spread; a.z = b.z + (Math.random() - .5) * spread;
    }
  if (type === 'is-a') setParent(source, target);
  return made;
}

// ----------------------------------------------------------------- the parser
// [from->type->to], where an operand is a label, a nested statement or ^a b c.
// A single letter in a sequence is a character Thought (c:a), shared by every word.
function parse(text) {
  let i = 0;
  const s = text.trim();
  const skip = () => { while (s[i] === ' ') i++; };
  const expect = token => {
    skip();
    if (!s.startsWith(token, i)) throw new Error(`Expected ${token} at ${i} in ${s}`);
    i += token.length;
  };
  const until = () => {
    const start = i;
    while (i < s.length && !s.startsWith('->', i) && s[i] !== ']') i++;
    return s.slice(start, i).trim();
  };
  function operand() {
    skip();
    if (s[i] === '[') return { statement: statement() };
    if (s[i] === '^') { i++; return { sequence: until().split(/\s+/) }; }
    return { label: until() };
  }
  function statement() {
    expect('['); const from = operand(); expect('->');
    const type = until(); expect('->'); const to = operand(); expect(']');
    return { from, type, to };
  }
  return statement();
}

function thoughtOf(operand) {
  if (operand.label) return node(operand.label);
  if (operand.sequence) {
    const head = node('', 'sequence');
    let previous = null;
    for (const item of operand.sequence) {
      const element = node('', 'element');
      const value = item.length === 1 ? node('c:' + item.toLowerCase()) : node(item);
      if (item.length === 1 && !value.parent) link(value, node('character'), 'is-a');
      link(head, element, 'FRST', { structural: true, short: true });
      if (previous) link(previous, element, 'NXT', { structural: true, short: true });
      link(element, value, 'VLU', { structural: true, short: true });
      previous = element;
    }
    return head;
  }
  // A nested statement is a Link, and a Link is a Thought: it gets a node.
  const { from, type, to } = operand.statement;
  const source = thoughtOf(from), target = thoughtOf(to);
  const thought = node(type, 'link');
  link(source, thought, '', { structural: true, part: true });
  link(thought, target, type, { part: true });
  return thought;
}

function apply(text) {
  const { from, type, to } = parse(text);
  const source = thoughtOf(from), target = thoughtOf(to);
  link(source, target, type);
  if (source.label.startsWith('w:') && !source.parent) link(source, node('word'), 'is-a');
}

// ------------------------------------------------------------------ the graph
const geometry = new THREE.SphereGeometry(1, 18, 14);
const materials = new Map();
function material(color) {
  if (!materials.has(color)) {
    const value = new THREE.Color(color);
    materials.set(color, new THREE.MeshLambertMaterial({ color: value, emissive: value, emissiveIntensity: 0.35 }));
  }
  return materials.get(color);
}
function makeNode(n) {
  const group = new THREE.Group();
  const mesh = new THREE.Mesh(geometry, material(n.color));
  mesh.scale.setScalar(n.r);
  group.add(mesh);
  n.mesh = mesh;
  if (showLabels && n.label && n.kind !== 'element' && n.kind !== 'sequence') {
    const sprite = new SpriteText(n.label);
    sprite.color = n.kind === 'link' ? '#f3c4ff' : '#ffffff';
    sprite.textHeight = n.r >= 4 ? 6 : n.label.length === 1 ? 4 : 3.4;
    sprite.backgroundColor = 'rgba(6,1,15,.55)'; sprite.padding = 0.8; sprite.borderRadius = 1.2;
    sprite.position.y = n.r + sprite.textHeight * 0.7;
    group.add(sprite);
  }
  return group;
}
function makeLinkLabel(l) {
  if (!showLabels || !l.label || !labelLinks) return null;
  const sprite = new SpriteText(l.label);
  sprite.color = l.color; sprite.textHeight = 2.6;
  sprite.backgroundColor = 'rgba(6,1,15,.6)'; sprite.padding = 0.6; sprite.borderRadius = 1;
  return sprite;
}
let labelLinks = true;  // the burst adds too many links to label them all

node('Thought');
const graph = new ForceGraph3D(document.getElementById('graph'), { controlType: 'trackball' })
  .backgroundColor('#06010f').showNavInfo(false)
  .nodeThreeObject(makeNode).nodeThreeObjectExtend(false).nodeLabel(() => '')
  .linkColor(l => l.color).linkOpacity(0.55).linkWidth(l => l.structural || !labelLinks ? 0 : 0.5)
  .linkDirectionalArrowLength(l => l.structural ? 0 : 3.5).linkDirectionalArrowRelPos(0.92).linkDirectionalArrowColor(l => l.color)
  .linkDirectionalParticles(l => performance.now() - l.born < 3500 ? 2 : 0)
  .linkDirectionalParticleWidth(1.4).linkDirectionalParticleSpeed(0.015).linkDirectionalParticleColor(l => l.color)
  .linkThreeObjectExtend(true).linkThreeObject(makeLinkLabel)
  .linkPositionUpdate((sprite, { start, end }) => {
    if (sprite) Object.assign(sprite.position, { x: (start.x + end.x) / 2, y: (start.y + end.y) / 2, z: (start.z + end.z) / 2 });
  })
  .graphData({ nodes, links });
graph.d3Force('link').distance(l => l.short ? 5 : l.type === 'is-a' ? 26 : 34);
graph.d3Force('charge').strength(n => n.kind === 'element' ? -12 : -60);
graph.cameraPosition({ x: 0, y: 0, z: 140 });

// Every Link is a Thought too; a nested statement's node already is its Link.
const thoughtCount = () => nodes.length + links.filter(l => !l.part).length;
let pendingRefresh = false;
function refresh() {
  if (pendingRefresh) return;
  pendingRefresh = true;
  requestAnimationFrame(() => {
    pendingRefresh = false;
    // A Thought with no placed neighbor yet starts near the middle, never without a position.
    for (const n of nodes) if (n.x === undefined) {
      n.x = camera.center.x + (Math.random() - .5) * 20; n.y = camera.center.y + (Math.random() - .5) * 20; n.z = camera.center.z + (Math.random() - .5) * 20;
    }
    graph.graphData({ nodes, links });
    for (const n of nodes) n.fresh = false;
    document.getElementById('thoughts').textContent = thoughtCount().toLocaleString();
    document.getElementById('links').textContent = links.filter(l => !l.part).length.toLocaleString();
  });
}

// ------------------------------------------------------------- the animation
// New Thoughts swell and settle. In fly mode the camera circles the graph,
// sweeping in through it and back out, drifting toward where it is growing.
const camera = { angle: 0, center: new THREE.Vector3(), radius: 60, look: new THREE.Vector3() };
let frame = 0, flyTime = 0, last = performance.now();
function animate(now) {
  const dt = Math.min((now - last) / 1000, 0.1); last = now;
  for (let i = nodes.length - 1; i >= 0 && now - nodes[i].born < 1600; i--) {
    const n = nodes[i], age = (now - n.born) / 1600;
    n.mesh?.scale.setScalar(n.r * (1 + 2.2 * (1 - age) ** 3));
  }
  if (frame++ % 20 === 0 && nodes.length) {
    const center = new THREE.Vector3();
    let count = 0;
    for (const n of nodes) if (n.x !== undefined) { center.add(new THREE.Vector3(n.x, n.y, n.z)); count++; }
    if (count) center.divideScalar(count);
    const distances = nodes.filter(n => n.x !== undefined).map(n => center.distanceTo(new THREE.Vector3(n.x, n.y, n.z))).sort((a, b) => a - b);
    const spread = distances[Math.floor(distances.length * 0.9)] || 0;
    camera.targetCenter = center; camera.targetRadius = Math.max(spread, 45);
  }
  if (camera.targetCenter) {
    const ease = 1 - Math.exp(-dt * 0.8);
    camera.center.lerp(camera.targetCenter, ease);
    camera.radius += (camera.targetRadius - camera.radius) * ease;
  }
  if (flying) {
    flyTime += dt;
    camera.angle += dt * 0.16;
    const newest = [...nodes].reverse().find(n => n.x !== undefined && n.kind === 'thought');
    const focus = camera.center.clone();
    if (newest) focus.lerp(new THREE.Vector3(newest.x, newest.y, newest.z), 0.3);
    camera.look.lerp(focus, 1 - Math.exp(-dt * 1.2));
    // Distance swings from well outside to inside the cloud and back.
    const reach = camera.radius * (1.55 + 0.95 * Math.sin(flyTime * 0.11)) + 25;
    const height = camera.radius * 0.55 * Math.sin(flyTime * 0.07);
    // Set directly: cameraPosition() leaves the view to the controls, which are off while flying.
    const view = graph.camera();
    view.position.set(camera.center.x + reach * Math.sin(camera.angle), camera.center.y + height, camera.center.z + reach * Math.cos(camera.angle));
    view.lookAt(camera.look);
    graph.controls().target?.copy(camera.look);
  }
  requestAnimationFrame(animate);
}
requestAnimationFrame(animate);
graph.enableNavigationControls(!flying);

// --------------------------------------------------------------- the captions
const headingBox = document.getElementById('heading'), linesBox = document.getElementById('lines');
const pretty = text => text.replaceAll('->', ' → ');
function showHeading(text) { headingBox.textContent = text || ''; linesBox.replaceChildren(); }
function addLine(text, keep = 3) {
  const line = document.createElement('div');
  line.textContent = pretty(text);
  linesBox.append(line);
  while (linesBox.children.length > keep) linesBox.firstChild.remove();
  [...linesBox.children].forEach((child, index, all) => { child.className = index < all.length - 1 ? 'old' : ''; child.style.opacity = 0.35 + 0.65 * (index + 1) / all.length; });
  return line;
}
const wait = async ms => {
  const end = performance.now() + ms / speed;
  while (performance.now() < end || paused) await new Promise(resolve => setTimeout(resolve, 30));
};
async function typeLine(text) {
  const line = addLine('');
  const shown = pretty(text);
  const total = Math.min(900, 22 * shown.length) / speed;
  const start = performance.now();
  while (true) {
    const share = Math.min((performance.now() - start) / total, 1);
    line.textContent = shown.slice(0, Math.ceil(shown.length * share));
    if (share >= 1) break;
    await new Promise(resolve => setTimeout(resolve, 16));
    while (paused) await new Promise(resolve => setTimeout(resolve, 30));
  }
}

async function run() {
  for (const step of SCRIPT) {
    showHeading(step.heading);
    if (step.hold) { addLine('Thought'); await wait(step.hold); continue; }
    for (const text of step.lines) {
      await typeLine(text);
      apply(text); refresh();
      await wait(650);
    }
    await wait(900);
  }
  // The burst: no more typing, and no more link labels.
  showHeading('…and it keeps growing');
  labelLinks = false;
  graph.linkThreeObject(makeLinkLabel).linkWidth(l => 0);
  const groups = burstLines();
  for (const [index, lines] of groups.entries()) {
    for (const text of lines) { apply(text); addLine(text, 4); }
    refresh();
    await wait(Math.max(70, 420 - index * 4));
  }
  showHeading(`${thoughtCount().toLocaleString()} Thoughts, and room for millions more`);
  linesBox.replaceChildren();
}
window.growingGraph = graph;  // for trying settings from the console
run();

// ------------------------------------------------------------------- the keys
document.addEventListener('keydown', event => {
  const key = event.key.toLowerCase();
  if (key === ' ') { paused = !paused; event.preventDefault(); }
  else if (key === 'f') { flying = !flying; graph.enableNavigationControls(!flying); }
  else if (key === 'l') { showLabels = !showLabels; graph.nodeThreeObject(makeNode).linkThreeObject(makeLinkLabel); }
  else if (key === 'c') captionBox.style.opacity = captionBox.style.opacity === '0' ? 1 : 0;
  else if (key === 'h') document.body.classList.toggle('clean');
  else if (key === '+' || key === '=') speed = Math.min(speed * 1.5, 20);
  else if (key === '-' || key === '_') speed = Math.max(speed / 1.5, 0.2);
  else if (key === 'r') location.reload();
});
