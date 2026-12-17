// The pattern guide: for each lesson, how to recognise the pattern and the steps from the question to the code
// (patterns.json), with the lesson's problems to open. Uses $, element(), loadList() and choose() from app.js
// and showTrack() from written.js.
const guide = { data: null, lesson: null };

async function loadGuide() {
  if (!guide.data) {
    const response = await fetch('patterns.json');
    if (!response.ok) throw new Error('The pattern guide could not be loaded.');
    guide.data = await response.json();
  }
  return guide.data;
}

// Shows the guide, at one lesson ("4. Prefix sum"), or the one shown last.
async function showGuide(lesson) {
  const data = await loadGuide();
  const list = await loadList().catch(() => []);
  const lessons = data.patterns.map(p => p.lesson);
  guide.lesson = [lesson, guide.lesson, localStorage.getItem('guideLesson')].find(l => lessons.includes(l)) ?? lessons[0];
  localStorage.setItem('guideLesson', guide.lesson);

  $('guideIntro').textContent = data.intro;
  $('guideNav').replaceChildren(...lessons.map(l => {
    const b = element('button', 'written-item' + (l === guide.lesson ? ' current' : ''), l);
    b.onclick = () => showGuide(l).catch(e => $('guideMain').replaceChildren(e.message));
    return b;
  }));
  showPattern(data.patterns.find(p => p.lesson === guide.lesson), list.filter(p => p.lesson === guide.lesson));
}

function showPattern(p, problems) {
  const section = (title, ...content) => { const s = element('section', 'guide-section', ''); s.append(element('h3', '', title), ...content); return s; };
  const items = (tag, texts) => { const l = document.createElement(tag); l.append(...texts.map(t => element('li', '', t))); return l; };

  const table = document.createElement('table');
  table.className = 'guide-table';
  const head = table.createTHead().insertRow();
  ['When the question asks…', 'What changes', 'Problem'].forEach(h => head.append(element('th', '', h)));
  const body = table.createTBody();
  for (const [when, change, title] of p.variations) {
    const row = body.insertRow();
    row.append(element('td', '', when), element('td', '', change));
    const cell = row.insertCell();
    const problem = problems.find(q => q.title.startsWith(title));
    if (problem) {
      const open = element('button', 'link', title);
      open.onclick = () => openFromGuide(problem.id);
      cell.append(open);
    } else cell.textContent = title;
  }

  const template = document.createElement('details');
  template.append(element('summary', '', 'Show the code template (try a problem first: it can give one away)'), element('pre', 'guide-code', p.template));

  const marks = { due: '↻ due for review', solved: '✓ solved', started: '• started', new: 'new' };
  const list = element('ul', 'guide-problems', '');
  list.append(...problems.map(q => {
    const li = element('li', '', '');
    const open = element('button', 'link', q.title);
    open.onclick = () => openFromGuide(q.id);
    li.append(open, element('span', 'guide-status ' + q.status, marks[q.status] ?? ''));
    return li;
  }));

  const quizLink = element('button', '', 'Quiz: name the pattern');
  quizLink.title = 'Read a problem as a story and say which pattern fits';
  quizLink.onclick = () => showTrack('quiz');
  $('guideMain').replaceChildren(
    element('h2', '', p.lesson.replace(/^\d+\.\s*/, '')),
    element('p', 'guide-summary', p.summary),
    section('How to spot it', items('ul', p.spot)),
    section('Steps', items('ol', p.steps)),
    section('How it changes from problem to problem', table),
    section('Template', template),
    section('Common mistakes', items('ul', p.mistakes)),
    section('Problems in this lesson', list),
    quizLink);
  $('guideMain').scrollTop = 0;
}

async function openFromGuide(id) {
  await showTrack('coding');
  await choose(id);
}
