// The chat window at the bottom right: ask your AI tutor about the problem or question that's open.
// The server runs your agent's own command-line tool (Claude Code, Codex or Gemini) with your work in the
// message, and returns its answer. Each problem or question keeps its own conversation in this browser.
// Uses $ and element() from app.js, openItem(), openAgentDialog() and updateAgentHint() from agent.js, save() from app.js and saveAnswer() from written.js.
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

// "Connect another AI app": for people who'd rather use their AI app's own window, over MCP.
function otherAppLink(text) {
  const p = element('p', 'chat-other', text + ' ');
  const b = element('button', 'chat-link', 'Connect another AI app');
  b.type = 'button';
  // The dialog first, so closing the chat doesn't bring back the "Start here" box behind it.
  b.onclick = async () => { await openAgentDialog(); openChat(false); };
  p.append(b);
  return p;
}

// Ready-made messages for an empty conversation.
const examples = {
  coding: ['Check my solution', 'Give me a hint', 'Why does my code fail a test?', 'Is my trace table right?'],
  written: ['Review my answer', 'What key points am I missing?', 'Ask me a follow-up question']
};

function chatWelcome(item) {
  const box = element('div', 'chat-empty');
  box.append(element('p', '', item.kind === 'coding'
    ? 'Ask for a hint, ask why a test fails, or have your solution checked. Your tutor sees your code, results, trace table and answers.'
    : 'Have your answer reviewed or ask about the question. Your tutor sees the question, its key points and your answer.'));
  for (const text of examples[item.kind === 'coding' ? 'coding' : 'written']) {
    const b = element('button', 'chat-example', text);
    b.type = 'button';
    b.onclick = () => { $('chatInput').value = text; sendChat(); };
    box.append(b);
  }
  box.append(otherAppLink('Prefer your own AI app?'));
  return box;
}

function chatSetup() {
  const box = element('div', 'chat-empty chat-setup');
  if (!chat.local) {
    box.append(element('strong', '', 'The chat needs the downloaded version'),
      element('p', '', "InterviewPractice is running in Docker, which can't run the AI tools on your computer. Use the downloaded InterviewPractice for the chat, or connect your AI app instead."),
      otherAppLink(''));
    return box;
  }
  const steps = element('ol', '');
  steps.append(element('li', '', 'Install Claude Code (claude.com/claude-code), Codex CLI or Gemini CLI.'),
    element('li', '', 'Open a terminal, run it once (for example: claude) and sign in.'),
    element('li', '', 'Close this chat and open it again.'));
  box.append(element('strong', '', 'The chat needs an AI tool on this computer'),
    element('p', '', 'It uses your own account, with no API key. Set it up once:'), steps,
    otherAppLink('Use Claude Desktop, Copilot, Cursor or another AI app instead?'));
  return box;
}

function showChat() {
  const item = openItem();
  chat.key = item ? chatKey(item) : '';
  $('chatAbout').textContent = item ? 'About: ' + chatSubject() : '';
  const log = $('chatLog');
  const available = chat.local && chat.agents.some(a => a.available);
  if (!available) {
    log.replaceChildren(chatSetup());
  } else if (!item) {
    log.replaceChildren(element('p', 'chat-empty', 'Open a problem or question first.'));
  } else {
    const history = chatHistory(item);
    log.replaceChildren(...(history.length ? history.map(m => bubble(m.from, m.text)) : [chatWelcome(item)]));
  }
  if (chat.busy) log.append(bubble('ai', `${agentName()} is thinking. This can take a little while…`, 'waiting'));
  log.scrollTop = log.scrollHeight;
  const ready = available && item && !chat.busy;
  $('chatInput').disabled = $('chatSend').disabled = !ready;
  document.querySelectorAll('.chat-example').forEach(b => b.disabled = !ready);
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
  $('tutorButton').setAttribute('aria-expanded', String(open));
  $('tutorButton').classList.toggle('active', open);
  if (open) $('agentHint').hidden = true;
  document.body.classList.toggle('chat-open', open);
  if (!open) { $('chatButton').focus(); return updateAgentHint(); }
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
    updateAgentHint();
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
