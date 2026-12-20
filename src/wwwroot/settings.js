// Settings (⚙ at the bottom of the menu, or the version at the top right): the language, the editor's text size, the AI tutor, read aloud
// and, in the downloaded version, updates. Each choice applies at once, except the update folder, which has its own Save.
// Uses $, element() and save() from app.js, saveAnswer() from written.js, chat, loadChatAgents(), chosenAgent(),
// chatSetup(), pickChatAgent() and showChat() from chat.js, fillSpeechSettings() from speak.js and
// fillUpdateSettings() and getJson() from update.js.

// section: the part to scroll to, such as 'settingsSpeech'. missingHebrew: read aloud found no voice for that language.
async function openSettings(section = null, missingHebrew = null) {
  showLanguageSettings();
  showEditorSettings();
  fillSpeechSettings(missingHebrew);
  const [about, app] = await Promise.all([fillUpdateSettings(), getJson('/api/app'), showTutorSettings()]);
  $('settingsAbout').textContent = about ?? (app?.label ? t('InterviewPractice {0}.', app.label) : '');
  if (!$('settingsDialog').open) $('settingsDialog').showModal();
  if (section) $(section).scrollIntoView({ block: 'start' });
}

// Language: English or Hebrew (i18n.js). Choosing the other one saves your work and reloads the page in it,
// with Settings open again.
function showLanguageSettings() {
  for (const [id, lang] of [['langEn', 'en'], ['langHe', 'he']]) $(id).setAttribute('aria-checked', String(LANG === lang));
}

for (const [id, lang] of [['langEn', 'en'], ['langHe', 'he']]) {
  $(id).onclick = async () => {
    if (LANG === lang) return;
    $(id).disabled = true;
    await Promise.all([save().catch(() => {}), saveAnswer().catch(() => {})]);
    localStorage.setItem('lang', lang);
    sessionStorage.setItem('reopenSettings', 'settingsLanguage');
    location.reload();
  };
}

// Editor: the text size of the code editors (editorFontSize() in app.js reads it when they're made).
function showEditorSettings() {
  $('editorFontSize').value = editorFontSize();
  $('editorFontSizeValue').textContent = editorFontSize();
  $('editorFontSample').textContent = 'for (int i = 0; i < nums.Length; i++)'; // code: stays in English
  $('editorFontSample').style.fontSize = editorFontSize() + 'px';
}

$('editorFontSize').oninput = () => {
  localStorage.setItem('editorFontSize', $('editorFontSize').value);
  monaco.editor.getEditors().forEach(e => e.updateOptions({ fontSize: editorFontSize() }));
  showEditorSettings();
};

// AI tutor: the same choice as Switch in the chat. One that isn't installed shows how to set it up.
async function showTutorSettings() {
  await loadChatAgents();
  const box = $('settingsAgents');
  if (!chat.local) {
    box.replaceChildren();
    $('settingsAgentNote').replaceChildren(chatSetup(null)); // Docker: the chat needs the downloaded version
    return;
  }
  box.replaceChildren(...chat.agents.map(a => {
    const b = element('button', '', a.name);
    b.type = 'button';
    b.setAttribute('role', 'radio');
    b.setAttribute('aria-checked', String(a.id === chat.agentId));
    if (!a.available) b.append(element('span', 'chat-badge', t('not installed')));
    b.onclick = () => { pickChatAgent(a); showTutorSettings(); };
    return b;
  }));
  const agent = chosenAgent();
  $('settingsAgentNote').replaceChildren(...(agent && !agent.available ? [chatSetup(agent)] : []));
}

$('settingsClose').onclick = () => $('settingsDialog').close();

// After a language switch, Settings opens again where it was.
{
  const reopen = sessionStorage.getItem('reopenSettings');
  if (reopen) {
    sessionStorage.removeItem('reopenSettings');
    openSettings(reopen);
  }
}
