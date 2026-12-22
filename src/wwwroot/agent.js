// The AI tutor: the hint pointing at the chat, connecting another AI app over MCP, and the feedback an agent
// leaves, shown next to your work. openChat() is in chat.js.
// Uses $, element(), problem and showPanel() from app.js, written from written.js and markdown() from markdown.js.
const feedbackShown = { key: '', at: '' };

// What's open now: a coding problem, or a written question.
function openItem() {
  if (['quiz', 'summary'].some(c => document.body.classList.contains(c))) return null; // the hidden problem isn't what you're looking at
  if (document.body.classList.contains('written'))
    return written.current ? { kind: written.track, id: written.current.id, box: 'writtenFeedback' } : null;
  return problem ? { kind: 'coding', id: problem.id, box: 'codingFeedback' } : null;
}

// Checks for feedback every few seconds, so an agent's review appears without reloading.
async function refreshFeedback() {
  const item = openItem();
  ['codingFeedback', 'writtenFeedback'].filter(id => id !== item?.box).forEach(id => $(id).hidden = true);
  if (!item) return;
  const key = `${item.kind}-${item.id}`;
  let feedback = null;
  try {
    const response = await fetch(`/api/feedback/${item.kind}/${item.id}`);
    if (response.status === 200) feedback = await response.json();
  } catch {
    return; // the app is restarting; try again next time
  }
  const box = $(item.box);
  if (!feedback) {
    box.hidden = true;
    Object.assign(feedbackShown, { key, at: '' });
    return;
  }
  if (feedbackShown.key === key && feedbackShown.at === feedback.at && !box.hidden) return;
  const arrivedNow = feedbackShown.key === key && feedbackShown.at !== feedback.at;
  Object.assign(feedbackShown, { key, at: feedback.at });
  const head = element('div', 'feedback-head', `${feedback.agent ? t('AI tutor feedback from {0}', feedback.agent) : t('AI tutor feedback')} · ${new Date(feedback.at).toLocaleString(LANG === 'he' ? 'he-IL' : undefined)}`);
  if (arrivedNow) head.append(element('span', 'feedback-new', t('New')));
  box.replaceChildren(head, markdown(feedback.text, 'feedback-text'));
  box.hidden = false;
  if (arrivedNow) {
    if (item.kind === 'coding') { showPanel(true); showDetails(); }
    box.scrollIntoView({ block: 'nearest' });
  }
}

// Connecting an agent, as an installer would: pick your agent, then "Set it up" writes its MCP settings
// (or runs its setup command). Agents the app can't set up show the steps instead. The choice is remembered.
let agents = [];

async function openAgentDialog() {
  try {
    agents = (await fetch('/api/agents').then(r => r.json())).agents;
  } catch {
    agents = [];
  }
  $('agentChoices').replaceChildren(...agents.map(a => {
    const b = element('button', 'agent-choice', a.name + (a.configured ? ' ✓' : ''));
    b.setAttribute('role', 'radio');
    b.dataset.id = a.id;
    b.title = a.configured ? t('Already connected') : '';
    b.onclick = () => chooseAgent(a.id);
    return b;
  }));
  const saved = localStorage.getItem('agent');
  if (agents.some(a => a.id === saved)) chooseAgent(saved);
  else $('agentDetail').hidden = true;
  $('agentDialog').showModal();
}

function chooseAgent(id) {
  const agent = agents.find(a => a.id === id);
  localStorage.setItem('agent', id);
  document.querySelectorAll('.agent-choice').forEach(b => b.setAttribute('aria-checked', String(b.dataset.id === id)));
  $('agentDetail').hidden = false;
  $('agentNote').textContent = agent.configured ? t('Already connected. Set it up again if the address changed.') : agent.note ? t(agent.note) : '';
  $('agentNote').hidden = !$('agentNote').textContent;
  $('agentAuto').hidden = !agent.canSetUp;
  $('agentDoes').textContent = t(agent.does);
  $('agentResult').textContent = '';
  $('agentSteps').textContent = agent.steps;
  // Without automatic setup, the steps are the way to do it, so they start open.
  $('agentManual').open = !agent.canSetUp;
}

async function setUpAgent() {
  const id = localStorage.getItem('agent');
  $('agentSetUp').disabled = true;
  $('agentResult').textContent = t('Setting it up…');
  try {
    const result = await fetch(`/api/agents/${id}/setup`, { method: 'POST' }).then(r => r.json());
    $('agentResult').textContent = (result.ok ? '✓ ' : '') + t(result.message);
    $('agentResult').className = result.ok ? 'good' : 'bad';
    if (!result.ok) $('agentManual').open = true;
    if (result.ok) {
      const agent = agents.find(a => a.id === id);
      agent.configured = true;
      document.querySelector(`.agent-choice[data-id="${id}"]`).textContent = agent.name + ' ✓';
    }
  } catch {
    $('agentResult').textContent = t('The app is not responding. Check that it is running.');
    $('agentResult').className = 'bad';
  } finally {
    $('agentSetUp').disabled = false;
  }
}

// Points new users at the chat: a dot on "Ask your tutor" until an AI has answered in the chat or used the tutor
// tools, and a box saying what it's for until then too, unless they chose "Not now".
async function updateAgentHint() {
  let connected;
  try {
    connected = (await fetch('/api/agent-status').then(r => r.json())).connected;
  } catch {
    return; // the app is restarting, or an older version: no hint
  }
  const show = !connected && localStorage.getItem('agentHint') !== 'dismissed' && !$('agentDialog').open && $('chatPanel').hidden;
  $('tutorButton').classList.toggle('nudge', !connected);
  $('agentHint').hidden = !show;
  if (show) $('tutorButton').setAttribute('aria-describedby', 'agentHint');
  else $('tutorButton').removeAttribute('aria-describedby');
}

$('tutorButton').onclick = () => { $('agentHint').hidden = true; openChat($('chatPanel').hidden); };
$('agentHintOpen').onclick = () => { $('agentHint').hidden = true; openChat(true); };
$('agentHintLater').onclick = () => {
  localStorage.setItem('agentHint', 'dismissed');
  updateAgentHint();
};$('agentDialog').addEventListener('close', updateAgentHint);
window.addEventListener('focus', updateAgentHint);
updateAgentHint();
$('agentSetUp').onclick = setUpAgent;
document.querySelectorAll('[data-copy]').forEach(b => b.onclick = async () => {
  try {
    await navigator.clipboard.writeText($(b.dataset.copy).textContent);
    b.textContent = t('Copied');
  } catch {
    b.textContent = t('Select and copy');
  }
  setTimeout(() => b.textContent = t('Copy'), 2000);
});
setInterval(() => { if (!document.hidden) refreshFeedback(); }, 3000);
