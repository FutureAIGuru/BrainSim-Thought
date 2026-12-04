// An editable combo box: type freely, or open the ▾ list of known values.
// Typing filters the list; arrows move through it; Enter or a click picks a
// value. (A native <datalist> shows only matches for the current text, so its
// arrow can't show every value once a field has one.) Modeled on the graph's
// Root picker in experiments.js; styles are under .combo in experiments.css.
//
//   const combo = createComboBox({ label: 'Target', values: ['brown', 'tail'], value: 'brown',
//                                  onPick: value => ... });
//   container.append(combo.element);  combo.input is the text field.
//   combo.setValues(list) replaces the suggestions.

let comboCount = 0;

export function createComboBox({ label, values = [], value = '', onPick = () => {} }) {
  const id = `combo-${++comboCount}`;
  const element = document.createElement('div');
  element.className = 'combo';
  const input = document.createElement('input');
  input.type = 'text'; input.value = value; input.autocomplete = 'off';
  input.placeholder = `Enter ${label.toLowerCase()}`;
  input.setAttribute('aria-label', label);
  input.setAttribute('role', 'combobox');
  input.setAttribute('aria-autocomplete', 'list');
  input.setAttribute('aria-expanded', 'false');
  input.setAttribute('aria-controls', `${id}-list`);
  const opener = document.createElement('button');
  opener.type = 'button'; opener.textContent = '▾'; opener.tabIndex = -1;
  opener.setAttribute('aria-label', `Show ${label.toLowerCase()} choices`);
  const menu = document.createElement('div');
  menu.id = `${id}-list`; menu.className = 'combo-choices'; menu.hidden = true;
  menu.setAttribute('role', 'listbox'); menu.setAttribute('aria-label', label);
  element.append(input, opener, menu);

  let known = [...values], index = -1;
  function close() {
    menu.hidden = true; index = -1;
    input.setAttribute('aria-expanded', 'false'); input.removeAttribute('aria-activedescendant');
  }
  function pick(choice) {
    input.value = choice; close(); input.focus(); onPick(choice);
  }
  function open(filter = '') {
    const matches = known.filter(item => item.toLowerCase().includes(filter.toLowerCase()));
    index = -1; input.removeAttribute('aria-activedescendant');
    menu.replaceChildren(...matches.map((item, number) => {
      const option = document.createElement('button');
      option.type = 'button'; option.textContent = item; option.tabIndex = -1;
      option.id = `${id}-option-${number}`;
      option.setAttribute('role', 'option'); option.setAttribute('aria-selected', 'false');
      // pointerdown keeps focus in the field, so the choice isn't lost to blur.
      option.addEventListener('pointerdown', event => event.preventDefault());
      option.onclick = () => pick(item);
      return option;
    }));
    if (!matches.length) {
      const empty = document.createElement('span');
      empty.textContent = 'No matching suggestions. You can still type a new one.';
      menu.append(empty);
    }
    menu.hidden = false; input.setAttribute('aria-expanded', 'true');
  }
  opener.addEventListener('pointerdown', event => event.preventDefault());
  opener.onclick = () => { if (menu.hidden) { open(); input.focus(); } else close(); };
  input.addEventListener('input', () => open(input.value));
  input.addEventListener('keydown', event => {
    if (event.isComposing) return;
    if (event.key === 'Escape' && !menu.hidden) { event.stopPropagation(); close(); return; }
    if (event.key === 'Enter' && !menu.hidden) {
      const option = menu.querySelectorAll('button')[index];
      close();
      // A highlighted choice is picked, and Enter does nothing else.
      if (option) { event.preventDefault(); event.stopImmediatePropagation(); pick(option.textContent); }
      return;
    }
    if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
    event.preventDefault();
    if (menu.hidden) open();
    const options = [...menu.querySelectorAll('button')];
    if (!options.length) return;
    index = index < 0 ? (event.key === 'ArrowDown' ? 0 : options.length - 1)
      : (index + (event.key === 'ArrowDown' ? 1 : -1) + options.length) % options.length;
    options.forEach((option, number) => option.setAttribute('aria-selected', String(number === index)));
    input.setAttribute('aria-activedescendant', options[index].id);
    options[index].scrollIntoView({ block: 'nearest' });
  });
  element.addEventListener('focusout', event => { if (!element.contains(event.relatedTarget)) close(); });

  return {
    element, input,
    get value() { return input.value.trim(); },
    set value(text) { input.value = text; },
    setValues(list) { known = [...list]; },
    knows(text) { return known.includes(text); },
  };
}
