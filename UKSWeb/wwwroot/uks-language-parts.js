// Shared by the pages of the language lab (Lab 5: uks-inflection.js, uks-reading.js, uks-talk.js): how templates,
// rules and meanings are written.
const css = new URL('./uks-language-parts.css?v=20261228-slots', import.meta.url).href;

export function useStyles(...sheets) {
  for (const sheet of [css, ...sheets])
    if (!document.querySelector(`link[href="${sheet}"]`))
      document.head.append(Object.assign(document.createElement('link'), { rel: 'stylesheet', href: sheet }));
}

export function element(tag, className, text) {
  const node = document.createElement(tag);
  if (className) node.className = className;
  if (text !== undefined && text !== null) node.textContent = text;
  return node;
}

export function button(caption, onClick, className) {
  const node = element('button', className, caption);
  node.type = 'button'; node.onclick = onClick;
  return node;
}

export const stillMotion = () => matchMedia('(prefers-reduced-motion: reduce)').matches;

// subjectRole → subject, secondConjunctRole → second conjunct
const roleName = role => role.replace(/Role\d*$/, '').replace(/([A-Z])/g, ' $1').toLowerCase();

// A wildcard's classes and its role: ??.nounPhrase.subjectRole → { classes: 'nounPhrase', role: 'subject' }
function wildcardParts(label) {
  const parts = label.split('.').slice(1), role = parts.find(part => /Role\d*$/.test(part));
  return { classes: parts.filter(part => part !== role).join(' ') || 'anything', role: role ? roleName(role) : '' };
}

// A meaning as the pages write it: [subjectRole→is.!→black] → [‹subject› → is → black]. In a template's own meaning a
// wildcard is a place to fill, named by its role or its class; elsewhere an open part is a question mark.
export const meaningText = (text, isPattern = false) => text
  .replace(/\.[?!](?=→|\]|$)/g, '')
  .replace(/\?\?[\w.]*/g, wildcard => {
    if (!isPattern || wildcard === '??') return '?';
    const { classes, role } = wildcardParts(wildcard);
    return `‹${role && !/^learned/.test(role) ? role : classes}›`;
  })
  .replace(/\b\w+Role\d*\b/g, role => `‹${roleName(role)}›`)
  .replace(/→/g, ' → ');

// An element in words: "a nounPhrase" or the word itself.
export const elementText = label => label.startsWith('??') ? `?? ${wildcardParts(label).classes}` : `“${label.replace(/^\w+:/, '')}”`;

// One element of a sequence as a slot: a wildcard (?? and its class, its role below) or a fixed word or letter.
export function slot(label) {
  if (!label.startsWith('??')) return element('span', 'slot fixed', label.replace(/^\w+:/, ''));
  const { classes, role } = wildcardParts(label), node = element('span', 'slot wildcard');
  node.append(element('b', '', '??'), ` ${classes}`);
  if (role && !/^(learned|letter)/.test(role)) node.append(element('small', '', role));
  node.title = label;
  return node;
}

// A whole sequence, as the UKS writes one: ^ and its elements. anything: a rule for any ending at all, which it keeps.
export function sequence(labels, { anything = false } = {}) {
  const node = element('span', 'slots');
  node.append(element('span', 'slots-start', '^'));
  if (anything) node.append(element('span', 'slot wildcard', 'anything'));
  node.append(...labels.map(slot));
  return node;
}

// The panel a figure is shown in: over the graph, from the step that names it until a step that doesn't.
export function createCover(className, panelTitle) {
  document.querySelector(`.${className}`)?.remove();  // an earlier panel's (a step with a fresh UKS makes new panels)
  const cover = element('div', `lab-cover ${className}`);
  let isShown = false;
  return {
    cover,
    show(title) {
      isShown = true;
      document.querySelector('.workspace')?.append(cover);
      panelTitle('graph', title);
      const host = element('div'); host.hidden = true;
      return host;
    },
    // Called before a step's components are made; removes the cover if none of them shows it.
    startStep(onHide) {
      isShown = false;
      queueMicrotask(() => { if (!isShown && cover.isConnected) { onHide?.(); cover.remove(); panelTitle('graph', null); } });
    }
  };
}

// The question after an answer: yes and no, for whoever waits for one.
export function yesOrNo(onAnswer) {
  const node = element('div', 'yes-no');
  node.append(button('Yes', () => onAnswer('yes')), button('No', () => onAnswer('no')));
  return node;
}
