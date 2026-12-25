// Sends InterviewPractice's daily summary to Telegram at its time, also when your computer is off. One bot serves everyone:
//  1. The app asks for a key and a code (POST /connect), and opens the bot with that code.
//  2. You press Start. Telegram calls POST /telegram with the code, which links your chat to the app's key.
//  3. The app uploads the messages of the next days (PUT /days). Every minute Cloudflare calls scheduled(), which sends
//     those that are due.
// A key only ever writes to the chat that pressed Start for it. The bot's token is a secret of this Worker.

const Minute = 60_000, Day = 24 * 60 * Minute;
const CodeLife = 15 * Minute, UserLife = 90 * Day;
const MaxBody = 100_000, MaxDays = 8, MaxParts = 5, MaxSendsADay = 20;
const MaxWaiting = 300, MaxUsers = 1000; // so nobody can fill the database
const PerMinute = 15; // the free plan allows 50 database queries and 50 calls to Telegram in one run

export default {
  // POST /connect    a new key and code, and the bot's name
  // GET /state       {connected, bot, lastSent, error}
  // PUT /days        {days: [{day, sendAt, parts}]}: the messages to come; those that aren't listed are removed
  // POST /send       {parts}: sends a message now
  // DELETE /me       deletes the user and the messages
  // POST /telegram   only for Telegram: what people write to the bot
  async fetch(request, env) {
    if (!env.TELEGRAM_TOKEN) return reply(503, { error: "The summary service isn't set up yet." });
    const url = new URL(request.url), action = `${request.method} ${url.pathname}`;
    try {
      if (action === 'POST /telegram') return await fromTelegram(request, env);
      if (action === 'POST /connect') return await connect(request, env, url.origin);
      const user = await findUser(request, env);
      if (!user) return reply(401, { error: "This app isn't connected to Telegram any more. Connect it again." });
      if (action === 'GET /state') return reply(200, { connected: user.chat !== null, bot: (await env.DB.prepare(`SELECT name FROM bot`).first())?.name, lastSent: user.last_sent, error: user.error });
      if (action === 'DELETE /me') {
        await forget(env, user.id);
        return reply(200, { deleted: true });
      }
      if (action !== 'PUT /days' && action !== 'POST /send') return reply(404, { error: 'There is nothing at this address.' });
      if (user.chat === null) return reply(409, { error: "Press Start in the bot's chat first." });
      const input = await readJson(request);
      if (action === 'PUT /days') {
        if (!Array.isArray(input?.days) || input.days.length > MaxDays || !input.days.every(validDay)) return reply(400, { error: 'These are not messages.' });
        await saveDays(env, user, input.days);
        return reply(200, { saved: input.days.length });
      }
      if (!validParts(input?.parts)) return reply(400, { error: 'This is not a message.' });
      const today = Math.floor(Date.now() / Day);
      const { sends } = await env.DB.prepare(`UPDATE users SET sends = CASE WHEN sends_day = ?1 THEN sends + 1 ELSE 1 END, sends_day = ?1 WHERE id = ?2 RETURNING sends`).bind(today, user.id).first();
      if (sends > MaxSendsADay) return reply(429, { error: "That's enough messages for today. Try again tomorrow." });
      try { for (const part of input.parts) await sendMessage(env, user.chat, part); }
      catch (e) {
        if (e.blocked) await forget(env, user.id);
        throw e;
      }
      return reply(200, { sent: true });
    } catch (e) {
      if (e instanceof TelegramError) return reply(502, { error: e.message });
      console.error(e);
      return reply(500, { error: 'Something went wrong in the summary service.' });
    }
  },

  async scheduled(event, env) {
    if (!env.TELEGRAM_TOKEN) return;
    const now = Date.now();
    await sendDue(env, now);
    if (new Date(now).getUTCMinutes() === 0) await cleanUp(env, now);
  }
};

const reply = (status, body) => Response.json(body, { status, headers: { 'Cache-Control': 'no-store' } });
const validParts = parts => Array.isArray(parts) && parts.length > 0 && parts.length <= MaxParts && parts.every(p => typeof p === 'string' && p.trim() && p.length <= 4096);
const validDay = d => /^\d{4}-\d\d-\d\d$/.test(d?.day) && Number.isSafeInteger(d.sendAt) && validParts(d.parts);
const hex = bytes => [...new Uint8Array(bytes)].map(b => b.toString(16).padStart(2, '0')).join('');
const hash = async text => hex(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text)));

// null when it's too long or isn't JSON.
async function readJson(request) {
  const decoder = new TextDecoder();
  let text = '', size = 0;
  for await (const chunk of request.body ?? []) // read to the end, but what's too long isn't kept
    if ((size += chunk.length) <= MaxBody) text += decoder.decode(chunk, { stream: true });
  try { return size > MaxBody ? null : JSON.parse(text + decoder.decode()); } catch { return null; }
}

// ---- Connecting

async function connect(request, env, origin) {
  const tooMany = () => reply(429, { error: 'Too many people are connecting right now. Try again in a few minutes.' });
  if (env.CONNECTS && !(await env.CONNECTS.limit({ key: request.headers.get('CF-Connecting-IP') ?? '' })).success) return tooMany();
  const now = Date.now();
  const [, count] = await env.DB.batch([
    env.DB.prepare(`DELETE FROM users WHERE code IS NOT NULL AND created < ?`).bind(now - CodeLife),
    env.DB.prepare(`SELECT COUNT(code) AS waiting, COUNT(*) AS users FROM users`)
  ]);
  if (count.results[0].waiting >= MaxWaiting || count.results[0].users >= MaxUsers) return tooMany();
  const bot = await listen(env, origin);
  const key = hex(crypto.getRandomValues(new Uint8Array(32)));
  // Short enough to type on a phone; without letters that look like digits. 32 letters, so every byte is as likely.
  const code = [...crypto.getRandomValues(new Uint8Array(10))].map(b => 'abcdefghjkmnpqrstuvwxyz023456789'[b % 32]).join('');
  await env.DB.prepare(`INSERT INTO users (id, code, created, seen) VALUES (?, ?, ?, ?)`).bind(await hash(key), code, now, now).run();
  return reply(200, { key, code, bot });
}

// Tells Telegram, once for each token and address, to send what people write to the bot here. Returns the bot's name.
async function listen(env, origin) {
  const id = await hash(`${env.TELEGRAM_TOKEN} ${origin}`);
  const known = await env.DB.prepare(`SELECT name FROM bot WHERE id = ?`).bind(id).first();
  if (known) return known.name;
  const { username } = await telegram(env, 'getMe', {});
  await telegram(env, 'setWebhook', { url: `${origin}/telegram`, secret_token: await webhookSecret(env), allowed_updates: ['message', 'my_chat_member'], max_connections: 5 });
  await env.DB.batch([env.DB.prepare(`DELETE FROM bot`), env.DB.prepare(`INSERT INTO bot (id, name) VALUES (?, ?)`).bind(id, username)]);
  return username;
}

// Telegram sends this with each call, so nobody else can pretend to be Telegram.
const webhookSecret = env => hash(`webhook ${env.TELEGRAM_TOKEN}`);

async function fromTelegram(request, env) {
  const encode = text => new TextEncoder().encode(text);
  const given = encode(await hash(request.headers.get('X-Telegram-Bot-Api-Secret-Token') ?? '')), expected = encode(await hash(await webhookSecret(env)));
  if (!crypto.subtle.timingSafeEqual(given, expected)) return reply(401, { error: 'Only Telegram may call this.' });
  const update = await readJson(request);
  // Someone who blocks the bot is forgotten.
  const member = update?.my_chat_member;
  if (member?.new_chat_member?.status === 'kicked') await forgetChat(env, member.chat.id);
  const message = update?.message;
  if (message?.chat?.type === 'private' && typeof message.text === 'string') { // not a group, where others would read it
    try { await answer(env, message.chat.id, message.text.trim().toLowerCase()); }
    catch (e) { if (!(e instanceof TelegramError)) throw e; } // the answer didn't arrive; Telegram shouldn't repeat the message
  }
  return reply(200, {});
}

async function answer(env, chat, text) {
  if (text === '/stop') {
    await forgetChat(env, chat);
    return sendMessage(env, chat, 'Stopped. Your chat and the messages to come were deleted from the summary service.');
  }
  const code = /^(?:\/start )?([a-z0-9]{10})$/.exec(text)?.[1];
  const user = code && await env.DB.prepare(`SELECT id FROM users WHERE code = ? AND created >= ?`).bind(code, Date.now() - CodeLife).first();
  if (user) {
    await forgetChat(env, chat); // one app for each chat: the newest
    await env.DB.prepare(`UPDATE users SET chat = ?, code = NULL WHERE id = ?`).bind(chat, user.id).run();
    return sendMessage(env, chat, "Connected to InterviewPractice. Your daily summary will come here.\n\nIf you didn't ask for this in the app, send /stop.");
  }
  if (code || text === '/start' || text === '/help')
    return sendMessage(env, chat, `${code ? "This code isn't valid any more. " : ''}To get your daily summary here, open InterviewPractice on your computer, go to Settings and choose Connect Telegram. /stop ends it and deletes your data.`);
}

async function findUser(request, env) {
  const key = /^Bearer ([0-9a-f]{64})$/.exec(request.headers.get('Authorization') ?? '')?.[1];
  const user = key && await env.DB.prepare(`SELECT * FROM users WHERE id = ?`).bind(await hash(key)).first();
  if (!user || (user.code && user.created < Date.now() - CodeLife)) return null;
  if (user.seen < Date.now() - Day) await env.DB.prepare(`UPDATE users SET seen = ? WHERE id = ?`).bind(Date.now(), user.id).run();
  return user;
}

const forget = (env, id) => env.DB.batch([
  env.DB.prepare(`DELETE FROM messages WHERE user = ?`).bind(id),
  env.DB.prepare(`DELETE FROM users WHERE id = ?`).bind(id)
]);
const forgetChat = (env, chat) => env.DB.batch([
  env.DB.prepare(`DELETE FROM messages WHERE user IN (SELECT id FROM users WHERE chat = ?)`).bind(chat),
  env.DB.prepare(`DELETE FROM users WHERE chat = ?`).bind(chat)
]);

// Codes nobody used, and apps that didn't call for 90 days.
const cleanUp = (env, now) => env.DB.batch([
  env.DB.prepare(`DELETE FROM users WHERE (code IS NOT NULL AND created < ?) OR seen < ?`).bind(now - CodeLife, now - UserLife),
  env.DB.prepare(`DELETE FROM messages WHERE user NOT IN (SELECT id FROM users)`)
]);

// ---- The messages

async function saveDays(env, user, days) {
  days = days.filter(d => !user.last_sent || d.day > user.last_sent); // a day is sent once
  await env.DB.batch([
    env.DB.prepare(`DELETE FROM messages WHERE user = ? AND day NOT IN (SELECT value FROM json_each(?))`).bind(user.id, JSON.stringify(days.map(d => d.day))),
    // Only what changed is written, as the free plan counts written rows. A new text doesn't hurry a message that waits
    // after a failure or is being sent; a new time does.
    ...days.map(d => env.DB.prepare(`INSERT INTO messages (user, day, send_at, next_at, parts) VALUES (?1, ?2, ?3, ?3, ?4)
      ON CONFLICT (user, day) DO UPDATE SET parts = excluded.parts, send_at = excluded.send_at,
        next_at = CASE WHEN send_at = excluded.send_at THEN next_at ELSE excluded.send_at END
      WHERE parts_sent = 0 AND (parts <> excluded.parts OR send_at <> excluded.send_at)`).bind(user.id, d.day, d.sendAt, JSON.stringify(d.parts)))
  ]);
}

async function sendDue(env, now) {
  // Taking them moves their time 5 minutes on. So a run that starts while this one still sends doesn't send them too,
  // and what fails is tried again then.
  const { results } = await env.DB.prepare(`UPDATE messages SET next_at = ?1 WHERE (user, day) IN (SELECT user, day FROM messages WHERE next_at <= ?2 ORDER BY next_at LIMIT ?3)
    RETURNING user, day, parts, parts_sent, (SELECT chat FROM users WHERE id = user) AS chat`).bind(now + 5 * Minute, now, PerMinute).all();
  const newest = new Map(); // after a long outage only the newest one of each user is sent
  for (const m of results) if (!(newest.get(m.user)?.day > m.day)) newest.set(m.user, m);
  let sent = 0, failed = 0, calls = 0;
  for (const m of newest.values()) {
    const parts = JSON.parse(m.parts);
    if (m.chat === null || (calls += parts.length) > 45) continue;
    try {
      // Counted after each part, so trying again doesn't repeat the parts that arrived.
      for (let i = m.parts_sent; i < parts.length; i++) {
        await sendMessage(env, m.chat, parts[i]);
        if (i + 1 < parts.length) await env.DB.prepare(`UPDATE messages SET parts_sent = ? WHERE user = ? AND day = ?`).bind(i + 1, m.user, m.day).run();
      }
      await env.DB.batch([
        env.DB.prepare(`DELETE FROM messages WHERE user = ? AND day <= ?`).bind(m.user, m.day),
        env.DB.prepare(`UPDATE users SET last_sent = ?, error = NULL WHERE id = ?`).bind(m.day, m.user)
      ]);
      sent++;
    } catch (e) {
      if (!(e instanceof TelegramError)) throw e;
      failed++;
      if (e.blocked) await forget(env, m.user);
      else await env.DB.prepare(`UPDATE users SET error = ? WHERE id = ?`).bind(e.message, m.user).run();
    }
  }
  if (sent || failed) console.log(`Sent ${sent} summaries, ${failed} failed`); // never whose
}

// ---- Telegram

class TelegramError extends Error { blocked = false; }

const sendMessage = (env, chat, text) =>
  telegram(env, 'sendMessage', { chat_id: chat, text, parse_mode: 'HTML', link_preview_options: { is_disabled: true } });

// The address has the token in it, so it's never logged and never part of an error.
async function telegram(env, method, parameters) {
  let answer;
  try {
    const response = await fetch(`${env.TELEGRAM_API ?? 'https://api.telegram.org'}/bot${env.TELEGRAM_TOKEN}/${method}`,
      { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(parameters), signal: AbortSignal.timeout(10_000) });
    answer = await response.json();
  } catch {
    throw new TelegramError("The summary service couldn't reach Telegram.");
  }
  if (answer?.ok) return answer.result;
  const code = answer?.error_code;
  if (code === 401 || code === 404) console.error("Telegram doesn't know the token. Set TELEGRAM_TOKEN again.");
  const error = new TelegramError(code === 401 || code === 404 ? "The summary service isn't set up right. Its bot token is wrong."
    : code === 403 ? 'The bot was blocked in Telegram, so it was disconnected. Connect it again.'
    : `Telegram refused: ${answer?.description ?? 'no reason given'}`);
  error.blocked = code === 403;
  throw error;
}
