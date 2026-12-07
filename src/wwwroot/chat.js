// The chat window at the bottom right: ask your AI tutor about the problem or question that's open.
// The server runs your agent's own command-line tool (Claude Code, Codex or Gemini) with your work in the
// message, and returns its answer. Each problem or question keeps its own conversation in this browser.
// Uses $ and element() from app.js, openItem() from agent.js, save() from app.js and saveAnswer() from written.js.
const chat = { agents: [], local: true, busy: false, key: '' };
const chatKey = item => `chat:${item.kind}-${item.id}`;
const MaxKept = 40;

function chatHistory(item) {
  try { return JSON.parse(localStorage.getItem(chatKey(item)) || '[]'); } catch { return []; }
}

function keepChat(item, history) {
  localStorage.setItem(chatKey(item), JSON.stringify(history.slice(-MaxKept)));
}

// What the conversation is about: the open problem or question.
function chatSubject() {
  if (document.body.classList.contains('written')) return written.current?.question ?? '';
  return problem ? `${problem.title} (${problem.id})` : '';
}

function bubble(from, text, extra = '') {
  return element('div', `chat-msg ${from} ${extra}`.trim(), text);
}

function showChat() {
  const item = openItem();
  chat.key = item ? chatKey(item) : '';
  $('chatAbout').textContent = item ? 'About: ' + chatSubject() : '';
  const log = $('chatLog');
  if (!chat.local) {
    log.replaceChildren(element('p', 'chat-empty', "The chat needs the downloaded version: in Docker the app can't run the AI agents on your computer. Use your agent's own window, as described under AI tutor."));
  } else if (!chat.agents.some(a => a.available)) {
    log.replaceChildren(element('p', 'chat-empty', "No agent to chat with was found. Install Claude Code, Codex CLI or Gemini CLI, sign in to it once in a terminal, then reopen the chat."));
  } else if (!item) {
    log.replaceChildren(element('p', 'chat-empty', 'Open a problem or question first.'));
  } else {
    const history = chatHistory(item);
    log.replaceChildren(...(history.length ? history.map(m => bubble(m.from, m.text))
      : [element('p', 'chat-empty', 'Ask for a hint, ask why your code fails a test, or say "check my solution". Your agent sees your code, results, trace and answers.')]));
  }
  if (chat.busy) log.append(bubble('ai', `${agentName()} is thinking. This can take a little while…`, 'waiting'));
  log.scrollTop = log.scrollHeight;
  const ready = chat.local && chat.agents.some(a => a.available) && item && !chat.busy;
  $('chatInput').disabled = $('chatSend').disabled = !ready;
}

const agentName = () => chat.agents.find(a => a.id === $('chatAgent').value)?.name ?? 'Your agent';

async function loadChatAgents() {
  try {
    const data = await (await fetch('/api/chat/agents')).json();
    chat.local = data.local;
    chat.agents = data.agents;
  } catch {
    chat.agents = [];
  }
  const usable = chat.agents.filter(a => a.available);
  $('chatAgent').replaceChildren(...usable.map(a => new Option(a.name, a.id)));
  const saved = localStorage.getItem('chatAgent');
  if (usable.some(a => a.id === saved)) $('chatAgent').value = saved;
  $('chatAgent').hidden = usable.length < 2;
}

async function openChat(open) {
  $('chatPanel').hidden = !open;
  $('chatButton').setAttribute('aria-expanded', String(open));
  document.body.classList.toggle('chat-open', open);
  if (!open) return $('chatButton').focus();
  await loadChatAgents();
  showChat();
  $('chatInput').focus();
}

async function sendChat() {
  const item = openItem();
  const message = $('chatInput').value.trim();
  if (!item || !message || chat.busy) return;
  const history = chatHistory(item);
  keepChat(item, [...history, { from: 'you', text: message }]);
  $('chatInput').value = '';
  chat.busy = true;
  showChat();
  try {
    // Save first, so the agent sees what's on the screen now.
    if (item.kind === 'coding') await save().catch(() => {});
    else await saveAnswer().catch(() => {});
    const response = await fetch('/api/chat', {
      method: 'POST', headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ agent: $('chatAgent').value, message, history, kind: item.kind, id: item.id })
    });
    const data = await response.json().catch(() => ({}));
    if (!response.ok) throw new Error(data.error || `The chat failed (${response.status}).`);
    keepChat(item, [...chatHistory(item), { from: 'ai', text: data.reply }]);
    chat.busy = false;
    showChat();
  } catch (e) {
    chat.busy = false;
    showChat();
    // Errors aren't kept: they'd be sent to the agent as part of the conversation next time.
    const sameItem = chatKey(item) === chat.key;
    if (sameItem) { $('chatLog').append(bubble('error', e.message)); $('chatLog').scrollTop = $('chatLog').scrollHeight; }
  }
  if (!$('chatPanel').hidden) $('chatInput').focus();
}

addEventListener('DOMContentLoaded', () => {
  $('chatButton').onclick = () => openChat(true);
  $('chatClose').onclick = () => openChat(false);
  $('chatPanel').addEventListener('keydown', e => { if (e.key === 'Escape') openChat(false); });
  $('chatClear').onclick = () => {
    const item = openItem();
    if (item && !chat.busy) { localStorage.removeItem(chatKey(item)); showChat(); }
  };
  $('chatAgent').onchange = () => localStorage.setItem('chatAgent', $('chatAgent').value);
  $('chatForm').onsubmit = e => { e.preventDefault(); sendChat(); };
  $('chatInput').addEventListener('keydown', e => {
    if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) { e.preventDefault(); sendChat(); }
  });
  // Another problem or question was opened: show its conversation.
  setInterval(() => {
    const item = openItem();
    if (!$('chatPanel').hidden && (item ? chatKey(item) : '') !== chat.key) showChat();
  }, 700);
});
