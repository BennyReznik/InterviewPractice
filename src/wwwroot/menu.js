// The menu on the left: what to practice. It's always there: small, with an icon for each part, or wide, with the
// names too. The ☰ button at its top switches between the two. On a wide screen the page makes room for the wide menu,
// and the choice is remembered; on a narrow one the wide menu opens over the page and gets small again after a choice.
// written.js calls showTrack() on a choice, and adds the written tracks with addMenuItem(). Uses $ from app.js.
let currentTrack = 'coding';
const narrowScreen = matchMedia('(max-width: 800px)');
const menuIcons = { coding: '💻', patterns: '📖', quiz: '🧩', 'design-patterns': '🏛️', architectures: '🧱', path: '🤖', summary: '📅', ai: '🧠', design: '🏗️' };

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
    if (b.dataset.track === (track === 'lab' ? 'path' : track)) b.setAttribute('aria-current', 'page'); else b.removeAttribute('aria-current');
  }
  if (narrowScreen.matches) openMenu(false);
}

[['coding', t('Coding')], ['patterns', t('Pattern guide')], ['quiz', t('Name the pattern')], ['design-patterns', t('Design patterns')], ['architectures', t('Architectures')], ['path', t('AI engineer path')], ['summary', t('Daily summary')]].forEach(([track, name]) => addMenuItem(track, name));

// Settings, at the bottom of the menu (settings.js): the language, the AI tutor, read aloud and updates.
{
  const b = document.createElement('button');
  b.id = 'settingsButton';
  b.className = 'settings-button';
  b.title = t('Settings: language, AI tutor, read aloud and updates');
  b.setAttribute('aria-label', t('Settings'));
  const icon = document.createElement('span');
  icon.className = 'menu-icon';
  icon.setAttribute('aria-hidden', 'true');
  icon.textContent = '⚙️';
  const name = document.createElement('span');
  name.className = 'menu-name';
  name.textContent = t('Settings');
  b.append(icon, name);
  b.onclick = () => openSettings();
  $('sideMenu').append(b, $('appVersion')); // the version you have (update.js), under Settings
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
