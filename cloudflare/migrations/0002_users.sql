-- One service for many people: each app that connected is a user, and has its own messages.
DROP TABLE messages;

CREATE TABLE users (
  id TEXT PRIMARY KEY,                -- the SHA-256 of the app's key; the key itself is only in the app
  code TEXT UNIQUE,                   -- waits for "/start code" in Telegram; NULL once it came
  chat INTEGER UNIQUE,                -- the Telegram chat to write to
  created INTEGER NOT NULL,           -- milliseconds since 1970 (UTC), like the other times
  seen INTEGER NOT NULL,              -- when the app last asked for something, to a day
  last_sent TEXT,                     -- the newest day that was sent: 2026-12-24
  error TEXT,                         -- why the last sending failed
  sends_day INTEGER NOT NULL DEFAULT 0, -- for the limit on "Send today's summary now"
  sends INTEGER NOT NULL DEFAULT 0
);

-- The messages to come. A message is deleted once it's sent.
CREATE TABLE messages (
  user TEXT NOT NULL,
  day TEXT NOT NULL,
  send_at INTEGER NOT NULL,
  next_at INTEGER NOT NULL,           -- when to try: send_at, or later after a failure
  parts TEXT NOT NULL,                -- JSON list: a long message is sent in parts
  parts_sent INTEGER NOT NULL DEFAULT 0,
  PRIMARY KEY (user, day)
) WITHOUT ROWID;
CREATE INDEX messages_next ON messages (next_at);

-- Which bot the token belongs to, once Telegram was told where to send its messages.
CREATE TABLE bot (id TEXT PRIMARY KEY, name TEXT NOT NULL);
