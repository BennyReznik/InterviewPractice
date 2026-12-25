// The daily summary: what you practiced on a day, where you needed help and what's due (DailySummary.cs), with an AI's
// advice if one wrote it. Also its part of Settings: sending it to your phone through Telegram (SummarySender.cs).
// Uses $, element(), askConfirm() and today() from app.js, currentTrack from menu.js, guideSection() and openFromGuide() from
// patterns.js, showTrack(), writtenApi() and openQuestion() from written.js, and markdown() from markdown.js.
const timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone;
let summaryDay = null; // the day shown, or null for today

const addDays = (day, n) => { const d = new Date(day + 'T12:00:00Z'); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
const dayName = day => new Date(day + 'T12:00:00').toLocaleDateString(LANG === 'he' ? 'he-IL' : 'en-GB', { weekday: 'long', day: 'numeric', month: 'long' });
// "4. Prefix sum" in the quiz: only the name.
const quizAnswerName = lesson => lesson ? lessonTitle(lesson) : t("I don't know");

async function showSummary() {
  const day = summaryDay ?? today();
  const response = await fetch(`/api/summary?date=${day}&timeZone=${encodeURIComponent(timeZone)}`);
  if (!response.ok) throw new Error(t('The daily summary could not be loaded.'));
  const s = await response.json();
  if (currentTrack !== 'summary' || day !== (summaryDay ?? today())) return; // something else was chosen while this was loading

  const nav = element('div', 'summary-nav', '');
  const go = (label, title, target, enabled = true) => {
    const b = element('button', '', label);
    b.title = title;
    b.setAttribute('aria-label', title);
    b.disabled = !enabled;
    b.onclick = () => { summaryDay = target === today() ? null : target; showSummary().catch(summaryFailed); };
    return b;
  };
  nav.append(go(LANG === 'he' ? '→' : '←', t('The day before'), addDays(day, -1)), element('h2', '', dayName(day)),
    go(LANG === 'he' ? '←' : '→', t('The day after'), addDays(day, 1), day < today()));

  const solved = s.problems.filter(p => p.solved);
  const problems = list => {
    const ul = element('ul', 'summary-list', '');
    ul.append(...list.map(p => {
      const how = [...p.how.map(h => t(h)), ...(p.seconds >= 60 ? [t('{0} min', Math.floor(p.seconds / 60))] : [])];
      const li = summaryItem(p.title, how.join(', '), () => openFromGuide(p.id));
      if (p.failedTests.length) li.append(element('div', 'note', t('Failed tests: {0}', ltr(p.failedTests.join(', ')))));
      return li;
    }));
    return ul;
  };
  const parts = [];
  const add = (title, list, content = problems) => { if (list.length) parts.push(guideSection(`${title} (${list.length})`, content(list))); };
  add(t('From memory'), solved.filter(p => !p.help));
  add(t('Needed help'), solved.filter(p => p.help));
  add(t('Not solved yet'), s.problems.filter(p => !p.solved));
  add(t('Written questions'), s.written, list => summaryList(list, w => summaryItem(w.question, w.hasFeedback ? t('has feedback') : '', () => openSummaryQuestion(w))));
  add(t('Pattern quiz: mistakes'), s.quiz.filter(q => !q.right),
    list => summaryList(list, q => summaryItem(q.title, t('It is {0}. You said: {1}.', quizAnswerName(q.lesson), quizAnswerName(q.said)), () => openFromGuide(q.id))));
  if (s.advice) parts.push(guideSection(t('Pitfalls and advice'), markdown(s.advice.text, 'feedback-text')));
  if (day === today()) add(t('Due by tomorrow'), s.due, list => summaryList(list, d => summaryItem(d.title, '', () => openFromGuide(d.id))));

  const counts = element('p', 'guide-summary', solved.length ? t('{0} solved: {1} from memory, {2} with help.', solved.length, solved.filter(p => !p.help).length, solved.filter(p => p.help).length)
    : s.problems.length + s.written.length + s.quiz.length ? t('No problems solved on this day.') : t('No practice on this day.'));
  const quizCount = s.quiz.length ? [element('p', 'note', t('Pattern quiz: {0} of {1} right.', s.quiz.filter(q => q.right).length, s.quiz.length))] : [];
  const skipped = s.skippedTrace ? [element('p', 'note', t('You skipped the trace and questions on {0} of them.', s.skippedTrace))] : [];
  const phone = element('button', 'link', t('Send this to your phone every day'));
  phone.onclick = () => openSettings('settingsTelegram');
  $('summaryMain').replaceChildren(nav, counts, ...quizCount, ...skipped, ...parts, phone);
}

const summaryFailed = e => $('summaryMain').replaceChildren(e.message);

function summaryList(list, item) {
  const ul = element('ul', 'summary-list', '');
  ul.append(...list.map(item));
  return ul;
}

function summaryItem(title, detail, open) {
  const li = element('li', '', '');
  const b = element('button', 'link', title);
  b.onclick = open;
  li.append(b);
  if (detail) li.append(element('span', 'summary-how', detail));
  return li;
}

async function openSummaryQuestion({ track, id }) {
  localStorage.setItem('subject-' + track, ''); // a chosen subject could hide the question
  await showTrack(track);
  await openQuestion(id).catch(e => writtenStatus(e.message));
}

// Settings: the bot's token, then your first message to the bot, then the time.
let telegramWait = null, telegramService = false;

async function telegram(method, path = '', body) {
  const response = await fetch('/api/telegram' + path, { method, headers: { 'Content-Type': 'application/json' }, body: body && JSON.stringify(body) });
  const data = await response.json().catch(() => ({}));
  if (!response.ok) throw new Error(t(data.error ?? 'Something went wrong. Try again.'));
  return data;
}

function showTelegram(s) {
  $('telegramToken').value = '';
  $('telegramNew').hidden = Boolean(s.bot);
  $('telegramCode').hidden = !s.code;
  $('telegramReady').hidden = !s.connected;
  if (document.activeElement !== $('telegramTime')) $('telegramTime').value = s.time; // not while you're typing one
  $('telegramOn').checked = s.on;
  if (s.code) {
    $('telegramLink').href = s.link;
    $('telegramLink').textContent = t('Open @{0} in Telegram', s.bot);
    $('telegramCodeText').textContent = s.code;
    $('telegramQr').setAttribute('viewBox', `0 0 ${s.qr?.size ?? 1} ${s.qr?.size ?? 1}`);
    $('telegramQr').querySelector('path').setAttribute('d', s.qr?.path ?? '');
    $('telegramBotName').textContent = '@' + s.bot;
  }
  if (s.connected) $('telegramChat').textContent = s.service ? t('Connected: @{0} writes to you, also when this computer is off.', s.bot) : t('Connected: @{0} writes to {1}.', s.bot, s.chatName ?? '');
  $('telegramResult').textContent = s.error ? t(s.error) : '';
  $('telegramNote').hidden = !s.bot || s.service; // it says that the app has to be running
  telegramService = s.service;
  clearTimeout(telegramWait);
  // While Settings is open, looks for your message every 3 seconds.
  if (s.code) telegramWait = setTimeout(() => { if ($('settingsDialog').open) telegramDo('POST', '/check').catch(() => {}); }, 3000);
}

// Each action shows the new state, or says why it failed.
async function telegramDo(method, path, body, done = '') {
  try {
    showTelegram(await telegram(method, path, body));
    if (done) $('telegramResult').textContent = done;
  } catch (e) { $('telegramResult').textContent = e.message; }
}

const showTelegramSettings = () => telegramDo('GET', '');
const saveTelegramTime = () => {
  if ($('telegramTime').value) telegramDo('PUT', '', { time: $('telegramTime').value, timeZone, on: $('telegramOn').checked }, t('Saved.'));
};
$('telegramTime').onchange = $('telegramOn').onchange = saveTelegramTime;
const connectTelegram = async (button, path, body) => {
  button.disabled = true;
  // The time zone first: the time means nothing without it.
  await telegramDo('PUT', '', { time: $('telegramTime').value || '21:00', timeZone, on: true });
  await telegramDo('POST', path, body);
  button.disabled = false;
};
$('telegramService').onclick = () => connectTelegram($('telegramService'), '/service');
$('telegramConnect').onclick = () => connectTelegram($('telegramConnect'), '/connect', { token: $('telegramToken').value });
$('telegramSend').onclick = () => telegramDo('POST', '/send', undefined, t('Sent. Look at Telegram.'));
$('telegramRestart').onclick = () => telegramDo('DELETE', '');
$('telegramDisconnect').onclick = async () => {
  if (await askConfirm(t('Disconnect Telegram?'), telegramService ? t('The daily summary stops coming, and your data is deleted from the server.')
    : t('The daily summary stops coming, and the token is removed from this computer. The bot itself stays in Telegram; BotFather can delete it.'), t('Disconnect')))
    telegramDo('DELETE', '');
};
