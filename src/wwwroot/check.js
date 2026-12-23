// The timer after Submit. It stops when everything is right: the tests, the complexities, and the trace and the answers
// unless they're skipped. The app can't check the trace and the answers itself, so an AI tutor does: the downloaded
// version asks the AI chosen in the chat, and otherwise your tutor says it when you ask for a review. Until then the
// timer is held at the time of Submit. The rules are in SubmitCheck.cs.
// Uses $, element(), api(), problem, seconds and the timer's functions from app.js, and the chat's agents from chat.js.
let submitCheck = null;

const timerHeld = () => ['waiting', 'right'].includes(submitCheck?.status);
const clock = s => `${String(Math.floor(s / 60)).padStart(2, '0')}:${String(s % 60).padStart(2, '0')}`;

// check: from the server, or null when the timer goes on. missing: why it goes on, right after a submit.
function applyCheck(check, missing = '') {
  submitCheck = check;
  if (timerHeld()) { seconds = check.seconds; showTimer(); } // back to the moment you pressed Submit
  showTimerState();
  showCheck(check ? '' : missing);
}

function showCheck(text = '', buttonText = '', onclick = null) {
  const box = $('submitCheck'), status = submitCheck?.status;
  let kind = 'reminder';
  if (status === 'right') {
    kind = 'good';
    text = t('✓ Everything was right when you submitted. The timer stopped at {0}.', clock(submitCheck.seconds));
  } else if (status === 'waiting') {
    text ||= t('The timer is held at {0} until your trace and answers are checked. Type "review" to your AI tutor. If they are right, the timer stops; if not, it goes on.', clock(submitCheck.seconds));
  } else if (status === 'wrong') {
    text = (submitCheck.traceCorrect ? t('Some answers to the questions are not right yet, so the timer goes on.')
      : submitCheck.answersCorrect ? t('The trace table is not right yet, so the timer goes on.')
      : t('The trace table and some answers are not right yet, so the timer goes on.')) + ' ' + t('Fix it and submit again.');
  }
  box.className = `submit-check ${kind}`;
  box.replaceChildren(text);
  if (status === 'wrong' && submitCheck.note) {
    const note = element('div', '', submitCheck.note);
    note.dir = 'auto';
    box.append(note);
  }
  if (buttonText) {
    const b = element('button', '', buttonText);
    b.onclick = onclick;
    box.append(' ', b);
  }
  box.hidden = !text;
}

// Why a submit that passed the tests doesn't stop the timer.
function stillMissing(complexity) {
  if (complexity && !(complexity.time.correct && complexity.space.correct))
    return t('The tests pass, but a complexity is wrong, so the timer goes on. Fix it and submit again.');
  return t('The tests pass, but some questions have no answer, so the timer goes on. Answer or skip them, and submit again.');
}

// The AI chosen in the chat checks the trace and the answers. In Docker, or without an AI, the text says to ask for a review.
async function askForCheck() {
  const id = problem.id, revisionAsked = submitCheck?.revision;
  const current = () => problem.id === id && submitCheck?.status === 'waiting' && submitCheck.revision === revisionAsked;
  await loadChatAgents();
  const agent = chosenAgent();
  if (!current() || !chat.local || !agent?.available) return;
  showCheck(t('The timer is held at {0} while {1} checks your trace and answers…', clock(submitCheck.seconds), agent.name));
  try {
    const { check } = await api(`/${id}/check/ask`, { method: 'POST', body: JSON.stringify({ agent: agent.id, lang: LANG }) });
    if (current()) applyCheck(check);
  } catch (e) {
    if (current()) showCheck(t("{0} couldn't check your trace and answers, so the timer is held at {1}. {2}", agent.name, clock(submitCheck.seconds), e.message), t('Try again'), askForCheck);
  }
}

// A tutor's answer, from a review outside this page, appears without reloading.
async function refreshCheck() {
  if (loading || !submitCheck || submitCheck.status === 'right') return;
  const id = problem.id, before = JSON.stringify(submitCheck);
  try {
    const { check } = await api(`/${id}/check`);
    // Not when something changed here meanwhile: another problem, a new submit, or Resume.
    if (problem.id === id && JSON.stringify(submitCheck) === before && JSON.stringify(check) !== before) applyCheck(check);
  } catch { } // the app is restarting; try again next time
}

// Resume while the timer is held, and Restart timer: it goes on without waiting for the check.
async function clearCheck() {
  if (!submitCheck) return;
  applyCheck(null);
  await enqueue(() => api(`/${problem.id}/check`, { method: 'DELETE' })).catch(e => message(e.message));
}

setInterval(() => { if (!document.hidden) refreshCheck(); }, 3000);
