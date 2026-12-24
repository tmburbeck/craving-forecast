// Walks through the Salus web app the way a new person would, failing on any broken step, and
// saves screenshots of each screen at phone, iPad and desktop sizes.
//
//   node walkthrough.mjs <base url> <screenshot folder>
//   node walkthrough.mjs http://127.0.0.1:5080 shots
import { chromium } from 'playwright';
import { mkdir, readdir, readFile } from 'node:fs/promises';
import { join } from 'node:path';

const hungerNote = "Salus won't ask you to resist physical hunger. If you're hungry, eat.";

const [base = 'http://127.0.0.1:5080', out = 'shots'] = process.argv.slice(2);
const sizes = {
  phone: { width: 390, height: 844 },
  ipad: { width: 820, height: 1180 },
  desktop: { width: 1440, height: 900 },
};
// Screenshots are taken at 2 PM in Chicago on today's date, so they stay comparable from run to run
// (the server decides what "today" is, so the date itself must stay real).
const zone = 'America/Chicago';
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

function watch(page) {
  page.on('pageerror', e => errors.push(String(e)));
  page.on('console', m => {
    // The app asks "is anyone signed in?" before sign-up; the browser logs that expected 401.
    // The delete step tries a wrong password first on purpose; the browser logs that expected 400.
    const expected400 = m.text().includes('400') && (m.location()?.url ?? '').includes('/api/me/delete');
    if (m.type() === 'error' && !m.text().includes('401') && !expected400) errors.push(m.text());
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
    await page.getByRole('button', { name: 'Okay', exact: true }).click();
    await page.getByText('Thanks. Forecast updated.').waitFor();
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

  await step('check in', async () => {
    await page.getByRole('link', { name: 'Check in' }).first().click();
    await page.waitForURL('**/checkin');
    await page.getByRole('main').getByText(hungerNote).waitFor();
    await page.getByRole('link', { name: 'Find support' }).waitFor();
    await page.getByRole('button', { name: 'Level 7' }).click();
    await page.getByRole('button', { name: 'Stressed after work' }).click();
    await page.screenshot({ path: `${out}/checkin-phone.png` });
    await page.getByRole('button', { name: 'Log it' }).click();
    await page.waitForURL('**/today');
    await page.getByText('Logged. Your forecast just updated.').waitFor();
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

  await step('a mid-zone notification opens the check-in straight away', async () => {
    // Tapping a "Halfway through" notification opens /checkin on a fresh load of the app.
    await page.goto(`${base}/checkin`);
    await page.getByRole('button', { name: 'Level 4' }).click();
    await page.getByRole('button', { name: 'Log it' }).click();
    await page.waitForURL('**/today');
    await page.getByText('Logged. Your forecast just updated.').waitFor();
  });

  await step('notifications are offered, and the worker shows a pushed nudge', async () => {
    await page.getByRole('button', { name: 'Turn on notifications' }).waitFor();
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
        if (await p.locator('leaf-border svg').count()) throw new Error('a vine stayed on the screen');
        const words = await p.locator('main').innerText();
        if (/danger|at risk/i.test(words)) throw new Error(`${route} still says "danger" or "at risk"`);
        if (route === 'insights') await p.getByRole('link', { name: 'Find support' }).waitFor();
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
      if (reducedMotion === 'reduce' && await p.evaluate(() => document.querySelectorAll('leaf-border svg').length)) throw new Error('a vine grew with reduced motion on');
      await settled(p);
      await p.getByRole('link', { name: 'Insights' }).click();
      await p.waitForURL('**/insights');
      const turning = await p.locator('.turn-edge').count();
      if (reducedMotion === 'reduce' ? turning : !turning) throw new Error(`page turn with ${reducedMotion}: ${turning}`);
      await p.getByRole('heading', { name: 'How it learns you' }).waitFor();
      await settled(p);
      if (await p.locator('.turn-edge, .turn-stage > *').count()) throw new Error('the page turn left something behind');
      await c.close();
    }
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
