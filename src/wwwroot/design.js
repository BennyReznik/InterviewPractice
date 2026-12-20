// Design patterns (design-patterns.json): an overview, then for each pattern the problem it solves, when to use it,
// a C# example, where .NET uses it, common mistakes and an interview question. Shown in the pattern guide's view.
// Uses $ and element() from app.js, guideSection(), guideList() and guideTable() from patterns.js, and currentTrack
// from menu.js. The examples are coloured by Monaco once it has loaded.
let designData = null;
const designOverview = 'Overview'; // the page's key; shown translated

async function loadDesign() {
  if (!designData) {
    const response = await fetch(dataFile('design-patterns.json'));
    if (!response.ok) throw new Error(t('The design patterns could not be loaded.'));
    designData = await response.json();
  }
  return designData;
}

// Shows one pattern ("Strategy"), the overview, or the page shown last.
async function showDesign(name) {
  const data = await loadDesign();
  if (currentTrack !== 'design-patterns') return; // something else was chosen while this was loading
  const names = [designOverview, ...data.patterns.map(p => p.name)];
  const chosen = [name, localStorage.getItem('designPattern')].find(n => names.includes(n)) ?? designOverview;
  localStorage.setItem('designPattern', chosen);

  $('guideIntro').textContent = data.intro;
  const link = n => {
    const b = element('button', 'written-item' + (n === chosen ? ' current' : ''), n === designOverview ? t('Overview') : n);
    b.onclick = () => openDesign(n);
    return b;
  };
  $('guideNav').replaceChildren(link(designOverview), ...data.groups.flatMap(g =>
    [element('div', 'guide-group', t(g)), ...data.patterns.filter(p => p.group === g).map(p => link(p.name))]));
  if (chosen === designOverview) showDesignOverview(data);
  else showDesignPattern(data.patterns.find(p => p.name === chosen));
  $('guideMain').scrollTop = 0;
}

const openDesign = name => showDesign(name).catch(e => $('guideMain').replaceChildren(e.message));

function showDesignOverview(data) {
  const [table, ...rest] = data.overview.sections;
  const rows = table.table.rows.map(([name, ...cells]) => {
    const b = element('button', 'link', name);
    b.onclick = () => openDesign(name);
    return [b, ...cells];
  });
  $('guideMain').replaceChildren(
    element('h2', '', t('Design patterns')),
    element('p', 'guide-summary', data.overview.summary),
    guideSection(table.title, guideTable(table.table.head, rows)),
    ...rest.map(s => guideSection(s.title, guideList('ul', s.items))));
}

function showDesignPattern(p) {
  const code = element('pre', 'guide-code', p.code);
  if (window.monaco) monaco.editor.colorize(p.code, 'csharp', { tabSize: 4 }).then(html => { code.innerHTML = html; }).catch(() => {});
  const points = document.createElement('details');
  points.append(element('summary', '', t('Show the key points (answer it yourself first)')), guideList('ul', p.interview.points));
  $('guideMain').replaceChildren(
    element('h2', '', p.name),
    element('p', 'note', t(p.group)),
    element('p', 'guide-summary', p.summary),
    guideSection(t('The problem'), ...p.problem.map(text => element('p', '', text))),
    guideSection(t('Use it when'), guideList('ul', p.use)),
    guideSection(t('Skip it when'), guideList('ul', p.avoid)),
    guideSection(t('Example'), code),
    guideSection(t('In .NET'), guideList('ul', p.dotnet)),
    guideSection(t('Common mistakes'), guideList('ul', p.mistakes)),
    guideSection(t('In an interview'), element('p', 'design-question', p.interview.question), points));
}
