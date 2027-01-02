// Written questions, such as AI and system design questions: answer in words (and, for design, with a diagram),
// compare with the key points, and ask the AI tutor in the chat for a review. Uses $ and element() from app.js and
// createDiagram() from diagram.js.
const written = { track: null, items: [], current: null, revision: 0, timer: 0, dirty: false, queue: Promise.resolve(), hasDiagram: false, editor: null };

const answerPlaceholder = t('Your answer, as you would say it in the interview: short and concrete, with an example from your own work if you have one.');
const designPlaceholder = t('Explain your design: the requirements and scale you assumed, how a request flows through the diagram, and the trade-offs you made.');

// Something to compare or review: a written answer, or boxes in the diagram.
const hasContent = () => $('writtenAnswer').value.trim() !== '' || (written.hasDiagram && !written.editor.isEmpty());

async function writtenApi(path, options = {}) {
  let response;
  try {
    response = await fetch('/api/written' + path, { headers: { 'Content-Type': 'application/json' }, ...options });
  } catch {
    throw new Error(t('The app is not responding. Check that Docker is running.'));
  }
  const body = await response.json().catch(() => ({}));
  if (response.status === 409) throw new Error(t('This answer was changed in another tab. Copy it if you need it, then reload the page.'));
  if (!response.ok) throw new Error(body.error ? t(body.error) : t('Something went wrong ({0}).', response.status));
  return body;
}

const writtenStatus = text => { $('writtenStatus').textContent = text; };

// "coding" shows the editor, "patterns" the pattern guide (patterns.js), "quiz" the pattern quiz (quiz.js), "path"
// the AI engineer path (path.js), "design-patterns" the design patterns (design.js) and "architectures" the
// architectures (arch.js), all three in the guide's view;
// "lab" is a lab with a real model (lab.js); any other value is a written track, such as "ai".
// lesson: for the guide and the path, the lesson to show; for the design patterns and the architectures, the page's name; for a lab, its id.
async function showTrack(name, lesson) {
  const isGuide = name === 'patterns';
  const isQuiz = name === 'quiz';
  const isPath = name === 'path';
  const isDesign = name === 'design-patterns';
  const isArch = name === 'architectures';
  const isSummary = name === 'summary';
  const isLab = name === 'lab';
  const isWritten = name !== 'coding' && !isGuide && !isQuiz && !isPath && !isDesign && !isArch && !isSummary && !isLab;
  if (labShown()) await saveLab().catch(() => {});
  await saveAnswer().catch(() => {}); // before the track, and with it the diagram setting, changes
  document.body.classList.toggle('written', isWritten);
  document.body.classList.toggle('guide', isGuide || isPath || isDesign || isArch);
  $('guideView').setAttribute('aria-label', isPath ? t('AI engineer path') : isDesign ? t('Design patterns') : isArch ? t('Architectures') : t('Pattern guide'));
  document.body.classList.toggle('quiz', isQuiz);
  document.body.classList.toggle('summary', isSummary);
  document.body.classList.toggle('lab', isLab);
  markMenu(name);
  localStorage.setItem('track', name);
  if (isWritten) await loadWrittenList(name).catch(e => writtenStatus(e.message));
  if (isGuide) await showGuide(lesson).catch(e => $('guideMain').replaceChildren(e.message));
  if (isPath) await showPath(lesson).catch(e => $('guideMain').replaceChildren(e.message));
  if (isDesign) await showDesign(lesson).catch(e => $('guideMain').replaceChildren(e.message));
  if (isArch) await showArchitecture(lesson).catch(e => $('guideMain').replaceChildren(e.message));
  if (isLab) await showLab(lesson).catch(e => $('labMain').replaceChildren(e.message));
  if (isSummary) await showSummary().catch(summaryFailed);
  if (isQuiz) await showQuiz().catch(e => $('quizMain').replaceChildren(e.message));
}

async function loadWrittenList(track) {
  const data = await writtenApi('/' + track);
  const switching = written.track !== track;
  if (switching) written.current = null; // the open question belongs to the old track
  written.track = track;
  written.items = data.items;
  $('writtenIntro').textContent = data.intro;
  written.hasDiagram = Boolean(data.diagram);
  if (written.hasDiagram && !written.editor) written.editor = createDiagram($('diagramBox'), answerChanged);
  $('diagramBox').hidden = !written.hasDiagram;
  $('writtenAnswer').placeholder = written.hasDiagram ? designPlaceholder : answerPlaceholder;
  $('writtenAnswer').classList.toggle('short', written.hasDiagram);

  // The Subject list narrows the questions to one group. The choice is remembered per track.
  const subjects = [...new Set(data.items.map(i => i.group))].sort((a, b) => a.localeCompare(b, undefined, { numeric: true }));
  const chosen = localStorage.getItem('subject-' + track) || '';
  $('writtenSubject').replaceChildren(new Option(t('All subjects ({0})', data.items.length), ''),
    ...subjects.map(s => new Option(`${s} (${data.items.filter(i => i.group === s).length})`, s)));
  $('writtenSubject').value = subjects.includes(chosen) ? chosen : '';
  showWrittenList();

  if (switching || !written.current) {
    const last = Number(localStorage.getItem('written-' + track));
    const shown = visibleItems();
    const first = shown.find(i => i.id === last) || shown.find(i => !i.answered) || shown[0];
    if (first) await openQuestion(first.id);
  } else {
    markCurrent();
  }
}

const visibleItems = () => written.items.filter(i => !$('writtenSubject').value || i.group === $('writtenSubject').value);

function showWrittenList() {
  const shown = visibleItems();
  const groups = [...new Set(shown.map(i => i.group))].sort((a, b) => a.localeCompare(b, undefined, { numeric: true })).map(group => {
    const list = element('ul', '', '');
    shown.filter(i => i.group === group).forEach(i => {
      const b = element('button', 'written-item' + (i.answered ? ' answered' : ''), i.question);
      b.dataset.id = i.id;
      b.onclick = () => openQuestion(i.id).catch(e => writtenStatus(e.message));
      const li = element('li', '', '');
      li.append(b);
      list.append(li);
    });
    return [element('h3', '', group), list];
  });
  $('writtenList').replaceChildren(...groups.flat());
  markCurrent();
}

// Choosing a subject shows its questions and opens the first unanswered one, unless the open question is in it.
async function chooseSubject() {
  localStorage.setItem('subject-' + written.track, $('writtenSubject').value);
  showWrittenList();
  const shown = visibleItems();
  if (!shown.some(i => i.id === written.current?.id)) {
    const first = shown.find(i => !i.answered) || shown[0];
    if (first) await openQuestion(first.id);
  }
}

async function openQuestion(id) {
  await saveAnswer();
  const item = await writtenApi(`/${written.track}/${id}`);
  written.current = item;
  written.revision = item.revision;
  $('writtenGroup').textContent = item.group;
  $('writtenQuestion').textContent = item.question;
  $('writtenAnswer').value = item.answer;
  if (written.hasDiagram) written.editor.load(item.diagram);
  $('writtenPoints').replaceChildren(...item.points.map(p => element('li', '', p)));
  $('writtenPointsBox').hidden = true;
  $('writtenShowPoints').textContent = t('Show key points');
  writtenStatus('');
  showEarlier();
  localStorage.setItem('written-' + written.track, id);
  markCurrent();
  if (!written.hasDiagram) $('writtenAnswer').focus();
}

// "Answer again": the answer moves to the earlier ones and the box starts empty.
async function answerAgain() {
  await saveAnswer();
  const { current, track } = written;
  const result = await writtenApi(`/${track}/${current.id}/again`, { method: 'POST', body: JSON.stringify({ revision: written.revision }) });
  if (written.current !== current) return;
  written.revision = result.revision;
  current.earlier = result.earlier;
  $('writtenAnswer').value = '';
  if (written.hasDiagram) written.editor.load(null);
  $('writtenPointsBox').hidden = true;
  $('writtenShowPoints').textContent = t('Show key points');
  showEarlier();
  markCurrent();
  refreshFeedback();
  writtenStatus(t('Your earlier answer is kept below.'));
  $('writtenAnswer').focus();
}

// The same for every answered question in the list: a subject, or all of them.
async function answerAllAgain() {
  await saveAnswer();
  const count = visibleItems().filter(i => i.answered).length;
  if (!await askConfirm(t('Answer these questions again?'),
    t('Answers to empty: {0}. Each one is kept in its question, under "Earlier answers".', count), t('Answer again'))) return;
  const { track } = written;
  await writtenApi(`/${track}/again`, { method: 'POST', body: JSON.stringify({ group: $('writtenSubject').value || null }) });
  if (written.track !== track) return;
  written.current = null; // loads the list and the open question again
  await loadWrittenList(track);
  refreshFeedback();
}

// The answers from before each "Answer again", the newest first. Closed until you open it, so it doesn't give them away.
function showEarlier() {
  const box = $('writtenEarlier'), earlier = written.current?.earlier ?? [];
  box.hidden = !earlier.length;
  box.open = false;
  box.querySelector('summary').textContent = t('Earlier answers ({0})', earlier.length);
  box.querySelector('div').replaceChildren(...earlier.toReversed().map(e => {
    const entry = element('div', 'earlier-answer', '');
    entry.append(element('div', 'note', new Date(e.at).toLocaleString(LANG === 'he' ? 'he-IL' : undefined)));
    if (e.answer.trim()) entry.append(element('p', 'earlier-text', e.answer));
    if (e.diagramText.length) {
      const list = element('ul', '', '');
      list.append(...e.diagramText.map(line => element('li', '', line)));
      entry.append(list);
    }
    if (e.feedback) entry.append(element('div', 'feedback-head', t('AI tutor feedback')), markdown(e.feedback.text, 'feedback-text'));
    const back = element('button', '', t('Bring this answer back'));
    back.onclick = () => bringBack(e).catch(error => writtenStatus(error.message));
    entry.append(back);
    return entry;
  }));
}

// What's in the box now becomes an earlier answer, so nothing is lost.
async function bringBack(earlier) {
  const { current } = written;
  await answerAgain();
  if (written.current !== current) return;
  $('writtenAnswer').value = earlier.answer;
  if (written.hasDiagram) written.editor.load(earlier.diagram);
  written.dirty = true;
  await saveAnswer();
}

function markCurrent() {
  const item = written.items?.find(i => i.id === written.current?.id);
  if (item) item.answered = hasContent();
  $('writtenAgain').disabled = !hasContent();
  const answered = written.items ? visibleItems().filter(i => i.answered).length : 0;
  $('writtenAllAgain').hidden = !answered;
  $('writtenAllAgain').textContent = $('writtenSubject').value ? t('Answer this subject again ({0})', answered) : t('Answer all again ({0})', answered);
  document.querySelectorAll('.written-item').forEach(b => {
    const isCurrent = Number(b.dataset.id) === written.current?.id;
    b.classList.toggle('current', isCurrent);
    if (isCurrent) b.classList.toggle('answered', Boolean(item?.answered));
  });
}

function answerChanged() {
  written.dirty = true;
  writtenStatus(t('Saving…'));
  clearTimeout(written.timer);
  written.timer = setTimeout(() => saveAnswer().catch(() => {}), 700);
}

// Saves go one at a time, so each uses the latest revision.
function saveAnswer() {
  clearTimeout(written.timer);
  const result = written.queue.then(async () => {
    if (!written.dirty || !written.current) return;
    written.dirty = false;
    try {
      const saved = await writtenApi(`/${written.track}/${written.current.id}`, {
        method: 'PUT', body: JSON.stringify({ answer: $('writtenAnswer').value, revision: written.revision, diagram: written.hasDiagram ? written.editor.get() : null })
      });
      written.revision = saved.revision;
      if (!written.dirty) writtenStatus(t('Saved'));
      markCurrent();
    } catch (e) {
      written.dirty = true;
      writtenStatus(e.message);
      throw e;
    }
  });
  written.queue = result.catch(() => {});
  return result;
}

// The key points wait until there's an answer, so you answer first and compare afterwards.
function togglePoints() {
  const box = $('writtenPointsBox');
  if (box.hidden && !hasContent()) return writtenStatus(t('Write your answer first, then compare it with the key points.'));
  box.hidden = !box.hidden;
  $('writtenShowPoints').textContent = box.hidden ? t('Show key points') : t('Hide key points');
}

(async () => {
  $('writtenAnswer').addEventListener('input', answerChanged);
  $('writtenShowPoints').onclick = togglePoints;
  $('writtenAgain').onclick = () => answerAgain().catch(e => writtenStatus(e.message));
  $('writtenAllAgain').onclick = () => answerAllAgain().catch(e => writtenStatus(e.message));
  $('writtenSubject').onchange = () => chooseSubject().catch(e => writtenStatus(e.message));
  addEventListener('beforeunload', e => { if (written.dirty) { saveAnswer().catch(() => {}); e.preventDefault(); } });
  try {
    const tracks = await writtenApi('');
    tracks.forEach(track => addMenuItem(track.track, t(track.title)));
    // The scripts after this one have the other views, such as the daily summary and the labs.
    if (document.readyState === 'loading') await new Promise(done => addEventListener('DOMContentLoaded', done, { once: true }));
    const saved = localStorage.getItem('track');
    if (saved && (['patterns', 'quiz', 'path', 'design-patterns', 'architectures', 'summary', 'lab'].includes(saved) || tracks.some(t => t.track === saved))) await showTrack(saved);
  } catch {
    // Without written questions the page is just the coding practice.
  }
})();
