// Several solutions to the open problem, from brute force to the best one ("solutions" in problems/{id}.json): the idea,
// the complexities, the code in your language, and what the next one improves. They open one at a time, so you can think
// of the better one before you see it. A slower solution counts as help when the review asks how it went, and one that is
// as fast as the reference solution counts as seeing it. Once you've solved the problem they're all open, and nothing counts.
let waysList = [], waysShown = 0, waysOpened = 1, waysKey = '';

// Solved, and not waiting for a review.
const waysFree = () => Boolean(problem.review && !problem.review.started && problem.review.due && daysUntil(problem.review.due) > 0);

async function openWays() {
  if (loading || !problem.hasSolutions) return;
  $('waysTitle').textContent = t('Solutions: {0}', problem.title);
  try {
    const list = await api(`/${problem.id}/solutions?lang=${problem.language}`);
    if (!list.length) throw new Error(t("The solutions couldn't be loaded."));
    waysList = list;
    const key = problem.id + ' ' + attemptMarker();
    if (waysKey !== key) { waysKey = key; waysOpened = 0; waysShown = 0; }
    if (waysFree()) waysOpened = list.length;
    if (!await waysAllow(0)) return;
    showWay(Math.min(waysShown, list.length - 1));
  } catch (e) {
    $('waysCounts').textContent = '';
    $('waysSteps').replaceChildren();
    $('waysBody').replaceChildren(element('p', 'bad', e.message));
    $('waysNext').hidden = true;
  }
  $('waysDialog').showModal();
}

// Asks before the first solution, and before the first one that is the full answer. False when you'd rather not see it.
async function waysAllow(index) {
  if (index < waysOpened) return true;
  const full = waysList[index].full;
  if (full && !solutionShown) {
    if (!await askConfirm(t('Show the full solution?'),
      t('This one is as fast as the best solution, so it counts as seeing it: "How did it go?" will suggest "Saw the solution", and the problem comes back tomorrow.'),
      t('Show the solution'))) return false;
    solutionShown = true;
    changed();
  } else if (!full && !slowerShown && !solutionShown) {
    if (!await askConfirm(t('Show a slower solution?'),
      t('The first solution is simple but slow. Seeing it counts as help when "How did it go?" asks. Could you write it yourself first?'),
      t('Show it'))) return false;
    slowerShown = true;
    changed();
  }
  waysOpened = index + 1;
  return true;
}

function showWay(index) {
  waysShown = index;
  const way = waysList[index], last = index === waysList.length - 1;
  $('waysCounts').textContent = waysFree() ? t('You solved this problem, so looking at these counts for nothing.')
    : solutionShown ? t('You saw the code in this attempt, so "How did it go?" will suggest "Saw the solution".')
    : t('From brute force to the best one. Before you open the next one, try to think of it yourself.');
  $('waysSteps').replaceChildren(...waysList.map((w, i) => {
    const open = i < waysOpened;
    const b = element('button', 'ways-step' + (i === index ? ' current' : ''), '');
    b.append(element('b', '', i + 1), element('span', '', open ? ltr(`O(${w.time})`) : '?'));
    b.setAttribute('aria-label', open ? t('Solution {0}: {1}', i + 1, w.name) : t('Solution {0}, not opened yet', i + 1));
    if (i === index) b.setAttribute('aria-current', 'true');
    b.disabled = i > waysOpened; // one at a time
    b.onclick = () => goToWay(i);
    return b;
  }));
  const text = (className, words) => {
    const p = element('p', className, words);
    p.dir = 'auto'; // the explanations are in English, like the problem
    return p;
  };
  const title = element('h3', '', way.name);
  title.dir = 'auto';
  const facts = element('div', 'ways-facts', '');
  facts.append(element('span', '', t('Time: {0}', ltr(`O(${way.time})`))), element('span', '', t('Space: {0}', ltr(`O(${way.space})`))),
    !way.passes ? element('span', 'bad', t('Too slow for the large tests'))
      : way.full ? element('span', 'good', t('Passes every test')) : element('span', '', t('Passes the tests, but is slower than the best one')));
  const parts = [title, facts, text('', way.idea), codeExample(way.code.trimEnd(), problem.language)];
  if (way.better) parts.push(element('h4', '', t('How to do better')), text('', way.better));
  if (way.reference && problem.hasSimulation) {
    const watch = element('button', '', t('Watch it run, step by step'));
    watch.onclick = () => { $('waysDialog').close(); openSimulation(); };
    parts.push(watch);
  }
  $('waysBody').replaceChildren(...parts);
  $('waysBody').scrollTop = 0;
  $('waysNext').hidden = last;
  $('waysNext').textContent = index + 1 < waysOpened ? t('Next solution') : t('Show a better solution');
}

async function goToWay(index) {
  if (!await waysAllow(index)) return;
  showWay(index);
  $('waysSteps').children[index].focus();
}

$('ways').onclick = openWays;
$('waysNext').onclick = () => goToWay(waysShown + 1);
$('waysClose').onclick = $('waysX').onclick = () => $('waysDialog').close();
