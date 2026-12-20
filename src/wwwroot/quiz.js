// "Name the pattern": a round of interview stories; say which pattern fits, then see what gives it away.
// The server picks the questions and keeps the results (PatternQuiz.cs). Uses $, element() and today() from app.js,
// loadGuide() and openFromGuide() from patterns.js and showTrack() from written.js.
// answers: one per answered question; answer: the one on screen, null while its question is open.
// The round is kept in this tab (sessionStorage), so a reload or a language switch continues it, on the same day.
const quiz = { round: null, answers: [], answer: null, busy: false, ...restoredQuiz() };

function restoredQuiz() {
  try {
    const saved = JSON.parse(sessionStorage.getItem('quizRound'));
    return saved?.day === today() && saved.round ? { round: saved.round, answers: saved.answers, answer: saved.answer } : {};
  } catch {
    return {};
  }
}

function keepQuiz() {
  const { round, answers, answer } = quiz;
  try { sessionStorage.setItem('quizRound', JSON.stringify({ day: today(), round, answers, answer })); } catch { }
}
const patternName = lessonTitle;
const grades = { right: t('✓ Right'), works: t('✓ That works too'), wrong: t('✗ Not this one') };

async function quizApi(path, options = {}) {
  let response;
  try {
    response = await fetch('/api/quiz' + path, { headers: { 'Content-Type': 'application/json' }, ...options });
  } catch {
    throw new Error(t('The app is not responding. Check that it is still running.'));
  }
  const body = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(body.error ? t(body.error) : t('Something went wrong ({0}).', response.status));
  return body;
}

// Opening the quiz again continues the round. Until you choose, it asks about solved problems once there are enough
// for a round, because an answer gives away how to start on a problem you haven't tried.
async function showQuiz() {
  if (!quiz.round) await newRound();
  else drawQuiz();
}

async function newRound(scope = localStorage.getItem('quizScope')) {
  let round = await quizApi(`?today=${today()}&scope=${scope ?? 'solved'}`);
  if (!scope && round.questions.length < 10) round = await quizApi(`?today=${today()}&scope=${scope = 'all'}`);
  Object.assign(quiz, { round: { ...round, scope: scope ?? 'solved' }, answers: [], answer: null });
  keepQuiz();
  drawQuiz();
}

function drawQuiz(error = '') {
  const { round, answers, answer } = quiz;
  const total = round.questions.length;
  const parts = [quizHead()];
  if (total === 0) {
    parts.push(element('p', '', round.scope === 'solved' && round.all > 0
      ? t("You have no solved problems to ask about yet. Problems that are due for review are left out, so the quiz can't give them away.")
      : t('There is nothing to ask right now: every problem is due for review or in review.')));
  } else if (!answer && answers.length === total) {
    parts.push(...quizResults());
  } else {
    parts.push(...quizQuestion());
  }
  if (error) parts.push(element('p', 'quiz-error', error));
  $('quizMain').replaceChildren(...parts);
}

function quizHead() {
  const { round } = quiz;
  const head = element('div', 'quiz-head', '');
  const label = element('label', '', t('Ask about') + ' ');
  const scope = document.createElement('select');
  scope.append(new Option(t("problems I've solved ({0})", round.solved), 'solved'), new Option(t('all problems ({0})', round.all), 'all'));
  scope.value = round.scope;
  scope.title = t("Starts a new round. With all problems, the answers give away the pattern of ones you haven't tried.");
  scope.onchange = () => {
    localStorage.setItem('quizScope', scope.value);
    newRound(scope.value).catch(e => drawQuiz(e.message));
  };
  label.append(scope);
  // A round continues after a reload; this starts a new one on purpose.
  const restart = element('button', '', t('Start over'));
  restart.id = 'quizRestart';
  restart.title = t('Starts a new round with new questions. Your answers so far are kept.');
  restart.onclick = () => newRound(round.scope).catch(e => drawQuiz(e.message));
  const controls = element('div', 'quiz-controls', '');
  controls.append(label, restart);
  head.append(element('h2', '', t('Name the pattern')), controls);
  return head;
}

function quizQuestion() {
  const { round, answers, answer } = quiz;
  const index = answer ? answers.length - 1 : answers.length;
  const question = round.questions[index];
  const story = element('p', 'quiz-story', question.text);
  story.tabIndex = -1; // gets the focus on the next question, so a second Enter doesn't answer it
  const buttons = element('div', 'quiz-choices', '');
  buttons.setAttribute('role', 'group');
  buttons.setAttribute('aria-label', t('Which pattern fits?'));
  round.lessons.forEach((lesson, i) => {
    const b = element('button', '', '');
    b.append(element('span', 'quiz-key', String(i + 1)), patternName(lesson));
    b.disabled = Boolean(answer);
    if (answer?.lesson === lesson) b.classList.add('best');
    else if (answer?.said === lesson) b.classList.add(answer.grade);
    b.onclick = () => answerQuiz(lesson);
    buttons.append(b);
  });
  const parts = [
    element('div', 'note', t('Question {0} of {1} · {2} right so far', index + 1, round.questions.length, answers.filter(a => a.grade !== 'wrong').length)),
    story,
    element('div', 'quiz-ask', t('Which pattern fits best?')), buttons];
  if (answer) {
    parts.push(quizFeedback(answer));
  } else {
    const skip = element('button', 'link', t("I don't know, show me (0)"));
    skip.onclick = () => answerQuiz(null);
    parts.push(skip);
  }
  return parts;
}

function quizFeedback(a) {
  const box = element('div', 'quiz-feedback ' + a.grade, '');
  box.setAttribute('role', 'status');
  const line = (title, text) => { const p = element('p', '', ''); p.append(element('b', '', title + ' '), text); return p; };
  box.append(element('div', 'quiz-grade', a.said ? grades[a.grade] : t("Here's how to see it")));
  if (a.said && a.said !== a.lesson) box.append(line(patternName(a.said) + ':', a.note ?? t("doesn't fit here.") + (a.sign ? ' ' + t('Use it when') + ' ' + a.sign : '')));
  box.append(line(patternName(a.lesson) + ':', a.why));
  const about = element('p', '', t('The problem is') + ' ');
  const open = element('button', 'link', a.title);
  open.onclick = () => openFromGuide(a.id);
  const guideLink = element('button', 'link', t('pattern guide'));
  guideLink.onclick = () => showTrack('patterns', a.lesson);
  about.append(open, t('. More in the') + ' ', guideLink, '.');
  const last = quiz.answers.length === quiz.round.questions.length;
  const next = element('button', 'primary', last ? t('See results') : t('Next question'));
  next.id = 'quizNext';
  next.onclick = nextQuizQuestion;
  box.append(about, next);
  return box;
}

async function answerQuiz(said) {
  if (quiz.busy || quiz.answer) return;
  quiz.busy = true;
  const { round } = quiz;
  const question = round.questions[quiz.answers.length];
  try {
    const result = await quizApi('/' + question.id, { method: 'POST', body: JSON.stringify({ story: question.story, said, today: today() }) });
    // For a pick without its own reason: when that pattern does fit.
    const sign = said && !result.note ? (await loadGuide().catch(() => null))?.patterns.find(p => p.lesson === said)?.sign : null;
    if (quiz.round !== round) return; // a new round was started meanwhile
    quiz.answer = { ...result, id: question.id, said, sign };
    quiz.answers.push(quiz.answer);
    round.summary = result.summary;
    keepQuiz();
    drawQuiz();
    $('quizNext').focus(); // so Enter goes on
  } catch (e) {
    drawQuiz(e.message);
  } finally {
    quiz.busy = false;
  }
}

function nextQuizQuestion() {
  quiz.answer = null;
  keepQuiz();
  drawQuiz();
  $('quizView').scrollTop = 0;
  $('quizMain').querySelector('.quiz-story, #quizAgain')?.focus({ preventScroll: true });
}

function quizResults() {
  const { round, answers } = quiz;
  const table = (headings, rows) => {
    const t = element('table', 'guide-table', '');
    const head = t.createTHead().insertRow();
    headings.forEach(h => head.append(element('th', '', h)));
    const body = t.createTBody();
    rows.forEach(cells => { const row = body.insertRow(); cells.forEach(c => row.insertCell().append(c)); });
    return t;
  };
  const rows = answers.map(a => {
    const open = element('button', 'link', a.title);
    open.onclick = () => openFromGuide(a.id);
    return [a.grade === 'wrong' ? '✗' : '✓', open, patternName(a.lesson), a.said ? patternName(a.said) : t("I don't know")];
  });
  const again = element('button', 'primary', t('New round'));
  again.id = 'quizAgain';
  again.onclick = () => newRound(round.scope).catch(e => drawQuiz(e.message));
  return [
    element('p', 'guide-summary', t('{0} of {1} right', answers.filter(a => a.grade !== 'wrong').length, answers.length)),
    table(['', t('Problem'), t('Best pattern'), t('Your answer')], rows),
    again,
    element('h3', '', t('All your rounds')),
    element('p', 'note', t('Each problem counts once, with your newest answer. The ones you missed come first in the next round, told as a different story.')),
    table([t('Pattern'), t('Right last time')], round.summary.map(s => [patternName(s.lesson), s.asked ? t('{0} of {1}', s.right, s.asked) : t('not asked yet')]))];
}

// 1 to 7 pick a pattern and 0 gives up, unless you're typing somewhere, such as in the chat.
addEventListener('keydown', e => {
  if (!document.body.classList.contains('quiz') || !quiz.round || e.ctrlKey || e.altKey || e.metaKey || e.repeat) return;
  if (e.target.closest?.('input, textarea, select, dialog') || quiz.answer || quiz.answers.length === quiz.round.questions.length) return;
  const lesson = quiz.round.lessons[Number(e.key) - 1];
  if (e.key === '0') answerQuiz(null);
  else if (/^[1-9]$/.test(e.key) && lesson) answerQuiz(lesson);
});
