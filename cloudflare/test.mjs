// Checks the Worker on this computer, with a stand-in for Telegram: node test.mjs. Nothing goes online.
import { createServer } from 'node:http';
import { readFileSync } from 'node:fs';
import { Miniflare, convertV4MiniflareOptions } from 'miniflare';

const token = '123:test';
let calls = [], refuse = null, webhook = null, webhooks = 0;
const server = createServer(async (request, response) => {
  let body = '';
  for await (const chunk of request) body += chunk;
  body = JSON.parse(body);
  const method = request.url.split('/').pop(), known = request.url.startsWith(`/bot${token}/`);
  const failed = !known ? [401, 'Unauthorized'] : method === 'sendMessage' ? refuse?.(body) : null;
  if (method === 'sendMessage' && !failed) calls.push(body);
  if (method === 'setWebhook' && !failed) { webhook = body; webhooks++; }
  response.setHeader('Content-Type', 'application/json');
  response.end(JSON.stringify(failed ? { ok: false, error_code: failed[0], description: failed[1] } : { ok: true, result: method === 'getMe' ? { username: 'test_bot' } : {} }));
});
await new Promise(done => server.listen(0, '127.0.0.1', done));

const bindings = { TELEGRAM_TOKEN: token, TELEGRAM_API: `http://127.0.0.1:${server.address().port}` };
const options = (more, limits) => convertV4MiniflareOptions({ modules: true, script: readFileSync('src/index.js', 'utf8'), compatibilityDate: '2026-12-01', d1Databases: ['DB'], bindings: { ...bindings, ...more }, ...limits });
let mf = new Miniflare(options());
for (const file of ['0001_messages.sql', '0002_users.sql'])
  for (const sql of readFileSync('migrations/' + file, 'utf8').replace(/--.*$/gm, '').split(';').map(s => s.trim()).filter(Boolean))
    await (await mf.getD1Database('DB')).prepare(sql).run();

let failures = 0;
const check = (name, ok) => { console.log(`${ok ? 'OK  ' : 'FAIL'} ${name}`); if (!ok) failures++; };
const call = async (key, method, path, body) => {
  const r = await mf.dispatchFetch('http://worker' + path, { method, headers: key ? { Authorization: `Bearer ${key}` } : {}, body: body && JSON.stringify(body) });
  return { status: r.status, ...await r.json() };
};
const update = (body, secret = webhook.secret_token) => mf.dispatchFetch('http://worker/telegram', { method: 'POST', headers: { 'X-Telegram-Bot-Api-Secret-Token': secret }, body: JSON.stringify(body) });
const write = (chat, text, type = 'private') => update({ message: { chat: { id: chat, type }, text } });
const sql = async (text, ...values) => (await (await mf.getD1Database('DB')).prepare(text).bind(...values).all()).results;
const tick = async () => (await mf.getWorker()).scheduled({ cron: '* * * * *' });
const join = async chat => { const c = await call(null, 'POST', '/connect'); await write(chat, `/start ${c.code}`); return c.key; };
const texts = chat => calls.filter(c => c.chat_id === chat).map(c => c.text).join();
const now = Date.now(), hour = 3_600_000;
const day = (day, sendAt, ...parts) => ({ day, sendAt, parts });

// Connecting
const first = await call(null, 'POST', '/connect');
check('connecting gives a key, a code and the bot, and tells Telegram where to call', /^[0-9a-f]{64}$/.test(first.key) && /^[a-z0-9]{10}$/.test(first.code) && first.bot === 'test_bot'
  && webhook.url === 'http://worker/telegram' && !webhook.secret_token.includes(token));
check('before Start nothing can be sent', (await call(first.key, 'GET', '/state')).connected === false && (await call(first.key, 'POST', '/send', { parts: ['x'] })).status === 409 && calls.length === 0);
const forged = await update({ message: { chat: { id: 666, type: 'private' }, text: `/start ${first.code}` } }, 'guess');
await write(-5, `/start ${first.code}`, 'group');
await write(666, '/start aaaaaaaaaa');
check('a forged call, a group and a wrong code connect nothing', forged.status === 401 && (await call(first.key, 'GET', '/state')).connected === false && calls.length === 1 && calls[0].text.includes("isn't valid"));
await write(1, `/start ${first.code}`);
check('Start with the code connects, and the bot says so', (await call(first.key, 'GET', '/state')).connected === true && texts(1).includes('Connected'));
await write(666, first.code);
check('a code works once', (await sql('SELECT chat FROM users WHERE chat = 666')).length === 0);
const a = first.key, b = await join(2);
check('Telegram is told only once', webhooks === 1);
check('the keys are not in the database', !JSON.stringify(await sql('SELECT * FROM users')).includes(a));
check('a wrong or missing key is refused', (await call('0'.repeat(64), 'GET', '/state')).status === 401 && (await call(null, 'PUT', '/days', { days: [] })).status === 401);

// Each key writes only to its own chat
calls = [];
await call(a, 'POST', '/send', { parts: ['<b>for one</b>'], chat: 2 });
await call(b, 'POST', '/send', { parts: ['for two'] });
check('each app writes only to its own chat, whatever it asks', texts(1) === '<b>for one</b>' && texts(2) === 'for two' && calls[0].parse_mode === 'HTML');
check('what is not a message is refused', (await call(a, 'PUT', '/days', { days: [{ day: 'x' }] })).status === 400 && (await call(a, 'POST', '/send', { parts: [] })).status === 400
  && (await call(a, 'POST', '/send', { parts: ['x'.repeat(200_000)] })).status === 400 && (await call(a, 'PUT', '/days', { days: Array(9).fill(day('2026-01-01', now, 'x')) })).status === 400);

// Sending on time
calls = [];
await call(a, 'PUT', '/days', { days: [day('2026-01-02', now + hour, 'old'), day('2026-01-03', now + 25 * hour, 'tomorrow')] });
await call(b, 'PUT', '/days', { days: [day('2026-01-02', now - 1000, 'two')] });
await tick();
check("only the due one is sent, to its user", texts(2) === 'two' && texts(1) === '');
await call(a, 'PUT', '/days', { days: [day('2026-01-02', now - 1000, 'new')] });
await Promise.all([tick(), tick()]); await tick();
check('a new upload replaces the old one, and a due message is sent once, even by two runs at a time', texts(1) === 'new');
check('a sent message is deleted', (await sql('SELECT * FROM messages')).length === 0);
await call(a, 'PUT', '/days', { days: [day('2026-01-02', now - 1000, 'again')] });
await tick();
check('a day that was sent is not sent again', texts(1) === 'new' && (await call(a, 'GET', '/state')).lastSent === '2026-01-02');
await call(a, 'PUT', '/days', { days: [day('2026-01-04', now - 2000, 'older'), day('2026-01-05', now - 1000, 'newest')] });
await tick(); await tick();
check('after an outage only the newest is sent', texts(1) === 'new,newest' && (await sql('SELECT * FROM messages')).length === 0);

// Failures
calls = [];
refuse = m => m.text === 'second' ? [429, 'Too Many Requests'] : null;
await call(a, 'PUT', '/days', { days: [day('2026-01-06', now - 1000, 'first', 'second')] });
await call(b, 'PUT', '/days', { days: [day('2026-01-06', now - 1000, 'other')] });
await tick(); await tick();
const [waiting] = await sql('SELECT * FROM messages');
check('a failure waits 5 minutes, says why, and holds up nobody else', texts(1) === 'first' && texts(2) === 'other' && waiting.next_at > now + 4 * 60_000 && (await call(a, 'GET', '/state')).error.includes('Too Many'));
refuse = null;
await sql('UPDATE messages SET next_at = 0');
await tick();
check('trying again sends only the missing part', texts(1) === 'first,second' && (await call(a, 'GET', '/state')).error === null);
for (let i = 0; i < 25; i++) await call(b, 'POST', '/send', { parts: ['spam'] });
check('one app can send at most 20 messages a day at once', calls.filter(c => c.text === 'spam').length === 19 && (await call(b, 'POST', '/send', { parts: ['spam'] })).status === 429);

// Leaving
await call(a, 'PUT', '/days', { days: [day('2099-01-01', now + hour, 'x')] });
await call(a, 'PUT', '/days', { days: [] });
check('an empty list stops the messages to come', (await sql('SELECT * FROM messages')).length === 0);
await call(a, 'PUT', '/days', { days: [day('2099-01-01', now + hour, 'x')] });
const again = await join(1);
check('connecting another app replaces the first, with its messages', (await call(a, 'GET', '/state')).status === 401 && (await call(again, 'GET', '/state')).connected && (await sql('SELECT * FROM messages')).length === 0);
await call(again, 'PUT', '/days', { days: [day('2099-01-01', now + hour, 'x')] });
await write(1, '/stop');
check('/stop deletes the user and the messages', (await call(again, 'GET', '/state')).status === 401 && (await sql('SELECT * FROM messages')).length === 0 && (await sql('SELECT * FROM users WHERE chat = 1')).length === 0);
await call(b, 'DELETE', '/me');
check('disconnecting in the app deletes it too', (await sql('SELECT * FROM users WHERE chat = 2')).length === 0);
const c = await join(3), d = await join(4);
await update({ my_chat_member: { chat: { id: 3 }, new_chat_member: { status: 'kicked' } } });
refuse = m => m.chat_id === 4 ? [403, 'Forbidden: bot was blocked by the user'] : null;
await call(d, 'PUT', '/days', { days: [day('2026-01-07', now - 1000, 'x')] });
await tick();
refuse = null;
check('who blocks the bot is forgotten', (await call(c, 'GET', '/state')).status === 401 && (await call(d, 'GET', '/state')).status === 401 && (await sql('SELECT * FROM messages')).length === 0);
const late = await call(null, 'POST', '/connect');
await sql('UPDATE users SET created = 0');
await write(9, `/start ${late.code}`);
check('a code is valid for 15 minutes', (await call(late.key, 'GET', '/state')).status === 401 && (await sql('SELECT * FROM users WHERE chat = 9')).length === 0);

// Many users, and limits
calls = [];
await sql(`WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 40) INSERT INTO users (id, chat, created, seen) SELECT 'u' || i, 1000 + i, ?1, ?1 FROM n`, now);
await sql(`INSERT INTO messages (user, day, send_at, next_at, parts) SELECT id, '2026-01-08', ?1, ?1, '["hi"]' FROM users WHERE chat > 1000`, now - 1000);
await tick(); const after1 = calls.length; await tick(); await tick();
check('40 people at the same time each get theirs once, within 3 minutes', after1 === 15 && calls.length === 40 && new Set(calls.map(c => c.chat_id)).size === 40);
await sql(`WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 300) INSERT INTO users (id, code, created, seen) SELECT 'w' || i, 'w' || i, ?1, ?1 FROM n`, now);
check('too many unfinished connections are refused', (await call(null, 'POST', '/connect')).status === 429);
await sql('DELETE FROM users');
await mf.setOptions(options({}, { ratelimits: { CONNECTS: { namespace_id: '1001', simple: { limit: 3, period: 60 } } } }));
const codes = [];
for (let i = 0; i < 5; i++) codes.push((await call(null, 'POST', '/connect')).status);
check('one address can connect only a few times a minute', codes[0] === 200 && codes[4] === 429);

await mf.setOptions(options({ TELEGRAM_TOKEN: '999:other' }));
const wrong = await call(null, 'POST', '/connect');
check('a wrong token is said, without showing it', wrong.status === 502 && wrong.error.includes('token') && !wrong.error.includes('999'));
await mf.setOptions(options({ TELEGRAM_TOKEN: '' }));
check('without its token it does nothing', (await call(null, 'POST', '/connect')).status === 503);

await mf.dispose();
server.close();
console.log(failures ? `${failures} failed.` : 'All checks passed.');
process.exit(failures ? 1 : 0);
