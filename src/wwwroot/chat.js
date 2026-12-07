// The chat window at the bottom right: ask your AI tutor about the problem or question that's open.
// The server runs your agent's own command-line tool (Claude Code, Codex or Gemini) with your work in the
// message, and streams its answer back. Each problem or question keeps its own conversation in this browser.
// Uses $ and element() from app.js, openItem(), openAgentDialog() and updateAgentHint() from agent.js, markdown() from markdown.js, save() from app.js and saveAnswer() from written.js.
const chat = { agents: [], local: true, busy: false, key: '', live: {}, stop: null };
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

// The tutor's messages are Markdown; yours and errors are shown as written.
function bubble(from, text, extra = '') {
  if (from !== 'ai' || extra) return element('div', `chat-msg ${from} ${extra}`.trim(), text);
  const b = element('div', 'chat-msg ai');
  b.append(markdown(text));
  return b;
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
  // The reply as it arrives, and what the agent is doing meanwhile.
  if (chat.busy && chat.live.key === chat.key) {
    if (chat.live.text) log.append(bubble('ai', chat.live.text));
    log.append(bubble('ai', `${chat.live.activity || agentName() + ' is thinking'}…`, 'waiting'));
  }
  log.scrollTop = log.scrollHeight;
  const ready = available && item && !chat.busy;
  $('chatInput').disabled = !ready;
  document.querySelectorAll('.chat-example').forEach(b => b.disabled = !ready);
  // While it answers, Send becomes Stop.
  $('chatSend').textContent = chat.busy ? 'Stop' : 'Send';
  $('chatSend').classList.toggle('primary', !chat.busy);
  $('chatSend').disabled = !chat.busy && !ready;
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

// Pinned: the chat runs across the bottom of the page at full width, and the page above it gets shorter.
// The bar on its top edge changes its height. Both are remembered.
function pinChat(pinned) {
  document.body.classList.toggle('chat-pinned', pinned);
  $('chatPin').setAttribute('aria-pressed', String(pinned));
  $('chatPin').textContent = pinned ? 'Unpin' : 'Pin to bottom';
  $('chatPin').title = pinned ? 'Show the chat as a small window again' : 'Pin the chat across the bottom of the page, full width';
  localStorage.setItem('chatPinned', pinned ? '1' : '');
}

function chatHeight(px) {
  const height = Math.round(Math.min(Math.max(px, 160), innerHeight - 160));
  $('chatPanel').style.setProperty('--chat-height', height + 'px');
  return height;
}

function resizeChat(e) {
  if (!document.body.classList.contains('chat-pinned')) return;
  e.preventDefault();
  const bar = $('chatResize');
  bar.setPointerCapture(e.pointerId);
  let height = 0;
  const move = m => { height = chatHeight(innerHeight - m.clientY); };
  const done = () => {
    bar.removeEventListener('pointermove', move);
    if (height) localStorage.setItem('chatHeight', String(height));
  };
  bar.addEventListener('pointermove', move);
  bar.addEventListener('pointerup', done, { once: true });
  bar.addEventListener('pointercancel', done, { once: true });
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

// Reads server-sent events: "data: {json}" blocks separated by a blank line.
async function* chatEvents(body) {
  const reader = body.getReader();
  const decoder = new TextDecoder();
  let buffer = '';
  while (true) {
    const { value, done } = await reader.read();
    if (done) break;
    buffer += decoder.decode(value, { stream: true });
    let end;
    while ((end = buffer.indexOf('\n\n')) >= 0) {
      const data = buffer.slice(0, end).split('\n').filter(l => l.startsWith('data:')).map(l => l.slice(5).trimStart()).join('\n');
      buffer = buffer.slice(end + 2);
      if (data) yield JSON.parse(data);
    }
  }
}

async function sendChat() {
  const item = openItem();
  const message = $('chatInput').value.trim();
  if (!item || !message || chat.busy) return;
  const history = chatHistory(item);
  keepChat(item, [...history, { from: 'you', text: message }]);
  $('chatInput').value = '';
  chat.busy = true;
  chat.live = { key: chatKey(item), text: '', activity: '' };
  chat.stop = new AbortController();
  showChat();
  let error = null;
  try {
    // Save first, so the agent sees what's on the screen now.
    if (item.kind === 'coding') await save().catch(() => {});
    else await saveAnswer().catch(() => {});
    const response = await fetch('/api/chat', {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, signal: chat.stop.signal,
      body: JSON.stringify({ agent: $('chatAgent').value, message, history, kind: item.kind, id: item.id })
    });
    if (!response.ok || !response.body) {
      const data = await response.json().catch(() => ({}));
      throw new Error(data.error || `The chat failed (${response.status}).`);
    }
    for await (const e of chatEvents(response.body)) {
      if (e.type === 'text') { chat.live.text += e.text; chat.live.activity = ''; }
      else if (e.type === 'tool') chat.live.activity = e.text;
      else if (e.type === 'error') error = e.text;
      if (!$('chatPanel').hidden && chat.key === chat.live.key) showChat();
    }
  } catch (e) {
    if (e.name !== 'AbortError') error = e.message;
  }
  const stopped = chat.stop.signal.aborted;
  const text = chat.live.text.trim();
  chat.busy = false;
  // The reply is kept, also a part of one. Errors aren't: they'd be sent to the agent as part of the conversation next time.
  if (text) keepChat(item, [...chatHistory(item), { from: 'ai', text: stopped ? text + ' (stopped)' : text }]);
  if (!$('chatPanel').hidden) showChat();
  if (error && chat.key === chatKey(item)) { $('chatLog').append(bubble('error', error)); $('chatLog').scrollTop = $('chatLog').scrollHeight; }
  if (!error && !stopped) updateAgentHint();
  if (!$('chatPanel').hidden) $('chatInput').focus();
}
addEventListener('DOMContentLoaded', () => {
  $('chatButton').onclick = () => openChat(true);
  $('chatClose').onclick = () => openChat(false);
  pinChat(localStorage.getItem('chatPinned') === '1');
  if (Number(localStorage.getItem('chatHeight'))) chatHeight(Number(localStorage.getItem('chatHeight')));
  $('chatPin').onclick = () => { pinChat(!document.body.classList.contains('chat-pinned')); $('chatInput').focus(); };
  $('chatResize').addEventListener('pointerdown', resizeChat);
  $('chatPanel').addEventListener('keydown', e => { if (e.key === 'Escape') openChat(false); });
  $('chatClear').onclick = () => {
    const item = openItem();
    if (item && !chat.busy) { localStorage.removeItem(chatKey(item)); showChat(); }
  };
  $('chatAgent').onchange = () => localStorage.setItem('chatAgent', $('chatAgent').value);
  $('chatForm').onsubmit = e => { e.preventDefault(); if (chat.busy) chat.stop?.abort(); else sendChat(); };
  $('chatInput').addEventListener('keydown', e => {
    if (e.key === 'Enter' && !e.shiftKey && !e.isComposing) { e.preventDefault(); sendChat(); }
  });
  // Another problem or question was opened: show its conversation.
  setInterval(() => {
    const item = openItem();
    if (!$('chatPanel').hidden && (item ? chatKey(item) : '') !== chat.key) showChat();
  }, 700);
});
