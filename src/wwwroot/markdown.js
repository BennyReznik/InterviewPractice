// Shows an AI's Markdown as formatted text: paragraphs, headings, lists, code blocks, simple tables, **bold**,
// *italic* and `code`. Built from page elements, never from HTML, so nothing in the text can run.
// Used by the chat (chat.js) and the AI tutor's feedback box (agent.js). Uses element() from app.js.
const listItem = /^\s*([-*+]|\d+[.)])\s+/;
const tableRow = /^\s*\|.*\|\s*$/;
const isBlockStart = line => /^\s*```/.test(line) || /^#{1,6}\s/.test(line) || listItem.test(line) || tableRow.test(line);

function markdown(text, className = '') {
  const root = element('div', `md ${className}`.trim());
  const lines = text.replace(/\r\n/g, '\n').split('\n');
  let i = 0;
  while (i < lines.length) {
    const line = lines[i];
    if (/^\s*```/.test(line)) {
      const code = [];
      for (i++; i < lines.length && !/^\s*```/.test(lines[i]); i++) code.push(lines[i]);
      i++;
      const pre = document.createElement('pre');
      pre.append(element('code', '', code.join('\n')));
      root.append(pre);
    } else if (!line.trim()) {
      i++;
    } else if (/^#{1,6}\s/.test(line)) {
      const heading = element('p', 'md-heading');
      heading.append(...inline(line.replace(/^#{1,6}\s+/, '')));
      root.append(heading);
      i++;
    } else if (listItem.test(line)) {
      const ordered = /^\s*\d/.test(line);
      const list = document.createElement(ordered ? 'ol' : 'ul');
      if (ordered) list.start = parseInt(line, 10) || 1;
      // Until the list ends, or switches between numbers and bullets.
      while (i < lines.length && listItem.test(lines[i]) && /^\s*\d/.test(lines[i]) === ordered) {
        let content = lines[i++].replace(listItem, '');
        // An indented line that isn't a new item continues this one.
        while (i < lines.length && /^\s{2,}\S/.test(lines[i]) && !listItem.test(lines[i])) content += ' ' + lines[i++].trim();
        const li = document.createElement('li');
        li.append(...inline(content));
        list.append(li);
      }
      root.append(list);
    } else if (tableRow.test(line)) {
      const rows = [];
      while (i < lines.length && tableRow.test(lines[i])) rows.push(lines[i++]);
      const cells = row => row.trim().replace(/^\||\|$/g, '').split('|').map(c => c.trim());
      const table = document.createElement('table');
      rows.filter(r => !/^\s*\|?[\s:|-]+\|?\s*$/.test(r)).forEach((r, n) => {
        const tr = table.insertRow();
        for (const c of cells(r)) {
          const cell = document.createElement(n === 0 && rows.length > 1 && /^\s*\|?[\s:|-]+\|?\s*$/.test(rows[1]) ? 'th' : 'td');
          cell.append(...inline(c));
          tr.append(cell);
        }
      });
      root.append(table);
    } else {
      const p = document.createElement('p');
      p.append(...inline(line));
      for (i++; i < lines.length && lines[i].trim() && !isBlockStart(lines[i]); i++) p.append(document.createElement('br'), ...inline(lines[i]));
      root.append(p);
    }
  }
  return root;
}

// **bold**, *italic*, `code` and [text](link) (shown as its text) inside one line.
function inline(text) {
  const nodes = [];
  const pattern = /`([^`]+)`|\*\*(.+?)\*\*|\*([^*\s](?:[^*]*[^*\s])?)\*|\[([^\]]+)\]\([^)\s]+\)/g;
  let last = 0, m;
  while ((m = pattern.exec(text))) {
    if (m.index > last) nodes.push(document.createTextNode(text.slice(last, m.index)));
    if (m[1] !== undefined) nodes.push(element('code', '', m[1]));
    else if (m[2] !== undefined) { const b = document.createElement('strong'); b.append(...inline(m[2])); nodes.push(b); }
    else if (m[3] !== undefined) { const em = document.createElement('em'); em.append(...inline(m[3])); nodes.push(em); }
    else nodes.push(document.createTextNode(m[4]));
    last = pattern.lastIndex;
  }
  if (last < text.length) nodes.push(document.createTextNode(text.slice(last)));
  return nodes;
}
