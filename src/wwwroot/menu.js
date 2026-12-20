// The menu on the left: what to practice. It's always there: small, with an icon for each part, or wide, with the
// names too. The ☰ button at its top switches between the two. On a wide screen the page makes room for the wide menu,
// and the choice is remembered; on a narrow one the wide menu opens over the page and gets small again after a choice.
// written.js calls showTrack() on a choice, and adds the written tracks with addMenuItem(). Uses $ from app.js.
let currentTrack = 'coding';
const narrowScreen = matchMedia('(max-width: 800px)');
const menuIcons = { coding: '💻', patterns: '📖', quiz: '🧩', 'design-patterns': '🏛️', path: '🤖', ai: '🧠', design: '🏗️' };

function openMenu(open, remember = true) {
  document.body.classList.toggle('menu-open', open);
  $('menuButton').setAttribute('aria-expanded', open);
  $('menuButton').title = open ? t('Show only the icons') : t('Show the names');
  if (remember && !narrowScreen.matches) localStorage.setItem('menu', open ? 'open' : 'closed');
}

function addMenuItem(track, title) {
  const b = document.createElement('button');
  b.dataset.track = track;
  b.title = title;
  b.setAttribute('aria-label', title);
  const icon = document.createElement('span');
  icon.className = 'menu-icon';
  icon.setAttribute('aria-hidden', 'true');
  icon.textContent = menuIcons[track] ?? '📝';
  const name = document.createElement('span');
  name.className = 'menu-name';
  name.textContent = title;
  b.append(icon, name);
  $('trackList').append(b);
}

// Marks the open track in the menu, and makes the menu small again on a narrow screen.
function markMenu(track) {
  currentTrack = track;
  for (const b of $('trackList').querySelectorAll('button')) {
    if (b.dataset.track === track) b.setAttribute('aria-current', 'page'); else b.removeAttribute('aria-current');
  }
  if (narrowScreen.matches) openMenu(false);
}

[['coding', t('Coding')], ['patterns', t('Pattern guide')], ['quiz', t('Name the pattern')], ['design-patterns', t('Design patterns')], ['path', t('AI engineer path')]].forEach(([track, name]) => addMenuItem(track, name));

// The language switch, at the bottom of the menu: English or Hebrew (i18n.js). It saves your work, then reloads the page.
{
  const b = document.createElement('button');
  b.id = 'langButton';
  b.className = 'lang-button';
  b.lang = LANG === 'he' ? 'en' : 'he';
  b.title = LANG === 'he' ? 'Switch to English' : 'עבור לעברית';
  b.setAttribute('aria-label', b.title);
  const icon = document.createElement('span');
  icon.className = 'menu-icon';
  icon.setAttribute('aria-hidden', 'true');
  icon.textContent = '🌐';
  const name = document.createElement('span');
  name.className = 'menu-name';
  name.textContent = LANG === 'he' ? 'English' : 'עברית';
  b.append(icon, name);
  b.onclick = async () => {
    b.disabled = true;
    await Promise.all([save().catch(() => {}), saveAnswer().catch(() => {})]);
    localStorage.setItem('lang', LANG === 'he' ? 'en' : 'he');
    location.reload();
  };
  $('sideMenu').append(b);
}

// Read aloud (speak.js): the voices and the speed.
{
  const b = document.createElement('button');
  b.id = 'speechButton';
  b.className = 'lang-button';
  b.title = t('Read aloud: voices and speed');
  b.setAttribute('aria-label', b.title);
  const icon = document.createElement('span');
  icon.className = 'menu-icon';
  icon.setAttribute('aria-hidden', 'true');
  icon.textContent = '🔊';
  const name = document.createElement('span');
  name.className = 'menu-name';
  name.textContent = t('Read aloud');
  b.append(icon, name);
  b.onclick = () => openSpeechDialog();
  $('sideMenu').append(b);
}
markMenu('coding');
openMenu(!narrowScreen.matches && localStorage.getItem('menu') !== 'closed', false);
$('menuButton').onclick = () => openMenu(!document.body.classList.contains('menu-open'));
$('menuBackdrop').onclick = () => openMenu(false);
$('trackList').onclick = e => { const b = e.target.closest('button'); if (b) showTrack(b.dataset.track); };
$('sideMenu').addEventListener('keydown', e => {
  if (e.key === 'Escape' && narrowScreen.matches && document.body.classList.contains('menu-open')) { openMenu(false); $('menuButton').focus(); }
});
narrowScreen.addEventListener('change', e => openMenu(!e.matches && localStorage.getItem('menu') !== 'closed', false));
