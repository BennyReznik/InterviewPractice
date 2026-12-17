// The AI engineer path (ai-path.json): each stage has a short lesson, tasks to build and questions to answer.
// It's shown in the pattern guide's view. Uses $, element() and loadList() from app.js, guideSection(), guideList(),
// guideTable() and openFromGuide() from patterns.js, and showTrack(), writtenApi() and openQuestion() from written.js.
let aiPath = null;

async function loadPath() {
  if (!aiPath) {
    const response = await fetch('ai-path.json');
    if (!response.ok) throw new Error('The AI engineer path could not be loaded.');
    aiPath = await response.json();
  }
  return aiPath;
}

// Shows the path at one stage ("AI 1. Answers from documents"), or the one shown last.
async function showPath(lesson) {
  const data = await loadPath();
  const [tasks, questions] = await Promise.all([loadList().catch(() => []), writtenApi('/ai').then(t => t.items).catch(() => [])]);
  if ($('track').value !== 'path') return; // something else was chosen while this was loading
  const stage = data.stages.find(s => s.lesson === (lesson ?? localStorage.getItem('pathStage'))) ?? data.stages[0];
  localStorage.setItem('pathStage', stage.lesson);

  $('guideIntro').textContent = data.intro;
  $('guideNav').replaceChildren(...data.stages.map(s => {
    const b = element('button', 'written-item' + (s === stage ? ' current' : ''), s.lesson.replace(/^AI /, ''));
    b.onclick = () => showPath(s.lesson).catch(e => $('guideMain').replaceChildren(e.message));
    return b;
  }));
  const byId = (items, ids) => ids.map(id => items.find(i => i.id === id)).filter(Boolean);
  showStage(stage, byId(tasks, stage.tasks), byId(questions, stage.questions));
}

function showStage(stage, tasks, questions) {
  const marks = { due: '↻ due for review', solved: '✓ solved', started: '• started', new: 'new' };
  const solved = tasks.filter(t => ['solved', 'due'].includes(t.status)).length;
  const answered = questions.filter(q => q.answered).length;

  const build = element('ol', 'guide-problems', '');
  build.append(...tasks.map(t => pathLink(t.title, t.status, marks[t.status] ?? '', () => openFromGuide(t.id))));
  const ask = element('ul', 'guide-problems', '');
  ask.append(...questions.map(q => pathLink(q.question, q.answered ? 'solved' : 'new', q.answered ? '✓ answered' : '', () => openPathQuestion(q.id))));

  $('guideMain').replaceChildren(
    element('h2', '', stage.lesson.replace(/^AI \d+\.\s*/, '')),
    element('p', 'guide-summary', stage.summary),
    element('p', 'note', `${solved} of ${tasks.length} tasks solved, ${answered} of ${questions.length} questions answered`),
    ...stage.sections.map(s => guideSection(s.title,
      ...(s.text ?? []).map(t => element('p', '', t)),
      ...(s.items ? [guideList('ul', s.items)] : []),
      ...(s.steps ? [guideList('ol', s.steps)] : []),
      ...(s.table ? [guideTable(s.table.head, s.table.rows)] : []),
      ...(s.code ? [element('pre', 'guide-code', s.code)] : []))),
    guideSection('Build it', element('p', 'note', 'Write one method in a small project. Start with the first one.'), build),
    guideSection('Interview questions', element('p', 'note', 'Answer in your own words, then compare with the key points.'), ask));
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
