// The downloaded version's update bar and settings. Uses $ and save() from app.js, and saveAnswer() from written.js.

const pause = ms => new Promise(done => setTimeout(done, ms));
const getJson = url => fetch(url).then(r => r.ok ? r.json() : null).catch(() => null);

// A newer release on GitHub. The page asks when it opens and every 30 minutes while it stays open; the app asks
// GitHub at most every 6 hours (see Updates.cs). "Later" hides it until the next release.
// "Update now" downloads, checks and unzips it in the app (see Updater.cs). The new version then starts in this
// version's place, and this page reloads into it. Without that, the link downloads the zip to install by hand.
let updating = false;
async function showUpdate() {
  if (updating) return;
  const r = await fetch('/api/update').catch(() => null);
  if (r?.status !== 200) return;
  const update = await r.json();
  if (localStorage.getItem('updateLater') === update.version) return;
  $('updateNow').textContent = t('Update now');
  for (const id of ['updateNow', 'updateWhere', 'updateLater']) $(id).disabled = false;
  const say = text => { $('updateText').textContent = text; };
  const intro = t('InterviewPractice {0} is out (you have {1}).', update.version, update.current);
  say(intro + ' ' + (update.canInstall ? t('Updating takes about a minute, and your progress comes with you.')
    : update.download ? t('Download it, close this app, then unzip the new version and start it: your progress comes with it.')
    : t('Close this app, then unzip the new version and start it: your progress comes with it.')));
  // The zip for this computer downloads straight away; without one, the link opens the release page.
  $('updateLink').href = update.download ?? update.url;
  if (update.download) $('updateLink').removeAttribute('target');
  $('updateLink').textContent = update.canInstall ? t('Download it yourself') : t('Download it');
  $('updateLink').hidden = update.canInstall;
  $('updateNotes').href = update.url;
  $('updateNotes').hidden = !update.download;
  $('updateNow').hidden = $('updateWhere').hidden = !update.canInstall;
  $('updateWhere').onclick = openSettings;
  $('updateLater').onclick = () => { localStorage.setItem('updateLater', update.version); $('update').hidden = true; };
  $('update').hidden = false;

  const busy = on => { updating = on; for (const id of ['updateNow', 'updateWhere', 'updateLater']) $(id).disabled = on; };
  const failed = message => {
    say(t(message));
    busy(false);
    $('updateNow').textContent = t('Try again');
    $('updateLink').hidden = false;
  };
  const steps = {
    downloading: s => t('Downloading InterviewPractice {0}… {1}%', update.version, s.percent),
    checking: () => t('Checking the download…'),
    unzipping: () => t('Unzipping…'),
  };

  $('updateNow').onclick = async () => {
    busy(true);
    say(t('Saving your work…'));
    await Promise.all([save().catch(() => {}), saveAnswer().catch(() => {})]);
    const started = await fetch('/api/update/install', { method: 'POST' }).catch(() => null);
    if (!started?.ok) return failed((await started?.json().catch(() => null))?.error ?? t('The app is not responding.'));
    say(steps.downloading({ percent: 0 }));
    let folder = '';
    for (;;) {
      await pause(500);
      const s = await getJson('/api/update/status');
      if (!s) break; // this version already stopped
      if (s.state === 'failed') return failed(s.error);
      if (s.state === 'starting') { folder = s.folder; break; }
      if (steps[s.state]) say(steps[s.state](s));
    }
    // The new version starts on this address once this one has stopped; then this page reloads into it.
    // A new program's first start can wait for the antivirus to check it (about half a minute on Windows).
    say(t('Starting InterviewPractice {0}… The first start can take up to a minute while your computer checks the new program. This page reloads by itself.', update.version));
    for (const until = Date.now() + 90_000; Date.now() < until;) {
      await pause(1000);
      if ((await getJson('/api/app'))?.version === update.version) return location.reload();
    }
    say(t("InterviewPractice {0} didn't start by itself. Start it from {1}: your work is there.", update.version, folder || t('the folder it was unzipped in')));
  };
}
showUpdate();
setInterval(showUpdate, 30 * 60 * 1000);

// Settings of the downloaded version (the button shows only there): where new versions go, and what happens to the
// old one after an update. A web page can't see the computer's folders, so "Browse…" asks the app to open the
// system's folder window.
(async () => {
  // The version you have, at the right of the header: a release's number, or in Docker the release and commit it
  // was built from (see WebApp.Label). Where there are settings (the downloaded version), it opens them.
  const [app, s] = await Promise.all([getJson('/api/app'), getJson('/api/settings')]);
  if (app?.label) {
    $('appVersion').textContent = app.label;
    $('appVersion').title = t(s ? app.labelTitle : app.labelTitle.replace(' Opens Settings.', ''));
    $('appVersion').classList.toggle('static', !s);
    if (s) $('appVersion').onclick = openSettings;
    $('appVersion').hidden = false;
  }
  if (!s) return;
  $('settingsButton').hidden = false;
  $('settingsButton').onclick = openSettings;
})();

async function openSettings() {
  const s = await getJson('/api/settings');
  if (!s) return;
  $('updateFolder').value = s.folder ?? '';
  $('updateFolder').placeholder = s.defaultFolder;
  $('updateFolderNote').textContent = t('Each update is unzipped here, in a new folder such as InterviewPractice-2.0.0.') + ' ' +
    t('Leave it empty for the folder this version is in ({0}).', s.defaultFolder);
  $('updateFolderPick').hidden = !s.canPick;
  $('removeOld').checked = s.removeOld;
  $('removeOldLabel').textContent = t(s.removeLabel);
  $('settingsAbout').textContent = t('Version {0}, in {1}. Your work is saved in {2}; updates never change it.', s.version, s.appFolder, s.workFolder);
  $('settingsResult').textContent = '';
  $('settingsDialog').showModal();
}

$('updateFolderPick').onclick = async () => {
  $('updateFolderPick').disabled = true;
  $('settingsResult').textContent = t('Choose a folder in the window that opened.');
  try {
    const r = await fetch('/api/settings/pick-folder', {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ start: $('updateFolder').value || null })
    }).catch(() => null);
    if (r?.status === 200) $('updateFolder').value = (await r.json()).folder;
    const error = r?.status === 200 || r?.status === 204 ? null : (await r?.json().catch(() => null))?.error;
    $('settingsResult').textContent = r?.status === 200 ? t('Press Save to keep it.') : r?.status === 204 ? ''
      : t(error ?? "The folder window didn't open. Type the folder's path instead.");
  } finally {
    $('updateFolderPick').disabled = false;
  }
};

$('settingsSave').onclick = async () => {
  const r = await fetch('/api/settings', {
    method: 'PUT', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ folder: $('updateFolder').value.trim() || null, removeOld: $('removeOld').checked })
  }).catch(() => null);
  $('settingsResult').textContent = r?.ok ? t('Saved.') : t((await r?.json().catch(() => null))?.error ?? 'The app is not responding.');
};

$('settingsClose').onclick = () => $('settingsDialog').close();
