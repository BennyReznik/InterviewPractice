// The simulation: the server runs the reference solution on one example with the debugger, and each step is drawn
// here. Arrays and strings are cells with their index variables (i, j, left, right…) under them, maps are tables,
// linked lists are nodes with arrows, trees are circles with lines to their children, and the other variables are values. What changed since the step before is
// highlighted and said in a sentence, next to what the solution does next and why. Each variable says what it is, and
// each line of the code is explained under it ("simulation" in problems/{id}.json). The code stays hidden until asked for. Debug (app.js) draws your own code's
// steps with simDraw and simChanges too.
// Watching counts as help when the review asks how it went; showing the code counts as seeing the solution.

let sim = null, simTimer = 0;

// Whole numbers with these names (or one or two letters) are drawn as pointers under the arrays they fit.
const simPointer = /^([a-z]{1,2}\d?|lo|hi|low|high|mid|left|right|start|end|begin|slow|fast|idx|index|read|write|pos|ptr|cur|curr|prev|next|top|front|back|last)$/i;

// The top-level items of "a, b, c": commas inside brackets or quotes don't split.
function simSplit(text) {
  const items = [];
  let depth = 0, quote = '', start = 0;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (quote) { if (c === '\\') i++; else if (c === quote) quote = ''; continue; }
    if (c === '"' || c === "'") quote = c;
    else if ('[{('.includes(c)) depth++;
    else if (']})'.includes(c)) depth--;
    else if (c === ',' && depth === 0) { items.push(text.slice(start, i).trim()); start = i + 1; }
  }
  const rest = text.slice(start).trim();
  if (rest || items.length) items.push(rest);
  return items;
}

// Where "key: value" splits: the first colon outside brackets and quotes.
function simColon(text) {
  let depth = 0, quote = '';
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (quote) { if (c === '\\') i++; else if (c === quote) quote = ''; continue; }
    if (c === '"' || c === "'") quote = c;
    else if ('[{('.includes(c)) depth++;
    else if (']})'.includes(c)) depth--;
    else if (c === ':' && depth === 0) return i;
  }
  return -1;
}

// What a value looks like, from the debugger's text for it (see Snapshot.Describe).
function simShape(value) {
  if (value.startsWith('[') && value.endsWith(']')) {
    const items = simSplit(value.slice(1, -1));
    if (items.length && items.every(x => x.startsWith('[') && x.endsWith(']'))) return { kind: 'grid', rows: items.map(x => simSplit(x.slice(1, -1))) };
    return { kind: 'array', items };
  }
  if (value.startsWith('{') && value.endsWith('}')) {
    const entries = simSplit(value.slice(1, -1)).map(x => {
      const at = simColon(x);
      return at < 0 ? null : [x.slice(0, at).trim(), x.slice(at + 1).trim()];
    });
    if (entries.every(Boolean)) return { kind: 'map', entries };
  }
  if (value.startsWith('tree [') && value.endsWith(']')) return { kind: 'tree', nodes: simSplit(value.slice(6, -1)) };
  if (value.includes(' → ')) return { kind: 'list', items: value.split(' → ') };
  if (value.startsWith('"') && value.endsWith('"') && value.length > 2) {
    try {
      const s = JSON.parse(value);
      if (s.length <= 40) return { kind: 'string', items: [...s].map(c => `'${c}'`) };
    } catch { /* drawn as a value */ }
  }
  return { kind: 'value' };
}

const simIsInt = value => /^-?\d+$/.test(value);

function openSimulation() {
  if (loading || !problem.hasSimulation) return;
  $('simTitle').textContent = t('Simulation: {0}', problem.title);
  const select = $('simTest'), previous = select.value;
  select.replaceChildren(...problem.examples.map((name, i) => new Option(name.length > 60 ? name.slice(0, 60) + '…' : name, `example-${i}`)));
  if ([...select.options].some(o => o.value === previous)) select.value = previous;
  simShowCounts();
  simShowCode(false);
  $('simDialog').showModal();
  simLoad(true);
}

function simShowCounts() {
  $('simCounts').textContent = solutionShown
    ? t('You saw the code in this attempt, so "How did it go?" will suggest "Saw the solution".')
    : t('This is the reference solution running on an example. Watching it counts as help when "How did it go?" asks, and showing the code counts as seeing the solution.');
}

// focusPlay: when the window opens, so the arrow keys step instead of changing the example.
async function simLoad(focusPlay = false) {
  simStop();
  sim = null;
  $('simView').replaceChildren(element('p', 'note', t('Running the solution…')));
  $('simSay').replaceChildren();
  $('simBar').replaceChildren();
  try {
    const response = await api(`/${problem.id}/simulate`, { method: 'POST', body: JSON.stringify({ test: $('simTest').value, lang: problem.language }) });
    const test = response.result.tests?.[0];
    if (!test) throw new Error(response.result.diagnostics?.[0]?.message || t("The solution couldn't run."));
    const lines = response.code.replace(/\n$/, '').split('\n');
    sim = { steps: test.steps || [], test, lines, why: response.lines || {}, names: response.names || {}, html: null, index: 0 };
    if (!simulated) { simulated = true; changed(); }
    if (window.monaco) {
      monaco.editor.colorize(response.code, problem.language, { tabSize: 4 })
        .then(html => { if (sim?.lines === lines) { sim.html = html.split(/<br\s*\/?>/); simDrawCode(); } })
        .catch(() => {});
    }
    simShowStep(0);
    if (focusPlay) $('simBar').querySelector('.sim-play')?.focus();
  } catch (e) {
    $('simView').replaceChildren(element('p', 'bad', e.message));
  }
}

function simShowCode(show) {
  $('simCodeWrap').hidden = $('simCodeBox').hidden = !show;
  $('simCode').setAttribute('aria-pressed', String(show));
  $('simCode').textContent = show ? t('Hide the code') : t('Show the code');
  document.querySelector('#simDialog .sim-body').classList.toggle('with-code', show);
  if (show) simDrawCode();
}

async function simToggleCode() {
  const show = $('simCodeBox').hidden;
  if (show && !solutionShown) {
    if (!await askConfirm(t('Show the code?'),
      t('Showing the code counts as seeing the solution: "How did it go?" will suggest "Saw the solution", and the problem comes back tomorrow.'),
      t('Show the code'))) return;
    solutionShown = true;
    changed();
    simShowCounts();
  }
  simShowCode(show);
}

// From the source lines, not the box: its text has no line breaks, since each line is its own element.
// The icon turns into a check mark. If the browser refuses, the code is selected instead, ready for Ctrl+C.
let simCopyTimer = 0;
function simCopyLabel(text, done) {
  $('simCopy').title = text;
  $('simCopy').setAttribute('aria-label', text);
  $('simCopy').classList.toggle('done', done);
}

$('simCopy').onclick = async () => {
  if (!sim) return;
  try {
    await navigator.clipboard.writeText(sim.lines.join('\n'));
    simCopyLabel(t('Copied'), true);
  } catch {
    getSelection().selectAllChildren($('simCodeBox'));
    simCopyLabel(t('Select and copy'), false);
  }
  clearTimeout(simCopyTimer);
  simCopyTimer = setTimeout(() => simCopyLabel(t('Copy'), false), 2000);
};

function simDrawCode() {
  if (!sim || $('simCodeBox').hidden) return;
  const step = sim.steps[sim.index];
  const box = $('simCodeBox');
  box.replaceChildren(...sim.lines.map((text, i) => {
    const line = document.createElement('div'), code = element('div', 'sim-line', text || ' ');
    if (sim.html?.[i]) code.innerHTML = sim.html[i]; // Monaco's own colouring of our own code
    line.append(code);
    if (sim.why[i + 1]) {
      const why = element('div', 'sim-why', '');
      why.append(element('span', '', sim.why[i + 1]));
      why.style.marginInlineStart = text.match(/^ */)[0].length + 'ch'; // starts where the code does
      line.append(why);
    }
    if (step && step.line === i + 1) line.className = 'on';
    return line;
  }));
  box.querySelector('.on')?.scrollIntoView({ block: 'nearest' });
}

function simShowStep(index) {
  if (!sim) return;
  const { steps, test } = sim;
  const last = steps.length; // one extra position after the last step shows the outcome
  index = Math.max(0, Math.min(index, last));
  sim.index = index;
  const finished = index === last;
  const step = steps[Math.min(index, last - 1)];
  const before = !finished && index > 0 ? steps[index - 1].vars : null;
  $('simView').replaceChildren(...(step ? simDraw(step.vars, before, steps[0].vars, sim.names) : [element('p', 'note', t('No steps were recorded.'))]));
  if (finished) $('simSay').replaceChildren(element('p', '', simOutcome(test)));
  else {
    const row = (label, text) => {
      const p = element('p', '', '');
      p.append(element('b', '', label), text);
      return p;
    };
    const why = sim.why[step?.line], said = element('span', '', why || '');
    said.dir = 'auto'; // the explanations are in English, like the problem
    $('simSay').replaceChildren(
      row(t('What changed'), index === 0 ? t('The solution starts with the example as its input.') : simChanges(step.vars, before, Boolean(why))),
      ...(why ? [row(t('What happens next'), said)] : []));
  }
  simDrawBar(index, last);
  simDrawCode();
}

function simOutcome(test) {
  if (test.error) return test.error;
  return test.status === 'passed' ? t('Finished: it returns {0}, the expected answer.', ltr(test.actual))
    : t('Finished: it returns {0}, expected {1}.', ltr(test.actual), ltr(test.expected));
}

function simDrawBar(index, last) {
  const button = (text, label, target) => {
    const b = element('button', '', text);
    b.setAttribute('aria-label', label);
    b.onclick = () => { simStop(); simShowStep(target); };
    b.disabled = target === index || target < 0 || target > last;
    return b;
  };
  const play = element('button', 'sim-play', simTimer ? t('⏸ Pause') : t('▶ Play'));
  play.onclick = simPlay;
  const slider = document.createElement('input');
  Object.assign(slider, { type: 'range', min: 0, max: last, value: index });
  slider.setAttribute('aria-label', t('Step'));
  slider.oninput = () => { simStop(); simShowStep(Number(slider.value)); };
  const where = element('span', 'note', index < last ? t('Step {0} of {1}', index + 1, last) : t('Finished'));
  $('simBar').replaceChildren(button('⏮', t('First step'), 0), button('◀', t('Previous step'), index - 1), play,
    button('▶', t('Next step'), index + 1), button('⏭', t('Last step'), last), slider, where);
}

function simPlay() {
  if (simTimer) return simStop();
  if (sim.index >= sim.steps.length) sim.index = 0;
  // Long enough to read a line's explanation the first time it comes up; after that, just the change.
  const read = new Set();
  const next = () => {
    const line = sim.steps[sim.index]?.line, isNew = sim.why[line] && !read.has(line);
    read.add(line);
    simTimer = setTimeout(() => {
      if (!sim || sim.index >= sim.steps.length) return simStop();
      simShowStep(sim.index + 1);
      next();
    }, isNew ? Math.min(7000, 1100 + 45 * sim.why[line].length) : 1100);
  };
  next();
  simShowStep(sim.index);
}

function simStop() {
  if (!simTimer) return;
  clearTimeout(simTimer);
  simTimer = 0;
  if (sim) simDrawBar(sim.index, sim.steps.length);
}

// The drawing of one step: collections first, each on its own row, then the other values in one row.
// Pointers go under the inputs (the first step's collections) and anything as long as one, such as an answer array;
// not under a stack or a map that only holds some of the indexes.
// names: what each variable is, shown next to its name.
function simDraw(vars, before, inputs, names = {}) {
  const inputLengths = new Set(inputs.map(v => simShape(v.value)).filter(s => s.items).map(s => s.items.length));
  const old = name => before?.find(b => b.name === name);
  const pointers = vars.filter(v => simIsInt(v.value) && simPointer.test(v.name));
  const blocks = [], values = element('div', 'sim-values', '');
  for (const v of vars) {
    const shape = simShape(v.value), prev = old(v.name);
    const changedNow = before && (!prev || prev.value !== v.value);
    const prevShape = prev ? simShape(prev.value) : null;
    if (shape.kind === 'value') {
      const chip = element('span', 'sim-chip' + (changedNow ? ' changed' : ''), '');
      chip.append(element('span', 'sim-name', v.name), document.createTextNode(' = ' + v.value));
      if (names[v.name]) chip.append(element('span', 'sim-what', names[v.name]));
      values.append(chip);
      continue;
    }
    const block = element('div', 'sim-block', '');
    // A .NET Stack lists its top item first; a JavaScript stack is an array, which grows at its end.
    const title = element('div', 'sim-name', v.name + (/stack/i.test(v.name) && shape.kind === 'array' ? ' ' + (problem.language === 'javascript' ? t('(top last)') : t('(top first)')) : ''));
    if (names[v.name]) title.append(element('span', 'sim-what', names[v.name]));
    block.append(title);
    if (shape.kind === 'map') block.append(simMap(shape, prevShape?.kind === 'map' ? prevShape : null, before !== null && before !== undefined));
    else if (shape.kind === 'tree') block.append(simTree(shape, prevShape?.kind === 'tree' ? prevShape : null, Boolean(before)));
    else if (shape.kind === 'grid') block.append(simGrid(shape, prevShape?.kind === 'grid' ? prevShape : null));
    else block.append(simCells(shape, prevShape && prevShape.kind === shape.kind ? prevShape : null, shape.kind === 'list' || !inputLengths.has(shape.items.length) ? [] : pointers, before));
    blocks.push(block);
  }
  if (values.childElementCount) blocks.push(values);
  return blocks;
}

function simCells(shape, prevShape, pointers, before) {
  const wrap = element('div', 'sim-cells' + (shape.kind === 'list' ? ' sim-list' : ''), '');
  shape.items.forEach((item, k) => {
    const cell = element('div', 'sim-cell', '');
    const value = element('div', 'sim-value', item);
    if (prevShape && prevShape.items[k] !== item) value.classList.add('changed');
    else if (!prevShape && before) value.classList.add('changed');
    const here = pointers.filter(p => Number(p.value) === k);
    if (here.length) value.classList.add('pointed');
    cell.append(value, element('div', 'sim-index', String(k)), element('div', 'sim-pointer', here.map(p => p.name).join(' ')));
    wrap.append(cell);
  });
  if (!shape.items.length) wrap.append(element('span', 'note', t('empty')));
  return wrap;
}

// A tree, from its values level by level: null is a missing child, and "…" means it goes on.
// Each node gets its own column, in left-to-right order, so a left child is always left of its parent.
function simTree(shape, prevShape, hasBefore) {
  const make = (text, index, depth) => ({ text, index, depth, left: null, right: null });
  const root = make(shape.nodes[0], 0, 0), nodes = [root], waiting = [root];
  let i = 1;
  while (waiting.length && i < shape.nodes.length) {
    const parent = waiting.shift();
    for (const side of ['left', 'right']) {
      const text = shape.nodes[i];
      if (text !== undefined && text !== 'null') {
        parent[side] = make(text, i, parent.depth + 1);
        nodes.push(parent[side]);
        waiting.push(parent[side]);
      }
      i++;
    }
  }
  let column = 0;
  (function place(node) {
    if (!node) return;
    place(node.left);
    node.x = column++ * 30 + 22;
    node.y = node.depth * 52 + 22;
    place(node.right);
  })(root);
  const width = column * 30 + 14, height = Math.max(...nodes.map(n => n.y)) + 22;
  const svg = (tag, attributes, text = '') => {
    const e = document.createElementNS('http://www.w3.org/2000/svg', tag);
    for (const [name, value] of Object.entries(attributes)) e.setAttribute(name, value);
    e.textContent = text;
    return e;
  };
  const picture = svg('svg', { class: 'sim-tree', width, height, viewBox: `0 0 ${width} ${height}`, role: 'img', 'aria-label': shape.nodes.join(', ') });
  for (const n of nodes)
    for (const child of [n.left, n.right])
      if (child) picture.append(svg('line', { x1: n.x, y1: n.y, x2: child.x, y2: child.y }));
  // With the same node on top, what moved or changed under it. Another node on top is a move to another part of the tree.
  const sameTop = prevShape?.nodes[0] === shape.nodes[0];
  for (const n of nodes) {
    const changed = hasBefore && (sameTop ? prevShape.nodes[n.index] !== n.text : n === root);
    picture.append(svg('circle', { cx: n.x, cy: n.y, r: 18, class: changed ? 'changed' : '' }),
      svg('text', { x: n.x, y: n.y + 5, class: changed ? 'changed' : '', ...(n.text.length > 3 ? { textLength: 30, lengthAdjust: 'spacingAndGlyphs' } : {}) }, n.text));
  }
  return picture;
}

function simGrid(shape, prevShape) {
  const table = element('table', 'sim-grid', '');
  shape.rows.forEach((row, r) => {
    const tr = document.createElement('tr');
    row.forEach((item, c) => {
      const td = element('td', '', item);
      if (prevShape && prevShape.rows[r]?.[c] !== item) td.className = 'changed';
      tr.append(td);
    });
    table.append(tr);
  });
  return table;
}

function simMap(shape, prevShape, hasBefore) {
  const table = element('table', 'sim-map', '');
  if (!shape.entries.length) table.append(element('tr', 'note', t('empty')));
  for (const [key, value] of shape.entries) {
    const was = prevShape?.entries.find(e => e[0] === key);
    const tr = document.createElement('tr');
    if (hasBefore && (!was || was[1] !== value)) tr.className = 'changed';
    tr.append(element('td', '', key), element('td', '', '→ ' + value));
    table.append(tr);
  }
  return table;
}

// What changed since the step before, in a sentence. Names and values keep their left-to-right order in Hebrew (ltr()).
function simChanges(vars, before, explained = false) {
  const parts = [];
  for (const v of vars) {
    const prev = before.find(b => b.name === v.name);
    if (prev?.value === v.value) continue;
    const name = ltr(v.name);
    if (!prev) { parts.push(t('{0} starts as {1}', name, ltr(simShort(v.value)))); continue; }
    const shape = simShape(v.value), was = simShape(prev.value);
    if (shape.kind === 'map' && was.kind === 'map') {
      const added = shape.entries.filter(e => !was.entries.some(w => w[0] === e[0]));
      const updated = shape.entries.filter(e => was.entries.some(w => w[0] === e[0] && w[1] !== e[1]));
      const removed = was.entries.filter(w => !shape.entries.some(e => e[0] === w[0]));
      added.forEach(e => parts.push(t('{0} gets {1}', name, ltr(`${e[0]} → ${e[1]}`))));
      updated.forEach(e => parts.push(t('{0} is now {1}', ltr(`${v.name}[${e[0]}]`), ltr(e[1]))));
      removed.forEach(e => parts.push(t('{0} loses {1}', name, ltr(e[0]))));
      continue;
    }
    if (shape.kind === 'array' && was.kind === 'array') {
      if (shape.items.length === was.items.length + 1 && was.items.every((x, k) => x === shape.items[k])) { parts.push(t('{0} gets {1} at the end', name, ltr(shape.items.at(-1)))); continue; }
      if (shape.items.length === was.items.length - 1 && shape.items.every((x, k) => x === was.items[k])) { parts.push(t('{0} drops {1} from the end', name, ltr(was.items.at(-1)))); continue; }
      const diff = shape.items.map((x, k) => x !== was.items[k] ? k : -1).filter(k => k >= 0);
      if (shape.items.length === was.items.length && diff.length === 1) { parts.push(t('{0} is now {1}', ltr(`${v.name}[${diff[0]}]`), ltr(shape.items[diff[0]]))); continue; }
    }
    parts.push(t('{0} is now {1}', name, ltr(simShort(v.value))));
  }
  if (!parts.length) return explained ? t('Nothing.') : t('Nothing changes in this step: it checks a condition or moves to the next line.');
  return parts.join(', ') + '.'; // not capitalized: it starts with a variable's name
}

const simShort = value => value.length > 60 ? value.slice(0, 60) + '…' : value;

$('simulate').onclick = openSimulation;
$('simTest').onchange = simLoad;
$('simCode').onclick = simToggleCode;
$('simClose').onclick = $('simX').onclick = () => $('simDialog').close();
$('simDialog').addEventListener('close', () => { simStop(); sim = null; });
// On the page, not the window: the step buttons are redrawn at each step, which drops the focus.
document.addEventListener('keydown', e => {
  if (!$('simDialog').open || $('confirmDialog').open || !sim || ['SELECT', 'INPUT'].includes(e.target.tagName)) return;
  if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
    e.preventDefault();
    simStop();
    simShowStep(sim.index + (e.key === 'ArrowRight' ? 1 : -1));
  } else if (e.key === ' ' && e.target.tagName !== 'BUTTON') {
    e.preventDefault();
    simPlay();
  }
});
