// The AI engineer path (ai-path.json): each stage has a short lesson, tasks to build and questions to answer.
// It's shown in the pattern guide's view. Uses $, element() and loadList() from app.js, guideSection(), guideList(),
// guideTable() and openFromGuide() from patterns.js, and showTrack(), writtenApi() and openQuestion() from written.js.
let aiPath = null;

async function loadPath() {
  if (!aiPath) {
    const response = await fetch(dataFile('ai-path.json'));
    if (!response.ok) throw new Error(t('The AI engineer path could not be loaded.'));
    aiPath = await response.json();
  }
  return aiPath;
}

// Shows the path at one stage ("AI 1. Answers from documents"), or the one shown last.
async function showPath(lesson) {
  const data = await loadPath();
  const [tasks, questions] = await Promise.all([loadList().catch(() => []), writtenApi('/ai').then(t => t.items).catch(() => [])]);
  if (currentTrack !== 'path') return; // something else was chosen while this was loading
  const stage = data.stages.find(s => s.lesson === (lesson ?? localStorage.getItem('pathStage'))) ?? data.stages[0];
  localStorage.setItem('pathStage', stage.lesson);
  const labs = stage.labs ? [await labLinks(stage.labs)] : [];
  if (currentTrack !== 'path') return;

  $('guideIntro').textContent = data.intro;
  $('guideNav').replaceChildren(...data.stages.map(s => {
    const b = element('button', 'written-item' + (s === stage ? ' current' : ''), t(s.lesson).replace(/^AI /, ''));
    b.onclick = () => showPath(s.lesson).catch(e => $('guideMain').replaceChildren(e.message));
    return b;
  }));
  const byId = (items, ids) => ids.map(id => items.find(i => i.id === id)).filter(Boolean);
  showStage(stage, byId(tasks, stage.tasks), byId(questions, stage.questions), labs);
}

function showStage(stage, tasks, questions, labs) {
  const marks = { due: t('↻ due for review'), solved: t('✓ solved'), started: t('• started'), new: t('new') };
  const solved = tasks.filter(t => ['solved', 'due'].includes(t.status)).length;
  const answered = questions.filter(q => q.answered).length;

  const build = element('ol', 'guide-problems', '');
  build.append(...tasks.map(t => pathLink(t.title, t.status, marks[t.status] ?? '', () => openFromGuide(t.id))));
  const ask = element('ul', 'guide-problems', '');
  ask.append(...questions.map(q => pathLink(q.question, q.answered ? 'solved' : 'new', q.answered ? t('✓ answered') : '', () => openPathQuestion(q.id))));

  $('guideMain').replaceChildren(
    element('h2', '', lessonTitle(stage.lesson)),
    element('p', 'guide-summary', stage.summary),
    element('p', 'note', t('{0} of {1} tasks solved, {2} of {3} questions answered', solved, tasks.length, answered, questions.length)),
    ...stage.sections.map(s => guideSection(s.title,
      ...(s.text ?? []).map(text => element('p', '', text)),
      ...(s.items ? [guideList('ul', s.items)] : []),
      ...(s.steps ? [guideList('ol', s.steps)] : []),
      ...(s.table ? [guideTable(s.table.head, s.table.rows)] : []),
      ...(s.code ? [element('pre', 'guide-code', s.code)] : []))),
    guideSection(t('Build it'), element('p', 'note', t('Write one method in a small project. Start with the first one.')), build),
    ...labs,
    guideSection(t('Interview questions'), element('p', 'note', t('Answer in your own words, then compare with the key points.')), ask));
  $('guideMain').scrollTop = 0;
}

function pathLink(text, status, mark, open) {
  const li = element('li', '', '');
  const b = element('button', 'link', text);
  b.onclick = open;
  li.append(b, element('span', 'guide-status ' + status, mark));
  return li;
}

async function openPathQuestion(id) {
  localStorage.setItem('subject-ai', ''); // a chosen subject could hide the question
  await showTrack('ai');
  await openQuestion(id).catch(e => writtenStatus(e.message));
}
