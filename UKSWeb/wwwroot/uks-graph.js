// Shared graph composition and presentation. Pages supply snapshots and actions;
// this module knows nothing about chapters, choices, or particular DOM element IDs.
// Repeated parameters preserve labels containing commas, spaces, and punctuation.
import { createHelpWindow } from './lab-window.js?v=20261212-windows';
const isLabel = value => typeof value === 'string' && value.length > 0;
const graphBatchSize = 32;

export function composeGraph(seeds, expansions, labels = new Map(), collapsed = new Set()) {
  const nodes = new Map(), links = new Map(), active = new Set(), queue = [], groups = [];
  // A collapsed Relationship is shown as its ordinary edge. Relationships
  // attached to it are hidden from this view, never removed from the UKS.
  const definitions = new Map(), knownNodes = new Map(), knownParts = new Map();
  for (const snapshot of [...seeds,...expansions.values()]) if(snapshot) {
    for(const node of snapshot.nodes)knownNodes.set(node.id,node);
    for(const link of snapshot.links) {
      if(!link.structural)definitions.set(link.id,link);
      else {
        const id=link.type==='target'?link.source:link.target;
        if(!knownParts.has(id))knownParts.set(id,{});
        knownParts.get(id)[link.type]=link.type==='target'?link.target:link.source;
      }
    }
  }
  for(const [id,parts] of knownParts)if(!definitions.has(id) && parts.source!==undefined && parts.target!==undefined)
    definitions.set(id, { id, source: parts.source, target: parts.target,
      type: knownNodes.get(parts['relationship type'])?.label || '?',
      structural: false, weight: knownNodes.get(id)?.weight });
  const hidden = new Set();
  let changed=true;
  while(changed) {
    changed=false;
    for(const [id,link] of definitions)if(!hidden.has(id) &&
      (collapsed.has(link.source)||collapsed.has(link.target)||hidden.has(link.source)||hidden.has(link.target))) {
      hidden.add(id);changed=true;
    }
  }
  function include(snapshot) {
    if(hidden.has(snapshot.selectedLinkId))return;
    const visibleLinks=snapshot.links.filter(link=>link.structural
      ? !collapsed.has(link.type==='target'?link.source:link.target) && !hidden.has(link.type==='target'?link.source:link.target)
      : !hidden.has(link.id));
    // Keep an edge available to reopen a collapsed node, even when its original
    // edge was replaced by component connectors in the incoming snapshot.
    for(const node of snapshot.nodes)if(collapsed.has(node.id) && !hidden.has(node.id) && definitions.has(node.id))
      visibleLinks.push(definitions.get(node.id));
    const affected=visibleLinks.length!==snapshot.links.length || snapshot.nodes.some(node=>collapsed.has(node.id)||hidden.has(node.id));
    const required=new Set([...(snapshot.roots || (snapshot.root==null?[]:[snapshot.root])),...visibleLinks.flatMap(link=>[link.source,link.target])]);
    groups.push(...(snapshot.sequences || []));
    for (const node of snapshot.nodes) {
      if(collapsed.has(node.id)||hidden.has(node.id)||affected&&!required.has(node.id))continue;
      if (!nodes.has(node.id)) queue.push(node.id);
      nodes.set(node.id, { ...node });
    }
    // Compact edges can reference components supplied by another seed.
    for(const id of required)if(!collapsed.has(id)&&!hidden.has(id)&&!nodes.has(id)&&knownNodes.has(id)) {
      nodes.set(id,{...knownNodes.get(id)});queue.push(id);
    }
    for (const link of visibleLinks) {
      if (!links.has(link.id) && !link.structural) queue.push(link.id);
      links.set(link.id, { ...link });
    }
  }
  for (const snapshot of seeds) if (snapshot) include(snapshot);
  for (let index = 0; index < queue.length; index++) {
    const id = queue[index];
    if (collapsed.has(id) || hidden.has(id) || active.has(id) || !expansions.has(id)) continue;
    active.add(id); include(expansions.get(id));
  }
  const components = new Map();
  for (const link of links.values()) if (link.structural) {
    const relationshipId = link.type === 'target' ? link.source : link.target;
    if (!components.has(relationshipId)) components.set(relationshipId,[]);
    components.get(relationshipId).push(link);
  }
  for (const [id, link] of links) {
    if ((active.has(id) || components.has(id)) && nodes.get(id)?.isRelationship || !nodes.has(link.source) || !nodes.has(link.target)) links.delete(id);
  }
  function describe(id, seen = new Set()) {
    const node = nodes.get(id);
    if (labels.has(id)) return labels.get(id);
    if (!node?.isRelationship || seen.has(id) || seen.size >= 16) return node?.label || '?';
    const parts = components.get(id) || [];
    const source = parts.find(link => link.type === 'source')?.source;
    const type = parts.find(link => link.type === 'relationship type')?.source;
    const target = parts.find(link => link.type === 'target')?.target;
    if (source === undefined || type === undefined || target === undefined) return node.label;
    const next = new Set(seen).add(id);
    return `[${describe(source, next)} → ${describe(type, next)} → ${describe(target, next)}]`;
  }
  for (const node of nodes.values()) {
    node.label = describe(node.id);
    node.expanded = active.has(node.id);
    node.hasComponents = components.has(node.id);
  }
  const roles = new Map();
  for (const link of links.values()) {
    if (!link.structural) {
      link.notation = `[${nodes.get(link.source)?.label || '?'} → ${link.type} → ${nodes.get(link.target)?.label || '?'}]`;
      if (Number.isFinite(link.weight)) link.notation += ` · weight ${link.weight}`;
      continue;
    }
    const role = link.type === 'relationship type' ? 'Type' : link.type === 'source' ? 'Source' : 'Target';
    const componentId = link.type === 'target' ? link.target : link.source;
    const relationshipId = link.type === 'target' ? link.source : link.target;
    const description = `${role}: ${nodes.get(componentId)?.label || '?'} — ${nodes.get(relationshipId)?.label || '?'}`;
    link.notation = description;
    if (!roles.has(componentId)) roles.set(componentId, []);
    roles.get(componentId).push(description);
  }
  for (const node of nodes.values()) {
    node.description = roles.get(node.id)?.join(' · ') || node.label;
    if (node.isRelationship && Number.isFinite(node.weight)) node.description += ` · weight ${node.weight}`;
  }
  const occupied = new Set();
  const sequences = groups.slice().sort((a, b) => b.elements.length - a.elements.length).filter(group => {
    if (group.elements.some(id => !nodes.has(id) || occupied.has(id))) return false;
    group.elements.forEach(id => occupied.add(id));
    return true;
  });
  return { nodes, links, active, sequences };
}

// A selected annotation must retain the represented Relationship's components,
// including nested Relationship endpoints, and any attached sequence unit.
export function selectRelationship(snapshot, link) {
  const ids = new Set([link.source, link.target]), selected = new Map([[link.id,link]]);
  const pending = [...ids], visited = new Set(), sequences = [];
  for (let index=0;index<pending.length;index++) {
    const id=pending[index];
    if(visited.has(id))continue;
    visited.add(id);
    for(const part of snapshot.links) {
      if(!part.structural || (part.type==='target'?part.source:part.target)!==id)continue;
      selected.set(part.id,part);
      for(const endpoint of [part.source,part.target])if(!ids.has(endpoint)){ids.add(endpoint);pending.push(endpoint);}
    }
    for(const group of snapshot.sequences || []) {
      if(!group.elements.includes(id) || sequences.includes(group))continue;
      sequences.push(group);
      for(const cell of group.elements)if(!ids.has(cell)){ids.add(cell);pending.push(cell);}
    }
  }
  for(const edge of snapshot.links)if(edge.sequence && ids.has(edge.source) && ids.has(edge.target))selected.set(edge.id,edge);
  return {selectedLinkId:link.id,nodes:snapshot.nodes.filter(node=>ids.has(node.id)),links:[...selected.values()],sequences};
}

// Fixed coordinates keep each row rigid as the surrounding graph settles.
export function arrangeSequences(nodes, sequences, previous = new Map()) {
  const rows = new Map(), members = new Map(), valueOwners = new Map(), byId = new Map(nodes.map(node => [node.id, node]));
  for (const node of nodes) if (node.sequenceFixed) {
    delete node.fx; delete node.fy; delete node.fz; delete node.sequenceFixed;
  }
  function apply(row) {
    row.cells.forEach((node, index) => {
      node.x = node.fx = row.anchor.x + index * row.spacing;
      node.y = node.fy = row.anchor.y; node.z = node.fz = row.anchor.z;
      node.sequenceFixed = true;
    });
    for (const [id,offset] of row.values) {
      const value = byId.get(id);
      value.x = value.fx = row.anchor.x + offset.x;
      value.y = value.fy = row.anchor.y + offset.y;
      value.z = value.fz = row.anchor.z + offset.z;
      value.sequenceFixed = true;
    }
  }
  for (const group of sequences) {
    const cells = group.elements.map(id => byId.get(id)).filter(Boolean);
    if (!cells.length) continue;
    const anchor = previous.get(group.id)?.anchor || { x: cells[0].x || 0, y: cells[0].y || 0, z: cells[0].z || 0 };
    const history = cells.some(node => node.isEventCell);
    const spacing = history ? 36 : 22;
    const row = { anchor, cells, spacing, values:new Map() }; rows.set(group.id, row);
    const occurrences = new Map();
    cells.forEach((node,index) => {
      members.set(node.id,row);
      const id = node.showSequenceCellLabel ? node.sequenceValue?.id : null;
      if (id == null || !byId.has(id) || valueOwners.has(id)) return;
      if (!occurrences.has(id)) occurrences.set(id,[]);
      occurrences.get(id).push(index);
    });
    let valueIndex = 0;
    const length = (cells.length - 1) * spacing;
    const valueSpacing = history ? Math.max(36, ...[...occurrences.keys()].map(id => byId.get(id).label.length * 3.4 + 10)) : 0;
    for (const [id] of occurrences) {
      const x = history ? length / 2 + (valueIndex - (occurrences.size - 1) / 2) * valueSpacing
        : occurrences.size > 1 ? valueIndex * length / (occurrences.size - 1) : length / 2;
      const previousOffset = history ? null : previous.get(group.id)?.values?.get(id);
      row.values.set(id,previousOffset || {x,y:55,z:0});
      valueIndex++;
      valueOwners.set(id,row);
    }
    // Timing is a second VLU facet; keep its Thoughts in a separate nearby row.
    cells.forEach((node,index)=>{
      for(const value of node.sequenceValues||[]){
        if(!value.metadata||!byId.has(value.id)||valueOwners.has(value.id))continue;
        row.values.set(value.id,previous.get(group.id)?.values?.get(value.id)||{x:index*spacing,y:-45,z:0});
        valueOwners.set(value.id,row);
      }
    });
    apply(row);
  }
  return { rows, enforce() { for (const row of rows.values()) apply(row); }, move(id, delta) {
    const row = members.get(id) || valueOwners.get(id); if (!row) return;
    const position = members.has(id) ? row.anchor : row.values.get(id);
    for (const axis of ['x', 'y', 'z']) position[axis] += delta[axis] || 0;
    apply(row);
  } };
}

function graphHelp(container, supplied = {}) {
  const button = supplied.button || document.createElement('button');
  button.innerHTML = '<img src="help-icon.svg" width="20" height="20" alt="" aria-hidden="true" style="display:block">'; button.title = 'Graph help'; button.setAttribute('aria-label', 'Graph help');
  button.setAttribute('aria-haspopup','dialog');
  if (!supplied.button) {

    Object.assign(button.style, { position: 'absolute', right: '12px', top: '12px', zIndex: 5 });
    container.parentElement.append(button);
  }
  // Shared graph Help content. Edit the HTML below; each <li> is one instruction.
  // Backticks allow this HTML template to span multiple lines.
  const html = `
    <ul>
      <li>Click a node to expand or collapse its connections.</li>
      <li>Click an edge to reveal the Relationship and its source, type, and target. Component connectors do not expand.</li>
      <li>Hover over nodes or edges to inspect them in the lower left.</li>
      <li>Drag the background to rotate. Right-drag to pan. Use the mouse wheel or pinch to zoom.</li>
      <li>Drag a node to move it. Sequence elements move together as a rigid row.</li>
      <li>Use Fit view to see everything, or select another root.</li>
    </ul>
  `;
  // A window (lab-window.js), first placed from a corner of the graph (the
  // page's windows.graphHelp; default top right); the graph stays usable.
  const { width = 440, ...place } = { corner: 'top-right', x: 12, y: 12, ...supplied.place };
  const help = createHelpWindow('help-box', 'Graph help', html, { place, width, anchor: container });
  button.onclick = () => help.open();
}

async function createGraphView(container, {
  getRootIds = () => new Set(),
  onNodeClick = () => {}, onLinkClick = () => {}, onInspect = () => {},
  onNodeDragEnd = () => {}, onSettled = () => {}, onViewChange = () => {},
  labels = true,
  colors = {}
} = {}) {
  if (typeof ForceGraph3D === 'undefined') throw new Error('The 3D graph library did not load. Check your connection and reload.');
  const { default: SpriteText } = await import('./external/three-spritetext-1.10.0.mjs');
  const { Sprite, SpriteMaterial, CanvasTexture } = await import('./external/three.module.min.js');
  // Color the color Thoughts themselves, never sequence cells (whose displayed
  // labels may borrow the names of their VLU targets).
  const thoughtColors={red:'#db3838',orange:'#ed8b23',yellow:'#f3d840',green:'#339d55',blue:'#397ddd',purple:'#9750c6',brown:'#94603d',pink:'#ee9ebd',white:'#f5f5f5',black:'#202020',gray:'#888888'};
  const palette = { background: '#090018', text: '#f3eef9', root: '#efbd64', node: '#58adfe',
    expanded: '#62d5be', relationship: '#ba8aef', edge: '#819ac2', connector: '#b28adc',
    clickableArrow: '#ffffff', linkLabel: '#ffffff', linkLabelBackground: '#2b1b44e6', ...colors };
  let showLabels = labels;
  let hoveredNode = null, hoveredLink = null;
  const sprites = new Map();
  let layout = arrangeSequences([], []);
  function makeLabel(node) {
    const sprite = new SpriteText(node.label);
    sprite.color = palette.text; sprite.textHeight = 5; sprite.center.y = -0.8;
    sprite.backgroundColor = palette.background + 'dd'; sprite.padding = 1;
    sprite.renderOrder = 10;
    sprite.material.depthWrite = false;
    sprite.material.depthTest = false;
    // Labels can overlap edges. They must not intercept the edge's pointer hit.
    sprite.raycast = () => {};
    sprites.set(node.id, sprite);
    return sprite;
  }
  // Tablets and phones have no hover, so a Relationship's type is written at
  // the middle of its line. NXT links between sequence cells stay unlabeled: there
  // are many of them and the row layout already shows their order. The label
  // is part of the link, so tapping it expands the Relationship like the line.
  const labelsLink = link => !link.structural && !link.sequence && Boolean(link.type);
  function makeLinkLabel(link) {
    const sprite = new SpriteText(link.type);
    sprite.color = palette.linkLabel; sprite.textHeight = 4.2;
    // A lighter, rounded tag, so it reads as a label on the line, not a gap in it.
    sprite.backgroundColor = palette.linkLabelBackground; sprite.padding = [1.4, .6]; sprite.borderRadius = 1.6;
    sprite.renderOrder = 9;
    sprite.material.depthWrite = false;
    sprite.material.depthTest = false;
    return sprite;
  }
  function placeLinkLabel(sprite, { start, end }, link) {
    if (!sprite) return;  // unlabeled links come here too
    const middle = link.__curve ? link.__curve.getPoint(.5)
      : { x: (start.x + end.x) / 2, y: (start.y + end.y) / 2, z: (start.z + end.z) / 2 };
    sprite.position.set(middle.x, middle.y, middle.z);
  }
  const linkObject = link => showLabels && labelsLink(link) ? makeLinkLabel(link) : null;
  // The library's default controls handle the synthetic touch release emitted
  // after node dragging; orbit controls can treat it as a missing touch pointer.
  const graph = new ForceGraph3D(container, { controlType: 'trackball' })
    .backgroundColor(palette.background).showNavInfo(false).nodeRelSize(6).nodeOpacity(1)
    .nodeColor(node => (!node.sequenceValue && !node.isRelationship && thoughtColors[node.label]) || (getRootIds().has(node.id) ? palette.root : node.isRelationship ? palette.relationship : node.expanded ? palette.expanded : palette.node))
    .nodeThreeObject(node => showLabels && !node.sequenceValue ? makeLabel(node) : null).nodeThreeObjectExtend(true)
    .nodeLabel(() => '').linkLabel(() => '')
    .linkColor(link => link.highlighted ? '#ff7a18' : link.structural || link.eventSequence ? palette.connector : palette.edge)
    .linkOpacity(.95).linkWidth(link => {
      if (link.structural) return 1.5;
      if (!Number.isFinite(link.weight)) return 2;
      // Keep weak connections visible and cap width outside the usual 0–1 range.
      return 1 + 2 * Math.min(1, Math.max(0, link.weight));
    })
    .linkCurvature(link => link.curvature || 0).linkHoverPrecision(8)
    // Arrows are white, so direction reads against every line color. A slightly larger
    // arrow marks a line that expands when clicked; a component connector's is smaller.
    .linkDirectionalArrowLength(link => link.structural ? 9 : 12).linkDirectionalArrowRelPos(.78)
    .linkDirectionalArrowColor(() => palette.clickableArrow)
    .linkThreeObject(linkObject).linkThreeObjectExtend(true).linkPositionUpdate(placeLinkLabel)
    .showPointerCursor(object => Boolean(object) && !object.structural && !object.isEvent)
    // Let the library finish its pointer/drag cleanup before a page changes
    // graph data or resizes the canvas in response to a click.
    .onNodeClick((node, event) => routeClick(event))
    .onLinkClick((link, event) => routeClick(event))
    .onBackgroundClick(event => routeClick(event))
    .onNodeHover(node => { hoveredNode = node; if (node || !hoveredLink) onInspect(node?.description || node?.label || ''); })
    .onLinkHover(link => { hoveredLink = link; if (link || !hoveredNode) onInspect(link?.notation || ''); })
    .onNodeDrag((node, delta) => layout.move(node.id, delta))
    .onNodeDragEnd(node => { layout.enforce(); onNodeDragEnd(node); })
    .onEngineTick(() => layout.enforce()).cooldownTicks(60).onEngineStop(onSettled);
  // Halos follow the playing sequence cell and its VLU value.
  // Each attaches to its rendered node so dragging/rotation cannot detach it. They
  // never participate in pointer picking, and run only during playback.
  const haloCanvas=document.createElement('canvas');haloCanvas.width=haloCanvas.height=128;
  const context=haloCanvas.getContext('2d'),gradient=context.createRadialGradient(64,64,0,64,64,64);
  gradient.addColorStop(0,'rgba(255,200,80,0)');
  gradient.addColorStop(.38,'rgba(255,200,80,0)');
  gradient.addColorStop(.48,'rgba(255,255,230,1)');
  gradient.addColorStop(.57,'rgba(255,185,50,.85)');
  gradient.addColorStop(1,'rgba(255,150,30,0)');
  context.fillStyle=gradient;context.fillRect(0,0,128,128);
  const haloMaterial=new SpriteMaterial({map:new CanvasTexture(haloCanvas),transparent:true,depthTest:false,depthWrite:false});
  const halos=[];
  function haloAt(index) {
    if(!halos[index]){const halo=new Sprite(haloMaterial);halo.scale.set(34,34,1);halo.renderOrder=9;halo.raycast=()=>{};halos[index]=halo;}
    return halos[index];
  }
  let playbackIds=[],haloFrame;
  // Accepts one id or several (e.g. a sequence cell and its VLU value), all
  // highlighted at once.
  function setPlayback(ids) {
    playbackIds=(Array.isArray(ids)?ids:[ids]).filter(id=>id!==null&&id!==undefined);
    cancelAnimationFrame(haloFrame);for(const halo of halos)halo.removeFromParent();
    if(!playbackIds.length)return;
    const follow=()=>{
      const nodes=graph.graphData().nodes;
      playbackIds.forEach((id,index)=>{
        const halo=haloAt(index),object=nodes.find(node=>node.id===id)?.__threeObj;
        if(object&&halo.parent!==object){halo.removeFromParent();object.add(halo);}
        halo.visible=!!object;
      });
      haloFrame=requestAnimationFrame(follow);
    };
    follow();
  }
  graph.controls().addEventListener('start', onViewChange);
  // Hidden turntable for screen recordings: Ctrl+Alt+R toggles a slow orbit of
  // the camera about the screen's vertical axis through the view's center.
  // Undocumented in the UI on purpose. From the console, uksSpin(degreesPerSecond)
  // sets the speed (0 stops).
  let spinRate = 0, spinFrame = 0, spinLast = 0;
  function spin(now) {
    const seconds = Math.min(.1, (now - spinLast) / 1000); spinLast = now;
    const camera = graph.camera(), target = graph.controls().target;
    const offset = camera.position.clone().sub(target).applyAxisAngle(camera.up.clone().normalize(), spinRate * Math.PI / 180 * seconds);
    camera.position.copy(target).add(offset); camera.lookAt(target);
    spinFrame = requestAnimationFrame(spin);
  }
  function setSpin(degreesPerSecond) {
    spinRate = degreesPerSecond; cancelAnimationFrame(spinFrame);
    if (spinRate) { spinLast = performance.now(); spinFrame = requestAnimationFrame(spin); }
  }
  const spinners = (window.__uksSpinners ||= new Set()); spinners.add(setSpin);
  window.uksSpin ||= degreesPerSecond => { window.__uksSpinRate = degreesPerSecond; for (const set of spinners) set(degreesPerSecond); };
  if (!window.__uksSpinKey) {
    window.__uksSpinKey = true;
    window.addEventListener('keydown', event => {
      if (!(event.ctrlKey && event.altKey && event.code === 'KeyR')) return;
      event.preventDefault(); window.uksSpin(window.__uksSpinRate ? 0 : 4);
    });
  }
  const centeringForce = graph.d3Force('center');
  const ordinaryLinkStrength = graph.d3Force('link').strength();
  graph.d3Force('link').distance(link => link.sequenceReferrer ? 40 : 65)
    .strength(link => link.sequenceReferrer ? 1 : ordinaryLinkStrength(link));
  graph.d3Force('charge').strength(-110);

  function routeClick(event) {
    // The library dispatches clicks against its last rendered hover target.
    // A quick move-and-click can otherwise expand the previous node, or be
    // treated as background. Let the next frame resolve the current pointer.
    requestAnimationFrame(() => {
      if (hoveredNode) onNodeClick(hoveredNode, event);
      else if (hoveredLink) onLinkClick(hoveredLink, event);
    });
  }

  function fit(duration = 400, padding = 65) {
    const nodes = graph.graphData().nodes.filter(node => Number.isFinite(node.x) && Number.isFinite(node.y) && Number.isFinite(node.z));
    if (!nodes.length) return;
    const bounds = axis => [Math.min(...nodes.map(node => node[axis])), Math.max(...nodes.map(node => node[axis]))];
    const [xmin, xmax] = bounds('x'), [ymin, ymax] = bounds('y'), [zmin, zmax] = bounds('z');
    const center = { x: (xmin + xmax) / 2, y: (ymin + ymax) / 2, z: (zmin + zmax) / 2 };
    const aspect = Math.max(.2, container.clientWidth / Math.max(1, container.clientHeight));
    const halfFov = (graph.camera().fov || 50) * Math.PI / 360;
    const labelWidth = showLabels ? Math.max(...nodes.map(node => node.label.length * 2.8), 20) : 20;
    let distance, direction = { x: 0, y: 0, z: 1 };
    if (nodes.length === 1) {
      // Node centers have zero extent here. Keep both sphere and label readable.
      distance = Math.max(200, labelWidth / (2 * Math.tan(halfFov) * aspect) * 1.4);
    } else {
      // Fit numerical node positions, not rendered meshes: the mesh update may
      // still be pending immediately after graphData changes on a fresh page.
      const minimumSide = Math.max(1, Math.min(container.clientWidth, container.clientHeight));
      const usable = Math.max(.5, 1 - 2 * Math.min(padding, minimumSide / 4) / minimumSide);
      const camera = graph.camera().position, target = graph.controls().target;
      const delta = { x: camera.x - target.x, y: camera.y - target.y, z: camera.z - target.z };
      const length = Math.hypot(delta.x, delta.y, delta.z);
      if (Number.isFinite(length) && length > 0) direction = { x: delta.x / length, y: delta.y / length, z: delta.z / length };
      // Fit the actual camera-facing extents. A bounding sphere around the
      // entire 3D diagonal wastes space, particularly in a wide graph pane.
      graph.camera().updateMatrixWorld();
      const basis = graph.camera().matrixWorld.elements;
      const vertical = Math.tan(halfFov) * usable, horizontal = vertical * aspect;
      distance = Math.max(200, ...nodes.map(node => {
        const x = node.x - center.x, y = node.y - center.y, z = node.z - center.z;
        const side = x * basis[0] + y * basis[1] + z * basis[2];
        const up = x * basis[4] + y * basis[5] + z * basis[6];
        const depth = x * direction.x + y * direction.y + z * direction.z;
        const text = showLabels ? Math.min(node.label.length * 1.4, 100) : 8;
        return depth + Math.max((Math.abs(side) + text + 8) / horizontal, (Math.abs(up) + 16) / vertical);
      }));
    }
    graph.cameraPosition({ x: center.x + direction.x * distance, y: center.y + direction.y * distance, z: center.z + direction.z * distance }, center, duration);
  }
  // Resize at most once per frame, and only for a real change. A hidden panel
  // (a tab behind another) measures 0; keep the last size.
  let resizeFrame = 0;
  const observer = new ResizeObserver(() => {
    cancelAnimationFrame(resizeFrame);
    resizeFrame = requestAnimationFrame(() => {
      const width = container.clientWidth, height = container.clientHeight;
      if (!width || !height || width === graph.width() && height === graph.height()) return;
      graph.width(width).height(height);
      if (graph.graphData().nodes.length === 1) fit(0);
    });
  });
  observer.observe(container);
  return {
    graph, fit, setPlayback,
    cameraState() {
      const position=graph.camera().position, target=graph.controls().target, up=graph.camera().up;
      return {position:{x:position.x,y:position.y,z:position.z},target:{x:target.x,y:target.y,z:target.z},up:{x:up.x,y:up.y,z:up.z}};
    },
    restoreCamera(state) {
      const valid=value=>value && ['x','y','z'].every(axis=>Number.isFinite(value[axis]));
      if (!valid(state?.position) || !valid(state?.target)) return;
      if (valid(state.up)) graph.camera().up.set(state.up.x,state.up.y,state.up.z);
      graph.cameraPosition(state.position,state.target,0);
    },
    resetLayout() { layout=arrangeSequences(graph.graphData().nodes,[]); },
    setData(data) {
      const lanes = new Map();
      const sequenceStarts = new Set((data.sequences || []).map(row => row.elements[0]));
      const sequenceCells = new Set((data.sequences || []).flatMap(row => row.elements));
      const eventCells = new Set(data.nodes.filter(node => node.isEventCell).map(node => node.id));
      for (const link of data.links) {
        const source = typeof link.source === 'object' ? link.source.id : link.source;
        const target = typeof link.target === 'object' ? link.target.id : link.target;
        link.sequenceReferrer = sequenceStarts.has(target) && !sequenceCells.has(source);
        link.eventSequence = link.sequence && eventCells.has(source) && eventCells.has(target);
        const key = JSON.stringify([source, target].sort());
        const lane = lanes.get(key) || 0;
        link.curvature = source === target ? .5 + lane * .18 : lane * .18;
        lanes.set(key, lane + 1);
      }
      const ids = new Set(data.nodes.map(node => node.id));
      for (const id of sprites.keys()) if (!ids.has(id)) sprites.delete(id);
      for (const node of data.nodes) {
        const sprite = sprites.get(node.id);
        if (sprite && sprite.text !== node.label) sprite.text = node.label;
      }
      layout = arrangeSequences(data.nodes, data.sequences || [], layout.rows);
      // A fixed row cannot follow the centering force. Letting that force move
      // only free nodes pushes the referrer far away to balance the row's mass.
      graph.d3Force('center', layout.rows.size ? null : centeringForce);
      graph.graphData({ nodes: data.nodes, links: data.links });
    },
    setLabels(visible) {
      showLabels = visible;
      sprites.clear();
      graph.nodeThreeObject(node => showLabels && !node.sequenceValue ? makeLabel(node) : null);
      graph.linkThreeObject(linkObject);
      if (graph.graphData().nodes.length === 1) fit();
    }
  };
}

// A showOnly pattern: '[source->type->target]' (?? matches anything; → accepted) or a lone Thought.
function parsePattern(text) {
  const match = /^\[([^\[\]]+?)->([^\[\]]+?)->([^\[\]]+)\]$/.exec(String(text).replace(/→/g, '->').trim());
  return match ? { source: match[1].trim(), type: match[2].trim(), target: match[3].trim() } : { thought: String(text).trim() };
}

// What a focused view shows of a packet: the links the patterns match, their ends, the lone
// Thoughts named, and the rows (with NXT and VLU) of any sequence cell among them.
export function focusedPacket(packet, patterns) {
  const same = (id, label) => label === '??' || String(id).toLowerCase() === label.toLowerCase();
  const links = packet.links.filter(link => !link.structural && !link.sequence && patterns.some(p => !p.thought &&
    p.type.toLowerCase() === String(link.type).toLowerCase() && same(link.source, p.source) && same(link.target, p.target)));
  const keep = new Set(links.flatMap(link => [link.source, link.target]));
  for (const p of patterns) if (p.thought) for (const node of packet.nodes) if (same(node.id, p.thought)) keep.add(node.id);
  const rows = (packet.sequences || []).filter(row => row.elements.some(id => keep.has(id)));
  const cells = new Set(rows.flatMap(row => row.elements));
  for (const id of cells) keep.add(id);
  for (const link of packet.links) if (!link.structural && cells.has(link.source) &&
    (link.sequence && cells.has(link.target) || link.type === 'VLU')) { links.push(link); keep.add(link.target); }
  return { roots: [], root: null, nodes: packet.nodes.filter(node => keep.has(node.id)), links: [...new Set(links)], sequences: rows };
}

// Reusable UKS explorer: owns graph snapshots, root selection, expansion,
// refresh, layout state, and rendering. Demo engines only supply preset seeds.
export async function createUKSGraph(container, {
  request, root = 'Thought', colors, labels = true, help, alwaysShowSequenceValues = false,
  perform = action => action(), onChange = () => {}, onInspect = () => {},
  // onRoot(label): the graph's one root, or null when it has none or several (a focused view).
  onRoot = () => {}, onError = () => {}, onDrag = () => {}
}) {
  const expansions = new Map(), positions = new Map(), pending = new Set(), collapsed = new Set(), collapsedSnapshots = new Map();
  let seeds = [], aliases = new Map(), rootSnapshot = null, rootId = null;
  let rootIds = new Set(), expandRoots = false, showSequenceValues = false, evidenceSnapshot = null, highlightedLinks = new Set();
  let highlightUntil = 0, highlightTimer;
  // A focused view (showOnly): exactly the relationships its patterns match. Clicks expand
  // from there as in any view; the next step's showOnly starts clean again.
  let focus = null;
  graphHelp(container, help);
  let rootLabel = root, customRoot = false, signature = '', generation = 0, fitPending = false;
  let view;
  // === WEB SERVICE: GET /api/thoughts?include=graph — graph nodes, Relationships, and VLU/NXT sequence structure for the requested Thoughts. ===
  // Returns {thoughts, missing, graph}: one combined packet, or with separate one packet per Thought (thoughts[i].graph).
  async function read(labels, { expand = false, separate = false, sequenceValues = false } = {}, automatic = false) {
    const parameters = new URLSearchParams([...labels.map(label => ['labels', label]), ['include', 'graph'],
      ['expand', String(expand)], ['separate', String(separate)], ['sequenceValues', String(sequenceValues || alwaysShowSequenceValues)]]);
    return request('/api/thoughts?' + parameters, { automatic, signal: AbortSignal.timeout(15000) });
  }
  // One Thought's packet; a missing Thought is a 404 error, as for other lookups.
  async function readThought(label, options = {}, automatic = false) {
    const data = await read([label], options, automatic);
    if (data.missing.length) throw Object.assign(new Error('That Thought is not available in this demo.'), { status: 404 });
    return data.graph;
  }
  // The focused view's packet: read the Thoughts the patterns name, keep what they match.
  async function readFocus(patterns, automatic = false) {
    const labels = [...new Set(patterns.flatMap(p => p.thought ? [p.thought] : [p.source, p.target]).filter(l => l !== '??'))];
    const packet = labels.length ? (await read(labels, { expand: true, sequenceValues: true }, automatic)).graph
      : { nodes: [], links: [], sequences: [] };
    return focusedPacket(packet, patterns);
  }
  // In a focused view, nodes stay where the first layout put them, so a link that changes
  // target (a1's REF) visibly moves among fixed Thoughts. A node that appears later is laid
  // out among the pinned ones, then pinned too.
  function pinFocused() {
    if (!focus) return;
    for (const node of positions.values()) if (!node.sequenceFixed && Number.isFinite(node.x)) {
      node.fx = node.x; node.fy = node.y; node.fz = node.z; node.focusPinned = true;
    }
  }
  function unpinAll() {
    for (const node of positions.values()) if (node.focusPinned) {
      delete node.fx; delete node.fy; delete node.fz; delete node.focusPinned;
    }
  }
  async function dispatch(action) {
    try { await perform(action); } catch (error) { onError(error); }
  }
  function render(fit = false) {
    const inputs = focus ? [focus.snapshot]
      : [...(rootSnapshot ? [rootSnapshot] : []), ...(evidenceSnapshot ? [evidenceSnapshot] : []), ...collapsedSnapshots.values(), ...(!customRoot ? seeds : [])];
    const { nodes, links, active, sequences } = composeGraph(inputs, expansions, focus ? new Map() : aliases, collapsed);
    for (const id of expansions.keys()) if (!active.has(id)) expansions.delete(id);
    for (const link of links.values()) link.highlighted = highlightedLinks.has(link.id) ||
      link.structural && (highlightedLinks.has(link.source) || highlightedLinks.has(link.target));
    const nextSignature = JSON.stringify({ roots: [...rootIds], sequences, nodes: [...nodes.values()], links: [...links.values()] });
    if (nextSignature !== signature) {
      signature = nextSignature;
      let index = 0;
      const rendered = [...nodes.values()].map(node => {
        let existing = positions.get(node.id);
        if (existing) Object.assign(existing, node);
        else {
          const angle = index / Math.max(2, nodes.size) * Math.PI * 2;
          existing = { ...node, x: Math.cos(angle) * 75, y: Math.sin(angle) * 75, z: 0 };
        }
        index++; return existing;
      });
      positions.clear(); for (const node of rendered) positions.set(node.id, node);
      view.setData({ nodes: rendered, links: [...links.values()], sequences });
      if (fit) { fitPending = true; view.graph.d3ReheatSimulation(); }
    }
    if (fit) view.fit(350);
    onChange({ nodes: [...nodes.values()], nodeCount: nodes.size, edgeCount: links.size, expandedCount: active.size, rootId });
  }
  async function expand(id, expectedRelationship = false) {
    if (pending.has(id)) return false;
    const version = generation;
    pending.add(id);
    try {
      const data = await readThought(id, { expand: true });
      if (version !== generation) return false;
      if (expectedRelationship && (!data.nodes.find(node => node.id === id)?.isRelationship || !data.links.some(link => link.structural)))
        throw new Error('The selected edge did not resolve to a Relationship Thought.');
      collapsed.delete(id);collapsedSnapshots.delete(id);
      expansions.set(id, data);
      render(true);
    } finally { pending.delete(id); }
  }
  async function toggleNode(node) {
    onInspect(node.description || node.label);
    if (node.isEvent) return false;
    if (node.isRelationship && node.hasComponents) {
      collapsed.add(node.id);
      if(expansions.has(node.id))collapsedSnapshots.set(node.id,expansions.get(node.id));
      expansions.delete(node.id);render(true);
    } else if (expansions.has(node.id)) { expansions.delete(node.id); render(true); }
    else return expand(node.id, node.isRelationship);
  }
  async function toggleEdge(link) {
    onInspect(link.notation);
    if (link.structural) return false;
    return expand(link.id, true);
  }
  view = await createGraphView(container, {
    getRootIds: () => rootIds, colors, labels,
    onNodeClick: node => dispatch(() => toggleNode(node)),
    onLinkClick: link => dispatch(() => toggleEdge(link)),
    onInspect, onNodeDragEnd: onDrag,
    onViewChange: () => { fitPending = false; },
    onSettled: () => { pinFocused(); if (fitPending) { fitPending = false; view?.fit(); } }
  });
  return {
    read, readThought,
    getState() {
      return {roots:[...rootIds],rootLabel,customRoot,expandRoots,showSequenceValues,expanded:[...expansions.keys()],collapsed:[...collapsed],
        positions:[...positions.values()].map(({id,x,y,z})=>({id,x,y,z})),camera:view.cameraState()};
    },
    async restoreState(state) {
      if (!state || !Array.isArray(state.roots)) return;
      const version=++generation; focus=null; unpinAll();
      const ids=state.roots.filter(isLabel).slice(0,256);
      if (!ids.length && state.roots.length) return;
      const data=ids.length ? (await read(ids,{expand:!!state.expandRoots,sequenceValues:!!state.showSequenceValues})).graph
        : {roots:[],root:null,nodes:[],links:[],sequences:[]};
      if (version!==generation) return;
      rootSnapshot=data; rootIds=new Set(data.roots); rootId=data.root;
      rootLabel=typeof state.rootLabel==='string'?state.rootLabel:rootLabel;
      customRoot=!!state.customRoot; expandRoots=!!state.expandRoots; showSequenceValues=!!state.showSequenceValues;
      expansions.clear();collapsed.clear();collapsedSnapshots.clear();
      for(const id of Array.isArray(state.collapsed)?state.collapsed:[])if(isLabel(id))collapsed.add(id);
      const expanded=[...new Set([...(Array.isArray(state.expanded)?state.expanded.filter(isLabel):[]),...collapsed])];
      for(let offset=0;offset<expanded.length;offset+=graphBatchSize) {
        const packet=await read(expanded.slice(offset,offset+graphBatchSize),{expand:true,separate:true,sequenceValues:showSequenceValues});
        if(version!==generation)return;
        for(const snapshot of packet.thoughts.map(thought=>thought.graph))(collapsed.has(snapshot.root)?collapsedSnapshots:expansions).set(snapshot.root,snapshot);
      }
      view.resetLayout(); positions.clear();
      for(const node of Array.isArray(state.positions)?state.positions:[]) {
        if(isLabel(node.id)&&['x','y','z'].every(axis=>Number.isFinite(node[axis])))positions.set(node.id,{...node});
      }
      fitPending=false; signature=''; render(); view.restoreCamera(state.camera);
      onRoot(rootIds.size===1 ? rootLabel : null);
    },
    async loadRoot(label, { showPresets = false } = {}) {
      if (!label.trim()) return false;
      const version = ++generation; focus = null; unpinAll();
      const data = await readThought(label.trim());
      if (version !== generation) return false;
      expandRoots = false; showSequenceValues = false; evidenceSnapshot = null; highlightedLinks.clear();
      rootLabel = label.trim(); rootId = data.root; rootIds = new Set(data.roots || [data.root]); rootSnapshot = data;
      customRoot = !showPresets; expansions.clear(); collapsed.clear(); collapsedSnapshots.clear();
      onRoot(rootLabel); onInspect('');
      render(true);
    },
    // Show exactly these relationships and Thoughts, and nothing else (Lab 5):
    //   '[Fido->is-a->dog]'  that relationship; types match exactly, so REF never matches REF.!
    //   '[a1->REF->??]'      ?? matches any source or target: whatever a1 points at now
    //   'cat'                a Thought by itself
    // A sequence cell shown brings its whole row and the row's values. A pattern that
    // matches nothing yet shows nothing until the relationship exists (refresh rereads).
    // Clicks expand as elsewhere; nodes are pinned once laid out (pinFocused); loading any
    // other view ends the focus.
    async showOnly(patterns, { fit = true } = {}) {
      const version = ++generation;
      const parsed = patterns.map(parsePattern);
      const snapshot = await readFocus(parsed);
      if (version !== generation) return false;
      unpinAll();
      focus = { patterns: parsed, snapshot };
      expandRoots = false; showSequenceValues = true; evidenceSnapshot = null; highlightedLinks.clear();
      rootSnapshot = null; rootId = null; rootIds = new Set(); customRoot = true;
      expansions.clear(); collapsed.clear(); collapsedSnapshots.clear();
      onRoot(null); onInspect('');
      render(fit);
    },
    async loadThoughts(values, { expand = false, sequenceValues = false } = {}) {
      const version = ++generation; focus = null; unpinAll();
      const data = !values.length ? {roots:[],root:null,nodes:[],links:[],sequences:[]}
        : (await read(values,{expand,sequenceValues})).graph;
      if (version !== generation) return false;
      expandRoots = expand; showSequenceValues = sequenceValues; evidenceSnapshot = null; highlightedLinks.clear();
      rootSnapshot = data; rootId = data.root; rootIds = new Set(data.roots);
      customRoot = true; expansions.clear(); collapsed.clear(); collapsedSnapshots.clear();
      if (data.roots.length === 1) {
        rootLabel = data.root || rootLabel;
        onRoot(rootLabel); onInspect('');
      } else onRoot(null);
      render(true);
    },
    async setEvidence(attributes = [], {fit = false, automatic = false} = {}) {
      const version = generation;
      const ids = [...new Set(attributes.flatMap(row => row.evidenceThoughtIds || []))];
      const selectedLinks = new Set(attributes.flatMap(row => row.evidenceLinkIds || []));
      const packets = [];
      for (let offset = 0; offset < ids.length; offset += graphBatchSize) {
        packets.push((await read(ids.slice(offset,offset+graphBatchSize),{expand:true}, automatic)).graph);
      }
      if (version !== generation) return;
      const links = packets.flatMap(packet => packet.links).filter(link => selectedLinks.has(link.id));
      const endpoints = new Set(links.flatMap(link => [link.source,link.target]));
      evidenceSnapshot = {nodes:packets.flatMap(packet => packet.nodes).filter(node => endpoints.has(node.id)),links};
      if (!automatic) {
        highlightUntil = Date.now() + 2000;
        clearTimeout(highlightTimer);
        highlightTimer = setTimeout(() => { highlightedLinks.clear(); render(); },2000);
      }
      highlightedLinks = Date.now() < highlightUntil ? selectedLinks : new Set();
      render(fit);
    },
    setPresets(snapshots, presetLabels = new Map(), { show = false, fit = false } = {}) {
      if(show) {
        const existing=new Set(seeds.map(snapshot=>snapshot.selectedLinkId));
        for(const snapshot of snapshots)if(snapshot.selectedLinkId!=null && !existing.has(snapshot.selectedLinkId))
          for(const link of snapshot.links)if(link.structural){const id=link.type==='target'?link.source:link.target;collapsed.delete(id);collapsedSnapshots.delete(id);}
      }
      seeds = snapshots; aliases = presetLabels;
      if (show) customRoot = false;
      const rootNode = seeds.flatMap(snapshot => snapshot.nodes).find(node => node.id.toLowerCase() === rootLabel.toLowerCase());
      if (!customRoot && rootNode && rootIds.size <= 1) { rootId = rootNode.id; rootIds = new Set([rootId]);
        if (!rootSnapshot?.nodes.some(node => node.id === rootId)) rootSnapshot = { nodes: [rootNode], links: [] }; }
      render(fit);
    },
    async refresh({ automatic = false, fit = false } = {}) {
      if (pending.size) return;
      const version = generation;
      if (focus) {
        const snapshot = await readFocus(focus.patterns, automatic);
        if (version !== generation || !focus) return;
        // Something appeared or went: fit the view to what is shown now.
        const ids = snapshot => snapshot.nodes.map(node => node.id).sort().join('\n');
        if (ids(snapshot) !== ids(focus.snapshot)) fit = true;
        focus.snapshot = snapshot;
      }
      else if (rootIds.size) {
        const data = (await read([...rootIds],{expand:expandRoots,sequenceValues:showSequenceValues}, automatic)).graph;
        if (version !== generation) return;
        rootSnapshot = data; rootId = data.root; rootIds = new Set(data.roots);
      }
      const ids = [...new Set([...expansions.keys(),...collapsedSnapshots.keys()])];
      for (let offset = 0; offset < ids.length; offset += graphBatchSize) {
        const data = await read(ids.slice(offset,offset+graphBatchSize),{expand:true,separate:true,sequenceValues:showSequenceValues}, automatic);
        if (version !== generation) return;
        for (const id of data.missing) {
          expansions.delete(id);collapsedSnapshots.delete(id);collapsed.delete(id);

        }
        for (const snapshot of data.thoughts.map(thought => thought.graph)) {
          if (expansions.has(snapshot.root)) expansions.set(snapshot.root, snapshot);
          if (collapsedSnapshots.has(snapshot.root)) collapsedSnapshots.set(snapshot.root,snapshot);

        }
      }
      render(fit);
    },
    setPlayback: id => view.setPlayback(id),
    fit: () => view.fit(),
    setLabels: visible => view.setLabels(visible)
  };
}
