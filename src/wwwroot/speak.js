// Read aloud: a 🔊 button on the problem, the guides, the written questions and the tutor's replies. It uses the
// browser's own voices (speechSynthesis), so nothing is sent anywhere. Each sentence is read with a Hebrew voice when it
// has Hebrew letters and an English one otherwise, so the English problems are read in English in the Hebrew app too.
// Code blocks are left out. The voices and speed are chosen in Settings (settings.js).
// Uses $ and element() from app.js and t() and LANG from i18n.js.
const speech = window.speechSynthesis ?? null;
let speaking = null; // the button whose text is being read
let speakRun = 0;    // a new reading or Stop makes the old one's queued sentences stop

const hasHebrew = text => /[\u0590-\u05FF]/.test(text);
const voiceLang = v => (v.lang || '').toLowerCase().replace('_', '-');
const isHebrewVoice = v => /^(he|iw)\b/.test(voiceLang(v));
const isEnglishVoice = v => /^en\b/.test(voiceLang(v));

function voicesFor(hebrew) {
  return (speech?.getVoices() ?? []).filter(hebrew ? isHebrewVoice : isEnglishVoice);
}

// The voice chosen in the dialog, or the most natural one there is: Edge's online "Natural" voices, then Google's.
function voiceFor(hebrew) {
  const voices = voicesFor(hebrew);
  const chosen = localStorage.getItem(hebrew ? 'voiceHe' : 'voiceEn');
  const score = v => (/natural/i.test(v.name) ? 4 : 0) + (/online|google/i.test(v.name) ? 2 : 0) + (/^en-us/i.test(voiceLang(v)) ? 1 : 0);
  return voices.find(v => v.name === chosen) ?? [...voices].sort((a, b) => score(b) - score(a))[0] ?? null;
}

const speechRate = () => Number(localStorage.getItem('speechRate')) || 1;

// The text as it reads: blocks become sentences and table cells are read row by row. Code, buttons and fields are left out.
function readableText(root) {
  const skip = 'pre, .guide-code, .arch-picture, .read-aloud, button, textarea, input, select, script, style, [hidden], [aria-hidden="true"], .monaco-editor';
  const blocks = /^(P|LI|H1|H2|H3|H4|TR|DIV|SECTION|UL|OL|TABLE|DETAILS|SUMMARY|BLOCKQUOTE|BR)$/;
  let out = '';
  (function walk(node) {
    for (const child of node.childNodes) {
      if (child.nodeType === Node.TEXT_NODE) { out += child.textContent; continue; }
      if (child.nodeType !== Node.ELEMENT_NODE || child.matches(skip)) continue;
      walk(child);
      if (child.tagName === 'TD' || child.tagName === 'TH') out += ', ';
      else if (blocks.test(child.tagName)) out += '\n';
    }
  })(root);
  return out;
}

// Short pieces, one sentence or line at a time: some browsers stop a long utterance halfway.
function sentences(text) {
  return text.split(/\n+|(?<=[.!?;:])\s+/)
    .map(s => s.replace(/(,\s*)+$/, '').replace(/\s+/g, ' ').trim())
    .filter(s => /[\p{L}\p{N}]/u.test(s))
    .flatMap(s => s.length <= 220 ? [s] : s.match(/.{1,220}(\s|$)/gu).map(p => p.trim()));
}

function stopSpeaking() {
  speakRun++;
  speech?.cancel();
  if (speaking) setSpeaking(speaking, false);
  speaking = null;
}

function setSpeaking(button, on) {
  button.classList.toggle('on', on);
  button.textContent = on ? '⏹' : '🔊';
  button.title = on ? t('Stop reading') : t('Read aloud');
  button.setAttribute('aria-label', button.title);
}

function speak(text, button) {
  stopSpeaking();
  const parts = sentences(text);
  if (!parts.length) return;
  if (!voiceFor(hasHebrew(text))) { openSettings('settingsSpeech', hasHebrew(text)); return; } // tells you how to add one
  const run = speakRun;
  speaking = button;
  if (button) setSpeaking(button, true);
  parts.forEach((part, i) => {
    const u = new SpeechSynthesisUtterance(part);
    const hebrew = hasHebrew(part);
    u.voice = voiceFor(hebrew) ?? voiceFor(!hebrew);
    u.lang = u.voice?.lang ?? (hebrew ? 'he-IL' : 'en-US');
    u.rate = speechRate();
    if (i === parts.length - 1) u.onend = u.onerror = () => { if (run === speakRun) { if (button) setSpeaking(button, false); speaking = null; } };
    speech.speak(u);
  });
}

// A 🔊 button that reads what target() returns (an element, read without its code), or stops when it's reading.
function readButton(target) {
  const b = element('button', 'read-aloud', '');
  b.type = 'button';
  setSpeaking(b, false);
  if (!speech) b.hidden = true;
  b.onclick = e => {
    e.stopPropagation();
    if (speaking === b) stopSpeaking();
    else speak(readableText(target()), b);
  };
  return b;
}

// Where the buttons go. The guide pages and the description are drawn again often, so a watcher adds them each time:
// one on the page title (the whole page) and one on each section (that section).
function addGuideButtons() {
  const main = $('guideMain');
  const title = main.querySelector(':scope > h2');
  if (title && !title.querySelector('.read-aloud')) title.append(readButton(() => main));
  main.querySelectorAll('.guide-section > h3').forEach(h => {
    if (!h.querySelector('.read-aloud')) h.append(readButton(() => h.parentElement));
  });
}

function addDescriptionButton() {
  const box = $('description');
  if (box.querySelector(':scope > .read-aloud')) return;
  const b = readButton(() => box);
  b.classList.add('corner');
  box.prepend(b);
}

if (speech) {
  new MutationObserver(addGuideButtons).observe($('guideMain'), { childList: true });
  new MutationObserver(addDescriptionButton).observe($('description'), { childList: true });
  $('writtenQuestion').after(readButton(() => $('writtenQuestion')));
  speech.getVoices(); // starts loading them; Chrome and Edge fill the list a moment later
  addEventListener('pagehide', () => speech.cancel()); // otherwise some browsers keep reading after a reload
}

// The tutor's replies (chat.js): a button under each one.
function withReadButton(bubbleElement) {
  if (speech) bubbleElement.append(readButton(() => bubbleElement));
  return bubbleElement;
}

// The Read aloud part of Settings (settings.js): a voice for Hebrew and for English, the speed, and how to add a
// voice that's missing.
function fillSpeechSettings(missingHebrew = null) {
  const fill = () => {
    for (const hebrew of [true, false]) {
      const select = $(hebrew ? 'voiceHe' : 'voiceEn');
      const voices = voicesFor(hebrew);
      select.replaceChildren(...voices.map(v => new Option(`${v.name} (${v.lang})`, v.name)));
      select.value = voiceFor(hebrew)?.name ?? '';
      select.disabled = !voices.length;
      $(hebrew ? 'voiceHeMissing' : 'voiceEnMissing').hidden = voices.length > 0;
    }
  };
  fill();
  speech?.addEventListener('voiceschanged', fill, { once: true });
  $('speechRate').value = speechRate();
  $('speechRateValue').textContent = `${speechRate().toFixed(1)}×`;
  $('speechMissing').hidden = missingHebrew === null;
  $('speechMissing').textContent = missingHebrew === null ? ''
    : missingHebrew ? t('There is no Hebrew voice in this browser yet.') : t('There is no English voice in this browser yet.');
  $('speechNone').hidden = Boolean(speech);
}

{
  const sample = hebrew => hebrew ? 'שלום! כך נשמע הקול הזה. נתחיל עם two pointers.' : 'Hello! This is how this voice sounds.';
  for (const hebrew of [true, false]) {
    const id = hebrew ? 'voiceHe' : 'voiceEn';
    $(id).onchange = () => localStorage.setItem(id, $(id).value);
    $(id + 'Try').onclick = () => speak(sample(hebrew), null);
  }
  $('speechRate').oninput = () => {
    localStorage.setItem('speechRate', $('speechRate').value);
    $('speechRateValue').textContent = `${Number($('speechRate').value).toFixed(1)}×`;
  };
  $('settingsDialog').addEventListener('close', stopSpeaking); // a voice being tried stops with the window
}
