-- One message for each day. The app replaces it while it isn't sent yet.
CREATE TABLE messages (
  day TEXT PRIMARY KEY,               -- 2026-12-24
  send_at INTEGER NOT NULL,           -- when to send it, in milliseconds since 1970 (UTC)
  chat INTEGER NOT NULL,              -- the Telegram chat to write to
  parts TEXT NOT NULL,                -- JSON list: a long message is sent in parts
  parts_sent INTEGER NOT NULL DEFAULT 0,
  status TEXT NOT NULL DEFAULT 'waiting', -- waiting, sent, or skipped (a newer one was due too)
  retry_at INTEGER NOT NULL DEFAULT 0,
  error TEXT
);
