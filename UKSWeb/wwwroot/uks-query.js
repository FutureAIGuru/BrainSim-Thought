// Reusable query controls and result panes. Demo pages supply selectable content.
import { showFloating, placeFrom } from './floating-window.js?v=20261203-panel2';
import { createComboBox } from './combo-box.js?v=20261203-combo';
// Navigation guide:
//   render()                 builds Show Attributes / search controls.
//   openAttributeDialog()    builds Thought Manager; includes a visual row map.
//   execute()                calls UKS queries and fills the result panes.
//   createComponent()        maps names in a page's choices list to these controls.
// Visible wording is beside the element creation; dialog placement is in its
// LAYOUT ASSEMBLY block. Corresponding CSS is grouped under #attribute-box.
export function createQueryPanel({ request, graph, perform, config, feedback, onSubject = () => {}, onStoreChange = async () => {}, placeEditor, controls:controlHost, results:resultHost, dialog:dialogHost }) {
  const controls = controlHost || document.querySelector('#query-controls');
  const results = resultHost || document.querySelector('#query-results');
  const dialog = dialogHost || document.querySelector('#attribute-box');
  const parts = new Map();
  // Candidate searches and subject inspection can coexist in one step.
  const resultPanes = new Map([
    ['attributes', results],
    ['candidates', controlHost ? results.cloneNode(false) : results]
  ]);
  if (controlHost) resultPanes.get('candidates').setAttribute('aria-label', 'Candidate results');
  const resultSources = new Map(), lastQueries = new Map();
  const selected = new Map();
  const attributes = [...config.attributes];
  let mode = 'attributes', subject = '', lastQuery = null, searchTimer;
  let fixedAttributeQuery = null;
  // A selector's starting value (spec.value) is applied once per spec, not on
  // every re-render, so the reader can still clear it. With spec.query it is
  // also queried when the step opens (activate).
  const appliedStartValues = new WeakSet();
  let startQuery = null;
  const placeholder = stream => element('p', stream === 'candidates' ? 'Select attributes to find likely candidates.' : 'Choose a Thought to see its attributes.');
  const key = attribute => JSON.stringify([attribute.relationshipType, attribute.target]);
  function element(tag, text, className) {
    const node = document.createElement(tag); if (text !== undefined) node.textContent = text;
    if (className) node.className = className; return node;
  }
  function select(values, label, value) {
    const field = element('label', label), input = document.createElement('select');
    input.setAttribute('aria-label',label);
    for (const item of values) { const option = element('option', item); option.value = item; input.append(option); }
    if (value) input.value = value;
    field.append(input); return {field,input};
  }
  function button(text, action) {
    const node = element('button', text); node.type = 'button'; node.onclick = () => perform(action); return node;
  }
  const formatWeight = value => Number.isFinite(value) ? Number(value.toFixed(3)).toString() : '—';
  function notation(row) { return `[${row.source} → ${row.relationshipType} → ${row.target}]`; }
  function attributeDetails(rows) {
    const list = element('ul', undefined, 'attribute-details');
    for (const row of rows) {
      const item = element('li', `[... → ${row.relationshipType} → ${row.target}]`);
      if (row.details?.length) item.append(attributeDetails(row.details));
      list.append(item);
    }
    return list;
  }
  function showAttributes(data, title = data.label, differences = new Set(), output = results) {
    const section = element('section'), heading = element('h3', title);
    section.append(heading);
    if (!data.attributes.length) section.append(element('p', 'No effective attributes.'));
    const list = element('ul');
    const rows = [...data.attributes].sort((a,b) => Number(differences.has(b.target))-Number(differences.has(a.target)));
    rows.push(...(data.suppressed || []).map(row => ({ ...row, suppressed: true })));
    rows.push(...(data.rules || []));
    for (const row of rows) {
      const item = element('li', undefined, 'attribute-tree-item');
      if (differences.has(row.target)) item.classList.add('attribute-difference');
      const detail = button(notation(row), async () => {
        const inspected = lastQueries.get('attributes');
        if (inspected) inspected.evidenceKey = JSON.stringify([row.source,row.relationshipType,row.target]);
        await graph.setEvidence([row], {fit:true});
        feedback(row.conditionalRule ? 'Orange highlights the stored rule.' :
          row.suppressed ? 'Orange highlights the suppressed stored relationship.' :
          row.evidenceLinkIds?.length ? 'Orange relationships show a stored supporting route for 2 seconds.' : 'No stored supporting route is available for this computed result.');
      });
      detail.className = 'result-notation result-link';
      detail.title = row.suppressed ? 'Highlight this stored relationship' : 'Highlight supporting relationships';
      const inherited = row.depth > 0;
      const origin = row.suppressed ? 'Suppressed' : inherited ? `${row.inheritedFrom || 'ancestor'} · ${row.depth} hop${row.depth === 1 ? '' : 's'}` : 'Direct';
      const label = row.conditionalStatus || origin;
      const metadata = element('small',`${label} · weight ${formatWeight(row.weight)}`,row.conditionalRule || row.suppressed ? '' : inherited ? 'inherited' : 'direct');
      metadata.title = row.conditionalRule ? 'The current facts do not establish the conclusion' :
        row.conditionalStatus === 'True' ? 'Inferred from the current facts by a rule' :
        row.suppressed ? 'Stored assertion excluded by the UKS query' :
        `${inherited ? 'Inherited from ' + (row.inheritedFrom || 'an ancestor') : 'Stored directly'}; effective Relationship weight ${formatWeight(row.weight)}`;
      const line = element('div', undefined, 'attribute-result-line');
      line.append(detail, metadata);
      item.append(line);
      if (row.details?.length) item.append(attributeDetails(row.details));
      list.append(item);
    }
    section.append(list); output.append(section);
  }
  async function execute(query, { automatic = false, showGraph = true } = {}) {
    const stream = query.mode === 'candidates' ? 'candidates' : 'attributes';
    // A single candidate pane also supports drilling into a candidate. If an
    // attribute-results component is present, keep that inspection separate.
    const paneStream = stream === 'attributes' && mode === 'candidates' && !resultSources.has('attributes') ? 'candidates' : stream;
    const results = resultPanes.get(paneStream), resultSource = resultSources.get(stream);
    let data;
    // An open Thought Manager window doesn't pause refreshes (it is not modal);
    // a focused menu or field does, so a refresh can't close it under the user.
    const paused = () => automatic && document.activeElement?.matches('select,input,textarea');
    if (paused()) return false;
    if (resultSource && query.source && resultSource!==query.source) return false;
    results.classList.remove('comparison-results');
    if (query.mode === 'candidates') {
      if (!query.attributes.length) {
        results.replaceChildren(); lastQueries.delete('candidates');
        if (!resultSources.has('attributes')) lastQueries.delete('attributes');
        if (showGraph && !lastQueries.has('attributes')) await graph.loadThoughts([]);
        feedback('Select attributes to find likely candidates.');return false;
      }
      if (!automatic) feedback('');
      const params = new URLSearchParams({root: config.root});
      for (const attribute of query.attributes) { params.append('types',attribute.relationshipType); params.append('targets',attribute.target); }
      // === WEB SERVICE: GET /api/candidates — search by selected attributes; return ranked candidates and supporting evidence. ===
      data = await request('/api/candidates?' + params, { automatic });
      if (paused()) return false;
      results.replaceChildren(element('h3', 'Likely candidates'));
      if (!data.candidates.length) results.append(element('p', 'No candidates found. Try fewer or different attributes.'));
      const list = element('ul');
      for (const candidate of data.candidates) {
        const row = element('li');
        const inspect = button(candidate.label, async () => {
          subject = candidate.label;onSubject(subject);
          await execute({mode:'attributes',subject:candidate.label,evidenceFilter:candidate.attributes});
        });
        inspect.className='result-link';inspect.title='Show this candidate’s attributes';
        // Earlier servers called the returned search weight "score". Prefer that
        // field when present: their separate "weight" was the Thought's own weight.
        const searchWeight=Number.isFinite(candidate.score) ? candidate.score : candidate.weight;
        const metadata=element('small',`${candidate.matched}/${candidate.total} match · weight ${Number.isFinite(searchWeight) ? searchWeight.toFixed(2) : "—"}`);
        metadata.title='Search weight returned by UKS SearchByAttributes, as displayed in the Windows query dialog.';
        row.append(inspect,metadata);list.append(row);
      }
      results.append(list);
      results.append(element('p', 'Ordered by UKS search weight; these are candidates, not probabilities.', 'query-note'));
      if (showGraph) await graph.loadThoughts(data.candidates.slice(0,32).map(item => item.id), {expand:true});
      await graph.setEvidence(data.candidates.slice(0,32).flatMap(item => item.attributes || []), {fit:showGraph,automatic});
    } else {
      if (!query.subject) return false;
      const labels = [query.subject];
      try {
        // === WEB SERVICE: GET /api/attributes (one per label) — retrieve effective attributes, including inheritance and exceptions. ===
        data = await Promise.all(labels.map(label => {
          const parameters = new URLSearchParams({ label });
          if (query.compareGroup) parameters.set('compareGroup', query.compareGroup);
          return request(`/api/attributes?${parameters}`, { automatic });
        }));
      } catch (error) {
        if (error.status !== 404 || error.code === 'sandbox_unavailable') throw error;
        if (paused()) return false;
        results.replaceChildren(element('h3',query.subject),element('p','No attributes yet. Add a relationship to begin.'));
        if (query.fixedSubject) return false;
        // Keep the selection so adding its first fact refreshes these results.
        lastQuery = query; lastQueries.set(stream,query);
        if (showGraph) await graph.loadThoughts([]);
        return false;
      }
      if (paused()) return false;
      results.replaceChildren();
      if (query.fixedSubject) {
        const attributes = query.showPendingRules === false ? { ...data[0], rules: [] } : data[0];
        showAttributes(attributes, `Attributes of ${query.subject}`, new Set(), results);
        return true;
      }
      const typesByTarget = new Map();
      for (const item of data) for (const row of item.attributes) {
        if (!typesByTarget.has(row.target)) typesByTarget.set(row.target,new Set());
        typesByTarget.get(row.target).add(row.relationshipType);
      }
      const differences = new Set([...typesByTarget].filter(([,types]) => types.size > 1).map(([target]) => target));
      for (const item of data) showAttributes(item,item.label,differences,results);
      if (showGraph) await graph.loadThoughts(data.map(item => item.id), {expand:true});
      let evidence = data.flatMap(item => item.attributes);
      if (query.evidenceKey) evidence = evidence.filter(row => JSON.stringify([row.source,row.relationshipType,row.target]) === query.evidenceKey);
      else if (query.evidenceFilter) evidence = evidence.filter(row => query.evidenceFilter.some(attribute => attribute.relationshipType === row.relationshipType && attribute.target === row.target));
      else if (query.mode === 'exceptions' && differences.size) evidence = evidence.filter(row => differences.has(row.target));
      await graph.setEvidence(evidence, {fit:showGraph,automatic});
    }
    lastQuery = query;lastQueries.set(stream,query);
    return true;
  }
  // Refresh only queries the visitor has actually requested. An unselected
  // Attributes of control stays on its prompt with an empty results pane.
  async function refreshResults(options = {}) {
    for (const query of lastQueries.values()) {
      if (!fixedAttributeQuery || query.mode === 'candidates') await execute(query, {...options, showGraph:false});
    }
    if (fixedAttributeQuery) await execute(fixedAttributeQuery, {...options, showGraph:false});
  }
  function render() {
    controls.replaceChildren();parts.clear();
    // Build every query component independently. The page's choices list decides
    // what is mounted; query mode must not prevent mixed search/attribute steps.
    {
      const list = element('div', undefined, 'attribute-choices'); list.setAttribute('aria-label','Search attributes');
      for (const attribute of attributes) {
        const label = element('label'), input = document.createElement('input');
        input.type = 'checkbox'; input.checked = selected.has(key(attribute));
        // Search after checkbox changes; a short debounce groups rapid selections.
        input.onchange = () => {
          if (input.checked) selected.set(key(attribute),attribute); else selected.delete(key(attribute));
          clearTimeout(searchTimer);
          searchTimer=setTimeout(()=>perform(()=>execute({mode:'candidates',source:parts.get('attribute-search')?.dataset.source || 'search',attributes:[...selected.values()]})),120);
        };
        label.append(input, document.createTextNode(`${attribute.relationshipType} → ${attribute.target}`)); list.append(label);
      }
      parts.set('attribute-choices',list);
      const group=element('div',undefined,'attribute-search');group.append(list);parts.set('attribute-search',group);controls.append(group);
    }
    {
      const subjects = mode === 'exceptions' ? config.exceptionSubjects || config.subjects : config.subjects;
      const choice = select(['',...subjects], 'Select Thought to show attributes', subject);
      // The prompt belongs inside the menu, not on a separate header line.
      // Keep the accessible name on the select after removing its visible label.
      choice.field.firstChild.remove();
      choice.input.options[0].textContent = 'Select Thought to show attributes';
      // Display the control's purpose with the name; option values stay UKS labels.
      for (const option of choice.input.options) {
        if (option.value) option.textContent = `Attributes of: ${option.value}`;
      }
      choice.input.value = subject;
      choice.input.onchange = () => {
        subject = choice.input.value;
        perform(async () => {
          onSubject(subject);
          if (!subject) {lastQuery = null; lastQueries.delete('attributes'); results.replaceChildren(element('p','Choose a Thought to see its attributes.')); await graph.loadThoughts([]); return false;}
          return execute({mode:mode === 'candidates' ? 'attributes' : mode,subject,source:choice.input.dataset.source || 'subject'});
        });
      };
      parts.set('thought-selector',choice.field);controls.append(choice.field);
    }
    const add = element('button','Thought Manager…'); add.type = 'button';
    add.onclick = () => openAttributeDialog();parts.set('attribute-editor',add); controls.append(add);
  }
  // THOUGHT MANAGER DIALOG
  // Visual order (assembled near the end of this function):
  //   Thought Manager                              [?]  [close]
  //   Add/delete prompt
  //   Source Thought   Relationship type   Target            [Add]
  //   Existing direct attribute                            [Delete]
  //   Operation status
  // Styles for these rows are grouped under #attribute-box in experiments.css.
  function openAttributeDialog() {
    // FIELD CREATION: each field is a combo box: type anything, or pick a known
    // label from its ▾ list. A known source or target label is sent quoted (that
    // exact Thought); other text goes to the server's parser (dog.big, [a->b->c]).
    function comboField(values, label, value = '') {
      const field = element('div', undefined, 'attribute-field');
      const choice = { field };
      const combo = createComboBox({ label, values, value, onPick: () => choice.changed?.() });
      combo.input.addEventListener('change', () => choice.changed?.());
      field.append(element('span', label), combo.element);
      return Object.assign(choice, {
        combo, input: combo.input,
        value: () => combo.value,
        // What the server receives for this field.
        sent: () => combo.knows(combo.value) ? JSON.stringify(combo.value) : combo.value
      });
    }
    const sourceField = comboField(config.subjects, 'Source Thought', subject || config.subjects[0]);
    const type = comboField(config.types, 'Relationship type');
    const target = comboField(config.targets, 'Target');
    const title = element('div', undefined, 'help-heading');
    const close = element('button','×'); close.type = 'button'; close.setAttribute('aria-label','Close attribute window'); close.onclick = () => dialog.close();
    const help = element('button'); help.type = 'button';
    // Shared question-circle artwork, also used by graph Help.
    help.innerHTML = '<img src="help-icon.svg" width="20" height="20" alt="" aria-hidden="true" style="display:block">'; help.title = 'Thought Manager help';
    help.setAttribute('aria-label','Thought Manager help'); help.setAttribute('aria-haspopup','dialog');
    help.onclick = () => {
      let helpDialog = document.querySelector('#attribute-help-box');
      if (!helpDialog) {
        helpDialog = element('dialog'); helpDialog.id = 'attribute-help-box';
        helpDialog.setAttribute('aria-label','Thought Manager help'); document.body.append(helpDialog);
      }
      // THOUGHT MANAGER HELP CONTENT: editable HTML, in visible reading order.
      // All examples are sent to the existing server parser when Add is pressed.
      helpDialog.innerHTML = `
        <div class="help-heading">
          <h2>Creating Thoughts and Relationships</h2>
          <button type="button" aria-label="Close attribute help">&times;</button>
        </div>
        <p>
          Type into Source Thought, Relationship type, and Target, or press &#9662; in a field
          to choose a label you've used before. A chosen label means exactly that Thought.
          Press <strong>Add</strong> to parse the fields and create any new Thoughts needed.
        </p>
        <h3>Names and attributes</h3>
        <ul>
          <li>A single name such as <code>fred</code> creates or reuses that Thought.</li>
          <li>
            Noun attributes come first: <code>big dog</code> becomes <code>dog.big</code>.
            Lowercase plural nouns are singularized: <code>legs</code> becomes <code>leg</code>.
          </li>
          <li>
            Type attributes follow the verb: <code>has 2</code> becomes <code>has.2</code>.
            <code>have 2</code> also becomes <code>has.2</code>.
          </li>
          <li>
            Double quotes preserve an exact label, including spaces or plurals:
            <code>"personal experience"</code> or <code>"legs"</code>.
          </li>
          <li>
            Dot notation such as <code>dog.big</code> creates a Thought inheriting
            from both <code>dog</code> and <code>big</code>.
          </li>
          <li>For a negative attribute, use a type such as <code>needs.NOT</code> with target <code>food</code>.</li>
        </ul>
        <h3>Sequences</h3>
        <p>
          Start a field with <code>^</code>, followed by space-separated values.
          For example, Source <code>Fido</code>, Type <code>spelled</code>,
          Target <code>^f i d o</code> creates a spelling sequence.
        </p>
        <h3>Relationships as Thoughts</h3>
        <p>
          Use brackets and arrows to put a whole Relationship in Source or Target.
          Both <code>-&gt;</code> and <code>→</code> arrows are accepted.
        </p>
        <pre>Source: [Fido-&gt;plays-&gt;fetch]
Type:   using
Target: frisbee</pre>
        <h3>Conditions and combined Relationships</h3>
        <p>Use <code>IF</code> as the Type and bracketed Relationships in the other fields. Conditions can be combined with <code>AND</code>:</p>
        <pre>Source: [Fido-&gt;gets-&gt;wet]
Type:   IF
Target: [[Fido-&gt;is-&gt;outside] AND [weather-&gt;is-&gt;rainy]]</pre>
        <p>The parser applies the possible (<code>.?</code>) property to conditional operands automatically.</p>
        <p>
          <strong>Delete</strong> removes the selected direct Relationship for the source.
          To delete an inherited attribute, choose the category where it is stored.
          Add and Delete leave the editor open for further changes.
        </p>
      `;
      helpDialog.querySelector('button').onclick = () => helpDialog.close();
      showFloating(helpDialog, window => {
        const box = dialog.getBoundingClientRect();
        const left = box.right + 12 + window.offsetWidth <= innerWidth ? box.right + 12 : Math.max(8, box.left - window.offsetWidth - 12);
        window.style.left = left + 'px'; window.style.top = box.top + 'px';
      });
    };
    const headingActions = element('div', undefined, 'attribute-heading-actions');
    headingActions.append(help,close);
    title.append(element('h2','Thought Manager'),headingActions);
    // The introduction stays fixed; action feedback has its own line below the fields.
    const prompt = element('p','Add an attribute or delete a direct relationship.','query-note');
    const introduction = element('div', undefined, 'attribute-intro');
    introduction.append(prompt);
    const message = element('p','', 'attribute-status'); message.setAttribute('role','status');
    let storedSource = null; // Canonical source returned by the server for typed phrases.
    const existing = select([], 'Existing direct attribute');
    let directVersion = 0;
    // DELETE ACTION: remove only the selected stored relationship, then refresh in place.
    const remove = button('Delete', async () => {
      if (!existing.input.value) return false;
      const removed = existing.input.selectedOptions[0]?.textContent || 'the relationship';
      // === WEB SERVICE: DELETE /api/thoughts — delete the selected Relationship by label. ===
      await request('/api/thoughts?' + new URLSearchParams({label:existing.input.value}), {method:'DELETE'});
      await loadExisting();
      // Editing a category must not replace the Thought being inspected.
      render();onSubject(subject);
      await refreshResults();
      await graph.refresh();
      await onStoreChange();
      message.textContent = `Deleted ${removed}.`;
      feedback(message.textContent);
    });
    remove.className = 'delete-attribute';
    // Populate the delete menu from UKS, not the demo's preset facts.
    // Versioning discards a late reply if the user has already changed the source.
    async function loadExisting() {
      const version = ++directVersion;
      remove.disabled = true; remove.dataset.unavailable = 'true';
      existing.input.replaceChildren(element('option','No direct attributes'));
      existing.input.options[0].value = '';
      const label = storedSource || sourceField.value();
      if (!label) return;
      let data;
      // === WEB SERVICE: GET /api/thoughts?include=linksTo — populate the Delete dropdown with the source’s stored direct Relationships. ===
      data = await request('/api/thoughts?' + new URLSearchParams({labels: label, include: 'linksTo'}));
      if (version !== directVersion || !data.thoughts.length) return;
      const links = data.thoughts[0].linksTo;
      existing.input.replaceChildren(...links.map(row => {
        const option = element('option', notation(row)); option.value = row.id; return option;
      }));
      if (!links.length) existing.input.append(element('option','No direct attributes'));
      if (!links.length) existing.input.options[0].value = '';
      remove.dataset.unavailable = String(!links.length); remove.disabled = !links.length;
    }
    sourceField.changed = () => { storedSource = null; loadExisting().catch(error => { message.textContent = error.message; }); };
    sourceField.input.addEventListener('input', () => {
      storedSource = null;
      // Never allow deletion of a relationship belonging to the previous source.
      ++directVersion; existing.input.replaceChildren(element('option','No direct attributes'));
      existing.input.options[0].value = ''; remove.disabled = true; remove.dataset.unavailable = 'true';
    });
    // ADD ACTION: use the common server parser; keep the dialog and entered values.
    const save = button('Add', async () => {
      const source = sourceField.value(), relationshipType = type.value(), destination = target.value();
      if (!source || !relationshipType || !destination) { message.textContent = 'Enter a source, relationship type, and target.'; return false; }
      // A known source or target label is sent quoted (that exact Thought); other text
      // and the relationship type go to the table page's parser as typed.
      // === WEB SERVICE: POST /api/statements — send Source/Type/Target to the shared parser; store the parsed Relationship. ===
      const added = await request('/api/statements', {method:'POST', headers:{'Content-Type':'application/json'}, body:JSON.stringify({
        source:sourceField.sent(), relationshipType:type.value(), target:target.sent()
      })});
      const sourceLabel = added.sourceLabel ?? (added.source.startsWith('[') ? '' : added.source);
      for (const [values,value] of [[config.subjects,sourceLabel],[config.types,added.relationshipType],[config.targets,added.target]]) {
        if (value && !values.includes(value)) values.push(value);
      }
      if (sourceLabel && config.exceptionSubjects && !config.exceptionSubjects.includes(sourceLabel)) config.exceptionSubjects.push(sourceLabel);
      remember({relationshipType:added.relationshipType,target:added.target});
      storedSource = sourceLabel || null;
      // Newly parsed labels join the combo lists without rebuilding the dialog.
      for (const [field,values] of [[sourceField,config.subjects],[type,config.types],[target,config.targets]]) field.combo.setValues(values);
      await loadExisting();
      // Preserve Attributes of and the graph root, even when another source is edited.
      render();onSubject(subject);
      await refreshResults();
      await graph.refresh();
      await onStoreChange();
      message.textContent = `Added [${added.source} → ${added.relationshipType} → ${added.target}].`;
      feedback(message.textContent);
    });
    // Enter in the final typed field performs the same Add action as the button.
    // Menu Enter keeps its normal selection behavior; IME composition is untouched.
    target.input.addEventListener('keydown',event=>{
      if(event.key==='Enter' && !event.isComposing){event.preventDefault();if(!save.disabled)save.click();}
    });
    const use = button('Use in search', async () => {
      const attribute = {relationshipType:type.value(),target:target.value()};
      if (!attribute.relationshipType || !attribute.target) { message.textContent = 'Enter a relationship type and target.'; return false; }
      remember(attribute); selected.set(key(attribute),attribute); dialog.close(); render();onSubject(subject);
      await execute({mode:'candidates',attributes:[...selected.values()]});
    });
    use.hidden = mode !== 'candidates';
    // LAYOUT ASSEMBLY: changing this order changes the visible row order.
    const deleteRow = element('div',undefined,'attribute-dialog-row'); deleteRow.append(existing.field,remove);
    const addRow = element('div',undefined,'attribute-dialog-row attribute-add-row'); addRow.append(sourceField.field,type.field,target.field,save);
    dialog.replaceChildren(
      title,          // Heading and close button.
      introduction,   // Prompt and menu/text toggle on the same row.
      addRow,         // Source, type, target, Add on one line.
      element('hr'),
      deleteRow,      // Existing relationship, Delete.
      use,            // Candidate-search-only shortcut.
      message         // Add/delete feedback; does not move the introduction.
    );
    // POSITIONING: a floating, non-modal window, first placed from a corner of
    // the graph (the page's windows.attributeEditor; default top left, 600 wide);
    // later it reopens where the reader left it.
    const { width = 600, ...place } = { corner: 'top-left', x: 12, y: 12, ...placeEditor };
    dialog.style.width = Math.min(width,window.innerWidth - 24) + 'px';
    dialog.style.maxHeight = 'calc(100dvh - 24px)';
    showFloating(dialog, placeFrom(document.querySelector('#graph'), place));
    perform(async () => { await loadExisting(); return false; });
  }
  function remember(attribute) {
    if (!attributes.some(item => key(item) === key(attribute))) attributes.push(attribute);
  }
  return {
    openEditor: openAttributeDialog,
    createComponent(spec) {
      const name=spec.component;
      if(['attribute-results','candidate-results','results'].includes(name)) {
        const stream = name === 'candidate-results' || name === 'results' && mode === 'candidates' ? 'candidates' : 'attributes';
        resultSources.set(stream,spec.source || (stream === 'candidates' ? 'search' : 'subject'));
        if (stream === 'attributes' && spec.subject) {
          fixedAttributeQuery = { mode: 'attributes', subject: spec.subject, fixedSubject: true,
            compareGroup: spec.compareGroup, showPendingRules: spec.showPendingRules };
        }
        const pane = resultPanes.get(stream);
        if (!pane.hasChildNodes()) pane.append(placeholder(stream));
        return pane;
      }
      const node=parts.get(name);
      if(!node)throw new Error(`Component ${name} is unavailable in this query step.`);
      if(name==='thought-selector') {
        const input = node.querySelector('select'); input.dataset.source=spec.id || 'subject';
        if (spec.label) { input.options[0].textContent=spec.label; input.setAttribute('aria-label',spec.label); }
        // Pages can choose a starting subject; spec.query also shows its results.
        if (spec.value && !appliedStartValues.has(spec)) {
          appliedStartValues.add(spec);
          if (!subject && config.subjects.includes(spec.value)) {
            subject = spec.value;
            if (spec.query) startQuery = { mode: mode === 'candidates' ? 'attributes' : mode, subject, source: spec.id || 'subject' };
          }
        }
        input.value=subject;
      }
      if(name==='attribute-search')node.dataset.source=spec.id || 'search';
      if(spec.label && node.tagName==='BUTTON')node.textContent=spec.label;
      return node;
    },
    showStep(nextMode) {
      clearTimeout(searchTimer);
      resultSources.clear();
      fixedAttributeQuery = null;
      const next = nextMode || 'attributes';
      if (mode !== next) {
        subject = ''; lastQuery = null; lastQueries.clear();
        for (const [stream,pane] of resultPanes) pane.replaceChildren(placeholder(stream));
        if (!controlHost) results.replaceChildren(element('p', next === 'candidates' ? 'Select attributes to find likely candidates.' : 'Choose a Thought to see its attributes.'));
      }
      mode = next; render();
    },
    async activate() {
      if (fixedAttributeQuery) await execute(fixedAttributeQuery, { showGraph: false });
      // A restored or changed selection wins over the step's starting value.
      const start = startQuery; startQuery = null;
      if (start && subject === start.subject && !lastQueries.has('attributes')) {
        onSubject(subject);
        await execute(start);
      }
      return false; // Initial output does not count as a user experiment action.
    },
    getState() { return {mode,subject,selected:[...selected.values()],attributes,lastQuery,lastQueries:[...lastQueries.values()], vocabulary:{subjects:config.subjects,types:config.types,targets:config.targets,exceptionSubjects:config.exceptionSubjects}}; },
    async restoreState(state) {
      if(!state || state.mode!==mode)return;
      for (const name of ['subjects','types','targets','exceptionSubjects']) {
        for (const value of Array.isArray(state.vocabulary?.[name]) ? state.vocabulary[name] : []) {
          if (typeof value === 'string' && value.trim() && config[name] && !config[name].includes(value)) config[name].push(value);
        }
      }
      subject=typeof state.subject==='string' && config.subjects.includes(state.subject)?state.subject:'';
      const valid=row=>row && typeof row.relationshipType==='string' && typeof row.target==='string';
      for(const row of Array.isArray(state.attributes)?state.attributes:[])if(valid(row))remember(row);
      selected.clear();for(const row of Array.isArray(state.selected)?state.selected:[])if(valid(row))selected.set(key(row),row);
      render();onSubject(subject);
      for (const query of Array.isArray(state.lastQueries) ? state.lastQueries : [state.lastQuery]) {
        if (!query || !['attributes','exceptions','candidates'].includes(query.mode)) continue;
        try { await execute(query); }
        catch(error) {if(error.status!==404 || error.code==='sandbox_unavailable')throw error;lastQuery=null;}
      }
    },
    get subject() { return subject; },
    async refresh(options = {}) { await refreshResults(options); },
    setBusy(busy) { controls.querySelectorAll('button,select,input').forEach(node => node.disabled = busy);
      dialog.querySelectorAll('button,select,input').forEach(node => node.disabled = node.dataset.unavailable === 'true' || busy && node.getAttribute('aria-label') !== 'Close attribute window'); }
  };
}
