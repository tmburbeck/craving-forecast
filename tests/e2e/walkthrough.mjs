// Walks through the Salus web app the way a new person would, failing on any broken step, and
// saves screenshots of each screen at phone, iPad and desktop sizes.
//
//   node walkthrough.mjs <base url> <screenshot folder>
//   node walkthrough.mjs http://127.0.0.1:5080 shots
import { chromium } from 'playwright';
import { mkdir, readdir, readFile } from 'node:fs/promises';
import { join } from 'node:path';

const hungerNote = "Salus won't ask you to resist physical hunger. If you're hungry, eat.";
const enjoyFood = "Sounds like your body's ready for some food. Enjoy it.";

const [base = 'http://127.0.0.1:5080', out = 'shots'] = process.argv.slice(2);
const sizes = {
  phone: { width: 390, height: 844 },
  ipad: { width: 820, height: 1180 },
  desktop: { width: 1440, height: 900 },
};
// Screenshots are taken at 2 PM, usually in Chicago, on today's date, so they stay comparable from run to run
// (the server decides what "today" is, so the date itself must stay real).
// In Chicago's evening the server would ask its evening questions in the middle of a step, so then it's somewhere where it's day.
const chicagoHour = +new Intl.DateTimeFormat('en-US', { timeZone: 'America/Chicago', hour: 'numeric', hourCycle: 'h23' }).format(new Date());
const zone = chicagoHour >= 6 && chicagoHour < 20 ? 'America/Chicago' : 'Asia/Karachi';
const context = { timezoneId: zone, locale: 'en-US' };
const today = new Intl.DateTimeFormat('en-CA', { timeZone: zone, year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date());
const offset = new Intl.DateTimeFormat('en-US', { timeZone: zone, timeZoneName: 'longOffset' })
  .formatToParts(new Date()).find(p => p.type === 'timeZoneName').value.replace('GMT', '') || '+00:00';
const clock = new Date(`${today}T14:00:00${offset}`);

await mkdir(out, { recursive: true });
// Full Chromium (not the lighter headless shell, which always denies notifications), still headless.
const browser = await chromium.launch({ channel: 'chromium' });
const errors = [];
let failed = false;

async function step(name, fn) {
  const started = Date.now();
  try {
    await fn();
    console.log(`ok    ${name} (${Date.now() - started} ms)`);
  } catch (e) {
    failed = true;
    console.log(`FAIL  ${name}\n      ${String(e.message).split('\n')[0]}`);
    throw e;
  }
}

/** The intro fades out on top of the app; wait for it before a screenshot. */
const introGone = p => p.locator('#intro').waitFor({ state: 'detached', timeout: 15000 });

/** Cards, vines and plants grow in for a couple of seconds; wait until everything holds still. */
const settled = async p => {
  await introGone(p);
  await p.waitForFunction(() => document.getAnimations().every(a => a.playState !== 'running'), null, { timeout: 15000 });
};

let expecting403 = false;
function watch(page) {
  page.on('pageerror', e => errors.push(String(e)));
  page.on('console', m => {
    // The app asks "is anyone signed in?" before sign-up; the browser logs that expected 401.
    // The delete step tries a wrong password first on purpose; the browser logs that expected 400.
    const expected400 = m.text().includes('400') && (m.location()?.url ?? '').includes('/api/me/delete');
    if (m.type() === 'error' && !m.text().includes('401') && !expected400 && !(expecting403 && m.text().includes('403'))) errors.push(m.text());
  });
}

const email = `walkthrough-${Date.now()}@example.com`;
let password = 'correct horse battery';
// Where the server writes emails instead of sending them (its Email:PickupDirectory). Unset: the reset step is skipped.
const mailDir = process.env.MAIL_DIR;

try {
  // Headless Chromium reports notifications as blocked unless they're granted up front, and the app
  // (correctly) hides its offer for blocked browsers, so grant them as a person saying yes would.
  const ctx = await browser.newContext({ viewport: sizes.phone, ...context, permissions: ['notifications'] });
  const page = await ctx.newPage();
  await page.clock.setFixedTime(clock);
  watch(page);

  await step('opening Salus shows the intro for a few seconds, then the welcome slides', async () => {
    await page.goto(`${base}/`);
    await page.waitForURL('**/welcome');
    // The app is usually ready in about a second, but the intro stays to greet the person. The page records
    // when the intro left, measured from when it opened, so this holds however slow the machine is.
    await introGone(page);
    const leftAt = Number(await page.evaluate(() => document.documentElement.dataset.introLeftAt));
    if (!(leftAt >= 3400)) throw new Error(`the intro left after ${leftAt} ms; it should stay at least 3.5 seconds`);
    await page.getByRole('heading', { name: 'Know your cravings before they arrive' }).waitFor();
    await page.screenshot({ path: `${out}/welcome-phone.png` });
  });

  await step('Find support opens before sign-up, asks nothing and sends nothing to the server', async () => {
    const calls = [];
    const record = r => { if (r.url().includes('/api/')) calls.push(r.url()); };
    page.on('request', record);
    await page.getByRole('link', { name: 'Find support' }).click();
    await page.waitForURL('**/support');
    const call = page.getByRole('link', { name: 'Call 866-662-1235' });
    await call.waitFor();
    // Someone who needs these shouldn't have to scroll for them on a phone.
    for (const link of [call, page.getByRole('link', { name: 'Call 988' }), page.getByRole('link', { name: 'Text 988' })]) {
      const box = await link.boundingBox();
      if (!box || box.y + box.height > sizes.phone.height) throw new Error('a support number is below the first screen');
    }
    if (await call.getAttribute('href') !== 'tel:+18666621235') throw new Error('the support number does not dial');
    if (await page.locator('main input, .narrow input, form').count()) throw new Error('the support page should ask nothing');
    await page.screenshot({ path: `${out}/support-phone.png` });
    page.off('request', record);
    if (calls.length) throw new Error(`opening support called the server: ${calls.join(', ')}`);
    // A link straight to the page works too, signed out.
    await page.goto(`${base}/support`);
    await page.getByRole('link', { name: 'Call 866-662-1235' }).waitFor();
    await page.goto(`${base}/welcome`);
    await introGone(page);
  });

  await step('create an account, after confirming 18 or older', async () => {
    await page.getByRole('link', { name: 'Skip' }).click();
    await page.waitForURL('**/signup');
    await page.getByRole('link', { name: 'Find support' }).waitFor();
    await page.getByLabel('Email').fill(email);
    await page.getByLabel('Password').fill(password);
    await page.getByRole('button', { name: 'Create account' }).click();
    await page.getByText("Tick the box to confirm you're 18 or older.").waitFor();
    if (!page.url().endsWith('/signup')) throw new Error('sign-up went ahead without the 18+ box');
    await page.getByLabel("I'm 18 or older").check();
    await page.screenshot({ path: `${out}/signup-phone.png` });
    await page.getByRole('button', { name: 'Create account' }).click();
    await page.waitForURL('**/quiz');
  });

  await step('take the quiz', async () => {
    await page.getByRole('heading', { name: 'When do you usually wake up?' }).waitFor();
    await page.screenshot({ path: `${out}/quiz-phone.png` });
    const pick = label => page.getByRole('button', { name: label, exact: true }).click();
    for (const answer of ['7 AM', '11 PM', '9–5, on-site', 'Dinner', 'Boredom', 'Breakfast']) await pick(answer);
    await page.getByRole('heading', { name: 'When do cravings usually get you?' }).waitFor();
    await pick('Afternoon energy slump');
    await pick('Watching TV / scrolling');
    await page.getByRole('button', { name: 'Next' }).click();
    await pick('Sweet');
    await pick('A mix of both');
    await page.getByRole('button', { name: 'See my forecast' }).click();
    await page.waitForURL('**/today');
    await page.getByRole('heading', { level: 1 }).waitFor();
  });

  await step('answer "How did you sleep?"', async () => {
    await page.getByText('Sleep: no answer yet').waitFor();
    await page.getByRole('button', { name: 'Short', exact: true }).click();
    await page.getByText('Cravings may feel stronger today').waitFor();
    // The dot says why, floats over the hills without moving them, and lets someone change a slip.
    await settled(page);
    await page.evaluate(() => scrollTo(0, 0));
    const hills = () => page.locator('day-drag').boundingBox().then(b => b.y), before = await hills();
    const dot = page.getByRole('button', { name: 'Sleep: short' });
    await dot.click();
    await page.getByText('A short night happens to everyone.').waitFor();
    if (await hills() !== before) throw new Error('opening the sleep note moved the hills');
    const note = await page.locator('.sleep-why').boundingBox();
    if (note.x < 0 || note.x + note.width > sizes.phone.width) throw new Error('the sleep note runs off the screen');
    await page.screenshot({ path: `${out}/sleep-phone.png` });
    await page.getByRole('group', { name: 'Change your answer' }).getByRole('button', { name: 'A bit short' }).click();
    await page.getByText('Thanks. Forecast updated.').waitFor();
    await page.getByRole('button', { name: 'Sleep: a bit short' }).waitFor();
    if (/\d ?h\b|hours/i.test(await page.locator('.sky').innerText())) throw new Error('Today shows hours of sleep');
  });

  /** The line on Today that opens in place. */
  const fold = name => page.getByRole('main').locator('details.fold').filter({ has: page.getByRole('heading', { name, exact: true }) });
  const unfold = async name => { await fold(name).locator('summary').click(); return fold(name); };

  await step('below the hills, Today is a few short lines until someone opens one', async () => {
    await page.reload();
    await fold('Something good to know').waitFor();
    await settled(page);
    const words = (await page.locator('.soil').innerText()).split(/\s+/).length;
    if (words > 70) throw new Error(`${words} words before anything is opened`);
    if (await page.locator('details.fold[open]').count()) throw new Error('something is already open');
    await page.screenshot({ path: `${out}/today-long-phone.png`, fullPage: true });
  });

  await step("the day's tip opens and links to its source, and opening another line closes it", async () => {
    const tip = await unfold('Something good to know');
    const source = tip.getByRole('link');
    if (!(await source.getAttribute('href')).startsWith('https://')) throw new Error('the tip has no source');
    if (/\d/.test(await tip.locator('.tip-text').innerText())) throw new Error('the tip shows a number');
    await settled(page);
    await page.screenshot({ path: `${out}/tip-phone.png` });
    await unfold('Taking a GLP-1 medicine?');
    if (await page.locator('details.fold[open]').count() !== 1) throw new Error('two lines are open at once');
    await unfold('Taking a GLP-1 medicine?');
  });

  await step('hunger and fullness in words, any time, sends nothing before a yes', async () => {
    const sent = [];
    const record = r => { if (r.url().endsWith('/api/me/fullness')) sent.push(r.url()); };
    page.on('request', record);
    const card = await unfold('Hungry, full or in between?');
    const words = await card.locator('.scale button').allInnerTexts();
    if (words.join() !== 'Very hungry,A little hungry,Neutral,Comfortably full,Too full') throw new Error(`the scale says ${words}`);
    const looks = await card.locator('.scale button').evaluateAll(all => all.map(e => { const s = getComputedStyle(e); return [e.offsetWidth, e.offsetHeight, s.backgroundColor, s.color].join(' '); }));
    if (new Set(looks).size !== 1) throw new Error(`the answers look different: ${looks}`);
    if (/\d/.test(await card.innerText())) throw new Error('the scale shows a number');
    await settled(page);
    await page.screenshot({ path: `${out}/fullness-phone.png` });
    await card.getByRole('button', { name: 'Very hungry' }).click();
    const reply = page.getByText(enjoyFood);
    await reply.waitFor();
    if (!await page.evaluate(() => document.activeElement?.className === 'fold-reply')) throw new Error('focus did not follow the reply');
    const box = await reply.boundingBox();
    if (box.y < 0 || box.y > sizes.phone.height) throw new Error('the reply is off the screen');
    if (sent.length) throw new Error('an answer was sent without permission');
    page.off('request', record);
  });

  await step('drag along the day, use the keyboard, and come back to now', async () => {
    const headline = page.getByRole('heading', { level: 1 }), slider = page.getByRole('slider', { name: 'Look through your day' });
    await settled(page);
    const now = await headline.innerText();
    await page.evaluate(() => scrollTo(0, 0));
    const hills = await page.locator('day-drag').boundingBox();
    const y = hills.y + hills.height / 2;
    // The end of the day is asleep for this account, so it's always an easy stretch.
    await page.mouse.move(hills.x + hills.width / 2, y);
    await page.mouse.down();
    await page.mouse.move(hills.x + hills.width - 2, y, { steps: 8 });
    await page.mouse.up();
    await page.getByRole('heading', { name: 'An easy stretch' }).waitFor();
    await slider.focus();
    await page.keyboard.press('Home');
    if (!(await slider.getAttribute('aria-valuetext')).startsWith('6\u00A0in the morning')) throw new Error('the slider does not say the time in words');
    if (/\d%/.test(await page.locator('main').innerText())) throw new Error('Today shows a percentage');
    await page.getByRole('button', { name: 'Back to now' }).click();
    if (await headline.innerText() !== now) throw new Error('"Back to now" did not go back to now');
  });

  /** Every check-in the page saves, as the server receives it. */
  const saved = [];
  page.on('request', r => { if (r.method() === 'POST' && r.url().endsWith('/api/me/checkins')) saved.push(r.postDataJSON()); });
  const answer = name => page.getByRole('main').getByRole('button', { name, exact: true });
  const title = name => page.getByRole('main').getByRole('heading', { name, level: 1 }).waitFor();

  /** Every hunger answer and choice the page sends. */
  const kept = [];
  page.on('request', r => { if (r.method() === 'POST' && /\/api\/me\/(hunger|loops)/.test(r.url())) kept.push({ to: r.url().split('/api/me/')[1], ...r.postDataJSON() }); });

  await step('the first check-in asks before Salus keeps any answers, and no works too', async () => {
    await page.getByRole('link', { name: 'Check in' }).first().click();
    await page.waitForURL('**/checkin');
    await title('Can Salus remember your answers?');
    await page.getByRole('main').getByText(hungerNote).waitFor();
    await page.mouse.move(0, 0); // the button under the mouse is a shade darker
    await settled(page);
    const looks = await page.locator('.step-end button').evaluateAll(all => all.map(e => { const s = getComputedStyle(e); return [e.offsetWidth, e.offsetHeight, s.backgroundColor, s.color, s.fontSize].join(' '); }));
    if (looks.length !== 2 || looks[0] !== looks[1]) throw new Error(`yes and no look different: ${looks}`);
    await settled(page);
    await page.screenshot({ path: `${out}/checkin-permission-phone.png` });
    await answer("No, don't keep them").click();
    await title('Are you physically hungry?');
    if (!await page.evaluate(() => document.activeElement?.tagName === 'H1')) throw new Error('focus did not follow the new question');
    await answer('Not sure').click();
    await page.waitForURL('**/checkin/unsure');
    await page.goto(`${base}/checkin`);
    await title('Are you physically hungry?'); // asked once, not every time
    if (kept.length) throw new Error(`kept without permission: ${JSON.stringify(kept)}`);
    // Changing that answer in Insights.
    await page.goto(`${base}/insights`);
    await answer('Start remembering').click();
    await answer('Stop remembering').waitFor();
    await page.goto(`${base}/today`);
    await settled(page);
  });

  await step('check in: "Yes, hungry" leads to eating and nowhere else', async () => {
    await page.getByRole('link', { name: 'Check in' }).first().click();
    await page.waitForURL('**/checkin');
    await title('Are you physically hungry?');
    await page.getByRole('main').getByRole('link', { name: 'Find support' }).waitFor();
    await settled(page);
    await page.screenshot({ path: `${out}/checkin-hunger-phone.png` });
    await answer('Yes').click();
    await page.waitForURL('**/checkin/eat');
    await title(enjoyFood);
    await settled(page);
    await page.screenshot({ path: `${out}/checkin-eat-phone.png` });
    const ways = await page.locator('main a, main button').evaluateAll(all => all.map(e => e.getAttribute('href') ?? e.textContent));
    if (ways.join() !== 'today') throw new Error(`the screen for hunger also offers: ${ways}`);
    await page.getByRole('link', { name: "I'll go eat" }).click();
    await page.waitForURL('**/today');
    if (saved.length) throw new Error('hunger was saved as a craving');
    if (JSON.stringify(kept) !== '[{"to":"hunger","answer":"Yes"}]') throw new Error(`kept ${JSON.stringify(kept)}`);
  });

  await step('check in: "Not sure", then the flower saves the right level in words, once', async () => {
    await page.goto(`${base}/checkin`);
    await answer('Not sure').click();
    await page.waitForURL('**/checkin/unsure');
    await title('Not sure is fine.');
    await page.getByRole('link', { name: 'I ate recently, keep going' }).click();
    await page.waitForURL('**/checkin/pull');
    await title("What's the pull like?");
    await page.getByRole('main').getByText(hungerNote).waitFor();
    const slider = page.getByRole('slider', { name: 'Strength of the craving' }), note = answer('Just note it');
    if (!await note.isDisabled()) throw new Error('an answer nobody gave could be saved');
    await slider.focus();
    const words = [];
    for (let level = 1; level <= 10; level++) {
      await page.keyboard.press('ArrowRight');
      await page.waitForFunction(n => document.querySelector('craving-flower').getAttribute('level') === String(n), level);
      words.push(await slider.getAttribute('aria-valuetext'));
    }
    if (words.join() !== ['Barely there', 'Just noticeable', 'A steady pull', 'Strong', 'Hard to ignore'].flatMap(w => [w, w]).join()) throw new Error(`the flower says ${words}`);
    // Dragging anywhere across the flower works too: 70% of the way along is level 7.
    await settled(page);
    const flower = await page.locator('flower-drag').boundingBox();
    await page.mouse.move(flower.x + 10, flower.y + 80);
    await page.mouse.down();
    await page.mouse.move(flower.x + flower.width * 0.7, flower.y + 80, { steps: 6 });
    await page.mouse.up();
    await page.locator('craving-flower[level="7"]').waitFor();
    // A growling stomach is hunger, so it says to eat; an unclear feeling asks about the last meal.
    const eat = page.getByRole('main').getByRole('link', { name: "I'll go eat" });
    await page.getByText('Anything in your body?').click();
    await answer('Growling stomach').click();
    await page.getByText("That can be hunger. If you're hungry, eat.").waitFor();
    if (await eat.getAttribute('href') !== 'checkin/eat') throw new Error('the hunger hint does not lead to eating');
    await answer('Growling stomach').click();
    await answer('Restless').click();
    await page.getByRole('heading', { name: 'When did you last eat?' }).waitFor();
    if (await eat.count()) throw new Error('eating was suggested before an answer');
    await answer('Longer ago, or not sure').click();
    await eat.waitFor();
    await page.getByText('Anything in your body?').click();
    await settled(page);
    await page.screenshot({ path: `${out}/checkin-unclear-phone.png`, fullPage: true });
    await page.getByText('Anything around you?').click();
    await answer('Seeing or smelling food').click();
    await page.getByText('Anything around you?').click();
    await page.locator('summary', { hasText: 'Seeing or smelling food' }).waitFor(); // still says what was picked
    await answer('Stressed').click(); // one feeling at a time
    if (await answer('Restless').getAttribute('aria-pressed') !== 'false' || await eat.count()) throw new Error('the first feeling stayed');
    if (/\d/.test(await page.locator('main').innerText())) throw new Error('the check-in shows a number');
    await settled(page);
    await page.screenshot({ path: `${out}/checkin-phone.png`, fullPage: true });
    await note.dblclick();
    await page.waitForURL('**/checkin/done');
    await title('Noticed.');
    if (saved.length !== 1 || saved[0].level !== 7 || saved[0].context.join() !== 'Stress' || saved[0].cues.join() !== 'SeeingFood' || saved[0].mood !== 'Stressed') throw new Error(`saved ${JSON.stringify(saved)}`);
    await settled(page);
    await page.screenshot({ path: `${out}/checkin-done-phone.png` });
    await page.getByRole('link', { name: 'Back to my day' }).click();
    await page.waitForURL('**/today');
  });

  await step('ride the wave: Pause stops all of it, every cloud leads to the same place', async () => {
    kept.length = 0;
    const moving = () => page.evaluate(() => document.getAnimations().filter(a => a.playState === 'running' && a.effect.target.closest('.wave')).length);
    for (const choice of ['Eat it and enjoy it', 'Wait a little', 'Not this time']) {
      await page.goto(`${base}/checkin/pull`);
      await answer('Ride the wave').click();
      await page.waitForURL('**/checkin/wave');
      await introGone(page);
      if (!await moving()) throw new Error('the wave is not moving');
      if (choice === 'Eat it and enjoy it') { await page.waitForTimeout(1300); await page.screenshot({ path: `${out}/wave-phone.png` }); }
      await answer('Pause').click();
      const tide = () => page.locator('.wave salus-scene').evaluate(s => s.time);
      await answer('Resume').waitFor();
      await page.waitForTimeout(100); // the last picture may be a frame behind
      const held = await tide();
      await page.waitForTimeout(300);
      if (await tide() !== held) throw new Error('the water still moves while paused');
      if (await moving()) throw new Error('something still moves while paused');
      await answer('Resume').click();
      await answer("When you're ready").click();
      await title('Picture eating it');
      await page.getByRole('main').getByRole('link', { name: 'Leave' }).waitFor();
      await answer("When you're ready").click();
      await title('What would you like?');
      if (!await page.evaluate(() => document.activeElement?.tagName === 'H1')) throw new Error('focus did not follow the new question');
      const sizes = await page.locator('.choice').evaluateAll(all => all.map(e => { const s = getComputedStyle(e); return [e.offsetWidth, e.offsetHeight, s.backgroundColor, s.color, s.fontSize].join(' '); }));
      if (new Set(sizes).size !== 1) throw new Error(`the choices look different: ${sizes}`);
      if (choice === 'Eat it and enjoy it') { await page.waitForTimeout(1300); await page.screenshot({ path: `${out}/clouds-phone.png` }); }
      await answer(choice).dblclick();
      await page.waitForURL('**/checkin/done');
      await title('Noticed.');
    }
    await page.goto(`${base}/checkin/wave`);
    await page.getByRole('main').getByRole('link', { name: 'Leave' }).click();
    await page.waitForURL('**/today');
    if (saved.length !== 1) throw new Error('the wave saved a craving nobody gave');
    if (kept.map(k => `${k.to} ${k.choice} ${k.level}`).join() !== 'loops Ate null,loops Waited null,loops Skipped null') throw new Error(`kept ${JSON.stringify(kept)}`);
  });

  await step('a little later, one small question closes the loop, for eating and for waiting', async () => {
    for (const [choice, question, reply, thanks] of [
      ['Eat it and enjoy it', 'Compared with what you expected, how did it feel?', 'Not as good', 'Noticed. Thanks.'],
      ['Wait a little', "How's the craving now?", 'Stronger', "Noticed. Thanks. If you're hungry, eat."]
    ]) {
      await page.goto(`${base}/checkin/wave`);
      await introGone(page);
      for (const next of ["When you're ready", "When you're ready"]) await answer(next).click();
      const made = page.waitForResponse(r => r.url().endsWith('/api/me/loops'));
      await answer(choice).click();
      if (!(await made).ok()) throw new Error('the choice was not kept');
      await page.waitForURL('**/checkin/done');
      await page.getByText('it will ask one small question').waitFor();
      // The server's clock can't be moved from here, so stand in for it; KeptAnswerTests covers the server's side.
      const loopId = '11111111-1111-1111-1111-111111111111', asks = followUp => ({ json: { keepAnswers: true, followUp } });
      await page.route('**/api/me/asks', r => r.fulfill(asks({ loopId, choice: choice.startsWith('Eat') ? 'Ate' : 'Waited' })));
      await page.route(`**/api/me/loops/${loopId}/follow-up`, r => r.fulfill(asks(null)));
      await page.goto(`${base}/today`);
      await page.getByRole('heading', { name: question }).waitFor();
      await settled(page);
      if (choice.startsWith('Eat')) await page.screenshot({ path: `${out}/follow-up-phone.png` });
      await answer(reply).click();
      await page.getByText(thanks, { exact: true }).waitFor();
      if (await page.getByRole('heading', { name: question }).count()) throw new Error('the question stayed after an answer');
      const sent = kept.at(-1).answer;
      if (sent !== (choice.startsWith('Eat') ? 'NotAsGood' : 'Stronger')) throw new Error(`sent ${sent}`);
      await page.unroute('**/api/me/asks');
      await page.unroute(`**/api/me/loops/${loopId}/follow-up`);
    }
  });

  await step("what's been helping: one optional tap after a craving eases, then a list in Insights and a reminder", async () => {
    const loopId = '22222222-2222-2222-2222-222222222222', own = 'A walk around the block';
    const state = { keepAnswers: true, followUp: { loopId, choice: 'Waited', own: [own] } };
    const json = r => r.fulfill({ json: state });
    let sent;
    await page.route('**/api/me/asks', json);
    await page.route(`**/api/me/loops/${loopId}/follow-up`, r => { state.followUp = null; return json(r); });
    await page.route(`**/api/me/loops/${loopId}/helped`, r => {
      sent = r.request().postDataJSON();
      state.helping = { cravings: [own, 'A little time'], eating: ['Taking my time'] };
      return json(r);
    });
    await page.goto(`${base}/today`);
    await answer('Weaker').click();
    await page.getByRole('heading', { name: 'What helped?' }).waitFor();
    await settled(page);
    await page.getByRole('heading', { name: 'What helped?' }).scrollIntoViewIfNeeded();
    await page.screenshot({ path: `${out}/helped-phone.png` });
    await answer(own).click();
    await page.getByRole('heading', { name: 'What helped?' }).waitFor({ state: 'detached' });
    if (sent.own !== own) throw new Error(`sent ${JSON.stringify(sent)}`);
    await page.getByRole('link', { name: 'Insights' }).first().click();
    const list = page.getByRole('region', { name: "What's been helping" });
    await list.getByText(own).waitFor();
    await settled(page);
    await list.evaluate(el => el.scrollIntoView({ block: 'center' }));
    await page.screenshot({ path: `${out}/helping-phone.png` });
    await page.goto(`${base}/checkin/wave`);
    for (const next of ["When you're ready", "When you're ready", 'Not this time']) await answer(next).click();
    await page.getByText("This has helped before: a walk around the block. If you're hungry, eat.").waitFor();
    await settled(page);
    await page.screenshot({ path: `${out}/helped-before-phone.png` });
    for (const route of ['asks', `loops/${loopId}/follow-up`, `loops/${loopId}/helped`]) await page.unroute(`**/api/me/${route}`);
  });

  await step('a check-in with no wave after it promises no question', async () => {
    await page.goto(`${base}/checkin/wave`);
    for (const next of ["When you're ready", "When you're ready", 'Wait a little']) await answer(next).click();
    await page.getByText('it will ask one small question').waitFor();
    await page.getByRole('link', { name: 'Back to my day' }).click();
    await page.getByRole('link', { name: 'Check in' }).first().click();
    await answer('No').click();
    await page.getByRole('slider', { name: 'Strength of the craving' }).fill('4');
    await answer('Just note it').click();
    await page.waitForURL('**/checkin/done');
    await title('Noticed.');
    if (await page.getByText('it will ask one small question').count()) throw new Error('it promised a question that will not come');
    saved.pop();
  });

  await step('the evening checkout: when cravings showed up, then how the body feels, and either can be skipped', async () => {
    const parts = ['Morning', 'Afternoon', 'Evening'], asks = checkout => ({ json: { keepAnswers: true, followUp: null, checkout } });
    const forecast = await (await page.request.get(`${base}/api/me/forecast`)).json();
    const cravings = page.getByRole('heading', { name: 'When did cravings show up today?' });
    const body = page.getByRole('heading', { name: 'How does your body feel right now?' });
    let sent, felt;
    // The server's clock can't be moved from here, so stand in for it; CheckoutTests covers the server's side.
    await page.route('**/api/me/asks', r => r.fulfill(asks({ date: today, parts })));
    await page.route('**/api/me/checkout', r => { sent = r.request().postDataJSON(); return r.fulfill({ json: forecast }); });
    await page.route('**/api/me/fullness', r => { felt = r.request().postDataJSON(); return r.fulfill(asks(null)); });
    for (const [picks, end, reply, feeling] of [[['Afternoon', 'Evening'], 'Done', 'Too full', 'TooFull'], [[], 'Hardly any', 'Skip', 'Passed'], [[], 'Not tonight', null, null]]) {
      sent = felt = undefined;
      await page.goto(`${base}/today`);
      await cravings.waitFor();
      if (await page.getByText('Was this accurate?').count()) throw new Error('it still asks after a window');
      for (const part of picks) await answer(part).click();
      await settled(page);
      if (picks.length) await page.screenshot({ path: `${out}/checkout-phone.png` });
      await answer(end).click();
      await cravings.waitFor({ state: 'detached' });
      if (sent.date !== today || sent.passed !== (end === 'Not tonight') || (sent.parts ?? []).join() !== picks.join()) throw new Error(`sent ${JSON.stringify(sent)}`);
      if (!reply) { if (await body.count()) throw new Error('a skipped checkout went on asking'); continue; }
      await body.waitFor();
      if (await answer('Take a moment').count()) throw new Error('the question is on the screen twice');
      await settled(page);
      if (picks.length) await page.screenshot({ path: `${out}/checkout-body-phone.png` });
      await answer(reply).click();
      await body.waitFor({ state: 'detached' });
      if (reply === 'Too full') await page.getByText("There's nothing to make up for.").waitFor();
      if (felt.moment !== 'EndOfDay' || felt.feeling !== feeling) throw new Error(`sent ${JSON.stringify(felt)}`);
    }
    for (const path of ['asks', 'checkout', 'fullness']) await page.unroute(`**/api/me/${path}`);
  });

  await step('someone who said yes to the shorter list is asked again', async () => {
    await page.route('**/api/me/asks', r => r.fulfill({ json: { keepAnswers: null, followUp: null, again: true } }));
    await page.goto(`${base}/insights`);
    await answer('Remember all of it').waitFor();
    await page.goto(`${base}/checkin`);
    await title('Can Salus remember your answers?');
    await page.getByText('You said yes before').waitFor();
    await settled(page);
    await page.screenshot({ path: `${out}/checkin-again-phone.png` });
    await page.unroute('**/api/me/asks');
  });

  await step('stopping in Insights erases the answers after a second tap', async () => {
    await page.goto(`${base}/insights`);
    await answer('Stop remembering').click();
    await page.getByText('Erase them for good?').waitFor();
    await answer('Stop and erase').click();
    await answer('Start remembering').waitFor();
  });

  await step('the weekly story: nothing for a new account, then a few slides moved by tap, button and arrow keys', async () => {
    const open = page.getByRole('link', { name: 'See your week' });
    const asked = page.waitForResponse('**/api/me/week');
    await page.goto(`${base}/insights`);
    if ((await (await asked).json()).slides.length) throw new Error('a new account already has a last week');
    await settled(page);
    if (await open.count()) throw new Error('an empty week is offered');

    const hungry = "If you're hungry, eat.";
const enjoyFood = "Sounds like your body's ready for some food. Enjoy it.";
    const slides = [
      { scene: 'Opening', title: 'Your week', lines: ['A short look back, from your own answers.'] },
      { scene: 'When', title: 'When cravings came', lines: ['Mostly in the afternoon.', 'The pull often felt lighter than the week before.'], hills: [0.25, 1, 0.5, 0.25] },
      { scene: 'Tried', title: 'What you tried', lines: ['You chose “Check in before the screen”.', 'The pull was quieter than the week before. What you tried may be part of that.'], hills: [0.9, 0.45] },
      { scene: 'Around', title: 'What was around them', lines: ['The bigger the cloud, the more often it was there.'],
        clouds: [{ text: 'A while since eating', size: 3 }, { text: 'TV or scrolling', size: 2 }, { text: 'Stressed', size: 2 }, { text: 'The usual time', size: 1 }] },
      { scene: 'Rhythm', title: 'Your hunger rhythm', lines: [`Your cravings often followed a long gap without food. That's hunger, not a lack of willpower. ${hungry}`] },
      { scene: 'Sleep', title: 'Sleep made a difference', lines: ['The pull was often stronger on days after a short night.'] },
      { scene: 'Working', title: "What's working", lines: ['You noticed when you were hungry. Listening to that is a real skill.', 'Eating what you wanted often felt better than you expected.', "You checked in with yourself, and that's what makes the forecast yours."] },
      { scene: 'Focus', title: 'Eat before the pull gets loud', lines: ["Signs of hunger were often there. Try eating something you like a little earlier in the afternoon. Any time you're hungry, eat."] },
    ];
    const story = { from: '2026-12-14', to: '2026-12-20', slides, offer: true, trying: null };
    await page.route('**/api/me/week', r => r.fulfill({ json: story }));
    await page.route('**/api/me/week/experiment', r => {
      story.trying = r.request().postDataJSON().try ? slides.at(-1).title : null;
      return r.fulfill({ json: story });
    });
    await page.reload();
    await open.scrollIntoViewIfNeeded();
    await settled(page);
    await page.screenshot({ path: `${out}/week-card-phone.png` });
    await open.click();
    const heading = n => page.getByRole('heading', { level: 1, name: slides[n].title, exact: true });
    for (let i = 0; i < slides.length; i++) {
      await heading(i).waitFor();
      for (const line of slides[i].lines) await page.getByText(line, { exact: true }).waitFor();
      await settled(page);
      // The words have to end above the buttons on a small phone too.
      for (const [name, size] of [['phone', sizes.phone], ['small', { width: 375, height: 667 }]]) {
        await page.setViewportSize(size);
        const words = await page.locator('.story-words').evaluate(x => x.getBoundingClientRect().top + x.scrollHeight);
        const foot = (await page.locator('.story-foot').boundingBox()).y;
        if (words > foot) throw new Error(`slide ${i + 1} runs under the buttons on a ${name} screen`);
        await page.screenshot({ path: `${out}/week-${i + 1}-${name}.png` });
      }
      await page.setViewportSize(sizes.phone);
      if (i === 0) await page.getByRole('button', { name: 'Next' }).click();
      else if (i === 1) await page.mouse.click(340, 380);
      else if (i < slides.length - 1) await page.keyboard.press('ArrowRight');
    }
    // One tap takes the last idea on, and another lets it go.
    await page.getByRole('button', { name: "I'll try it" }).click();
    await page.getByText("You're trying this.").waitFor();
    await page.screenshot({ path: `${out}/week-trying-phone.png` });
    await page.getByRole('button', { name: 'Not this week' }).click();
    await page.getByRole('button', { name: "I'll try it" }).click();
    await page.setViewportSize(sizes.desktop);
    await settled(page);
    await page.screenshot({ path: `${out}/week-desktop.png` });
    await page.setViewportSize(sizes.phone);
    await page.mouse.click(40, 600);
    await heading(slides.length - 2).waitFor();
    await page.getByRole('button', { name: 'Next' }).click();
    await page.getByRole('link', { name: 'Done' }).click();
    await page.waitForURL('**/insights');
    await page.getByText("You're trying: Eat before the pull gets loud.").waitFor();
    await page.unroute('**/api/me/week');
    await page.unroute('**/api/me/week/experiment');
  });

  await step('a check-in that cannot be saved says so, and the wave is still there', async () => {
    const before = errors.length;
    await page.goto(`${base}/checkin/pull`);
    await page.route('**/api/me/checkins', r => r.abort());
    await page.getByRole('slider', { name: 'Strength of the craving' }).fill('5');
    await answer('Just note it').click();
    await page.getByRole('alert').waitFor();
    const box = await page.getByRole('alert').boundingBox();
    if (box.y + box.height > sizes.phone.height) throw new Error('the message is off the screen');
    await answer('Ride the wave').click();
    await page.waitForURL('**/checkin/wave');
    await page.unroute('**/api/me/checkins');
    errors.splice(before); // the browser logs the request this step blocked on purpose
    saved.pop();
    await page.getByRole('main').getByRole('link', { name: 'Leave' }).click();
    await page.waitForURL('**/today');
  });

  await step('"Eating feels harder lately" opens support and changes nothing', async () => {
    const forecast = () => page.evaluate(async () => (await fetch('/api/me/forecast')).text());
    const before = await forecast();
    await page.getByRole('link', { name: 'Eating feels harder lately' }).click();
    await page.waitForURL('**/support');
    await page.getByRole('heading', { name: 'Some things deserve a person' }).waitFor();
    await page.getByRole('link', { name: 'Back to Salus' }).click();
    await page.waitForURL('**/today');
    if (await forecast() !== before) throw new Error('opening support changed the forecast');
  });

  await step('GLP-1 mode: reading about it changes nothing, and it turns on only with a stage picked', async () => {
    const sent = [];
    const record = r => { if (r.url().includes('/api/me/glp')) sent.push(`${r.method()} ${r.url().split('/api/me/')[1]}`); };
    page.on('request', record);
    await page.goto(`${base}/today`);
    await page.getByRole('heading', { name: 'Taking a GLP-1 medicine?' }).waitFor();
    await (await unfold('Taking a GLP-1 medicine?')).getByRole('link', { name: 'See how' }).click();
    await page.waitForURL('**/glp-1');
    await title('When hunger goes quiet');
    await page.getByRole('heading', { name: 'When to call someone' }).waitFor();
    const on = answer('Turn on GLP-1 mode');
    if (!await on.isDisabled()) throw new Error('it can be turned on without a stage');
    await answer('Just starting').click();
    await settled(page);
    await page.screenshot({ path: `${out}/glp-off-phone.png`, fullPage: true });
    if (sent.length) throw new Error(`reading about it sent ${sent}`);
    await on.click();
    await title('With your medicine');
    await page.getByRole('main').getByText("Not feeling hungry isn't a reason to skip a meal.").waitFor();
    await answer('8\u00A0AM').click();
    await page.getByRole('button', { name: '8\u00A0AM', pressed: true }).waitFor();
    await settled(page);
    await page.screenshot({ path: `${out}/glp-on-phone.png`, fullPage: true });
    page.off('request', record);
  });

  await step('GLP-1 mode on Today and in the check-in: one tap, a kind reply, and eating comes first', async () => {
    await page.goto(`${base}/today`);
    const question = page.getByRole('heading', { name: 'How does eating feel today?' });
    await question.waitFor();
    if (await page.getByRole('heading', { name: 'Taking a GLP-1 medicine?' }).count()) throw new Error('it is still offered after being turned on');
    await settled(page);
    await page.screenshot({ path: `${out}/glp-today-phone.png`, fullPage: true });
    await answer("Can't eat or drink much").click();
    await page.getByText("If you can't keep fluids down, call your prescriber or doctor today.").waitFor();
    await page.screenshot({ path: `${out}/glp-reply-phone.png` });
    await page.getByRole('link', { name: 'When to call someone', exact: true }).click();
    await page.waitForURL('**/glp-1#when-to-call');
    await page.goto(`${base}/today`);
    await page.getByRole('heading', { name: 'With your medicine' }).waitFor();
    if (await question.count()) throw new Error('it asked twice in one day');
    await page.goto(`${base}/checkin/pull`);
    await page.getByText("If it's been a while since you ate, eat something, hungry or not.").waitFor();
    await settled(page);
    await page.screenshot({ path: `${out}/glp-checkin-phone.png` });
    await page.getByRole('main').getByRole('link', { name: "I'll go eat" }).click();
    await page.waitForURL('**/checkin/eat');
  });

  await step('GLP-1 mode: every stage has its own words, and turning it off erases it after a second tap', async () => {
    await page.goto(`${base}/insights`);
    await page.getByText("On. You're here: just starting.").waitFor();
    await page.getByRole('link', { name: 'Change or turn off' }).click();
    for (const [stage, words] of [
      ['Changing dose', 'Things can feel new again'], ['Settled on it', 'regular meals can do some of its job'],
      ['Pausing or planning to stop', "It's your appetite returning"], ['Starting again', 'talk with your prescriber before you begin again'],
      ['Stopped', "you haven't done anything wrong"]
    ]) {
      await answer(stage).click();
      await page.getByText(words).waitFor();
    }
    if (await page.getByRole('heading', { name: 'How does eating feel today?' }).count()) throw new Error('someone who stopped is still asked');
    await title('After your medicine');
    await settled(page);
    await page.screenshot({ path: `${out}/glp-stopped-phone.png`, fullPage: true });
    await answer('Turn GLP-1 mode off').click();
    await answer('Turn off and erase').click();
    await title('When hunger goes quiet');
    await page.goto(`${base}/today`);
    await unfold('Taking a GLP-1 medicine?');
    await answer('No thanks').click();
    await page.reload();
    await page.getByRole('heading', { level: 1 }).waitFor();
    await settled(page);
    if (await page.getByRole('heading', { name: 'Taking a GLP-1 medicine?' }).count()) throw new Error('it was offered again after "No thanks"');
  });

  await step('a link straight to the check-in works on a fresh load', async () => {
    await page.goto(`${base}/checkin`);
    await answer('No').click();
    await page.waitForURL('**/checkin/pull');
    await page.getByRole('slider', { name: 'Strength of the craving' }).fill('4');
    await answer('Just note it').click();
    await page.waitForURL('**/checkin/done');
    if (saved.at(-1).level !== 4) throw new Error(`saved ${JSON.stringify(saved.at(-1))}`);
    await page.getByRole('link', { name: 'Back to my day' }).click();
    await page.waitForURL('**/today');
  });

  await step('the installed app\'s icon offers "Check in", and it opens the check-in', async () => {
    const manifest = await (await page.request.get(`${base}/manifest.webmanifest`)).json();
    const shortcut = manifest.shortcuts.find(s => s.name === 'Check in');
    const icon = await page.request.get(new URL(shortcut.icons[0].src, `${base}/`).href);
    if (!icon.headers()['content-type']?.startsWith('image/png')) throw new Error('the shortcut has no picture');
    await page.goto(new URL(shortcut.url, `${base}/`).href);
    await page.getByRole('heading', { name: 'Are you physically hungry?' }).waitFor();
    await page.goto(`${base}/today`);
  });

  await step('notifications are offered, and the worker shows a pushed nudge', async () => {
    await (await unfold('Heads-ups before cravings')).getByRole('button', { name: 'Turn on notifications' }).waitFor();
    // Deliver a push straight to the service worker, the way a push service would, and check it's shown.
    const cdp = await ctx.newCDPSession(page);
    const registered = new Promise(resolve => cdp.on('ServiceWorker.workerRegistrationUpdated', e => {
      const r = e.registrations.find(x => x.scopeURL.startsWith(base) && !x.isDeleted);
      if (r) resolve(r.registrationId);
    }));
    await cdp.send('ServiceWorker.enable');
    await page.evaluate(() => navigator.serviceWorker.ready);
    const registrationId = await registered;
    await cdp.send('ServiceWorker.deliverPushMessage', {
      origin: new URL(base).origin, registrationId,
      data: JSON.stringify({ title: 'Afternoon slump in 30 minutes', body: "If you're hungry, eat. One idea: yogurt with berries.", url: '/today', tag: 'walkthrough' })
    });
    await page.waitForFunction(async () =>
      (await (await navigator.serviceWorker.ready).getNotifications()).some(n => n.title === 'Afternoon slump in 30 minutes'), null, { timeout: 10000 });
    await cdp.detach();
  });

  await step('Today and Insights at phone, iPad and desktop sizes', async () => {
    const state = await ctx.storageState();
    for (const [size, viewport] of Object.entries(sizes)) {
      const c = await browser.newContext({ viewport, storageState: state, ...context });
      const p = await c.newPage();
      await p.clock.setFixedTime(clock);
      watch(p);
      for (const route of ['today', 'insights']) {
        await p.goto(`${base}/${route}`);
        await p.getByRole('heading', { level: 1 }).waitFor();
        await settled(p);
        if (await p.locator('leaf-border > *').count()) throw new Error('a vine stayed on the screen');
        const words = await p.locator('main').innerText();
        if (/danger|at risk/i.test(words)) throw new Error(`${route} still says "danger" or "at risk"`);
        // The painting has to be there, not only the plain picture that stands in for it.
        if (route === 'today') await p.locator('salus-scene canvas.ready').waitFor();
        if (route === 'insights') await p.getByRole('link', { name: 'Find support' }).waitFor();
        if (route === 'insights') {
          // This account is new, so Salus can't claim to have noticed anything yet, and nothing looks like a score.
          await p.getByRole('heading', { name: 'Salus is still learning your days.' }).waitFor();
          if (/%|trust|rule/i.test(words)) throw new Error('insights shows a score');
          if (await p.getByRole('progressbar').count()) throw new Error('insights has a meter');
        }
        await p.screenshot({ path: `${out}/${route}-${size}.png` });
      }
      await c.close();
    }
  });

  await step('the page turn cleans up after itself, and reduced motion skips all of it', async () => {
    const state = await ctx.storageState();
    for (const reducedMotion of ['no-preference', 'reduce']) {
      const c = await browser.newContext({ viewport: sizes.phone, storageState: state, reducedMotion, ...context });
      const p = await c.newPage();
      watch(p);
      await p.goto(`${base}/today`);
      await p.getByRole('heading', { level: 1 }).waitFor();
      if (reducedMotion === 'reduce' && await p.evaluate(() => document.querySelectorAll('leaf-border > *').length)) throw new Error('a vine grew with reduced motion on');
      await settled(p);
      await p.getByRole('link', { name: 'Insights' }).click();
      await p.waitForURL('**/insights');
      const turning = await p.locator('.turn-edge').count();
      if (reducedMotion === 'reduce' ? turning : !turning) throw new Error(`page turn with ${reducedMotion}: ${turning}`);
      await p.getByRole('heading', { name: 'What Salus is noticing' }).waitFor();
      await settled(p);
      if (await p.locator('.turn-edge, .turn-stage > *, .turn-stage[style*=clip], main[style*=transform]').count()) throw new Error('the page turn left something behind');
      if (reducedMotion === 'reduce') {
        // The whole check-in still works with nothing moving by itself.
        const still = async where => {
          const moving = await p.evaluate(() => document.getAnimations().filter(a => a.playState === 'running' && a.effect.getComputedTiming().endTime > 1).map(a => a.animationName ?? a.transitionProperty));
          if (moving.length) throw new Error(`${moving} moves on ${where}`);
        };
        await p.goto(`${base}/checkin`);
        await p.getByRole('main').getByRole('button', { name: 'No', exact: true }).click();
        await p.waitForURL('**/checkin/pull');
        await p.getByRole('slider', { name: 'Strength of the craving' }).fill('6');
        await introGone(p);
        await still('the flower');
        await p.getByRole('button', { name: 'Ride the wave' }).click();
        await p.waitForURL('**/checkin/wave');
        await p.getByText('Breathe slowly', { exact: true }).waitFor();
        await still('the wave');
        for (const next of ["When you're ready", "When you're ready", 'Wait a little']) await p.getByRole('button', { name: next }).click();
        await p.waitForURL('**/checkin/done');
        await still('the last screen');
      }
      await c.close();
    }
  });

  await step('change quiz answers to a night shift: any hour can be picked, and nothing starts over', async () => {
    const about = () => page.evaluate(() => fetch('/api/me/profile').then(r => r.json()));
    const pick = label => page.getByRole('button', { name: label, exact: true }).click();
    await page.goto(`${base}/insights`);
    await page.getByRole('link', { name: 'Change my answers' }).click();
    await page.waitForURL('**/quiz-answers');
    const save = page.getByRole('button', { name: 'Save changes' });
    await page.getByRole('button', { name: /^Wake up/ }).click();
    if (await save.isEnabled()) throw new Error('there is nothing to save yet');
    await pick('Another time');
    await settled(page);
    await page.screenshot({ path: `${out}/quiz-answers-phone.png`, fullPage: true });
    await pick('4 PM');
    await page.getByRole('button', { name: /^Go to bed/ }).click();
    await pick('Another time');
    if (await page.getByRole('button', { name: '4 PM', exact: true }).count()) throw new Error('bedtime offers the hour of waking');
    await pick('8 AM');
    await page.getByRole('button', { name: /^Work/ }).click();
    await pick('Night shift, done in the morning');
    await save.click();
    await page.waitForURL('**/today');
    await page.getByText('Saved. Your forecast follows your new answers.').waitFor();
    const { answers } = await about();
    if (answers.wakeHour !== 16 || answers.bedHour !== 8 || answers.schedule !== 'Night') throw new Error(`saved ${JSON.stringify(answers)}`);

    await page.goto(`${base}/quiz-answers`);
    await page.getByRole('button', { name: /^Wake up/ }).click();
    await pick('7 AM');
    await page.getByRole('button', { name: /^Go to bed/ }).click();
    await pick('11 PM');
    await page.getByRole('button', { name: /^Work/ }).click();
    await pick('9–5, on-site');
    await save.click();
    await page.waitForURL('**/today');
  });

  await step("go-tos: someone's own ideas are saved as they're added, and heads-ups use them", async () => {
    await page.goto(`${base}/insights`);
    await page.getByRole('link', { name: 'See my go-tos' }).click();
    await page.waitForURL('**/go-tos');
    const foods = page.getByRole('region', { name: 'Foods you enjoy' });
    await foods.getByRole('textbox').fill('Leftover curry');
    await foods.getByRole('textbox').press('Enter');
    await foods.getByRole('button', { name: 'Remove Leftover curry' }).waitFor();
    const doing = page.getByRole('region', { name: 'Things you like to do' });
    await doing.getByRole('textbox').fill('Call my sister');
    await doing.getByRole('button', { name: 'Add' }).click();
    await doing.getByRole('button', { name: 'Remove Call my sister' }).waitFor();
    await settled(page);
    await page.screenshot({ path: `${out}/go-tos-phone.png`, fullPage: true });
    const nudges = await page.evaluate(() => fetch('/api/me/nudges?days=3').then(r => r.json()));
    if (!nudges.length || !nudges.every(n => n.tips.includes('Leftover curry'))) throw new Error('a heads-up left out the go-tos');
    await page.reload();
    await foods.getByRole('button', { name: 'Remove Leftover curry' }).click();
    await foods.getByText('Leftover curry').waitFor({ state: 'detached' });
  });

  await step('choose which notifications come, and pause them for a day', async () => {
    const asks = () => page.evaluate(() => fetch('/api/me/asks').then(r => r.json()));
    await page.goto(`${base}/insights`);
    const card = page.getByRole('region', { name: 'What Salus sends you' });
    await card.getByLabel('Evening checkout').uncheck();
    await page.waitForFunction(() => fetch('/api/me/asks').then(r => r.json()).then(a => a.notifications.checkout === false));
    if ((await asks()).evenings.length) throw new Error('the checkout is off, but its notifications are still planned');
    await card.getByLabel('Evening checkout').check();
    await card.getByRole('button', { name: 'Pause for a day' }).click();
    await card.getByText(/^Paused until/).waitFor();
    await settled(page);
    await card.screenshot({ path: `${out}/notification-choices-phone.png` });
    await card.getByRole('button', { name: 'Turn back on now' }).click();
    await card.getByRole('button', { name: 'Pause for a day' }).waitFor();
    if ((await asks()).notifications.pausedUntil) throw new Error('still paused');
  });

  await step('opening Salus in another time zone moves the account there, and says so', async () => {
    const away = await browser.newContext({ viewport: sizes.phone, locale: 'en-US', timezoneId: 'Asia/Tokyo', storageState: await ctx.storageState() });
    const there = await away.newPage();
    watch(there);
    await there.goto(`${base}/today`);
    await there.getByText('Salus now follows the time in Tokyo.').waitFor();
    await settled(there);
    await there.screenshot({ path: `${out}/travel-phone.png` });
    await away.close();
    await page.goto(`${base}/today`);
    await page.getByText(`Salus now follows the time in ${zone.split('/')[1]}.`).waitFor();
    await page.reload();
    await page.getByRole('heading', { level: 1 }).waitFor();
    if (await page.getByText('Salus now follows').count()) throw new Error('it says so again after nothing changed');
  });

  await step('Help & FAQ opens from Insights and answers expand', async () => {
    await page.goto(`${base}/insights`);
    await page.getByRole('link', { name: 'Help & FAQ' }).last().click();
    await page.waitForURL('**/help');
    await page.getByRole('heading', { name: 'Help & FAQ' }).waitFor();
    const answer = page.getByText('Apple only allows them once Salus is on your Home Screen');
    if (await answer.isVisible()) throw new Error('answers should start closed');
    await page.getByText('How do I get notifications on an iPhone or iPad?').click();
    await answer.waitFor();
    await page.getByRole('link', { name: 'Find support' }).last().waitFor();
    await page.screenshot({ path: `${out}/help-phone.png`, fullPage: true });
  });

  await step('the privacy policy opens from Help, and its contact form sends a message', async () => {
    await page.getByRole('link', { name: 'Privacy policy', exact: true }).click();
    await page.waitForURL('**/privacy');
    await page.getByRole('heading', { name: 'Privacy policy', level: 1 }).waitFor();
    await page.getByRole('heading', { name: 'What Salus keeps' }).waitFor();
    await page.screenshot({ path: `${out}/privacy-phone.png`, fullPage: true });

    await page.getByRole('link', { name: 'contact form' }).last().click();
    await page.waitForURL('**/contact');
    await page.getByLabel('Your email').fill(email);
    await page.getByLabel('Message').fill('Hello from the walk-through. Can I get a copy of my data?');
    await page.getByRole('button', { name: 'Send message' }).click();
    await page.getByRole('heading', { name: 'Message sent' }).waitFor();
    if (mailDir) {
      const mails = await Promise.all((await readdir(mailDir)).filter(f => f.endsWith('.json'))
        .map(async f => JSON.parse(await readFile(join(mailDir, f), 'utf8'))));
      const sent = mails.find(m => m.Subject.startsWith('Salus contact form') && m.ReplyTo === email);
      if (!sent || !sent.Text.includes('copy of my data')) throw new Error('the contact message was not forwarded');
    }
  });

  await step('download my data, and change the password while staying signed in', async () => {
    await page.goto(`${base}/insights`);
    await page.getByRole('link', { name: 'Your data and password' }).click();
    await page.waitForURL('**/your-account');
    const [file] = await Promise.all([page.waitForEvent('download'), page.getByRole('link', { name: 'Download my data' }).click()]);
    const data = JSON.parse(await readFile(await file.path(), 'utf8'));
    if (data.email !== email || !data.salus?.checkIns?.length) throw new Error('the file is missing the email or the check-ins');
    if (!/^salus-data-.*\.json$/.test(file.suggestedFilename())) throw new Error(`unexpected file name ${file.suggestedFilename()}`);

    const before = errors.length;
    await page.getByLabel('Current password').fill('not my password');
    await page.getByLabel('New password').fill('one more passphrase');
    await page.getByRole('button', { name: 'Save new password' }).click();
    await page.getByText("That current password isn't right.").waitFor();
    errors.push(...errors.splice(before).filter(e => !e.includes('400'))); // the browser logs the refusal
    await page.screenshot({ path: join(out, 'account-phone.png'), fullPage: true });
    await page.getByLabel('Current password').fill(password);
    await page.getByRole('button', { name: 'Save new password' }).click();
    await page.getByText("Password changed. You're still signed in here.").waitFor();
    password = 'one more passphrase';
    await page.goto(`${base}/today`);
    await page.getByRole('link', { name: 'Check in' }).first().waitFor();
  });

  await step('when the server cannot be reached, nobody looks signed out, and signing out says it did not work', async () => {
    const before = errors.length;
    const unreachable = route => route.fulfill({ status: 502 });
    await page.route('**/api/me', unreachable);
    await page.goto(`${base}/`);
    const retry = page.getByRole('button', { name: 'Try again' });
    await retry.waitFor();
    await page.unroute('**/api/me', unreachable);
    await retry.click();
    await page.locator('h1.hero').waitFor();

    await page.goto(`${base}/insights`);
    await page.route('**/api/auth/logout', unreachable);
    await page.getByRole('button', { name: 'Sign out' }).last().click();
    await page.getByText("Couldn't sign you out.").waitFor();
    if (!page.url().endsWith('/insights')) throw new Error('it left Insights without signing out');
    await page.unroute('**/api/auth/logout', unreachable);
    // The browser logs the refused requests, which were refused on purpose.
    errors.push(...errors.splice(before).filter(e => !e.includes('502')));
  });

  await step('sign out, and a signed-out visit to Today goes to sign-in', async () => {
    await page.goto(`${base}/insights`);
    await page.getByRole('button', { name: 'Sign out' }).last().click();
    await page.waitForURL('**/signin');
    await page.goto(`${base}/today`);
    await page.waitForURL('**/signin');
  });

  await step('switch between sign-in and create-account', async () => {
    await page.getByRole('heading', { name: 'Welcome back' }).waitFor();
    await page.getByRole('button', { name: 'New here? Create an account' }).click();
    await page.getByRole('heading', { name: 'Create your account' }).waitFor();
    await page.waitForURL('**/signup');
    await page.getByRole('button', { name: 'Already have an account? Sign in' }).click();
    await page.getByRole('heading', { name: 'Welcome back' }).waitFor();
    await page.waitForURL('**/signin');
  });

  await step('a wrong password is refused with a clear message', async () => {
    await page.getByLabel('Email').fill(email);
    await page.getByLabel('Password').fill('not the right password');
    await page.getByRole('button', { name: 'Sign in' }).click();
    await page.getByText("That email and password don't match.").waitFor();
  });

  await step('forgot password: the emailed link sets a new password', async () => {
    if (!mailDir) { console.log('      (skipped: MAIL_DIR not set)'); return; }
    await page.getByRole('link', { name: 'Forgot your password?' }).click();
    await page.waitForURL('**/forgot');
    await page.getByLabel('Email').fill(email);
    await page.getByRole('button', { name: 'Send reset link' }).click();
    await page.getByRole('heading', { name: 'Check your email' }).waitFor();

    let link;
    for (const f of (await readdir(mailDir)).filter(f => f.endsWith('.json')).sort().reverse()) {
      const mail = JSON.parse(await readFile(join(mailDir, f), 'utf8'));
      if (mail.To === email) { link = mail.Text.split('\n').map(s => s.trim()).find(s => s.includes('/reset-password?')); break; }
    }
    if (!link) throw new Error('no password-reset email was written');
    const target = new URL(link); // the link names the real site; open the same page on the site under test
    await page.goto(`${base}${target.pathname}${target.search}`);
    await page.getByRole('heading', { name: 'Choose a new password' }).waitFor();
    password = 'a brand new passphrase';
    await page.getByLabel('New password').fill(password);
    await page.getByRole('button', { name: 'Save new password' }).click();
    await page.getByRole('heading', { name: 'Password changed' }).waitFor();
    await page.getByRole('link', { name: 'Sign in' }).click();
    await page.waitForURL('**/signin');
  });

  await step('sign back in goes straight to Today', async () => {
    await page.getByLabel('Email').fill(email);
    await page.getByLabel('Password').fill(password);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await page.waitForURL('**/today');
  });

  await step('a free account never meets Vesta', async () => {
    await page.goto(`${base}/today`);
    await page.getByRole('heading', { name: 'Something good to know' }).waitFor();
    if (await page.getByText('Vesta').count()) throw new Error('Today mentions her');
    const asks = await (await ctx.request.get(`${base}/api/me/asks`)).json();
    if (asks.vesta) throw new Error('the server sent her opening line');
    const refused = await ctx.request.get(`${base}/api/me/vesta`);
    if (refused.status() !== 403) throw new Error(`her chat answered ${refused.status()}`);
    const dry = await ctx.request.put(`${base}/api/me/look`, { data: { look: 'Ocean' } });
    if (asks.look || dry.status() !== 403) throw new Error('a free account was offered the ocean look');
    expecting403 = true; // the browser logs it
    await page.goto(`${base}/vesta`);
    await page.waitForURL('**/today');
    expecting403 = false;
  });

  // An account the server's Premium:Testers setting names. Unset: this part is skipped.
  const vestaEmail = process.env.VESTA_EMAIL;
  if (!vestaEmail) console.log('skip  Vesta (set VESTA_EMAIL to an account named in Premium__Testers)');
  else await step('someone with Premium talks with Vesta, by tapping and by typing a food, and picks the ocean look', async () => {
    const hers = await browser.newContext({ viewport: sizes.phone, ...context });
    const post = (url, data) => hers.request.post(`${base}/api/${url}`, { data });
    const account = { email: vestaEmail, password: 'correct horse battery' };
    await post('auth/register', account); // a second run finds it there
    if (!(await post('auth/login?useCookies=true', account)).ok()) throw new Error('her account could not sign in');
    await post('me/profile', { wakeHour: 7, bedHour: 23, schedule: 'Office', largestMeal: 'Dinner', graze: 'Boredom', skip: 'None', triggers: ['Slump', 'Tv'], cravingType: 'Sweet', nudgeStyle: 'Mix', timeZoneId: zone });
    const chat = await (await hers.request.get(`${base}/api/me/vesta`)).json();
    // The way to a reply that opens the box to type in. Which chat it is depends on the hour.
    const wayTo = (id, way = []) => {
      for (const r of chat.steps[id].replies) {
        if (!r.next) return [...way, r.text];
        const found = wayTo(r.next, [...way, r.text]);
        if (found) return found;
      }
    };

    const talk = await hers.newPage();
    watch(talk);
    await talk.goto(`${base}/today`);
    const card = talk.getByRole('region', { name: 'Vesta' });
    await card.getByText(chat.steps[chat.start].line).waitFor();
    await settled(talk);
    await card.scrollIntoViewIfNeeded();
    await talk.screenshot({ path: `${out}/vesta-today-phone.png` });
    await talk.setViewportSize(sizes.desktop);
    await card.scrollIntoViewIfNeeded();
    await settled(talk);
    await talk.screenshot({ path: `${out}/vesta-today-desktop.png` });
    await talk.setViewportSize(sizes.phone);
    await card.getByRole('link', { name: 'Talk with Vesta' }).click();
    await talk.waitForURL('**/vesta');

    const log = talk.getByRole('log'), replies = talk.getByRole('group', { name: 'Your reply' });
    await replies.waitFor();
    await settled(talk);
    await talk.screenshot({ path: `${out}/vesta-phone.png` });
    // Taps stay on the device.
    const sent = [];
    talk.on('request', r => { if (r.method() !== 'GET' && r.url().includes('/api/')) sent.push(r.url()); });
    for (const text of wayTo(chat.start)) await replies.getByRole('button', { name: text, exact: true }).click();
    if (sent.length) throw new Error(`a tap was sent: ${sent}`);

    const box = talk.getByLabel('What sounds good?');
    await box.waitFor();
    await talk.screenshot({ path: `${out}/vesta-type-phone.png` });
    await box.fill('tomato soup');
    await box.press('Enter');
    await log.getByText(/^Vesta: .*tomato soup/i).waitFor();
    await talk.getByRole('link', { name: 'Back to my day' }).waitFor();
    await settled(talk);
    await talk.screenshot({ path: `${out}/vesta-food-phone.png` });

    // Something heavy gets people to talk to, not a line about food.
    await talk.getByRole('button', { name: 'Undo reply' }).click();
    await replies.getByRole('button', { name: 'Something else' }).click();
    await box.fill("I can't do this anymore");
    await talk.getByRole('button', { name: 'Tell Vesta' }).click();
    await log.getByText('call or text 988').waitFor();
    await log.getByRole('link', { name: 'Find support' }).waitFor();
    await settled(talk);
    await talk.screenshot({ path: `${out}/vesta-care-phone.png` });
    await talk.setViewportSize(sizes.desktop);
    await talk.screenshot({ path: `${out}/vesta-desktop.png` });

    await talk.getByRole('link', { name: 'Back to my day' }).click();
    await talk.waitForURL('**/today');
    await card.getByText("The fire's still going").waitFor();

    // The ocean look: picked in Insights, everywhere at once, and there from the first moment next time.
    const worn = () => talk.evaluate(() => document.documentElement.dataset.look ?? 'garden');
    await talk.goto(`${base}/insights`);
    const looks = talk.getByRole('group', { name: 'The look of Salus' });
    await looks.getByRole('button', { name: 'Ocean' }).click();
    await looks.getByRole('button', { name: 'Ocean', pressed: true }).waitFor();
    if (await worn() !== 'ocean') throw new Error('the ocean look was picked but not put on');
    await settled(talk);
    await looks.scrollIntoViewIfNeeded();
    await talk.screenshot({ path: `${out}/ocean-pick-phone.png` });
    await talk.goto(`${base}/today`, { waitUntil: 'commit' });
    await talk.locator('#intro').waitFor({ state: 'attached' });
    if (await worn() !== 'ocean') throw new Error('the garden showed before the ocean look');
    await talk.locator('.boat').first().waitFor();
    await settled(talk);
    await talk.screenshot({ path: `${out}/ocean-today-phone.png` });
    await talk.setViewportSize(sizes.desktop);
    await settled(talk);
    await talk.screenshot({ path: `${out}/ocean-today-desktop.png` });
    await talk.goto(`${base}/insights`);
    await looks.getByRole('button', { name: 'Garden' }).click();
    await looks.getByRole('button', { name: 'Garden', pressed: true }).waitFor();
    if (await worn() !== 'garden') throw new Error('the garden did not come back');
    await hers.close();
  });

  await step('delete my account: needs the password, then erases it for good', async () => {
    await page.goto(`${base}/insights`);
    await page.getByRole('link', { name: 'Delete my account' }).click();
    await page.waitForURL('**/delete-account');
    await page.getByRole('heading', { name: 'Delete your account?' }).waitFor();
    await page.getByLabel('Enter your password to confirm').fill('not my password');
    await page.getByRole('button', { name: 'Delete my account' }).click();
    await page.getByText("That password isn't right.").waitFor();
    await page.screenshot({ path: join(out, 'delete-phone.png'), fullPage: true });
    await page.getByLabel('Enter your password to confirm').fill(password);
    await page.getByRole('button', { name: 'Delete my account' }).click();
    await page.getByRole('heading', { name: 'Your account is deleted' }).waitFor();

    await page.goto(`${base}/today`);
    await page.waitForURL('**/signin');
    await page.getByLabel('Email').fill(email);
    await page.getByLabel('Password').fill(password);
    await page.getByRole('button', { name: 'Sign in' }).click();
    await page.getByText("That email and password don't match.").waitFor();
  });

  if (errors.length) {
    failed = true;
    console.log(`FAIL  errors in the browser:\n      ${errors.join('\n      ')}`);
  }
} catch {
  // already reported by step()
} finally {
  await browser.close();
}

process.exit(failed ? 1 : 0);
