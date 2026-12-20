// A small drag-and-drop diagram editor for system design answers: typed boxes and labelled arrows.
// createDiagram(host, onChange) returns { load(diagram), get(), isEmpty() }.
function createDiagram(host, onChange) {
  const NS = 'http://www.w3.org/2000/svg';
  const VW = 1000, VH = 560, W = 150, H = 54;
  const types = {
    client: [t('Client'), '#3794ff'], balancer: [t('Load balancer'), '#b5cea8'], service: [t('Service'), '#4ec9b0'],
    database: [t('Database'), '#c586c0'], cache: [t('Cache'), '#d7ba7d'], queue: [t('Queue'), '#ce9178'],
    storage: [t('Storage'), '#9cdcfe'], external: [t('External'), '#9d9d9d'], note: [t('Note'), '#6a6a6a']
  };
  let nodes = [], edges = [], selected = null, drag = null, nextId = 1;

  const make = (tag, attrs = {}, parent) => {
    const e = document.createElementNS(NS, tag);
    for (const [k, v] of Object.entries(attrs)) e.setAttribute(k, v);
    parent?.append(e);
    return e;
  };

  // Toolbar: one button per box type, the label of what's selected, Delete and Clear.
  const toolbar = element('div', 'diagram-tools', '');
  for (const [type, [name, color]] of Object.entries(types)) {
    const b = element('button', 'add-box', '+ ' + name);
    b.style.borderInlineStartColor = color;
    b.title = t('Add a box: {0}', name);
    b.onclick = () => add(type);
    toolbar.append(b);
  }
  const label = element('input', '', '');
  label.placeholder = t('Select a box or arrow to name it');
  label.setAttribute('aria-label', t('Name of the selected box or arrow'));
  label.maxLength = 80;
  label.dir = 'auto';
  const remove = element('button', '', t('Delete'));
  remove.title = t('Delete the selected box or arrow (Delete key)');
  const clear = element('button', '', t('Clear'));
  toolbar.append(label, remove, clear);

  const svg = make('svg', { viewBox: `0 0 ${VW} ${VH}`, class: 'diagram', tabindex: '0', role: 'img', 'aria-label': t('Diagram'), direction: 'ltr' });
  const defs = make('defs');
  make('path', { d: 'M0,0 L10,5 L0,10 z', fill: '#c8c8c8' }, make('marker', { id: 'arrow', viewBox: '0 0 10 10', refX: '10', refY: '5', markerWidth: '8', markerHeight: '8', orient: 'auto-start-reverse' }, defs));
  const help = element('p', 'note', t('Add boxes with the buttons, drag them to move. Drag from the blue dot on a box to another box to draw an arrow. Click a box or arrow, then type its name above.'));
  // On a narrow window the drawing keeps a readable size and scrolls sideways.
  const scroll = element('div', 'diagram-scroll', '');
  scroll.append(svg);
  host.replaceChildren(toolbar, scroll, help);

  const point = e => {
    const p = svg.createSVGPoint();
    p.x = e.clientX; p.y = e.clientY;
    return p.matrixTransform(svg.getScreenCTM().inverse());
  };
  const nodeAt = (x, y) => [...nodes].reverse().find(n => x >= n.x && x <= n.x + W && y >= n.y && y <= n.y + H);
  const changed = () => { render(); onChange(); };

  // New boxes go in the first free spot of a grid, so they don't land on top of each other.
  function add(type) {
    let x = 30, y = 30;
    search: for (let row = 0; row < 8; row++)
      for (let col = 0; col < 5; col++) {
        x = 30 + col * 195; y = 30 + row * 85;
        if (!nodes.some(n => Math.abs(n.x - x) < W && Math.abs(n.y - y) < H)) break search;
      }
    const node = { id: 'n' + nextId++, type, label: types[type][0], x, y };
    nodes.push(node);
    select({ kind: 'node', id: node.id });
    changed();
    label.focus();
    label.select();
  }

  function select(s) {
    selected = s;
    const item = current();
    label.disabled = !item;
    label.value = item?.label ?? '';
    remove.disabled = !item;
    render();
  }
  const current = () => selected?.kind === 'node' ? nodes.find(n => n.id === selected.id)
    : selected?.kind === 'edge' ? edges[selected.index] : null;

  function deleteSelected() {
    if (selected?.kind === 'node') {
      nodes = nodes.filter(n => n.id !== selected.id);
      edges = edges.filter(e => e.from !== selected.id && e.to !== selected.id);
    } else if (selected?.kind === 'edge') {
      edges.splice(selected.index, 1);
    } else return;
    select(null);
    onChange();
  }

  // Where the line from a box's centre toward (tx, ty) leaves the box.
  function border(n, tx, ty) {
    const cx = n.x + W / 2, cy = n.y + H / 2, dx = tx - cx, dy = ty - cy;
    if (!dx && !dy) return [cx, cy];
    const s = Math.min(dx ? (W / 2 + 4) / Math.abs(dx) : Infinity, dy ? (H / 2 + 4) / Math.abs(dy) : Infinity);
    return [cx + dx * s, cy + dy * s];
  }

  function wrap(text, max = 18) {
    const lines = [''];
    for (const word of text.split(/\s+/)) {
      if ((lines.at(-1) + ' ' + word).trim().length > max && lines.at(-1)) lines.push(word);
      else lines[lines.length - 1] = (lines.at(-1) + ' ' + word).trim();
    }
    return lines.slice(0, 2).map((l, i, all) => i === 1 && lines.length > 2 ? l.slice(0, max - 1) + '…' : l);
  }

  function render() {
    svg.replaceChildren(defs);
    if (!nodes.length) make('text', { x: VW / 2, y: VH / 2, class: 'diagram-empty', 'text-anchor': 'middle' }, svg).textContent = t('Start with the boxes above: for example Client, Service and Database.');
    edges.forEach((e, index) => {
      const a = nodes.find(n => n.id === e.from), b = nodes.find(n => n.id === e.to);
      if (!a || !b) return;
      const [x1, y1] = border(a, b.x + W / 2, b.y + H / 2), [x2, y2] = border(b, a.x + W / 2, a.y + H / 2);
      const isSelected = selected?.kind === 'edge' && selected.index === index;
      const g = make('g', { 'data-edge': index, class: 'edge' + (isSelected ? ' selected' : '') }, svg);
      make('line', { x1, y1, x2, y2, class: 'edge-hit' }, g);
      make('line', { x1, y1, x2, y2, class: 'edge-line', 'marker-end': 'url(#arrow)' }, g);
      if (e.label) make('text', { x: (x1 + x2) / 2, y: (y1 + y2) / 2 - 6, class: 'edge-label', 'text-anchor': 'middle' }, g).textContent = e.label;
    });
    for (const n of nodes) {
      const [name, color] = types[n.type];
      const isSelected = selected?.kind === 'node' && selected.id === n.id;
      const g = make('g', { 'data-node': n.id, class: 'node' + (isSelected ? ' selected' : ''), transform: `translate(${n.x},${n.y})` }, svg);
      make('rect', { width: W, height: H, rx: n.type === 'database' ? 16 : 6, stroke: color, class: 'box' + (n.type === 'note' ? ' note' : '') }, g);
      make('text', { x: 8, y: 13, class: 'box-type', fill: color }, g).textContent = name;
      const lines = wrap(n.label);
      lines.forEach((line, i) => make('text', { x: W / 2, y: H / 2 + 8 + (i - (lines.length - 1) / 2) * 15, class: 'box-label', 'text-anchor': 'middle' }, g).textContent = line);
      make('circle', { cx: W, cy: H / 2, r: 7, class: 'handle', 'data-handle': n.id }, g);
    }
    if (drag?.kind === 'connect') {
      const from = nodes.find(n => n.id === drag.from);
      const [x1, y1] = border(from, drag.x, drag.y);
      make('line', { x1, y1, x2: drag.x, y2: drag.y, class: 'edge-line drawing', 'marker-end': 'url(#arrow)' }, svg);
    }
  }

  svg.addEventListener('pointerdown', e => {
    const p = point(e);
    const handle = e.target.closest('[data-handle]'), nodeEl = e.target.closest('[data-node]'), edgeEl = e.target.closest('[data-edge]');
    svg.focus();
    if (handle) {
      drag = { kind: 'connect', from: handle.dataset.handle, x: p.x, y: p.y };
    } else if (nodeEl) {
      const n = nodes.find(n => n.id === nodeEl.dataset.node);
      select({ kind: 'node', id: n.id });
      drag = { kind: 'move', id: n.id, dx: p.x - n.x, dy: p.y - n.y, moved: false };
    } else if (edgeEl) {
      select({ kind: 'edge', index: Number(edgeEl.dataset.edge) });
      return;
    } else {
      select(null);
      return;
    }
    svg.setPointerCapture(e.pointerId);
    e.preventDefault();
  });

  svg.addEventListener('pointermove', e => {
    if (!drag) return;
    const p = point(e);
    if (drag.kind === 'move') {
      const n = nodes.find(n => n.id === drag.id);
      n.x = Math.round(Math.max(0, Math.min(VW - W, p.x - drag.dx)));
      n.y = Math.round(Math.max(0, Math.min(VH - H, p.y - drag.dy)));
      drag.moved = true;
    } else {
      drag.x = p.x; drag.y = p.y;
    }
    render();
  });

  svg.addEventListener('pointerup', e => {
    if (!drag) return;
    const d = drag;
    drag = null;
    if (d.kind === 'move') {
      if (d.moved) onChange();
      render();
      return;
    }
    const p = point(e), target = nodeAt(p.x, p.y);
    if (target && target.id !== d.from && !edges.some(x => x.from === d.from && x.to === target.id)) {
      edges.push({ from: d.from, to: target.id, label: '' });
      select({ kind: 'edge', index: edges.length - 1 });
      onChange();
      label.focus();
    } else {
      render();
    }
  });

  svg.addEventListener('dblclick', () => { if (current()) { label.focus(); label.select(); } });
  svg.addEventListener('keydown', e => {
    if (e.key === 'Delete' || e.key === 'Backspace') { e.preventDefault(); deleteSelected(); }
  });
  label.addEventListener('input', () => {
    const item = current();
    if (!item) return;
    item.label = label.value;
    changed();
  });
  label.addEventListener('keydown', e => { if (e.key === 'Enter') svg.focus(); });
  remove.onclick = deleteSelected;
  clear.onclick = () => {
    if (!clear.dataset.confirm) {
      clear.dataset.confirm = '1';
      clear.textContent = t('Confirm clear');
      setTimeout(() => { delete clear.dataset.confirm; clear.textContent = t('Clear'); }, 3000);
      return;
    }
    delete clear.dataset.confirm;
    clear.textContent = t('Clear');
    nodes = []; edges = [];
    select(null);
    onChange();
  };

  return {
    load(diagram) {
      nodes = (diagram?.nodes ?? []).map(n => ({ ...n }));
      edges = (diagram?.edges ?? []).map(e => ({ ...e }));
      nextId = Math.max(0, ...nodes.map(n => Number(String(n.id).replace(/\D/g, '')) || 0)) + 1;
      drag = null;
      select(null);
    },
    get: () => ({ nodes: nodes.map(n => ({ ...n })), edges: edges.map(e => ({ ...e })) }),
    isEmpty: () => nodes.length === 0
  };
}
