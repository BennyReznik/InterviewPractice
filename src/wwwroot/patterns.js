// The pattern guide: for each lesson, how to recognise the pattern and the steps from the question to the code
// (patterns.json), with the lesson's problems to open. Uses $, element(), loadList() and choose() from app.js
// and showTrack() from written.js.
const guide = { data: null, lesson: null };

async function loadGuide() {
  if (!guide.data) {
    const response = await fetch(dataFile('patterns.json'));
    if (!response.ok) throw new Error(t('The pattern guide could not be loaded.'));
    guide.data = await response.json();
  }
  return guide.data;
}

// Shows the guide, at one lesson ("4. Prefix sum"), or the one shown last.
async function showGuide(lesson) {
  const data = await loadGuide();
  const list = await loadList().catch(() => []);
  if (currentTrack !== 'patterns') return; // something else was chosen while this was loading
  const lessons = data.patterns.map(p => p.lesson);
  guide.lesson = [lesson, guide.lesson, localStorage.getItem('guideLesson')].find(l => lessons.includes(l)) ?? lessons[0];
  localStorage.setItem('guideLesson', guide.lesson);

  $('guideIntro').textContent = data.intro;
  $('guideNav').replaceChildren(...lessons.map(l => {
    const b = element('button', 'written-item' + (l === guide.lesson ? ' current' : ''), t(l));
    b.onclick = () => showGuide(l).catch(e => $('guideMain').replaceChildren(e.message));
    return b;
  }));
  showPattern(data.patterns.find(p => p.lesson === guide.lesson), list.filter(p => p.lesson === guide.lesson));
}

// Parts of a lesson, also used by the AI engineer path (path.js).
function guideSection(title, ...content) {
  const s = element('section', 'guide-section', '');
  s.append(element('h3', '', title), ...content);
  return s;
}

function guideList(tag, texts) {
  const list = document.createElement(tag);
  list.append(...texts.map(text => element('li', '', text)));
  return list;
}

// A cell is text or an element.
function guideTable(head, rows) {
  const table = element('table', 'guide-table', '');
  table.createTHead().insertRow().append(...head.map(h => element('th', '', h)));
  const body = table.createTBody();
  for (const row of rows) body.insertRow().append(...row.map(c => { const cell = element('td', '', ''); cell.append(c); return cell; }));
  return table;
}

function showPattern(p, problems) {
  const section = guideSection, items = guideList;
  const table = guideTable([t('When the question asks…'), t('What changes'), t('Problem')], p.variations.map(([when, change, title]) => {
    const problem = problems.find(q => q.title.startsWith(title));
    if (!problem) return [when, change, title];
    const open = element('button', 'link', title);
    open.onclick = () => openFromGuide(problem.id);
    return [when, change, open];
  }));

  const template = document.createElement('details');
  template.append(element('summary', '', t('Show the code template (try a problem first: it can give one away)')), element('pre', 'guide-code', preferredLanguage() === 'javascript' ? p.templateJs : p.template));

  const marks = { due: t('↻ due for review'), solved: t('✓ solved'), started: t('• started'), new: t('new') };
  const list = element('ul', 'guide-problems', '');
  list.append(...problems.map(q => {
    const li = element('li', '', '');
    const open = element('button', 'link', q.title);
    open.onclick = () => openFromGuide(q.id);
    li.append(open, element('span', 'guide-status ' + q.status, marks[q.status] ?? ''));
    return li;
  }));

  const quizLink = element('button', '', t('Quiz: name the pattern'));
  quizLink.title = t('Read a problem as a story and say which pattern fits');
  quizLink.onclick = () => showTrack('quiz');
  $('guideMain').replaceChildren(
    element('h2', '', lessonTitle(p.lesson)),
    element('p', 'guide-summary', p.summary),
    section(t('How to spot it'), items('ul', p.spot)),
    section(t('Steps'), items('ol', p.steps)),
    section(t('How it changes from problem to problem'), table),
    section(t('Template'), template),
    section(t('Common mistakes'), items('ul', p.mistakes)),
    section(t('Problems in this lesson'), list),
    quizLink);
  $('guideMain').scrollTop = 0;
}

async function openFromGuide(id) {
  await showTrack('coding');
  await choose(id);
}
