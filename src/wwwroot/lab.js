// Labs with a real model: you write a prompt and the code around it, Claude Code on this computer answers, and the score
// says how many examples came out right (LabRunner.cs). Opened from a stage of the AI engineer path (path.js). Uses $,
// element(), scheduleCheck(), lang() and editorFontSize() from app.js, guideSection() and guideTable() from patterns.js,
// chatEvents() and withCode() from chat.js, currentTrack from menu.js and showTrack() from written.js.
// results: by example id, for the newest run in this page. stop: set while a run is going.
const lab = { data: null, editor: null, revision: 0, saved: '', timer: 0, queue: Promise.resolve(), stop: null, results: new Map(), totals: null, submit: false, error: '' };

const labShown = () => document.body.classList.contains('lab');

async function labApi(path, options = {}) {
  let response;
  try {
    response = await fetch('/api/labs' + path, { headers: { 'Content-Type': 'application/json' }, ...options });
  } catch (e) {
    if (e.name === 'AbortError') throw e;
    throw new Error(t('The app is not responding. Check that it is still running.'));
  }
  if (response.status === 409) throw new Error(t('This lab was changed in another tab. Copy your code if you need it, then reload the page.'));
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    throw new Error(body.error ? t(body.error) : t('Something went wrong ({0}).', response.status));
  }
  return response;
}

// The section on a stage's page that leads to its labs.
async function labLinks(ids) {
  const labs = await labApi('').then(r => r.json()).catch(() => []);
  const list = element('ul', 'guide-problems', '');
  list.append(...labs.filter(l => ids.includes(l.id)).map(l => pathLink(l.title, l.best?.passed >= l.passMark ? 'solved' : 'started',
    l.best ? t('best score: {0} of {1}', l.best.passed, l.total) : '', () => showTrack('lab', l.id))));
  return guideSection(t('Try it with a real model'),
    element('p', 'note', t('Optional: write the prompt too, and see what a real model makes of it. It needs Claude Code on this computer, with your own account.')), list);
}

async function showLab(id) {
  id ??= Number(localStorage.getItem('lab')) || 0;
  if (lab.data?.id !== id || !lab.stop) { // during a run, coming back shows the run
    const list = await labApi('').then(r => r.json());
    const found = list.find(l => l.id === id) ?? list[0];
    if (!found) throw new Error(t('There are no labs.'));
    const data = await labApi('/' + found.id).then(r => r.json());
    if (!labShown()) return; // something else was chosen while this was loading
    if (lab.data?.id !== data.id) Object.assign(lab, { results: new Map(), totals: null, error: '' });
    Object.assign(lab, { data, revision: data.revision, saved: data.code });
  }
  localStorage.setItem('lab', lab.data.id);
  await new Promise(done => require(['vs/editor/editor.main'], done)); // app.js loads it too, and defines the theme
  drawLab();
}

function drawLab() {
  const d = lab.data;
  const back = element('button', 'link', t('Back to the AI engineer path'));
  back.onclick = () => showTrack('path', d.lesson);

  const files = d.files.map(f => {
    const box = document.createElement('details');
    box.append(element('summary', '', f.name), element('pre', 'guide-code', f.code));
    return box;
  });
  const hints = d.hints.map((h, i) => {
    const box = document.createElement('details');
    box.append(element('summary', '', t('Hint {0}', i + 1)), element('p', 'lab-text', h));
    return box;
  });

  const box = element('div', '', '');
  box.id = 'labEditor';
  box.dir = 'ltr';

  const model = document.createElement('select');
  model.id = 'labModel';
  model.append(...d.models.map(m => new Option(`Claude ${m[0].toUpperCase()}${m.slice(1)}`, m)));
  model.value = d.models.includes(localStorage.getItem('labModel')) ? localStorage.getItem('labModel') : d.models[0];
  model.onchange = () => localStorage.setItem('labModel', model.value);
  const label = element('label', '', t('Model') + ' ');
  label.append(model);
  const button = (id, text, className, click) => { const b = element('button', className, text); b.id = id; b.onclick = click; return b; };
  const controls = element('div', 'lab-controls', '');
  controls.append(label,
    button('labRun', t('▶ Run the examples'), 'run', () => runLab(false)),
    button('labSubmit', t('Submit'), 'primary', () => runLab(true)),
    button('labStop', t('Stop'), '', () => lab.stop?.abort()),
    button('labReset', t('Reset code'), '', resetLab));

  const results = element('div', '', '');
  results.id = 'labResults';
  results.setAttribute('aria-live', 'polite');
  $('labMain').replaceChildren(back, element('h2', '', d.title), element('p', 'lab-text', d.description),
    ...(d.installed ? [] : [labSetup()]),
    guideSection(t('Your code'), ...files, box, controls,
      element('p', 'note', t('Run uses {0} examples. Submit adds {1} hidden ones, and needs {2} of {3} right. Each example is at least one model call and counts toward the limits of your Claude plan.',
        d.examples.length, d.total - d.examples.length, d.passMark, d.total))),
    results, guideSection(t('Hints'), ...hints));

  lab.editor?.getModel()?.dispose();
  lab.editor?.dispose();
  lab.editor = monaco.editor.create(box, {
    value: lab.saved, language: 'csharp', theme: 'practice-dark', 'semanticHighlighting.enabled': true, automaticLayout: true, minimap: { enabled: false },
    fontSize: editorFontSize(), tabSize: 4, insertSpaces: true, scrollBeyondLastLine: false, wordBasedSuggestions: 'off', autoClosingBrackets: 'always',
    autoIndent: 'full', fixedOverflowWidgets: true, wordWrap: 'on', quickSuggestions: suggestionsOn(), suggestOnTriggerCharacters: suggestionsOn()
  });
  lab.editor.addCommand(monaco.KeyMod.CtrlCmd | monaco.KeyCode.Enter, () => runLab(false));
  lab.editor.onDidChangeModelContent(() => {
    clearTimeout(lab.timer);
    lab.timer = setTimeout(() => saveLab().catch(labFailed), 800);
    scheduleCheck(lab.editor);
  });
  drawLabResults();
}

function labSetup() {
  const box = element('div', 'lab-setup', '');
  if (!lab.data.local) {
    box.append(element('p', '', t('The labs need the downloaded version: Docker can\'t run Claude Code on your computer.') + ' ' + t('You can still read the lab and write the code here.')));
    return box;
  }
  const steps = element('ol', '', '');
  steps.append(...lab.data.setup.map(s => withCode('li', t(s))));
  const again = element('button', '', t('Check again'));
  again.onclick = () => saveLab().then(() => showLab(lab.data.id)).catch(labFailed);
  box.append(element('strong', '', t("{0} isn't installed on this computer", 'Claude Code')), steps, again);
  return box;
}

function labFailed(e) {
  if (e.name === 'AbortError') return;
  lab.error = e.message;
  drawLabResults();
}

// Saves one at a time, so each knows the revision of the one before.
function saveLab() {
  clearTimeout(lab.timer);
  return lab.queue = lab.queue.catch(() => {}).then(async () => {
    const code = lab.editor?.getValue();
    if (!lab.data || code === undefined || code === lab.saved) return;
    const response = await labApi(`/${lab.data.id}/code`, { method: 'PUT', body: JSON.stringify({ code, revision: lab.revision }), keepalive: code.length < 50000 });
    lab.revision = (await response.json()).revision;
    lab.saved = code;
  });
}

function resetLab() {
  const b = $('labReset');
  if (b.dataset.confirm) {
    lab.editor.executeEdits('reset', [{ range: lab.editor.getModel().getFullModelRange(), text: lab.data.starter }]); // Ctrl+Z undoes this
    delete b.dataset.confirm;
    b.textContent = t('Reset code');
  } else {
    b.dataset.confirm = '1';
    b.textContent = t('Confirm reset');
    setTimeout(() => { delete b.dataset.confirm; b.textContent = t('Reset code'); }, 3000);
  }
}

async function runLab(submit) {
  if (lab.stop || !lab.data.installed) return;
  const stop = lab.stop = new AbortController();
  Object.assign(lab, { results: new Map(), totals: null, submit, error: '' });
  monaco.editor.setModelMarkers(lab.editor.getModel(), 'judge', []);
  drawLabResults();
  let finished = false;
  try {
    await saveLab();
    const response = await labApi(`/${lab.data.id}/run`, {
      method: 'POST', signal: stop.signal, body: JSON.stringify({ code: lab.saved, revision: lab.revision, model: $('labModel').value, submit })
    });
    for await (const e of chatEvents(response.body)) {
      if (e.type === 'case') lab.results.set(e.case.id, e.case);
      else {
        finished = true;
        if (e.type === 'done') lab.totals = e.totals;
        else if (e.type === 'error') lab.error = t(e.text);
        else if (e.type === 'compile') {
          lab.error = t('The code doesn\'t compile, so no model was called.') + e.diagnostics.map(d => `\n${t('line {0}', d.line)}: ${d.message}`).join('');
          monaco.editor.setModelMarkers(lab.editor.getModel(), 'judge', e.diagnostics.map(d => ({
            startLineNumber: d.line, endLineNumber: d.line, startColumn: d.column, endColumn: d.column + 1, message: d.message, severity: monaco.MarkerSeverity.Error })));
        }
      }
      drawLabResults();
    }
    if (!finished) lab.error = t('The run ended before all examples were done.');
  } catch (e) {
    lab.error = stop.signal.aborted ? t('Stopped. A run that isn\'t finished has no score.') : e.message;
  } finally {
    lab.stop = null;
    drawLabResults();
  }
}

const labTicket = ticket => ticket ? Object.values(ticket).map(String).join(' · ') : String(ticket);

function drawLabResults() {
  const box = $('labResults');
  if (!box) return;
  const { data, results, totals, stop } = lab;
  $('labRun').disabled = $('labSubmit').disabled = $('labModel').disabled = !data.installed || Boolean(stop);
  $('labStop').hidden = !stop;
  const parts = [];
  if (lab.error) parts.push(element('p', 'lab-error', lab.error));
  const total = lab.submit ? data.total : data.examples.length;
  if (stop) parts.push(element('p', 'lab-score', t('{0} of {1} examples done…', results.size, total)));
  if (totals) {
    const text = t('{0} of {1} right', totals.passed, totals.total);
    parts.push(element('p', 'lab-score ' + (!totals.submit ? '' : totals.reached ? 'good' : 'bad'), !totals.submit ? text
      : text + '. ' + (totals.reached ? t('You reached the pass mark of {0}.', totals.passMark) : t('The pass mark is {0}.', totals.passMark))));
    // Claude Code adds a few instructions of its own, so the input is more than the messages.
    parts.push(element('p', 'note', t('{0} model calls, {1} tokens in and {2} out. With an API key this would cost about ${3}; on a Claude plan it uses your plan\'s limits instead.',
      totals.calls, totals.inputTokens.toLocaleString(LANG), totals.outputTokens.toLocaleString(LANG), totals.cost < 0.01 ? totals.cost.toFixed(4) : totals.cost.toFixed(2))));
    parts.push(element('p', 'note', t('A model\'s answers vary: the same prompt can score a little higher or lower next time.')));
  }
  if (results.size) {
    // Visible examples in the lab's order, then the hidden ones; the wrong ones of each first.
    const order = new Map(data.examples.map((e, i) => [e.id, i]));
    const rows = [...results.values()].sort((a, b) => a.hidden - b.hidden || a.passed - b.passed || (order.get(a.id) ?? 0) - (order.get(b.id) ?? 0));
    parts.push(guideTable(['', t('Message'), t('Right answer'), t('Your ticket'), t('What the model said')], rows.map(r => {
      const mark = element('span', r.passed ? 'lab-good' : 'lab-bad', r.passed ? '✓' : '✗');
      mark.setAttribute('aria-label', r.passed ? t('right') : t('wrong'));
      if (r.hidden) return [mark, t('Hidden example') + ': ' + r.about, '', '', ''];
      const said = element('div', 'lab-said', r.replies.join('\n\n———\n\n') || '–');
      return [mark, r.text, labTicket(r.expected), r.error ? element('span', 'lab-bad', r.error) : labTicket(r.actual), said];
    })));
  }
  box.replaceChildren(...(parts.length ? [guideSection(t('Results'), ...parts)] : []));
}

addEventListener('pagehide', () => { if (lab.editor) saveLab().catch(() => {}); });
