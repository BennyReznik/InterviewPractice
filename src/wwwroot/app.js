const $ = id => document.getElementById(id);
const labels = {
  'passed': t('Passed'), 'wrong-answer': t('Wrong answer'), 'runtime-error': t('Runtime error'),
  'time-limit': t('Time limit exceeded'), 'compile-error': t('Compile error'), 'not-run': t('Not run')
};
let editor, problem, revision = 0, seconds = 0, loading = true, dirty = false, saveTimer = 0, queue = Promise.resolve();

// JavaScript errors go to the app's log (work/logs), so problems in the page can be found later.
// At most 20 per page load, and not the "Canceled" errors the editor uses for stopped suggestions.
let errorsSent = 0;
function reportError(message, source, line, stack) {
  if (errorsSent++ >= 20 || /^Canceled/.test(message)) return;
  fetch('/api/client-error', {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ message: String(message), source, line, stack })
  }).catch(() => {});
}
addEventListener('error', e => reportError(e.message, e.filename, e.lineno, e.error?.stack));
addEventListener('unhandledrejection', e => reportError(e.reason?.message ?? String(e.reason), null, null, e.reason?.stack));

function today() {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

async function api(path, options = {}) {
  let response;
  try {
    response = await fetch('/api/problems' + path, { headers: { 'Content-Type': 'application/json' }, ...options });
  } catch {
    throw new Error(t('The app is not responding. Check that Docker is running.'));
  }
  const body = await response.json().catch(() => ({}));
  if (body.revision !== undefined) revision = body.revision;
  if (response.status === 409) throw new Error(t('This problem was changed in another tab. Copy your code if you need it, then reload the page.'));
  if (!response.ok) throw new Error(body.error ? t(body.error) : t('Something went wrong ({0}).', response.status));
  return body;
}

const work = () => ({
  code: editor.getValue(), time: bigO($('time').value), space: bigO($('space').value),
  trace: $('trace').value, seconds, revision, rows: readRows(), custom: readCustoms(), answers: readAnswers(), hintsShown, noteShown, skipTrace,
  simulated, slowerShown, solutionShown, lang: problem.language
});

// The language you last chose above the editor: new problems and reviews open in it.
const preferredLanguage = () => localStorage.getItem('codeLang') || 'csharp';

// The complexity boxes show a fixed "O(" and ")" around what you type; the saved answer is the whole "O(n)".
// Typing the O( ) yourself, or an answer saved before this, is unwrapped so it isn't doubled.
const insideO = value => {
  const v = (value || '').trim();
  const m = v.match(/^O\s*\((.*)\)\s*$/is) || v.match(/^O\s*\((.*)$/is);
  return m ? m[1].trim() : v;
};
const bigO = value => insideO(value) ? `O(${insideO(value)})` : '';

// After a submit, each complexity box turns green if it matches the reference solution, or red with the expected
// answer under it. check: { time: { correct, expected }, space: ... } from the server, or null to clear both.
// Changing a box clears its color.
function showComplexity(check, ids = ['time', 'space']) {
  for (const id of ids) {
    const answer = check?.[id];
    $(id).classList.toggle('answer-right', answer?.correct === true);
    $(id).classList.toggle('answer-wrong', answer?.correct === false);
    if (answer?.correct === false) $(id).setAttribute('aria-invalid', 'true'); else $(id).removeAttribute('aria-invalid');
    $(id + 'Expected').hidden = !answer;
    $(id + 'Expected').textContent = !answer ? '' : answer.correct ? t('Correct') : t('Expected: {0}', answer.expected);
    $(id + 'Expected').classList.toggle('wrong', answer?.correct === false);
  }
}

// Hints: one at a time, each only after a warning. The count is saved and sent with each attempt.
let hintsShown = 0;
// The simulation (sim.js): watched in this attempt, and whether its code was shown. The list of solutions (ways.js) records
// a slower one that was opened, or the full solution, like the simulation's code. Each counts toward how the review went.
let simulated = false, slowerShown = false, solutionShown = false;

function showHints() {
  $('hints').replaceChildren(...problem.hints.slice(0, hintsShown).map(h => element('li', '', h)));
  $('hintWarning').hidden = true;
  const left = problem.hints.length - hintsShown;
  $('hint').hidden = problem.hints.length === 0;
  $('hint').disabled = left === 0;
  $('hint').textContent = left === 0 ? t('No more hints') : t('Hint ({0} left)', left);
}

function askForHint() {
  if (loading || hintsShown >= problem.hints.length) return;
  showPanel(true); // the warning and hints appear in the panel, above the mask, so the details stay covered
  const n = hintsShown + 1, total = problem.hints.length;
  $('hintWarningText').textContent = (n === 1
    ? t("A hint gives away part of the solution, and in an interview you won't have one. Before you look, try a small example by hand.")
    : n === total
      ? t('This is the last hint, and it gives away the main idea.')
      : t('Each hint says more than the one before.'))
    + ' ' + t('Hints you use are recorded with your attempt. Show hint {0} of {1}?', n, total);
  $('hintWarning').hidden = false;
  $('hintCancel').focus();
}

// Your note about what went wrong last time. A review hides it until you pass or open it here, above the mask.
// Opening it is saved with the attempt and counts as help, like a hint.
let noteShown = false;

// "Skip trace and questions": this attempt hides the trace table and the follow-up questions, and submit then
// needs only the code and the complexities. It's saved with the attempt; a new review starts without it.
// A real-world task has no trace table, so there it skips only the questions.
let skipTrace = false;

function showSkip() {
  const project = Boolean(problem.project);
  const skipped = skipTrace && (!project || problem.questions.length > 0);
  $('skipBar').hidden = project && problem.questions.length === 0;
  document.body.classList.toggle('skip-trace', skipped);
  $('skipTrace').textContent = project ? (skipped ? t('Show the questions') : t('Skip the questions'))
    : skipped ? t('Show trace and questions') : t('Skip trace and questions');
  $('skipTrace').setAttribute('aria-pressed', String(skipped));
  $('skipTrace').title = project ? (skipped ? t('Bring back the questions for this attempt') : t('Hide the questions for this attempt'))
    : skipped ? t('Bring back trace and questions for this attempt') : t('Hide trace and questions for this attempt');
  $('skipNote').textContent = !skipped ? ''
    : project ? t('Skipped for this attempt.') : t('Skipped for this attempt: submit needs only the code and the complexities.');
}

function toggleSkip() {
  skipTrace = !skipTrace;
  document.querySelectorAll('.missing').forEach(e => e.classList.remove('missing'));
  showSkip();
  changed();
}

function showMistake() {
  const box = $('mistakeNote'), { mistake, review } = problem;
  box.hidden = !mistake || !review?.started;
  if (box.hidden) return;
  if (noteShown) {
    box.replaceChildren(element('b', '', t('Your note from {0}', mistake.on)), element('div', 'mistake-text', mistake.text));
    return;
  }
  const open = element('button', '', t('Show my note'));
  open.onclick = () => { noteShown = true; showMistake(); changed(); };
  box.replaceChildren(element('span', '', t('You left yourself a note after the last solve. It shows when you pass. Opening it now counts as help.') + ' '), open);
}

// Saves and runs go one at a time, so each uses the latest revision.
function enqueue(action) {
  const result = queue.then(action);
  queue = result.catch(() => {});
  return result;
}

// The panel starts masked on a fresh attempt (a new problem or a review), because the trace prompt, column guide
// and follow-up questions can give the method away. Showing it is remembered for that attempt.
let detailsShown = true;
const attemptKey = () => 'details:' + problem.id;
const attemptMarker = () => problem.review?.started ? 'review ' + problem.review.due : 'first';

// Own tests don't count: a review keeps them from the earlier attempt, but starts with blank code and answers.
function hasPanelWork(w) {
  return Boolean(w.time?.trim() || w.space?.trim() || (w.rows || []).some(r => r.some(v => v.trim()))
    || (w.answers || []).some(a => a.trim()));
}

function applyMask() {
  document.body.classList.toggle('details-masked', !detailsShown);
  $('panelMask').hidden = detailsShown;
  for (const child of $('right').children) {
    if (!['panelMask', 'hintArea', 'panelTools'].includes(child.id)) child.inert = !detailsShown;
  }
}

function showDetails() {
  if (detailsShown) return;
  detailsShown = true;
  localStorage.setItem(attemptKey(), attemptMarker());
  applyMask();
}

// Covering the panel again is remembered too, even when it already has work in it.
function hideDetails() {
  detailsShown = false;
  localStorage.setItem(attemptKey(), 'hidden ' + attemptMarker());
  applyMask();
  $('showDetails').focus();
}

function detailsShownOnLoad() {
  if (problem.project) return true; // a task has no trace table, so nothing there gives the method away
  const stored = localStorage.getItem(attemptKey());
  if (stored === attemptMarker()) return true;
  if (stored === 'hidden ' + attemptMarker()) return false;
  return hasPanelWork(problem.work);
}

// The editor starts covered too, on a fresh attempt: read the problem and plan first, then "Start solving".
// The timer runs only after that, and running, submitting and debugging wait for it. Remembered for the attempt;
// an attempt that already has code or panel work counts as started.
let solving = true;
const solvingAdvice = $('solvingAdvice').innerHTML;
const solvingKey = () => 'solving:' + problem.id;

// A real-world task is a small project: the file you write in, and read-only ones that open over the editor. They can be
// read before "Start solving". The trace table and complexities don't apply, so the page hides them.
let fileEditor = null;

function showProject() {
  const { project } = problem;
  document.body.classList.toggle('task', Boolean(project));
  $('fileTabs').hidden = !project;
  $('solvingAdvice').innerHTML = project
    ? `<b>${t('Read the task and the project files first.')}</b> ${t('They open from the tabs above. Plan which cases your method has to handle. The timer starts when you start solving.')}`
    : solvingAdvice;
  if (project) {
    $('fileTabs').replaceChildren(...[project.edit, ...project.files.map(f => f.name)].map(name => {
      const b = element('button', '', name);
      b.setAttribute('role', 'tab');
      b.title = name === project.edit ? t('You write in this file') : t('Part of the project, read-only');
      if (name === project.edit) b.prepend(element('span', 'edit-mark', '✎ '));
      b.dataset.name = name;
      b.onclick = () => openFile(name);
      return b;
    }));
  }
  openFile(project?.edit);
}

function openFile(name) {
  const file = problem.project?.files.find(f => f.name === name);
  document.querySelectorAll('#fileTabs button').forEach(b => b.setAttribute('aria-selected', String(b.dataset.name === name)));
  $('fileView').hidden = !file;
  if (!file) return;
  fileEditor ??= monaco.editor.create($('fileView'), {
    language: 'csharp', theme: 'practice-dark', 'semanticHighlighting.enabled': true, automaticLayout: true, readOnly: true, domReadOnly: true,
    readOnlyMessage: { value: t('This file is part of the project. Write your code in the first tab.') },
    minimap: { enabled: false }, fontSize: editorFontSize(), scrollBeyondLastLine: false
  });
  fileEditor.setValue(file.code);
}

function applyEditorMask() {
  document.body.classList.toggle('editor-masked', !solving);
  $('editorMask').hidden = solving;
  $('editor').inert = !solving;
  ['run', 'submit', 'debug', 'simulate', 'ways', 'reset', 'pause', 'restart'].forEach(id => $(id).disabled = !solving);
  showTimerState();
}

function startSolving() {
  openFile(problem.project?.edit);
  solving = true;
  localStorage.setItem(solvingKey(), attemptMarker());
  applyEditorMask();
  editor.focus();
}

function solvingOnLoad() {
  return localStorage.getItem(solvingKey()) === attemptMarker()
    || problem.work.code.trim() !== problem.starter.trim() || hasPanelWork(problem.work);
}

// How much of the panel is filled in: complexities, trace rows and follow-up answers. The counts of each are on the arrow bar.
let progressText = '';
function updateProgress() {
  if (!problem) return;
  const complexities = problem.project ? 0 : 2; // a task needs none
  const filled = ['time', 'space'].filter(id => $(id).value.trim()).length;
  const traceRows = skipTrace ? 0 : problem.traceRows, questions = skipTrace ? 0 : problem.questions.length;
  const rows = Math.min(fullRows(), traceRows);
  const answered = questions ? readAnswers().filter(a => a.trim()).length : 0;
  const done = filled + rows + answered, total = complexities + traceRows + questions;
  $('progress').hidden = total === 0;
  $('progress').textContent = t('{0} of {1} filled in', done, total);
  progressText = [...(complexities ? [skipTrace ? t('Complexities {0} of 2, trace skipped', filled) : t('Complexities {0} of 2, trace {1} of {2} rows', filled, rows, traceRows)] : []),
    ...(questions ? [t('questions {0} of {1}', answered, questions)] : [])].join(', ');
  showPanelLabel();
}

function changed() {
  updateProgress();
  if (loading) return;
  dirty = true;
  $('saved').textContent = t('Saving…');
  clearTimeout(saveTimer);
  saveTimer = setTimeout(() => save().catch(() => {}), 700);
}

// Asks before a step that can't be undone, in the app's own window instead of the browser's: true for yes.
// title, text and yes are already translated. Escape or Cancel is no.
function askConfirm(title, text, yes) {
  const dialog = $('confirmDialog');
  $('confirmTitle').textContent = title;
  $('confirmText').textContent = text;
  $('confirmYes').textContent = yes;
  return new Promise(resolve => {
    $('confirmYes').onclick = () => { dialog.returnValue = 'yes'; dialog.close(); };
    $('confirmNo').onclick = () => dialog.close();
    dialog.addEventListener('close', () => resolve(dialog.returnValue === 'yes'), { once: true });
    dialog.returnValue = '';
    dialog.showModal();
    $('confirmNo').focus();
  });
}

// The editors' text size, chosen with A− and A+ at the editor's corner or in Settings (settings.js): 14 until you change it.
function editorFontSize() {
  const size = Number(localStorage.getItem('editorFontSize'));
  return size >= 12 && size <= 24 ? size : 14;
}

function setEditorFontSize(size) {
  localStorage.setItem('editorFontSize', String(Math.min(24, Math.max(12, size))));
  if (window.monaco) monaco.editor.getEditors().forEach(e => e.updateOptions({ fontSize: editorFontSize() }));
  showFontButtons();
  if ($('settingsDialog').open) showEditorSettings();
}

function showFontButtons() {
  $('fontSmaller').disabled = editorFontSize() <= 12;
  $('fontBigger').disabled = editorFontSize() >= 24;
}

$('fontSmaller').onclick = () => setEditorFontSize(editorFontSize() - 1);
$('fontBigger').onclick = () => setEditorFontSize(editorFontSize() + 1);
showFontButtons();

function save() {
  clearTimeout(saveTimer);
  return enqueue(async () => {
    if (!dirty) return;
    dirty = false;
    try {
      const sent = work();
      await api(`/${problem.id}/work`, { method: 'PUT', body: JSON.stringify(sent) });
      savedSeconds = sent.seconds;
      if (!dirty) $('saved').textContent = t('Saved');
    } catch (e) {
      dirty = true;
      $('saved').textContent = e.message;
      throw e;
    }
  });
}

// The language menu above the editor. Each language has its own code; the notes, the trace and the time are shared.
async function switchLanguage(lang) {
  try {
    if (solving) changed(); // also saves the time
    await save();
    await enqueue(() => api(`/${problem.id}/language`, { method: 'POST', body: JSON.stringify({ lang, revision }) }));
    localStorage.setItem('codeLang', lang);
    await load(problem.id);
  } catch (e) {
    $('codeLang').value = problem.language;
    message(e.message);
  }
}

// The timer counts only while the problem is on screen, not in the pattern guide, the quiz or the written questions.
const codingShown = () => !['written', 'guide', 'quiz', 'summary', 'lab'].some(c => document.body.classList.contains(c));

// Pausing is remembered for the attempt in this browser, so a refresh keeps the timer stopped.
// The running time is saved when the page closes or reloads, so it doesn't go back to the last save.
let paused = false, savedSeconds = 0;
function saveTimeOnLeave() {
  if (!problem || loading || dirty || seconds === savedSeconds) return;
  savedSeconds = seconds;
  // keepalive: the browser finishes the request after the page is gone.
  fetch(`/api/problems/${problem.id}/work`, { method: 'PUT', keepalive: true, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(work()) })
    .then(r => r.json()).then(body => { if (body.revision !== undefined) revision = body.revision; }).catch(() => {});
}
const pausedKey = () => 'paused:' + problem.id;
function setPaused(on) {
  paused = on;
  showTimerState();
}

// The timer waits (not started), counts, is paused, is held after a submit (check.js), or has stopped because all was right.
function showTimerState() {
  const stopped = submitCheck?.status === 'right', still = !stopped && (paused || timerHeld());
  $('pause').textContent = still ? t('Resume') : t('Pause');
  $('pause').setAttribute('aria-pressed', String(still));
  $('pause').disabled = !solving || stopped;
  $('timer').classList.toggle('waiting', !solving);
  $('timer').classList.toggle('paused', still);
  $('timer').classList.toggle('stopped', stopped);
  $('timer').title = !solving ? t('Starts when you press Start solving') : stopped ? t('Stopped: everything was right when you submitted')
    : timerHeld() ? t('Held until your trace and answers are checked') : '';
}

function showTimer() {
  $('timer').textContent = clock(seconds);
}

// The trace prompt with its example in bold: arrays (also nested), "strings" and values such as target = 7.
// An index such as prefix[0] isn't an array, so brackets right after a name stay plain.
function traceLabelParts(prompt) {
  const example = /(?<![\w\]])\[(?:[^[\]]|\[[^[\]]*\])*\]|"[^"]*"|\b(?:target|k|h)(?: =)? -?\d+/g;
  const parts = [];
  let last = 0;
  for (const m of prompt.matchAll(example)) {
    parts.push(prompt.slice(last, m.index), element('b', '', m[0]));
    last = m.index + m[0].length;
  }
  parts.push(prompt.slice(last));
  return parts;
}

function element(tag, className, text) {
  const e = document.createElement(tag);
  e.className = className;
  e.textContent = text;
  return e;
}

// Trace table and own tests

// A red outline from a blocked submit goes away as soon as the box has something in it.
function clearMissing(e) {
  if (e.target.value.trim()) e.target.classList.remove('missing');
}

function field(tag, label, value, placeholder = '') {
  const e = document.createElement(tag);
  e.value = value;
  e.placeholder = placeholder;
  e.setAttribute('aria-label', label);
  e.addEventListener('input', changed);
  e.addEventListener('input', clearMissing);
  return e;
}

function removeButton(label, target) {
  const b = element('button', 'remove', '×');
  b.setAttribute('aria-label', label);
  b.onclick = () => { target.remove(); changed(); };
  return b;
}

function addRow(values = []) {
  const row = document.createElement('tr');
  problem.traceColumns.forEach((name, i) => {
    const input = field('input', name, values[i] || '');
    input.addEventListener('keydown', e => {
      if (e.key !== 'Enter') return;
      e.preventDefault();
      if (!row.nextElementSibling) addRow();
      row.nextElementSibling.querySelector('input').focus();
    });
    const cell = document.createElement('td');
    cell.append(input);
    row.append(cell);
  });
  const last = document.createElement('td');
  last.append(removeButton(t('Remove row'), row));
  row.append(last);
  $('rows').tBodies[0].append(row);
}

function showRows(rows) {
  const head = document.createElement('tr');
  problem.traceColumns.forEach((name, i) => {
    const th = element('th', problem.traceHelp[i] ? 'explained' : '', name);
    th.title = problem.traceHelp[i] || '';
    head.append(th);
  });
  head.append(element('th', '', ''));
  // What goes in each column, so "window" can't be read as its length when the letters are meant.
  $('traceGuide').hidden = problem.traceHelp.length === 0;
  $('traceGuideList').replaceChildren(...problem.traceColumns.flatMap((name, i) =>
    [element('dt', '', name), element('dd', '', problem.traceHelp[i] || '')]));
  const thead = document.createElement('thead');
  thead.append(head);
  $('rows').replaceChildren(thead, document.createElement('tbody'));
  const count = Math.max(rows.length, problem.traceRows);
  for (let i = 0; i < count; i++) addRow(rows[i]);
}

const readRows = () => [...$('rows').tBodies[0].rows]
  .map(r => [...r.querySelectorAll('input')].map(i => i.value))
  .filter(r => r.some(v => v.trim()));

const fullRows = () => readRows().filter(r => r.every(v => v.trim())).length;

function addCustom(test = { input: '', expected: '' }) {
  const box = element('div', 'custom', '');
  box.append(
    field('textarea', t('Input'), test.input, problem.exampleInput),
    field('textarea', t('Predicted answer'), test.expected, problem.exampleAnswer),
    removeButton(t('Remove test'), box));
  $('customs').append(box);
}

// Follow-up questions, answered after solving. The tutor checks the answers on "review".
function showQuestions(answers) {
  $('questionsBox').hidden = problem.questions.length === 0;
  $('questions').replaceChildren(...problem.questions.map((q, i) => {
    const item = element('li', '', '');
    const answer = field('textarea', t('Answer to question {0}', i + 1), answers[i] || '', t('Your answer, as you would say it out loud'));
    answer.dir = 'auto';
    answer.addEventListener('input', showQuestionCount);
    item.append(element('div', '', q), answer);
    return item;
  }));
  showQuestionCount();
}

const readAnswers = () => [...$('questions').querySelectorAll('textarea')].map(t => t.value);

function showQuestionCount() {
  $('questionCount').textContent = t('({0} of {1} answered)', readAnswers().filter(a => a.trim()).length, problem.questions.length);
  updateProgress();
  $('questionsReminder')?.replaceWith(questionsReminder());
}

// Answers are optional, but a solved problem with unanswered questions gets a reminder.
// With nothing to remind, it returns an empty placeholder, so the reminder can come back.
function questionsReminder() {
  const missing = readAnswers().filter(a => !a.trim()).length;
  if (!problem.review || problem.review.started || missing === 0 || skipTrace) {
    const empty = document.createElement('span');
    empty.id = 'questionsReminder';
    return empty;
  }
  const box = element('div', 'reminder', missing === problem.questions.length
    ? t("You haven't answered any of the {0} follow-up questions. You can skip them, but interviewers often ask them.", missing)
    : t('{0} of {1} follow-up questions have no answer yet. You can skip them.', missing, problem.questions.length));
  box.id = 'questionsReminder';
  const b = element('button', '', t('Answer now'));
  b.onclick = () => {
    $('questionsBox').open = true;
    const empty = [...$('questions').querySelectorAll('textarea')].find(t => !t.value.trim());
    empty?.scrollIntoView({ block: 'center' });
    empty?.focus();
  };
  box.append(' ', b);
  return box;
}

const readCustoms = () => [...$('customs').children].map(box => {
  const [input, expected] = box.querySelectorAll('textarea');
  return { input: input.value, expected: expected.value };
}).filter(t => t.input.trim() || t.expected.trim());

// Interview versions: the same problem told as a story, the way interviewers ask it. A random
// question also hides the problem's name, so you have to recognise the pattern yourself.
let interviewMode = localStorage.getItem('interview') === 'on', mystery = false, revealed = false, story = '';

function setInterviewMode(on) {
  interviewMode = on;
  localStorage.setItem('interview', on ? 'on' : 'off');
}

// A switch at the top of the description: the plain problem, or the interview version (a story). The choice
// is remembered. For a random question, the plain description also reveals the problem's name.
function showDescription() {
  const box = $('description');
  const asStory = (interviewMode || mystery) && story && !revealed;
  if (!story) {
    box.replaceChildren(problem.description);
  } else {
    const views = element('div', 'view-switch', '');
    views.setAttribute('role', 'group');
    views.setAttribute('aria-label', t('How the problem is described'));
    const plain = element('button', '', t('Problem description'));
    const interview = element('button', '', t('Interview version'));
    plain.setAttribute('aria-pressed', String(!asStory));
    interview.setAttribute('aria-pressed', String(asStory));
    interview.title = t('The same problem told as a story, the way an interviewer might ask it');
    plain.onclick = () => {
      if (mystery) revealed = true;
      else setInterviewMode(false);
      showDescription();
    };
    interview.onclick = () => { setInterviewMode(true); revealed = false; showDescription(); };
    views.append(plain, interview);
    const note = asStory
      ? element('div', 'interview-bar', t('Before coding, ask your questions (empty input? negatives? sorted? how big?) and say which pattern fits.'))
      : mystery ? element('div', 'interview-bar', t('Pattern: {0}.', lessonTitle(problem.lesson))) : '';
    box.replaceChildren(views, note, asStory ? story : problem.description);
  }
  // A link to the lesson's pattern guide, except while the story hides which pattern it is.
  if (!asStory && !problem.project) {
    const link = element('button', 'link', t('📘 Pattern guide: {0}', lessonTitle(problem.lesson)));
    link.title = t('How to spot this pattern and the steps from the question to the code');
    link.onclick = () => showTrack('patterns', problem.lesson);
    box.append(element('div', 'pattern-link', ''));
    box.lastChild.append(link);
  }
  if (problem.lesson.startsWith('AI ')) {
    const link = element('button', 'link', t('📘 Lesson: {0}', lessonTitle(problem.lesson)));
    link.title = t('The stage of the AI engineer path that this task belongs to');
    link.onclick = () => showTrack('path', problem.lesson);
    box.append(element('div', 'pattern-link', ''));
    box.lastChild.append(link);
  }
  // The trace prompt and columns name the method (such as "dictionary after"), so they wait until the original is shown.
  document.body.classList.toggle('story', Boolean(asStory));
  showProblemName();
}

// While a random question is unsolved and unrevealed, the list shows "Mystery question" instead of its name.
function showProblemName() {
  const select = $('problem');
  select.querySelector('option[value="mystery"]')?.remove();
  if (mystery && !revealed) {
    select.prepend(new Option(t('? Mystery question'), 'mystery'));
    select.value = 'mystery';
  } else if (problem) {
    select.value = problem.id;
  }
}

async function randomQuestion() {
  const list = await loadList();
  // Due problems start a review when opened, so they're left out.
  const pool = list.filter(p => p.status !== 'due' && p.id !== problem?.id && !p.isTask);
  if (pool.length) await choose(pool[Math.floor(Math.random() * pool.length)].id, true);
}

// Loading problems and reviews

async function loadList() {
  const list = await api('?today=' + today());
  const marks = { due: '↻ ', solved: '✓ ', started: '• ', new: '' };
  $('problem').replaceChildren();
  for (const lesson of [...new Set(list.map(p => p.lesson))]) {
    const group = document.createElement('optgroup');
    group.label = t(lesson);
    list.filter(p => p.lesson === lesson).forEach(p => group.append(new Option(`${marks[p.status]}${p.title}${p.isTask ? '' : ` (${p.id})`}`, p.id)));
    $('problem').append(group);
  }
  showProblemName();
  showDue(list.filter(p => p.status === 'due').sort((a, b) => a.due.localeCompare(b.due))); // the longest waiting first
  return list;
}

// The review queue: one row, drawn like an array in the simulation. Each cell is a problem's number, and the marked one is
// next: the first one that isn't open already. "See all" adds the names, with since when each one is due.
let dueOpen = false, dueProblems = [];

function showDue(due = dueProblems) {
  dueProblems = due;
  $('due').hidden = due.length === 0;
  if (due.length === 0) return;
  const next = due.find(p => p.id !== problem?.id);
  const open = (b, p) => { b.onclick = () => choose(p.id); return b; };
  const row = element('div', 'due-row', '');
  const cells = element('div', 'due-cells', '');
  cells.append(...due.map(p => {
    const b = open(element('button', 'due-cell' + (p === next ? ' pointed' : ''), p.id), p);
    if (p.id === problem?.id) b.setAttribute('aria-current', 'true');
    b.title = p.title;
    b.setAttribute('aria-label', p.title);
    return b;
  }));
  const all = element('button', '', dueOpen ? t('Hide the list') : t('See all'));
  all.setAttribute('aria-expanded', String(dueOpen));
  all.onclick = () => { dueOpen = !dueOpen; showDue(); $('due').querySelector('[aria-expanded]').focus(); };
  row.append(element('span', '', t('Reviews due: {0}', due.length)), cells);
  if (next) {
    const name = element('span', 'due-next', t('Next:') + ' ');
    name.append(element('b', '', next.title));
    row.append(name, open(element('button', 'primary', t('Start review')), next));
  }
  if (due.length > 1) row.append(all);
  const names = element('div', 'due-names', '');
  names.hidden = !dueOpen || due.length === 1;
  names.append(...due.map(p => {
    const b = open(element('button', '', p.title), p);
    b.append(element('span', 'when', p.due === today() ? t('today') : t('since {0}', p.due)));
    return b;
  }));
  $('due').replaceChildren(row, names);
}

async function load(id) {
  loading = true;
  try {
    let next = await api('/' + id);
    // A due problem opens blank. The server keeps the old solution in "attempts".
    if (next.review?.due && next.review.due <= today() && !next.review.started) {
      await api(`/${id}/start-review`, { method: 'POST', body: JSON.stringify({ revision: next.work.revision, today: today(), lang: preferredLanguage() }) });
      next = await api('/' + id);
    } else if (next.work.revision === 0 && next.language !== preferredLanguage() && next.languages.includes(preferredLanguage())) {
      await api(`/${id}/language`, { method: 'POST', body: JSON.stringify({ lang: preferredLanguage(), revision: 0 }) });
      next = await api('/' + id);
    }
    const same = problem?.id === next.id; // only its language changed: keep the story
    problem = next;
    revision = problem.work.revision;
    seconds = savedSeconds = problem.work.seconds;
    setPaused(localStorage.getItem(pausedKey()) === attemptMarker());
    if (!same) { revealed = false; dueOpen = false; showDue(); } // the list gives its space back to the code
    if (!same) story = problem.variants.length ? problem.variants[Math.floor(Math.random() * problem.variants.length)] : '';
    showDescription();
    showProject();
    $('traceLabel').replaceChildren(...traceLabelParts(problem.tracePrompt), element('span', 'trace-rows', ' ' + t('(at least {0} rows)', problem.traceRows)));
    $('time').value = insideO(problem.work.time);
    $('space').value = insideO(problem.work.space);
    showComplexity(null);
    $('trace').value = problem.work.trace;
    showRows(problem.work.rows || []);
    $('customs').replaceChildren();
    (problem.work.custom || []).forEach(t => addCustom(t));
    $('ownTests').open = (problem.work.custom || []).length > 0;
    noteShown = Boolean(problem.work.noteShown);
    skipTrace = Boolean(problem.work.skipTrace);
    simulated = Boolean(problem.work.simulated);
    slowerShown = Boolean(problem.work.slowerShown);
    solutionShown = Boolean(problem.work.solutionShown);
    $('simulate').hidden = !problem.hasSimulation;
    $('ways').hidden = !problem.hasSolutions;
    showSkip();
    showMistake();
    hintsShown = Math.min(problem.work.hintsShown || 0, problem.hints.length);
    showHints();
    showQuestions(problem.work.answers || []);
    $('questionsBox').open = (problem.work.answers || []).some(a => a.trim());
    debugSession = null;
    debugLine.clear();
    $('codeLang').value = problem.language;
    monaco.editor.setModelLanguage(editor.getModel(), problem.language);
    editor.setValue(problem.work.code); // after "problem" changed, so the compiler gets the right project
    fillDebugTests();
    monaco.editor.setModelMarkers(editor.getModel(), 'judge', []);
    $('results').replaceChildren(reviewNote(), questionsReminder());
    $('saved').textContent = '';
    localStorage.setItem('lastProblem', id);
    sessionStorage.setItem('openProblem', JSON.stringify({ id, day: today() })); // a reload of this tab reopens it
    showTimer();
    detailsShown = detailsShownOnLoad();
    applyMask();
    solving = solvingOnLoad();
    applyEditorMask();
    applyCheck(problem.check);
    if (submitCheck?.status === 'waiting') askForCheck(); // a reload stopped the check that was going
    updateProgress();
    dirty = false;
  } finally {
    loading = !problem;
  }
}

const daysUntil = date => Math.round((new Date(date + 'T00:00Z') - new Date(today() + 'T00:00Z')) / 86400000);
const inDays = date => { const n = daysUntil(date); return n <= 0 ? t('today') : n === 1 ? t('tomorrow') : t('in {0} days', n); };

function reviewNote(solvedNow = false) {
  const review = problem.review;
  if (!review) return element('div', 'skip', '');
  if (!review.due) return element('div', 'skip', t('No review scheduled.'));
  if (review.started) return element('div', 'summary skip', t('Review in progress. Your old solution is saved in attempts. Submit a passing solution to finish.'));
  const box = document.createElement('div');
  box.append(review.last?.on === today() && problem.reviewChoices?.length ? howItWent() : nextReview());
  if (!mystery || revealed || solvedNow) box.append(mistakeField()); // the note could name a random question
  return box;
}

const nextReview = () => element('div', 'skip', t('Next review: {0} ({1})', problem.review.due, inDays(problem.review.due)));

// "How did it go?", on the day you solved it. The suggested answer is already saved, so ignoring this is fine too.
const ratings = {
  memory: [t('From memory'), t('You solved it yourself. The gap until the next review grows.')],
  help: [t('With help'), t('You needed hints, the tutor or several tries. The same gap comes again.')],
  solution: [t('Saw the solution'), t('You read or copied a solution. It comes back tomorrow, and the gaps start over.')]
};

function howItWent() {
  const { last } = problem.review;
  const box = element('div', 'how-it-went', '');
  const buttons = element('div', 'actions', '');
  buttons.setAttribute('role', 'group');
  buttons.setAttribute('aria-label', t('How did it go?'));
  for (const { rating, due } of problem.reviewChoices) {
    const firstTime = rating === 'memory' && last.stageBefore == null; // nothing to remember yet
    const [name, title] = firstTime ? [t('Solved it myself'), t('The first review comes in 3 days.')] : ratings[rating];
    const b = element('button', '', name);
    b.append(element('span', 'when', inDays(due)));
    b.title = title;
    b.setAttribute('aria-pressed', String(rating === last.rating));
    b.onclick = () => rate(rating, box);
    buttons.append(b);
  }
  box.append(element('div', 'question', t('How did it go?')), buttons);
  if (last.why && last.rating === 'help') box.append(element('div', 'note', t('“With help” was suggested because {0}.', joinedReasons(last.why))));
  box.append(nextReview());
  return box;
}

// "What went wrong?", on any solved problem until its next review starts. It starts with your earlier note, if there is one.
function mistakeField() {
  const id = problem.id, old = problem.mistake;
  const box = element('label', 'mistake-field', t('What went wrong? (optional)'));
  const input = document.createElement('input');
  Object.assign(input, { value: old?.text ?? '', maxLength: 500, placeholder: t('For example: forgot to skip duplicates after a match'), dir: 'auto' });
  const status = element('span', 'note', old && old.on !== today()
    ? t('Your note from {0}. Change it, or clear it if it no longer applies.', old.on)
    : t('Your next review hides this note until you pass or open it.'));
  let timer = 0, savedText = input.value.trim();
  const saveNote = () => {
    clearTimeout(timer);
    const text = input.value.trim();
    if (text === savedText) return;
    savedText = text;
    if (problem.id === id) problem.mistake = text ? { on: today(), text } : null; // so showing the results again keeps it
    enqueue(() => api(`/${id}/mistake`, { method: 'PUT', body: JSON.stringify({ text, today: today() }) })).then(
      () => { status.className = 'note'; status.textContent = text ? t('Saved for your next review.') : t('Note removed.'); },
      e => { savedText = null; status.className = 'bad'; status.textContent = e.message; });
  };
  input.oninput = () => { clearTimeout(timer); timer = setTimeout(saveNote, 700); };
  input.onchange = saveNote; // leaving the box, or Enter
  box.append(input, status);
  return box;
}

async function rate(rating, box) {
  const id = problem.id;
  const buttons = [...box.querySelectorAll('button')];
  buttons.forEach(b => b.disabled = true);
  try {
    const response = await api(`/${id}/rate`, { method: 'POST', body: JSON.stringify({ rating, today: today() }) });
    if (problem.id !== id) return; // another problem was opened meanwhile
    Object.assign(problem, response);
    const updated = howItWent();
    box.replaceWith(updated);
    updated.querySelector('[aria-pressed="true"]')?.focus();
  } catch (e) {
    buttons.forEach(b => b.disabled = false);
    box.querySelector('.bad')?.remove();
    box.append(element('div', 'bad', e.message));
  }
}

async function choose(id, asMystery = false) {
  const wasMystery = mystery;
  try { await save(); mystery = asMystery; await load(id); }
  catch (e) {
    mystery = wasMystery;
    showProblemName();
    message(e.message);
  }
}

// Debugger: the server runs one test and records every step; here you move through them.

let debugSession = null, debugLine = null;

function fillDebugTests() {
  const select = $('debugTest'), previous = select.value;
  select.replaceChildren(
    ...problem.examples.map((name, i) => new Option(name.length > 45 ? name.slice(0, 45) + '…' : name, `example-${i}`)),
    ...readCustoms().map((c, i) => new Option(t('Own test {0}: {1}', i + 1, c.input.replace(/\n/g, ', ')), `own-${i}`)));
  if ([...select.options].some(o => o.value === previous)) select.value = previous;
}

async function debug() {
  if (loading) return;
  openFile(problem.project?.edit);
  const buttons = [$('run'), $('submit'), $('debug'), $('problem')];
  buttons.forEach(b => b.disabled = true);
  message(t('Running with the debugger…'), 'skip');
  clearTimeout(saveTimer);
  try {
    const test = $('debugTest').value;
    const response = await enqueue(() => {
      dirty = false;
      return api(`/${problem.id}/debug`, { method: 'POST', body: JSON.stringify({ work: work(), test }) });
    });
    if (!dirty) $('saved').textContent = t('Saved');
    const result = response.result;
    if (result.status === 'compile-error' || result.status === 'debug-unsupported') return showResult(result, false);
    debugSession = { test: result.tests[0], steps: result.tests[0].steps || [], index: 0 };
    showStep(0);
  } catch (e) {
    dirty = true;
    message(e.message);
  } finally {
    buttons.forEach(b => b.disabled = false);
  }
}

function showStep(index) {
  const { steps, test } = debugSession;
  const last = steps.length; // one extra position after the last step shows the outcome
  index = Math.max(0, Math.min(index, last));
  debugSession.index = index;
  const box = $('results');
  box.replaceChildren();

  const button = (text, label, target) => {
    const b = element('button', '', text);
    b.setAttribute('aria-label', label);
    b.onclick = () => showStep(target);
    b.disabled = target === index || target < 0 || target > last;
    return b;
  };
  const slider = document.createElement('input');
  Object.assign(slider, { type: 'range', min: 0, max: last, value: index });
  slider.setAttribute('aria-label', t('Step'));
  slider.oninput = () => showStep(Number(slider.value));
  const stop = element('button', '', t('Stop'));
  stop.onclick = () => stopDebug('');
  const bar = element('div', 'stepper', '');
  bar.append(button('⏮', t('First step'), 0), button('◀', t('Previous step'), index - 1), button('▶', t('Next step'), index + 1),
    button('⏭', t('Last step'), last), slider, stop);

  const where = index < last ? t('Step {0} of {1}: about to run line {2}', index + 1, steps.length, steps[index].line) : t('Finished');
  box.append(element('div', 'summary skip', t('Debugging {0}', test.name)), element('div', '', where), bar,
    element('div', 'note', t('Alt+→ and Alt+← also step. Changed values are highlighted.')));

  if (index < last) {
    const step = steps[index], before = index > 0 ? steps[index - 1].vars : [];
    // As a picture (the simulation's drawing, sim.js) or as a list; the choice is remembered.
    const asList = localStorage.getItem('debugView') === 'list';
    const view = element('button', 'link', asList ? t('Show as a picture') : t('Show as a list'));
    view.onclick = () => { localStorage.setItem('debugView', asList ? 'picture' : 'list'); showStep(index); };
    box.append(view);
    if (!step.vars.length) box.append(element('div', 'note', t('No variables yet')));
    else if (asList) {
      const table = element('table', 'vars', '');
      step.vars.forEach(v => {
        const row = document.createElement('tr');
        const old = before.find(b => b.name === v.name);
        if (index > 0 && (!old || old.value !== v.value)) row.className = 'changed';
        row.append(element('td', '', v.name), element('td', '', v.value));
        table.append(row);
      });
      box.append(table);
    } else {
      const picture = element('div', 'sim-picture', '');
      picture.append(...simDraw(step.vars, index > 0 ? before : null, steps[0].vars));
      box.append(picture);
      if (index > 0) box.append(element('div', 'sim-say', simChanges(step.vars, before)));
    }
    debugLine.set([{
      range: new monaco.Range(step.line, 1, step.line, 1),
      options: { isWholeLine: true, className: 'debug-line', glyphMarginClassName: 'debug-glyph' }
    }]);
    editor.revealLineInCenterIfOutsideViewport(step.line);
  } else {
    debugLine.clear();
    const good = test.status === 'passed';
    const kind = good ? 'good' : 'bad';
    let outcome = test.error ? test.error : t('Returned {0}', test.actual);
    if (!test.error) outcome += test.custom ? t(', you predicted {0}', test.expected) : t(', expected {0}', test.expected);
    box.append(element('div', 'summary ' + kind, outcome));
    if (test.output) box.append(element('pre', 'test', t('Output:') + '\n' + test.output));
  }
}

function stopDebug(note) {
  if (!debugSession) return;
  debugSession = null;
  debugLine.clear();
  if (note) message(note, 'skip'); else $('results').replaceChildren();
}

// Running

function message(text, className = 'bad') {
  showPanel(true); // results appear in the panel, so a run or an error opens it
  showDetails();
  $('results').replaceChildren(element('div', 'summary ' + className, text));
}

// The right panel (results, trace, questions) can be hidden to give the editor more room.
function showPanel(open) {
  document.body.classList.toggle('panel-hidden', !open);
  localStorage.setItem('panel', open ? 'open' : 'hidden');
  $('togglePanel').setAttribute('aria-expanded', String(open));
  showPanelLabel();
}

function showPanelLabel() {
  const b = $('togglePanel');
  const open = !document.body.classList.contains('panel-hidden');
  b.title = (open ? t('Hide this panel to give the editor more room') : t('Show the results, trace and questions'))
    + (progressText ? `\n${progressText}` : '');
  b.setAttribute('aria-label', b.title.replace('\n', '. '));
}

function showResult(result, submit) {
  const box = $('results');
  box.replaceChildren();
  monaco.editor.setModelMarkers(editor.getModel(), 'judge', result.diagnostics.map(d => ({
    startLineNumber: d.line, endLineNumber: d.line, startColumn: d.column, endColumn: d.column + 1,
    message: d.message, severity: monaco.MarkerSeverity.Error
  })));
  if (result.status === 'compile-error') {
    box.append(element('div', 'summary bad', t('Compile error')));
    result.diagnostics.forEach(d => {
      const b = element('button', 'link', t('Line {0}: {1}', d.line, d.message));
      b.onclick = () => { editor.setPosition({ lineNumber: d.line, column: d.column }); editor.revealLineInCenter(d.line); editor.focus(); };
      box.append(b);
    });
    return;
  }
  const good = result.status === 'passed';
  const count = t('{0} of {1} tests passed', result.passed, result.total);
  box.append(element('div', 'summary ' + (good ? 'good' : 'bad'),
    good ? `${count}. ${submit ? t('Solved! Type "review" in the chat.') : t('Submit also runs the edge cases.')}` : `${labels[result.status]}. ${count}.`));
  if (submit && good) box.append(reviewNote(true));
  if (result.tests.some(r => r.custom && r.status === 'wrong-answer'))
    box.append(element('div', 'summary bad', t('A result differs from your prediction. Find out which one is wrong.')));
  // The labels in the details line up in English; in Hebrew each is followed by one space.
  const pad = text => LANG === 'he' ? t(text) + ' ' : text.padEnd(11);
  result.tests.forEach(r => {
    const kind = r.status === 'passed' ? 'good' : r.status === 'not-run' ? 'skip' : 'bad';
    const label = r.custom && r.status === 'wrong-answer' ? t('Differs from your prediction') : labels[r.status];
    const card = element('div', 'test ' + kind, `${label}: ${r.name}${r.status === 'passed' ? ` (${r.ms} ms)` : ''}`);
    let details = '';
    if (r.status !== 'passed' && r.status !== 'not-run') {
      details = `${pad('Input:')}${r.input}\n${pad(r.custom ? 'Predicted:' : 'Expected:')}${r.expected}`;
      if (r.actual !== null) details += `\n${pad('Actual:')}${r.actual}`;
      if (r.error) details += `\n${r.error}`;
    }
    if (r.output) details += `${details ? '\n' : ''}${t('Output:')}\n${r.output}`;
    if (details) card.append(element('pre', '', details));
    box.append(card);
  });
}

// After a pass: the next problem in teaching order that hasn't been solved yet.
function showNext(list) {
  const here = list.findIndex(p => p.id === problem.id);
  const next = [...list.slice(here + 1), ...list.slice(0, here)].find(p => p.status === 'new' || p.status === 'started');
  if (!next) return;
  const b = element('button', 'primary next', t('Next problem: {0} →', next.title));
  b.onclick = () => choose(next.id);
  $('results').querySelector('.summary').after(b);
}

// Submit needs both complexities and enough complete trace rows. When something is missing, the empty boxes are
// outlined in red, and the first one is scrolled to and focused, so the reason is visible even when you've scrolled.
function submitReady() {
  if (problem.project) return true;
  document.querySelectorAll('.missing').forEach(e => e.classList.remove('missing'));
  const missing = ['time', 'space'].map($).filter(e => !e.value.trim());
  const rowsNeeded = skipTrace ? 0 : problem.traceRows;
  let needed = rowsNeeded - fullRows();
  if (needed > 0) {
    while ($('rows').tBodies[0].rows.length < rowsNeeded) addRow();
    for (const row of $('rows').tBodies[0].rows) {
      const inputs = [...row.querySelectorAll('input')];
      if (needed <= 0 || inputs.every(i => i.value.trim())) continue;
      missing.push(...inputs.filter(i => !i.value.trim()));
      needed--;
    }
  }
  if (missing.length === 0) return true;
  const parts = [];
  if (missing.some(e => e.id === 'time' || e.id === 'space')) parts.push(t('both complexities'));
  if (rowsNeeded - fullRows() > 0)
    parts.push(t('at least {0} complete trace rows (use - where a value does not apply)', problem.traceRows));
  const storyNote = document.body.classList.contains('story') && rowsNeeded - fullRows() > 0
    ? ' ' + t('The trace table appears when you switch to the problem description.') : '';
  message(t('Fill in {0} before submitting. The empty boxes are outlined in red.', parts.join(t(' and '))) + storyNote);
  $('results').firstElementChild.classList.add('flash');
  missing.forEach(e => e.classList.add('missing'));
  missing[0].scrollIntoView({ block: 'center' });
  missing[0].focus({ preventScroll: true });
  return false;
}

async function run(submit) {
  if (loading) return;
  stopDebug('');
  openFile(problem.project?.edit); // errors are marked in the file you write
  if (submit && !submitReady()) return;
  const buttons = [$('run'), $('submit'), $('problem'), $('reset'), ...$('due').querySelectorAll('button')];
  buttons.forEach(b => b.disabled = true);
  message(t('Running…'), 'skip');
  clearTimeout(saveTimer);
  try {
    const response = await enqueue(() => {
      dirty = false;
      return api(`/${problem.id}/run`, { method: 'POST', body: JSON.stringify({ work: work(), submit, today: today() }) });
    });
    if (!dirty) $('saved').textContent = t('Saved');
    problem.review = response.review;
    problem.reviewChoices = response.reviewChoices;
    showMistake(); // after a pass the note moves to the results, where it can be changed
    showResult(response.result, submit);
    if (submit) {
      showComplexity(response.complexity);
      applyCheck(response.check, response.result.status === 'passed' ? stillMissing(response.complexity) : '');
      if (submitCheck?.status === 'waiting') askForCheck();
    }
    const list = await loadList();
    if (submit && response.result.status === 'passed') {
      showNext(list);
      const reminder = questionsReminder();
      $('results').querySelector('.summary').after(reminder);
      if (reminder.textContent) $('questionsBox').open = true;
    }
  } catch (e) {
    dirty = true;
    message(e.message);
  } finally {
    buttons.forEach(b => b.disabled = false);
    $('results').scrollIntoView({ block: 'nearest' });
  }
}

// Editor

const types = 'Array ArgumentException Console Dictionary HashSet IDictionary IEnumerable IList KeyValuePair LinkedList List Math PriorityQueue Queue SortedDictionary SortedSet Stack StringBuilder'.split(' ');
// What the editor in front belongs to, a problem or a lab: the server knows the other files of its project.
const openCode = () => document.body.classList.contains('lab') ? lab.data : problem;
// Editor help comes from the C# compiler on the server: it knows the type of every variable.
async function lang(path, body, token) {
  const abort = new AbortController();
  token?.onCancellationRequested(() => abort.abort());
  try {
    const response = await fetch('/api/lang/' + path, {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ ...body, problemId: openCode()?.id }), signal: abort.signal
    });
    return response.ok ? await response.json() : null;
  } catch {
    return null; // cancelled, or the app is restarting: no help this time
  }
}

const suggestionsOn = () => $('suggest').checked;
let checkTimer = 0;

// Errors while typing, shortly after you stop. Also used by the labs (lab.js), with their own editor.
function scheduleCheck(from = editor) {
  clearTimeout(checkTimer);
  const model = from.getModel();
  if (!suggestionsOn()) { monaco.editor.setModelMarkers(model, 'live', []); return; }
  checkTimer = setTimeout(async () => {
    const version = model.getVersionId();
    const errors = model.getLanguageId() === 'javascript' ? await checkJavaScript(model) : await lang('check', { code: model.getValue() });
    if (!errors || model.isDisposed() || model.getVersionId() !== version) return; // typed again meanwhile
    monaco.editor.setModelMarkers(model, 'judge', []); // these replace the errors from the last run
    monaco.editor.setModelMarkers(model, 'live', errors.map(d => {
      const word = model.getWordAtPosition({ lineNumber: d.line, column: d.column });
      return {
        startLineNumber: d.line, endLineNumber: d.line, startColumn: d.column,
        endColumn: word ? word.endColumn : d.column + 1, message: d.message, severity: monaco.MarkerSeverity.Error
      };
    }));
  }, 700);
}

// JavaScript help comes from the editor's own TypeScript service, in the browser. It knows the types in the starter's comment.
const jsWorker = async model => (await monaco.languages.typescript.getJavaScriptWorker())(model.uri);

// Syntax errors, and mistakes that are surely mistakes: an unknown name or property, or assigning to a const. Its other
// type errors would mark code that's fine in JavaScript.
const jsMistakes = [2304, 2339, 2448, 2451, 2551, 2552, 2588];
async function checkJavaScript(model) {
  try {
    const worker = await jsWorker(model), file = model.uri.toString();
    const [syntax, types] = await Promise.all([worker.getSyntacticDiagnostics(file), worker.getSemanticDiagnostics(file)]);
    return [...syntax, ...types.filter(d => jsMistakes.includes(d.code))].map(d => {
      const at = model.getPositionAt(d.start ?? 0);
      return { line: at.lineNumber, column: at.column, message: typeof d.messageText === 'string' ? d.messageText : d.messageText.messageText };
    });
  } catch {
    return null; // the code changed meanwhile
  }
}

// Suggestions and parameter hints are our own below, because the Suggestions checkbox can't turn the editor's off.
const jsModes = {
  completionItems: false, signatureHelp: false, hovers: true, documentSymbols: true, definitions: true, references: true, documentHighlights: true,
  documentRangeFormattingEdits: true, onTypeFormattingEdits: true, rename: false, diagnostics: false, codeActions: false, inlayHints: false
};

function setUpJavaScript() {
  const { javascriptDefaults, ScriptTarget } = monaco.languages.typescript;
  javascriptDefaults.setModeConfiguration(jsModes);
  javascriptDefaults.setCompilerOptions({ target: ScriptTarget.ESNext, allowJs: true, checkJs: true, allowNonTsExtensions: true, lib: ['esnext'] });
  javascriptDefaults.setDiagnosticsOptions({ noSemanticValidation: true, noSyntaxValidation: true, noSuggestionDiagnostics: true });
  javascriptDefaults.addExtraLib(`
    declare class ListNode { constructor(val?: number, next?: ListNode | null); val: number; next: ListNode | null; }
    declare class TreeNode { constructor(val?: number, left?: TreeNode | null, right?: TreeNode | null); val: number; left: TreeNode | null; right: TreeNode | null; }
    declare var console: { log(...values: any[]): void; info(...values: any[]): void; warn(...values: any[]): void; error(...values: any[]): void; debug(...values: any[]): void; };
  `, 'interview-practice.d.ts');
  const kinds = monaco.languages.CompletionItemKind;
  const kindOf = {
    var: kinds.Variable, let: kinds.Variable, const: kinds.Variable, 'local var': kinds.Variable, parameter: kinds.Variable, function: kinds.Function,
    'local function': kinds.Function, method: kinds.Method, property: kinds.Property, getter: kinds.Property, class: kinds.Class, keyword: kinds.Keyword
  };
  const parts = list => (list || []).map(p => p.text).join('');
  monaco.languages.registerCompletionItemProvider('javascript', {
    triggerCharacters: ['.'],
    async provideCompletionItems(model, position) {
      if (!suggestionsOn()) return { suggestions: [] };
      const word = model.getWordUntilPosition(position), offset = model.getOffsetAt(position);
      const range = { startLineNumber: position.lineNumber, endLineNumber: position.lineNumber, startColumn: word.startColumn, endColumn: word.endColumn };
      const found = await (await jsWorker(model)).getCompletionsAtPosition(model.uri.toString(), offset);
      return {
        suggestions: (found?.entries || []).filter(e => e.kind !== 'warning').map(e => ({
          label: e.name, insertText: e.insertText ?? e.name, kind: kindOf[e.kind] ?? kinds.Variable, sortText: e.sortText, range, file: model.uri.toString(), offset
        }))
      };
    },
    async resolveCompletionItem(item) {
      if (!item.file) return item;
      const model = monaco.editor.getModel(monaco.Uri.parse(item.file));
      const details = model && await (await jsWorker(model)).getCompletionEntryDetails(item.file, item.offset, item.label);
      return details ? { ...item, detail: parts(details.displayParts), documentation: { value: parts(details.documentation) } } : item;
    }
  });
  monaco.languages.registerSignatureHelpProvider('javascript', {
    signatureHelpTriggerCharacters: ['(', ','],
    async provideSignatureHelp(model, position) {
      if (!suggestionsOn()) return null;
      const help = await (await jsWorker(model)).getSignatureHelpItems(model.uri.toString(), model.getOffsetAt(position), {});
      if (!help) return null;
      return {
        value: {
          signatures: help.items.map(s => {
            const parameters = s.parameters.map(p => ({ label: parts(p.displayParts) }));
            return { label: parts(s.prefixDisplayParts) + parameters.map(p => p.label).join(parts(s.separatorDisplayParts)) + parts(s.suffixDisplayParts), parameters };
          }),
          activeSignature: help.selectedItemIndex, activeParameter: help.argumentIndex
        },
        dispose() {}
      };
    }
  });
  const here = p => new monaco.Range(p.lineNumber, p.column, p.lineNumber, p.column);
  monaco.languages.registerRenameProvider('javascript', {
    async resolveRenameLocation(model, position) {
      const info = await (await jsWorker(model)).getRenameInfo(model.uri.toString(), model.getOffsetAt(position), {});
      if (!info?.canRename) return { range: here(position), text: '', rejectReason: t("This can't be renamed.") };
      if (problem?.keep.includes(info.displayName))
        return { range: here(position), text: '', rejectReason: t('The tests use {0} by name, so it keeps its name.', info.displayName) };
      const start = model.getPositionAt(info.triggerSpan.start), end = model.getPositionAt(info.triggerSpan.start + info.triggerSpan.length);
      return { range: monaco.Range.fromPositions(start, end), text: info.displayName };
    },
    async provideRenameEdits(model, position, newName) {
      const file = model.uri.toString();
      const found = await (await jsWorker(model)).findRenameLocations(file, model.getOffsetAt(position), false, false, true) || [];
      return {
        edits: found.filter(l => l.fileName === file).map(l => ({
          resource: model.uri, versionId: model.getVersionId(),
          textEdit: {
            range: monaco.Range.fromPositions(model.getPositionAt(l.textSpan.start), model.getPositionAt(l.textSpan.start + l.textSpan.length)),
            text: (l.prefixText ?? '') + newName + (l.suffixText ?? '') // { a } becomes { a: b }
          }
        }))
      };
    }
  });
}

// A full address: the editor's JavaScript service runs in a worker, which can't use one relative to the page.
require.config({ paths: { vs: new URL('vs', document.baseURI).href } });
require(['vs/editor/editor.main'], async () => {
  const kinds = monaco.languages.CompletionItemKind;
  const kindOf = {
    Method: kinds.Method, ExtensionMethod: kinds.Method, Property: kinds.Property, Field: kinds.Field,
    Local: kinds.Variable, Parameter: kinds.Variable, Class: kinds.Class, Structure: kinds.Struct,
    Interface: kinds.Interface, Enum: kinds.Enum, EnumMember: kinds.EnumMember, Keyword: kinds.Keyword,
    Namespace: kinds.Module, Constant: kinds.Constant, Delegate: kinds.Function, TypeParameter: kinds.TypeParameter,
    Event: kinds.Event, Text: kinds.Text
  };
  monaco.languages.registerCompletionItemProvider('csharp', {
    triggerCharacters: ['.'],
    async provideCompletionItems(model, position, _context, token) {
      if (!suggestionsOn()) return { suggestions: [] };
      const word = model.getWordUntilPosition(position);
      const range = { startLineNumber: position.lineNumber, endLineNumber: position.lineNumber, startColumn: word.startColumn, endColumn: word.endColumn };
      const result = await lang('complete', { code: model.getValue(), line: position.lineNumber, column: position.column }, token);
      if (!result) return { suggestions: [] };
      return {
        incomplete: result.incomplete,
        suggestions: result.items.map((item, i) => ({
          label: item.label, insertText: item.insert, kind: kindOf[item.kind] ?? kinds.Text,
          detail: item.detail ?? undefined, sortText: String(i).padStart(4, '0'), range
        }))
      };
    }
  });
  // Code snippets, as in Visual Studio: type "fo", pick "for" and press Tab (or type "for" and press Tab) to get
  // the whole loop. Tab then moves between the parts to fill in. Off with the Suggestions checkbox, like the rest.
  const jsSnippets = [
    ['for', 'for loop', 'for (let ${1:i} = 0; ${1:i} < ${2:length}; ${1:i}++) {\n\t$0\n}'],
    ['forr', 'for loop, from the end to the start', 'for (let ${1:i} = ${2:length} - 1; ${1:i} >= 0; ${1:i}--) {\n\t$0\n}'],
    ['forof', 'for...of loop', 'for (const ${1:item} of ${2:array}) {\n\t$0\n}'],
    ['while', 'while loop', 'while (${1:true}) {\n\t$0\n}'],
    ['do', 'do...while loop', 'do {\n\t$0\n} while (${1:true});'],
    ['if', 'if statement', 'if (${1:true}) {\n\t$0\n}'],
    ['else', 'else block', 'else {\n\t$0\n}'],
    ['switch', 'switch statement', 'switch (${1:value}) {\n\tcase ${2:1}:\n\t\t$0\n\t\tbreak;\n\tdefault:\n\t\tbreak;\n}'],
    ['cl', 'console.log', 'console.log($0);']
  ];
  const csSnippets = [
    ['for', 'for loop', 'for (int ${1:i} = 0; ${1:i} < ${2:length}; ${1:i}++)\n{\n\t$0\n}'],
    ['forr', 'for loop, from the end to the start', 'for (int ${1:i} = ${2:length} - 1; ${1:i} >= 0; ${1:i}--)\n{\n\t$0\n}'],
    ['foreach', 'foreach loop', 'foreach (var ${1:item} in ${2:collection})\n{\n\t$0\n}'],
    ['while', 'while loop', 'while (${1:true})\n{\n\t$0\n}'],
    ['do', 'do...while loop', 'do\n{\n\t$0\n} while (${1:true});'],
    ['if', 'if statement', 'if (${1:true})\n{\n\t$0\n}'],
    ['else', 'else block', 'else\n{\n\t$0\n}'],
    ['switch', 'switch statement', 'switch (${1:value})\n{\n\tcase ${2:1}:\n\t\t$0\n\t\tbreak;\n\tdefault:\n\t\tbreak;\n}'],
    ['cw', 'Console.WriteLine', 'Console.WriteLine($0);']
  ];
  for (const [language, snippets] of [['csharp', csSnippets], ['javascript', jsSnippets]]) monaco.languages.registerCompletionItemProvider(language, {
    provideCompletionItems(model, position) {
      if (!suggestionsOn()) return { suggestions: [] };
      const word = model.getWordUntilPosition(position);
      const before = model.getLineContent(position.lineNumber).slice(0, word.startColumn - 1);
      if (/\.\s*$/.test(before) || /^\s*\/\//.test(before)) return { suggestions: [] }; // not after a dot or in a comment
      const range = { startLineNumber: position.lineNumber, endLineNumber: position.lineNumber, startColumn: word.startColumn, endColumn: word.endColumn };
      return {
        suggestions: snippets.map(([label, detail, body]) => ({
          label, detail: `${t(detail)} ${t("(snippet)")}`, kind: kinds.Snippet, insertText: body,
          insertTextRules: monaco.languages.CompletionItemInsertTextRule.InsertAsSnippet,
          documentation: { value: '```' + language + '\n' + body.replace(/\$\{\d+:([^}]*)\}/g, '$1').replace(/\$\d/g, '') + '\n```' }, range
        }))
      };
    }
  });
  setUpJavaScript();
  // Rename (F2, or Ctrl+R Ctrl+R as in Visual Studio): changes a variable, parameter or method of yours everywhere
  // it's used, by meaning, so another variable with the same name elsewhere is left alone. Not tied to the
  // Suggestions checkbox, because it helps edit the code, not solve the problem.
  const renameRange = ([line, column, length]) => new monaco.Range(line + 1, column + 1, line + 1, column + 1 + length);
  monaco.languages.registerRenameProvider('csharp', {
    async resolveRenameLocation(model, position, token) {
      const result = await lang('rename', { code: model.getValue(), line: position.lineNumber, column: position.column }, token);
      const here = new monaco.Range(position.lineNumber, position.column, position.lineNumber, position.column);
      if (!result) return { range: here, text: '', rejectReason: t("The app is not responding, so it can't rename now.") };
      if (result.error) return { range: here, text: '', rejectReason: t(result.error) };
      if (openCode()?.keep.includes(result.name))
        return { range: here, text: '', rejectReason: t('The tests use {0} by name, so it keeps its name.', result.name) };
      const range = result.ranges.map(renameRange).find(r => r.containsPosition(position)) ?? renameRange(result.ranges[0]);
      return { range, text: result.name };
    },
    async provideRenameEdits(model, position, newName, token) {
      const result = await lang('rename', { code: model.getValue(), line: position.lineNumber, column: position.column, newName }, token);
      if (!result || result.error) return { edits: [], rejectReason: result?.error ? t(result.error) : t("The app is not responding, so it can't rename now.") };
      return {
        edits: result.ranges.map(r => ({ resource: model.uri, versionId: model.getVersionId(), textEdit: { range: renameRange(r), text: newName } }))
      };
    }
  });
  // Format the code as Visual Studio does (Ctrl+K Ctrl+D, or Shift+Alt+F): Roslyn lays it out on the server.
  monaco.languages.registerDocumentFormattingEditProvider('csharp', {
    async provideDocumentFormattingEdits(model, options, token) {
      const result = await lang('format', { code: model.getValue() }, token);
      return result ? [{ range: model.getFullModelRange(), text: result.code }] : [];
    }
  });
  monaco.languages.registerSignatureHelpProvider('csharp', {
    signatureHelpTriggerCharacters: ['(', ','],
    signatureHelpRetriggerCharacters: [','],
    async provideSignatureHelp(model, position, token) {
      if (!suggestionsOn()) return null;
      const result = await lang('signature', { code: model.getValue(), line: position.lineNumber, column: position.column }, token);
      if (!result) return null;
      return {
        value: {
          signatures: result.items.map(s => ({ label: s.label, parameters: s.parameters.map(p => ({ label: p })) })),
          activeSignature: result.activeSignature, activeParameter: result.activeParameter
        },
        dispose() {}
      };
    }
  });

  // Colors for names the compiler recognises, as in Visual Studio. The basic C# coloring only knows keywords,
  // so without this IList and Array look like any other name. Same order as LanguageService.TokenTypes.
  const tokenTypes = ['class', 'interface', 'struct', 'enum', 'typeParameter', 'method', 'property', 'variable', 'parameter', 'enumMember', 'namespace'];
  monaco.editor.defineTheme('practice-dark', {
    base: 'vs-dark', inherit: true, colors: {},
    rules: [
      { token: 'class', foreground: '4EC9B0' }, { token: 'struct', foreground: '86C691' },
      { token: 'interface', foreground: 'B8D7A3' }, { token: 'enum', foreground: 'B8D7A3' }, { token: 'typeParameter', foreground: 'B8D7A3' },
      { token: 'method', foreground: 'DCDCAA' }, { token: 'property', foreground: '9CDCFE' },
      { token: 'variable', foreground: '9CDCFE' }, { token: 'parameter', foreground: '9CDCFE' },
      { token: 'enumMember', foreground: '4FC1FF' }, { token: 'namespace', foreground: 'D4D4D4' }
    ]
  });
  monaco.languages.registerDocumentSemanticTokensProvider('csharp', {
    getLegend: () => ({ tokenTypes, tokenModifiers: [] }),
    async provideDocumentSemanticTokens(model, _lastId, token) {
      const tokens = await lang('classify', { code: model.getValue() }, token);
      if (!tokens) return null;
      // Monaco wants each token relative to the one before: line delta, start (delta on the same line), length, type, modifiers.
      const data = new Uint32Array(tokens.length * 5);
      let line = 0, start = 0;
      tokens.forEach(([l, c, length, type], i) => {
        data.set([l - line, l === line ? c - start : c, length, type, 0], i * 5);
        line = l; start = c;
      });
      return { data };
    },
    releaseDocumentSemanticTokens() {}
  });

  $('editor').dir = 'ltr';
  $('fileView').dir = 'ltr';
  editor = monaco.editor.create($('editor'), {
    language: 'csharp', theme: 'practice-dark', 'semanticHighlighting.enabled': true, automaticLayout: true, minimap: { enabled: false },
    fontSize: editorFontSize(), tabSize: 4, glyphMargin: true, insertSpaces: true, scrollBeyondLastLine: false, wordBasedSuggestions: 'off',
    autoClosingBrackets: 'always', autoIndent: 'full', fixedOverflowWidgets: true, snippetSuggestions: 'top'
  });

  // Close "<" only after a type name, so "i < n" is left alone.
  editor.onDidType(text => {
    const p = editor.getPosition(), model = editor.getModel(), line = model.getLineContent(p.lineNumber);
    const before = line.slice(0, p.column - 1);
    if (model.getLanguageId() !== 'csharp') return;
    if (text === '<' && types.some(t => new RegExp(`\\b${t}<$`).test(before))) {
      editor.executeEdits('generic', [{ range: new monaco.Range(p.lineNumber, p.column, p.lineNumber, p.column), text: '>' }]);
      editor.setPosition(p);
    } else if (text === '>' && line[p.column - 1] === '>' && line.split('>').length > line.split('<').length) {
      editor.executeEdits('generic', [{ range: new monaco.Range(p.lineNumber, p.column, p.lineNumber, p.column + 1), text: '' }]);
    }
  });
  debugLine = editor.createDecorationsCollection();
  editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Enter, () => run(false));
  editor.addCommand(monaco.KeyMod.chord(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyR, monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyR),
    () => editor.trigger('keyboard', 'editor.action.rename', null)); // Visual Studio's rename keys; F2 works too
  editor.addCommand(monaco.KeyMod.chord(monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyK, monaco.KeyMod.CtrlCmd | monaco.KeyCode.KeyD),
    () => editor.trigger('keyboard', 'editor.action.formatDocument', null)); // Visual Studio's format keys; Shift+Alt+F works too
  editor.onDidChangeModelContent(() => {
    // Bracket closing needs up-to-date tokens; Monaco updates them in the background, too late for fast typing.
    const model = editor.getModel();
    model.tokenization?.forceTokenization?.(model.getLineCount());
    if (!loading) stopDebug(t('The code changed, so the recorded steps no longer match. Press Debug again.'));
    changed();
    scheduleCheck();
  });
  ['time', 'space', 'trace'].forEach(id => $(id).addEventListener('input', changed));
  ['time', 'space'].forEach(id => $(id).addEventListener('input', clearMissing));
  ['time', 'space'].forEach(id => $(id).addEventListener('input', () => showComplexity(null, [id])));
  ['time', 'space'].forEach(id => $(id).addEventListener('blur', () => {
    const inside = insideO($(id).value);
    if (inside !== $(id).value) $(id).value = inside;
  }));

  $('run').onclick = () => run(false);
  $('submit').onclick = () => run(true);
  $('debug').onclick = debug;
  $('debugTest').onfocus = fillDebugTests;
  addEventListener('keydown', e => {
    if (!debugSession || !e.altKey || !['ArrowRight', 'ArrowLeft'].includes(e.key)) return;
    e.preventDefault();
    showStep(debugSession.index + (e.key === 'ArrowRight' ? 1 : -1));
  });
  $('addRow').onclick = () => { addRow(); $('rows').tBodies[0].lastElementChild.querySelector('input').focus(); };
  $('skipTrace').onclick = toggleSkip;
  $('addCustom').onclick = () => { addCustom(); $('customs').lastElementChild.querySelector('textarea').focus(); };
  $('hint').onclick = askForHint;
  $('showDetails').onclick = showDetails;
  $('startSolving').onclick = startSolving;
  $('hideDetails').onclick = hideDetails;
  $('togglePanel').onclick = () => showPanel(document.body.classList.contains('panel-hidden'));
  showPanel(localStorage.getItem('panel') !== 'hidden');
  $('hintCancel').onclick = () => { $('hintWarning').hidden = true; $('hint').focus(); };
  $('hintShow').onclick = () => { hintsShown++; showHints(); changed(); $('hints').lastElementChild?.scrollIntoView({ block: 'nearest' }); };
  $('restart').onclick = () => { clearCheck(); seconds = 0; showTimer(); changed(); };
  $('pause').onclick = () => { // saves the time when pausing
    if (timerHeld()) { clearCheck(); setPaused(false); } // go on without waiting for the check
    else setPaused(!paused);
    if (paused) { localStorage.setItem(pausedKey(), attemptMarker()); changed(); } else localStorage.removeItem(pausedKey());
  };
  $('suggest').checked = localStorage.getItem('suggest') !== 'off';
  const applySuggest = () => {
    const on = $('suggest').checked;
    localStorage.setItem('suggest', on ? 'on' : 'off');
    editor.updateOptions({ quickSuggestions: on, suggestOnTriggerCharacters: on, parameterHints: { enabled: on }, tabCompletion: on ? 'on' : 'off' });
    scheduleCheck();
  };
  $('suggest').onchange = applySuggest;
  applySuggest();
  $('reset').onclick = () => {
    const b = $('reset');
    if (b.dataset.confirm) {
      editor.executeEdits('reset', [{ range: editor.getModel().getFullModelRange(), text: problem.starter }]); // Ctrl+Z undoes this
      delete b.dataset.confirm;
      b.textContent = t('Reset code');
    } else {
      b.dataset.confirm = '1';
      b.textContent = t('Confirm reset');
      setTimeout(() => { delete b.dataset.confirm; b.textContent = t('Reset code'); }, 3000);
    }
  };
  $('codeLang').onchange = e => switchLanguage(e.target.value);
  $('problem').onchange = e => { if (e.target.value !== 'mystery') choose(e.target.value); };
  // "More" holds what you need now and then. Reset code stays open, because it asks you to press it again.
  const showMore = open => {
    const menu = $('moreMenu');
    menu.hidden = !open;
    $('more').setAttribute('aria-expanded', String(open));
    if (!open) return;
    // On a narrow screen the button is near the side menu, which would cover the list: then it opens the other way.
    menu.classList.remove('from-start');
    const box = menu.getBoundingClientRect(), page = document.querySelector('header').getBoundingClientRect();
    menu.classList.toggle('from-start', box.left < page.left || box.right > page.right);
  };
  $('more').onclick = () => showMore($('moreMenu').hidden);
  $('moreMenu').addEventListener('click', e => { if (e.target.closest('#random, #restart')) { showMore(false); $('more').focus(); } });
  addEventListener('pointerdown', e => { if (!e.target.closest?.('.more')) showMore(false); });
  document.querySelector('.more').addEventListener('keydown', e => {
    if (e.key === 'Escape' && !$('moreMenu').hidden) { showMore(false); $('more').focus(); }
  });
  document.querySelector('.more').addEventListener('focusout', e => { if (e.relatedTarget && !e.relatedTarget.closest('.more')) showMore(false); });
  $('random').onclick = () => randomQuestion().catch(e => message(e.message));
  setInterval(() => { if (!loading && solving && !paused && !timerHeld() && !document.hidden && codingShown()) { seconds++; showTimer(); } }, 1000);
  addEventListener('focus', () => { if (!loading) loadList().catch(() => {}); }); // picks up reviews that became due
  addEventListener('beforeunload', e => { if (dirty) { save().catch(() => {}); e.preventDefault(); } });

  try {
    const list = await loadList();
    const last = Number(localStorage.getItem('lastProblem'));
    const remembered = list.find(p => p.id === last);
    // A reload goes back to the problem this tab had open that day, also a review you're in the middle of.
    const open = (() => { try { return JSON.parse(sessionStorage.getItem('openProblem')); } catch { return null; } })();
    const reloaded = open?.day === today() ? list.find(p => p.id === open.id) : null;
    // Otherwise reviews start only when chosen, not because the problem was the last one open.
    const first = reloaded ?? (remembered && remembered.status !== 'due' ? remembered : list.find(p => p.status !== 'due') || list[0]);
    await load(first.id);
  } catch (e) {
    message(e.message);
  }
});

// The update bar and the settings are in update.js.

// The downloaded version has no window to say where your work is saved, so the page says it once, again when work
// was copied from an older copy of the app, and after an update, what happened to the old version's folder.
(async () => {
  const appInfo = () => fetch('/api/app').then(r => r.ok ? r.json() : null).catch(() => null);
  let info = await appInfo();
  if (!info?.workFolder) return;
  // Right after an update the new version is still removing the old folder: wait for what happened, up to 30 seconds.
  for (let i = 0; info.updated && !info.updated.message && i < 30; i++) {
    await new Promise(done => setTimeout(done, 1000));
    info = await appInfo() ?? info;
  }
  const { workFolder, copiedFrom, updated, version } = info;
  const [key, value] = updated ? ['updatedNotice', version] : copiedFrom ? ['copiedNotice', copiedFrom] : ['workFolderNotice', workFolder];
  if (localStorage.getItem(key) === value) return;
  $('noticeText').textContent = updated
    ? t("You're now on InterviewPractice {0}, with all your work.", version) + ' ' + (updated.message ? t(updated.message) : '')
    : copiedFrom
    ? t('Your work from the older copy in {0} was copied to {1}. That copy is unchanged; you can delete it.', copiedFrom, workFolder)
    : t('Your work is saved in {0}. New versions find it there, so updating keeps your progress.', workFolder);
  $('noticeOk').onclick = () => { localStorage.setItem(key, value); $('notice').hidden = true; };
  $('notice').hidden = false;
})();

// The downloaded version stops when its last page is closed: tell it when this page opens and closes.
// A page kept in the back-forward cache counts as closed until you come back to it.
const pageId = crypto.randomUUID?.() ?? String(Math.random()).slice(2);
const pageState = state => navigator.sendBeacon(`/api/page/${pageId}/${state}`);
pageState('open');
addEventListener('pagehide', () => { saveTimeOnLeave(); pageState('closed'); });
addEventListener('pageshow', e => { if (e.persisted) pageState('open'); });
