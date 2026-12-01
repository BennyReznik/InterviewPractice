// Written questions, such as AI questions: answer in words, compare with the key points, and ask the AI tutor
// for a review. Uses $ and element() from app.js.
const written = { track: null, current: null, revision: 0, timer: 0, dirty: false, queue: Promise.resolve() };

async function writtenApi(path, options = {}) {
  let response;
  try {
    response = await fetch('/api/written' + path, { headers: { 'Content-Type': 'application/json' }, ...options });
  } catch {
    throw new Error('The app is not responding. Check that Docker is running.');
  }
  const body = await response.json().catch(() => ({}));
  if (response.status === 409) throw new Error('This answer was changed in another tab. Copy it if you need it, then reload the page.');
  if (!response.ok) throw new Error(body.error || `Something went wrong (${response.status}).`);
  return body;
}

const writtenStatus = text => { $('writtenStatus').textContent = text; };

// "coding" shows the editor; any other value is a written track, such as "ai".
async function showTrack(name) {
  const isWritten = name !== 'coding';
  if (!isWritten) await saveAnswer().catch(() => {});
  document.body.classList.toggle('written', isWritten);
  $('track').value = name;
  localStorage.setItem('track', name);
  if (isWritten) await loadWrittenList(name).catch(e => writtenStatus(e.message));
}

async function loadWrittenList(track) {
  const data = await writtenApi('/' + track);
  const switching = written.track !== track;
  written.track = track;
  $('writtenIntro').textContent = data.intro;
  const groups = [...new Set(data.items.map(i => i.group))].map(group => {
    const list = element('ul', '', '');
    data.items.filter(i => i.group === group).forEach(i => {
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
  if (switching || !written.current) {
    const last = Number(localStorage.getItem('written-' + track));
    const first = data.items.find(i => i.id === last) || data.items.find(i => !i.answered) || data.items[0];
    if (first) await openQuestion(first.id);
  } else {
    markCurrent();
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
  $('writtenPoints').replaceChildren(...item.points.map(p => element('li', '', p)));
  $('writtenPointsBox').hidden = true;
  $('writtenShowPoints').textContent = 'Show key points';
  writtenStatus('');
  localStorage.setItem('written-' + written.track, id);
  markCurrent();
  $('writtenAnswer').focus();
}

function markCurrent() {
  document.querySelectorAll('.written-item').forEach(b => {
    const isCurrent = Number(b.dataset.id) === written.current?.id;
    b.classList.toggle('current', isCurrent);
    if (isCurrent) b.classList.toggle('answered', $('writtenAnswer').value.trim() !== '');
  });
}

function answerChanged() {
  written.dirty = true;
  writtenStatus('Saving…');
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
        method: 'PUT', body: JSON.stringify({ answer: $('writtenAnswer').value, revision: written.revision })
      });
      written.revision = saved.revision;
      if (!written.dirty) writtenStatus('Saved');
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
  if (box.hidden && !$('writtenAnswer').value.trim()) return writtenStatus('Write your answer first, then compare it with the key points.');
  box.hidden = !box.hidden;
  $('writtenShowPoints').textContent = box.hidden ? 'Show key points' : 'Hide key points';
}

async function askForReview() {
  if (!$('writtenAnswer').value.trim()) return writtenStatus('Write your answer first.');
  try {
    await saveAnswer();
    await writtenApi(`/${written.track}/${written.current.id}/review`, { method: 'POST' });
    writtenStatus('Ready. Type "review" to your AI tutor.');
  } catch (e) {
    writtenStatus(e.message);
  }
}

(async () => {
  $('writtenAnswer').addEventListener('input', answerChanged);
  $('writtenShowPoints').onclick = togglePoints;
  $('writtenReview').onclick = askForReview;
  $('track').onchange = e => showTrack(e.target.value);
  addEventListener('beforeunload', e => { if (written.dirty) { saveAnswer().catch(() => {}); e.preventDefault(); } });
  try {
    const tracks = await writtenApi('');
    tracks.forEach(t => $('track').append(new Option(t.title, t.track)));
    const saved = localStorage.getItem('track');
    if (saved && tracks.some(t => t.track === saved)) await showTrack(saved);
  } catch {
    // Without written questions the page is just the coding practice.
  }
})();
