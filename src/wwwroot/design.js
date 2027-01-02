// Design patterns (design-patterns.json): an overview, then for each pattern the problem it solves, when to use it,
// a C# example, where .NET uses it, common mistakes and an interview question. Shown in the pattern guide's view.
// Uses $ and element() from app.js, guideSection(), guideList() and guideTable() from patterns.js, and currentTrack
// from menu.js. The examples are coloured by Monaco once it has loaded. The architectures (arch.js) use the same parts.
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
  const chosen = guideMenu(data, data.patterns, 'designPattern', name, openDesign);
  $('guideMain').replaceChildren(...(chosen ? designPage(chosen) : overviewPage(t('Design patterns'), data.overview, openDesign)));
  $('guideMain').scrollTop = 0;
}

const openDesign = name => showDesign(name).catch(e => $('guideMain').replaceChildren(e.message));

// The list on the left: the overview, then the pages by group. Returns the page to show: the one called name, or the
// one shown last (kept in this browser under key), or undefined for the overview.
function guideMenu(data, pages, key, name, open) {
  const names = [designOverview, ...pages.map(p => p.name)];
  const chosen = [name, localStorage.getItem(key)].find(n => names.includes(n)) ?? designOverview;
  localStorage.setItem(key, chosen);
  $('guideIntro').textContent = data.intro;
  const link = n => {
    const b = element('button', 'written-item' + (n === chosen ? ' current' : ''), n === designOverview ? t('Overview') : n);
    b.onclick = () => open(n);
    return b;
  };
  $('guideNav').replaceChildren(link(designOverview), ...data.groups.flatMap(g =>
    [element('div', 'guide-group', t(g)), ...pages.filter(p => p.group === g).map(p => link(p.name))]));
  return pages.find(p => p.name === chosen);
}

// The first section is a table of the pages, with their names as links.
function overviewPage(title, overview, open) {
  const [table, ...rest] = overview.sections;
  const rows = table.table.rows.map(([name, ...cells]) => {
    const b = element('button', 'link', name);
    b.onclick = () => open(name);
    return [b, ...cells];
  });
  return [
    element('h2', '', title),
    element('p', 'guide-summary', overview.summary),
    guideSection(table.title, guideTable(table.table.head, rows)),
    ...rest.map(s => guideSection(s.title, guideList('ul', s.items)))];
}

function codeExample(text, language = 'csharp') {
  const code = element('pre', 'guide-code', text);
  if (window.monaco) monaco.editor.colorize(text, language, { tabSize: 4 }).then(html => { code.innerHTML = html; }).catch(() => {});
  return code;
}

function interviewQuestion(interview) {
  const points = document.createElement('details');
  points.append(element('summary', '', t('Show the key points (answer it yourself first)')), guideList('ul', interview.points));
  return guideSection(t('In an interview'), element('p', 'design-question', interview.question), points);
}

function designPage(p) {
  return [
    element('h2', '', p.name),
    element('p', 'note', t(p.group)),
    element('p', 'guide-summary', p.summary),
    guideSection(t('The problem'), ...p.problem.map(text => element('p', '', text))),
    guideSection(t('Use it when'), guideList('ul', p.use)),
    guideSection(t('Skip it when'), guideList('ul', p.avoid)),
    guideSection(t('Example'), codeExample(p.code)),
    guideSection(t('In .NET'), guideList('ul', p.dotnet)),
    guideSection(t('Common mistakes'), guideList('ul', p.mistakes)),
    interviewQuestion(p.interview)];
}
