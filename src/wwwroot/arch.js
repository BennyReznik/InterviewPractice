// Architectures (architectures.json): an overview, then for each one who created it and when, the idea, a picture,
// the folders, a C# example, when to use it, common mistakes, an interview question and links to read more. Shown in
// the pattern guide's view. Uses $ and element() from app.js, guideSection(), guideList() and guideTable() from
// patterns.js, currentTrack from menu.js, and guideMenu(), overviewPage(), codeExample() and interviewQuestion() from design.js.
let archData = null;

async function loadArchitectures() {
  if (!archData) {
    const response = await fetch(dataFile('architectures.json'));
    if (!response.ok) throw new Error(t('The architectures could not be loaded.'));
    archData = await response.json();
  }
  return archData;
}

// Shows one architecture ("Onion"), the overview, or the page shown last.
async function showArchitecture(name) {
  const data = await loadArchitectures();
  if (currentTrack !== 'architectures') return; // something else was chosen while this was loading
  const chosen = guideMenu(data, data.architectures, 'architecture', name, openArchitecture);
  $('guideMain').replaceChildren(...(chosen ? architecturePage(chosen) : overviewPage(t('Architectures'), data.overview, openArchitecture)));
  $('guideMain').scrollTop = 0;
}

const openArchitecture = name => showArchitecture(name).catch(e => $('guideMain').replaceChildren(e.message));

// Boxes in rows (from top to bottom) or columns, with an arrow after each part that has one.
function archPicture(picture) {
  const box = element('div', 'arch-picture ' + picture.direction, '');
  for (const part of picture.parts) {
    const group = element('div', 'arch-part', '');
    const boxes = element('div', 'arch-boxes', '');
    boxes.append(...part.boxes.map(b => element('span', 'arch-box', b)));
    group.append(element('div', 'arch-label', part.label), boxes);
    box.append(group);
    if (part.arrow) box.append(element('div', 'arch-arrow', part.arrow));
  }
  return box;
}

function architecturePage(a) {
  const links = element('ul', '', '');
  links.append(...a.sources.map(s => {
    const link = element('a', '', s.source);
    link.href = s.url;
    link.target = '_blank';
    link.rel = 'noopener';
    const item = element('li', '', '');
    item.append(link);
    return item;
  }));
  const paragraphs = texts => texts.map(text => element('p', '', text));
  const facts = element('p', 'arch-facts', '');
  facts.append(element('span', '', t('Who: {0}', a.who)), element('span', '', t('When: {0}', ltr(a.year))));
  return [
    element('h2', '', a.name),
    element('p', 'note', t(a.group)),
    element('p', 'guide-summary', a.summary),
    facts,
    guideSection(t('Where it comes from'), ...paragraphs(a.history)),
    guideSection(t('The idea'), ...paragraphs(a.idea)),
    guideSection(t('Picture'), archPicture(a.picture), element('p', 'note', a.picture.caption)),
    guideSection(t('Folders'), element('pre', 'guide-code', a.tree)),
    guideSection(t('Example'), codeExample(a.code)),
    guideSection(t('Use it when'), guideList('ul', a.use)),
    guideSection(t('Skip it when'), guideList('ul', a.avoid)),
    guideSection(t('Common mistakes'), guideList('ul', a.mistakes)),
    interviewQuestion(a.interview),
    guideSection(t('Read more'), links)];
}
