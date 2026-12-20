// Hebrew: the interface and the guides in Hebrew, right to left. Problems, hints and written questions stay in English,
// as in most interviews in Israel, and so does code. The language is kept in this browser (localStorage "lang"); the
// switch at the bottom of the menu saves your work and reloads the page (menu.js).
// t() translates an interface text through HE in he.js, and fills {0}, {1}… from its arguments. A text with numbers or
// names in it, such as a message from the server, can match one of HE_PATTERNS instead. Without a translation it stays
// English. The page's own HTML is translated here, before app.js reads it.
const LANG = localStorage.getItem('lang') === 'he' ? 'he' : 'en';

function t(text, ...args) {
  let s = text;
  if (LANG === 'he' && typeof text === 'string') {
    s = HE[text];
    if (s === undefined) {
      const pattern = HE_PATTERNS.find(([re]) => re.test(text));
      s = pattern ? text.replace(pattern[0], pattern[1]) : text;
    }
  }
  return args.length ? s.replace(/\{(\d+)\}/g, (m, i) => args[i] ?? m) : s;
}

// A lesson's name ("4. Prefix sum"), translated, without its number.
const lessonTitle = lesson => t(lesson).replace(/^(AI )?\d+\.\s*/, '');

// The guides (patterns.json and the others) have a Hebrew copy next to them, such as patterns.he.json.
const dataFile = name => LANG === 'he' ? name.replace(/\.json$/, '.he.json') : name;

// Code, names and values inside a Hebrew sentence, such as "nums[2]" or "8 → 1", kept in their left-to-right order.
const ltr = text => LANG === 'he' ? '\u2066' + text + '\u2069' : String(text);

// "you used 2 hints and you watched the simulation": the parts of a sentence the server joined, each translated.
function joinedReasons(text) {
  if (LANG !== 'he') return text;
  const parts = text.split(/, | and /).map(p => t(p));
  return parts.length === 1 ? parts[0] : parts.slice(0, -1).join(', ') + ' ו' + parts.at(-1);
}

function translatePage(root) {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let node; (node = walker.nextNode());) {
    const key = node.nodeValue.replace(/\s+/g, ' ').trim();
    if (key && HE[key] !== undefined) node.nodeValue = node.nodeValue.match(/^\s*/)[0] + HE[key] + node.nodeValue.match(/\s*$/)[0];
  }
  for (const e of root.querySelectorAll('[title], [placeholder], [aria-label]')) {
    for (const name of ['title', 'placeholder', 'aria-label']) {
      const value = e.getAttribute(name);
      if (value && HE[value] !== undefined) e.setAttribute(name, HE[value]);
    }
  }
}

if (LANG === 'he') {
  document.documentElement.lang = 'he';
  document.documentElement.dir = 'rtl';
  document.title = t(document.title);
  translatePage(document.body);
}
// Text you type can be in either language: each box takes the direction of what's typed in it.
for (const id of ['writtenAnswer', 'chatInput']) document.getElementById(id).dir = 'auto';
