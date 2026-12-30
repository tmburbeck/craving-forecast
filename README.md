# Salus

[![CI](https://github.com/tmburbeck/craving-forecast/actions/workflows/ci.yml/badge.svg)](https://github.com/tmburbeck/craving-forecast/actions/workflows/ci.yml)
![Backend: Rust (Axum + SQLx)](https://img.shields.io/badge/backend-Rust%20(Axum%20%2B%20SQLx)-DEA584?logo=rust&logoColor=1E2A24)
![Frontend: Svelte + Vite + TypeScript](https://img.shields.io/badge/frontend-Svelte%20%2B%20Vite%20%2B%20TypeScript-FF3E00?logo=svelte&logoColor=white)
![Database: Supabase Postgres](https://img.shields.io/badge/database-Supabase%20Postgres-3ECF8E?logo=supabase&logoColor=1E2A24)

A hunger and craving forecaster for people who are tired of counting and tracking, named for the Roman goddess of health and well-being. Instead of logging food, users rate their hunger or craving (1–10) and tag the context. The app learns their personal "craving windows" and sends a nudge 30 minutes before each one, matched to the trigger: something to eat or something to do, and always to eat if they're hungry. In the evening, a short checkout asks when cravings showed up and how hungry or full they feel, and those answers help personalize the forecast.

**Use it:** https://salus-tmburbeck.pages.dev works on phones, iPads and computers. On an iPhone or Android phone, open it in your browser and choose **Add to Home Screen** to install it as a PWA with Web Push notifications. It has a [Help & FAQ](https://salus-tmburbeck.pages.dev/help), a [privacy policy](https://salus-tmburbeck.pages.dev/privacy) and a [Find support](https://salus-tmburbeck.pages.dev/support) page.

## Preview

[![Salus refreshed UI & Rust backend preview](https://github.com/tmburbeck/craving-forecast/blob/screenshots/preview/salus-preview.gif?raw=true)](https://github.com/tmburbeck/craving-forecast/raw/screenshots/preview/salus-preview.mp4)

*Inline preview built from live Playwright screenshots running against the Rust API — [watch or download the full 1080p MP4](https://github.com/tmburbeck/craving-forecast/raw/screenshots/preview/salus-preview.mp4).*

## Screens

Taken automatically by the web walk-through in CI on every merge to `main` (against the Rust server container); pull requests get their own set as a comment.

| Phone | iPad | Desktop |
| --- | --- | --- |
| <img src="https://github.com/tmburbeck/craving-forecast/blob/screenshots/main/today-phone.png?raw=true" width="220" alt="Today on a phone"> | <img src="https://github.com/tmburbeck/craving-forecast/blob/screenshots/main/today-ipad.png?raw=true" width="280" alt="Today on an iPad"> | <img src="https://github.com/tmburbeck/craving-forecast/blob/screenshots/main/today-desktop.png?raw=true" width="400" alt="Today on a desktop"> |
| <img src="https://github.com/tmburbeck/craving-forecast/blob/screenshots/main/insights-phone.png?raw=true" width="220" alt="Insights on a phone"> | <img src="https://github.com/tmburbeck/craving-forecast/blob/screenshots/main/insights-ipad.png?raw=true" width="280" alt="Insights on an iPad"> | <img src="https://github.com/tmburbeck/craving-forecast/blob/screenshots/main/insights-desktop.png?raw=true" width="400" alt="Insights on a desktop"> |

## How this was built

Salus is a **Rust + Svelte/Vite/TypeScript PWA**: the forecasting engine and HTTP API live in Rust (`crates/salus-core` and `crates/salus-api` on `axum` + `sqlx` + `tokio`), and the installable web app lives in `web/` (Svelte 5, Vite, TypeScript, ~91 kB gzipped JS) deployed to Cloudflare Pages. Originally prototyped in .NET, it was fully refactored to Rust and Svelte/Vite while keeping 100% compatibility with existing Supabase accounts, sessions, and password hashes.

**What I decided**
- **The product:** the forecasting idea, the name (Salus, the Roman goddess of health), the calm Garden and Ocean looks, and a longer, warmer welcome screen.
- **The architecture:** moving the entire stack to a lean Rust backend (`crates/salus-api` + `crates/salus-core`, 4-stage `cargo-chef` `Dockerfile`) and a fast Svelte + Vite + TypeScript PWA (`web/`) while preserving drop-in compatibility with existing Supabase accounts.
- **The priorities:** an installable responsive web app instead of app-store friction, password reset first (the most common support headache), then account deletion, notifications that ask for feedback, and a privacy policy.
- **The trade-offs:** a contact form instead of publishing an email address, no custom domain for a portfolio project, and leaving harmless test data rather than building admin tools to remove it.
- **The cloud setup:** creating the Cloudflare, Render and Supabase accounts and keeping every secret in their settings and on GitHub, never in the code or the chat.

**What the AI did, with me reviewing**
- Built the pure-Rust forecasting engine (`crates/salus-core`) and HTTP API (`crates/salus-api` on `axum` + `sqlx`) with compatibility for the existing Supabase `salus` schema, PBKDF2 password hashes, saved JSON account formats, Supabase pooler resilience, and pure-Rust RFC 8291/8292 Web Push.
- Built the Svelte 5 + Vite + TypeScript PWA (`web/`) with the WebGL painted garden, Ocean look, Vesta companion, weekly story, GLP-1 mode, and accessibility & reading-comfort refinements.
- Wrote the test suites (Rust workspace core, wording/daily-tip guardrails, and API integration tests; Svelte/TypeScript typechecking; Cloudflare proxy tests) and a Playwright browser walk-through that exercises sign-up, quiz, check-in, Vesta, Ocean look, password reset, backup/restore, and account deletion against the live Rust Docker container on every PR.
- Set up CI that tests Rust and TypeScript, builds the `cargo-chef` Docker container with Buildx cache, runs the Playwright walk-through and Postgres backup/restore verification, posts phone/iPad/desktop screenshots on each pull request, and deploys to Cloudflare Pages and Render on merge to `main`.

**Timeline:** initial prototype in November 2026, moved to Cloudflare/Render/Supabase in December 2026, and refactored onto pure Rust + Svelte/Vite/TypeScript in late December 2026. The pull request history shows each step.

## How the prediction works

| Layer | When it leads | What it does |
|---|---|---|
| **1. Archetypes** | Day 1 | A 9-question, ~60 second quiz scores six rule-based archetypes (Afternoon dip, Late-evening wind-down, After-work unwind, Hunger later in the day, Quiet time at home, Weekends). Each one adds craving windows based on the user's own wake time, bedtime and shift. |
| **2. Daily context** | Days 2–7 | Daily signals adjust each day: a one-tap morning sleep check, activity, back-to-back meetings, plus Friday-evening and Sunday-afternoon rules. Poor sleep raises the forecast across the whole day. |
| **3. Bayesian personalization** | Day 7 onward | Each hour blends baseline and personal data: `risk = (1 − w) · baseline + w · personal`, where `w = ceiling(day) × n / (n + 2)`. The ceiling is 0% on day 1, 50% on day 7 and 100% on day 14. The `n / (n + 2)` term is confidence weighting: an hour only moves to personal data once it has enough check-ins. |

**The evening checkout.** Once a day, the user taps the times of day when cravings showed up. A window in a picked part of the day counts as right, and one that ended in an unpicked part counts as missed. Every rule covering that window has a trust score, modeled as Beta(3 + accurate, 1 + 1.5 × missed). Misses count more because they carry more information. A rule whose trust drops below 40% is phased out. Answers also become weighted check-ins (×3 for a confirmed craving, ×2 for a miss), so the personal layer learns faster than it would from routine check-ins alone.

## Projects

```
crates/salus-core   Pure Rust engine (zero I/O): archetypes, context signals, blending, zones,
                    nudges, feedback, GLP-1, weekly story, curated daily tips, wording guardrails.
crates/salus-api    Rust HTTP API (axum + sqlx + pure-Rust Web Push RFC 8291/8292), Supabase
                    Postgres + local SQLite storage, Brevo email, Vesta companion, alert mailer.
web                 Svelte 5 + Vite + TypeScript PWA for phone, iPad and desktop (installable to
                    the home screen), with WebGL painted garden, Ocean look and Web Push.
cloudflare          Builds and serves the web app from Cloudflare Pages and proxies /api to the API.
tests/e2e           Playwright walk-through of the web app; also takes the CI screenshots.
```

## Run it

**Rust backend (`crates/salus-api` + `crates/salus-core`):**

```bash
cargo test --workspace                 # core, wording/daily-tip guardrails & API integration tests
cargo run --bin salus-api              # API at http://localhost:5077 (SQLite salus.db)
```

**Svelte + Vite + TypeScript PWA (`web/`):**

Requires Node 22.

```bash
cd web
npm ci
npm run check                          # svelte-check + TypeScript strict typecheck
npm run dev                            # dev server at http://localhost:5173 (proxies /api -> 127.0.0.1:5077)
```

For a production build served directly by the Rust server, run `cd web && npm run build` and start the API with `STATIC_DIR=web/dist cargo run --bin salus-api`, or build the Cloudflare Pages bundle with `bash cloudflare/build.sh https://your-site.pages.dev`.

The Rust API reads its configuration from environment variables (`ConnectionStrings__Salus`, `Proxy__Key`, `Email__BrevoApiKey`, `Email__Sender`, `Contact__ForwardTo`, `Premium__Testers`, `PORT`, etc.).

**End-to-end Playwright walk-through:**

From `tests/e2e` (with Node 22): `npm ci`, `npx playwright install chromium`, then `node walkthrough.mjs http://127.0.0.1:8788 shots`. It skips the password-reset step unless the server writes its emails to a folder: start the server with `Email__PickupDirectory` set to that folder, and the walk-through with `MAIL_DIR` set to the same one. It skips Vesta unless `VESTA_EMAIL` is set to an address that the server has in `Premium__Testers`.

## Hosting

Everything runs on free plans:

| Piece | Where | Set up by |
|---|---|---|
| Web app | Cloudflare Pages, which also passes `/api` on to the server | CI, on every merge to `main` |
| Server | Render, from the `Dockerfile` | `render.yaml`; Render deploys `main` once its checks pass |
| Database | Supabase (Postgres) | The server creates its tables, in a schema called `salus` |
| Email | Brevo | Optional; without it, password resets and the contact form are off |

**1. Database.** Create a Supabase project in a US West region. Under **Connect**, copy the **Session pooler** address (`postgresql://...`) and fill in the database password.

**2. Server.** In Render, choose **New → Blueprint** and pick this repository. It asks for:

| Name | Value |
|---|---|
| `ConnectionStrings__Salus` | The Supabase address |
| `Proxy__Key` | A long random string, so sign-in limits count each visitor separately |
| `Email__BrevoApiKey`, `Email__Sender` | A Brevo API key (not an SMTP key) and a sender address verified there, or empty |
| `Contact__ForwardTo` | The inbox for contact-form messages, or empty |
| `Premium__Testers` | Emails of accounts that try Premium features early, separated by commas, or empty |

**3. Web app.** In the GitHub repository, under Settings → Secrets and variables → Actions, add these and re-run CI on `main`:

| Kind | Name | Value |
|---|---|---|
| Secret | `CLOUDFLARE_ACCOUNT_ID` | From the Cloudflare dashboard |
| Secret | `CLOUDFLARE_API_TOKEN` | A token that can edit Cloudflare Pages |
| Secret | `PROXY_KEY` | The same value as `Proxy__Key` |
| Variable | `CLOUDFLARE_PAGES_PROJECT` | The project name, such as `salus-tmburbeck` |
| Variable | `API_ORIGIN` | Only if Render's address isn't the one in `cloudflare/wrangler.toml` |
| Variable | `WEB_ADDRESS` | Only if the site's address isn't `https://<project>.pages.dev` |

### Alerts

- **When the server logs an error,** it emails `Contact__ForwardTo`, or `Alerts__To` if that's set: within a minute of the first, then at most once an hour. The email holds the wording from the code and the kind of error, never anything about a person. It needs the email settings above.
- **When Salus doesn't answer, or can't send email,** `uptime.yml` opens an issue here, which GitHub emails to the repository's owner, and closes it once that's fixed. It's set to look every half hour, but GitHub often starts it hours apart. GitHub also pauses scheduled workflows in a public repository after 60 days without activity. If that happens, turn it back on under Actions.
- **If emails don't arrive,** open `/api/health/email` on the live site. It asks Brevo and says what's wrong; the server's log has Brevo's own words. When Brevo refuses the server's address, allow it under Settings → Security → Authorized IPs in Brevo.

### Backups

Supabase's free plan makes no automatic backups. `backup.yml` makes one every night: it copies the database, restores the copy into an empty one to prove it works, and locks it with a passphrase. It runs from a private repository of yours, because files kept by this one are public. Backups are deleted after 30 days, which the privacy policy promises.

**To set it up:**

1. On GitHub, create a **private** repository, such as `salus-backups`.
2. In its Settings → Secrets and variables → Actions, add `DATABASE` (the address in `ConnectionStrings__Salus`) and `PASSPHRASE` (a new one, 20 characters or more). Keep the passphrase in a password manager too: without it, no backup can be opened.
3. Add this as `.github/workflows/backup.yml`, then choose **Actions → Back up Salus → Run workflow** to make the first one. GitHub emails you if a night fails.

```yaml
name: Back up Salus
on:
  schedule:
    - cron: '20 9 * * *'
  workflow_dispatch:
    inputs:
      restore-run:
        description: To restore, the number at the end of a backup run's address
permissions:
  contents: read
  actions: read
jobs:
  salus:
    uses: tmburbeck/craving-forecast/.github/workflows/backup.yml@main
    with:
      restore-run: ${{ inputs.restore-run || '' }}
    secrets:
      DATABASE: ${{ secrets.DATABASE }}
      PASSPHRASE: ${{ secrets.PASSPHRASE }}
      RESTORE_DATABASE: ${{ secrets.RESTORE_DATABASE }}
```

**To restore,** create a new Supabase project and save its address as the secret `RESTORE_DATABASE`. Run the workflow with the number of the backup's run, then set `ConnectionStrings__Salus` in Render to the new address. A restore never writes to a database that already holds Salus, so the live one can't be overwritten.

## Endpoints

Everything under `/api/me` needs a signed-in user (the web app uses the `salus.auth` cookie from `/api/auth/login?useCookies=true`; API clients may also send `Authorization: Bearer <accessToken>`) and only ever touches that user's data.

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/health`, `/api/health/database`, `/api/health/email` | Whether the server is up, its database answers, and email can go out (or what stops it). No sign-in |
| GET | `/api/daily-tip?date=` | Curated daily tip with evidence level and HTTPS source URL. No sign-in |
| POST | `/api/auth/register` | Create an account (email + password of 10+ characters) |
| POST | `/api/auth/login` | Sign in → `accessToken` (1 hour) + `refreshToken` (or `salus.auth` cookie) |
| POST | `/api/auth/refresh` | Swap a refresh token for new tokens |
| POST | `/api/auth/logout` | End a web (cookie) session |
| POST | `/api/auth/forgot` | Email a password-reset link (same answer whether or not the account exists) |
| POST | `/api/auth/reset` | Set a new password with the emailed code |
| GET | `/api/me` | Signed-in email, and whether the quiz is done |
| POST | `/api/me/profile` | Onboarding quiz → day-1 forecast (once per account) |
| GET, PUT | `/api/me/profile` | Reads the quiz answers and go-tos, or changes the answers. What was learned stays, except about windows whose hours change |
| PUT | `/api/me/time-zone` | Moves the account to the `timeZoneId` a device is in. Earlier check-ins keep the hour they had where they happened |
| PUT | `/api/me/go-tos` | Someone's own `foods` and `activities`, up to 10 each, suggested before Salus's ideas |
| PUT | `/api/me/notifications` | `headsUps` and `checkout` on or off, and `paused` for a day. The same on every device |
| GET | `/api/me/forecast?date=` | Hourly risk, zones, archetypes, factors, rule trust, next nudge |
| PUT | `/api/me/context/{date}` | Sleep / meetings / activity (only fields you send change) |
| POST | `/api/me/checkins` | 1–10 rating with optional context tags, cues and a feeling. Feelings and a growling stomach are kept only with permission |
| GET | `/api/me/asks` | Whether answers may be kept, and the follow-up to ask now |
| PUT | `/api/me/keep-answers` | `keep`: true or false. False erases what was kept |
| PUT, DELETE | `/api/me/glp` | Turns the optional GLP-1 mode on with a `stage`, or changes it. DELETE turns it off and erases it |
| PUT | `/api/me/glp/meals` | The `hours` for meal reminders, up to 6 |
| POST | `/api/me/glp/comfort` | How eating feels: `Fine`, `Nauseous`, `TooFull`, `HardToEat` or `Passed` |
| POST | `/api/me/glp/same` | Nothing has changed with the medicine |
| POST | `/api/me/hunger` | `Yes`, `No` or `NotSure`. This and the next three answer 409 without permission |
| POST | `/api/me/fullness` | How the body feels, from `VeryHungry` to `TooFull`, or `NotSure` or `Passed`, with its `moment`: `Anytime` or `EndOfDay` |
| POST | `/api/me/loops` | The choice after the wave: `Ate`, `Waited` or `Skipped`, with an optional 1–10 `level` |
| POST | `/api/me/loops/{id}/follow-up` | How it felt, or how the craving is now |
| POST | `/api/me/loops/{id}/helped` | What helped, after a follow-up that went well: one of the listed answers (`help`) or a go-to activity (`own`) |
| POST | `/api/me/checkout` | The evening checkout: the `parts` of the day when cravings showed up, or `passed`, with its `date` |
| GET | `/api/me/week` | The weekly look back: a few slides about the last full week, or none when it holds too few answers |
| PUT | `/api/me/week/experiment` | Takes on the last slide's idea for a week (`try`), or lets it go. The next story says what changed |
| GET | `/api/me/vesta` | Premium only: the chat with Vesta that fits the time of day, with every line and reply |
| PUT | `/api/me/look` | Premium only: `Garden` or `Ocean`. The look worn comes back with `/asks` |
| POST | `/api/me/vesta/typed` | Premium only: Vesta's answer to a typed food or anything else. The text isn't kept |
| GET | `/api/me/nudges?days=7` | Upcoming nudges |
| GET | `/api/push/public-key` | VAPID public key for Web Push |
| POST | `/api/me/push/subscriptions` | Save this browser's push subscription |
| POST | `/api/me/push/unsubscribe` | Stop notifications on this browser |
| POST | `/api/me/push/test` | Send a test notification to every device |
| GET | `/api/me/export` | Everything kept about the person, as a JSON file |
| POST | `/api/me/password` | Changes the password (`currentPassword`, `newPassword`) and ends every other session |
| POST | `/api/me/delete` | Delete the account and all its data (password required) |
| POST | `/api/contact` | Contact form: forwards a message to the owner's inbox |

## Design notes

- **A day has three small parts:** one tap about sleep, a heads-up 30 minutes before each craving window (a "zone" in the code), and an evening checkout: when cravings showed up, by time of day, then hunger and fullness. The checkout sends one notification, an hour before bed and never after 10:30 PM (except for someone who's up at night), unless it's already done. Each kind can be turned off or paused for a day.
- **Notifications reach the PWA via Web Push.** The Rust API keeps each browser's subscription and, once a minute, pushes whatever is due (catching up on any missed in the last 20 minutes, each sent once). It uses RFC 8291 (`aes128gcm`) and RFC 8292 (VAPID) in pure Rust, which Apple requires; on iPhone and iPad, notifications work once Salus is added to the Home Screen (iOS 16.4+). The VAPID keys are generated on first use and stored in the database. On Render's free plan the server visits its own address every 10 minutes so it doesn't sleep through a nudge.
- **A day follows the person, not the calendar.** Someone who wakes at noon or later counts as up at night: their windows past midnight, checkout and sleep question move with them, and patterns get names that fit any hour (`NightNames`).
- **Sleep shows as a dot and a word**, never hours: Rested, A bit short or Short.
- **Vesta** is a warm companion for accounts with Premium; the server refuses everyone else, and the web app shows them nothing. Her chats and typed-food replies live in `crates/salus-api/src/vesta.rs` and are filled in from what the person already told Salus; no AI service is involved. An account has Premium when its saved state says so or its email is in `Premium__Testers`.
- **The painted garden.** `web/public/js/painted.js` paints the garden: hills under a sky that follows the hour, the craving flower, vines, leaves and clouds, the place where Vesta stands, and the weekly story, whose hills rise and sink from one slide to the next. When someone rides the wave, the flower's petals leave and its heart rises as the sun over breathing water. It needs WebGL and the textures in `web/public/art/`; without them the plain picture in `garden.css` and the drawn vines in `garden.js` show instead. Everything but the breathing water settles within a few seconds, and is still from the start with reduced motion. The ocean look is drawn in SVG, so `web/src/lib/presentation/storyArt.ts` gives the weekly story's hills both ways.
- **Looks.** Salus is drawn as a garden, or as an ocean for accounts with Premium (`/api/me/look`; the server refuses everyone else). `web/public/css/theme.css` and `web/public/css/ocean.css` give the same CSS custom properties different colors and textures, and `web/src/lib/presentation/looks.ts` holds the ocean shapes: swells for hills, and a boat that sits on the hour being looked at. The account keeps the choice and each browser remembers it in `localStorage` so the right look is applied before first paint.
- **Today says little until asked.** Below the hills there's one small question at most, then single lines that open in place, one at a time (`web/src/components/shared/Fold.svelte`). Something new for Today is another line, not another card.
- **Daily tips** are a curated list of 31 tips in `crates/salus-core/src/daily_tips.rs` served via `GET /api/daily-tip`, each written from the HTTPS source it links to. The rules for adding one are at the top of that file, and `crates/salus-core/tests/wording_and_tips_tests.rs` enforces them.
- **Rust API & Supabase compatibility.** `crates/salus-api` (`Dockerfile`, 4-stage `cargo-chef` build) verifies and hashes passwords using the PBKDF2 v2/v3 format for seamless account compatibility, uses the `salus` Postgres schema (and matching SQLite tables in development), hardens `sqlx` Postgres pooling for Supabase (`statement_cache_capacity(0)`, `test_before_acquire(true)`, short idle/lifetime caps, plus transient retry in the nudge dispatcher), and implements Web Push (`aes128gcm` + VAPID) in pure Rust.
- **Accessibility, reading comfort & slow wake-up.** `web/index.html` and `web/public/css/app.css` include a keyboard jump-to-content link using theme tokens, `:focus-visible` outlines, reduced-motion instant intro dismissal, a calm wake-up note if loading takes more than 5 seconds (e.g., while Render's free tier wakes up), softer hairline borders and diffused card shadows, subtle frosted floating navigation, airy body line-height (`1.55`), and a `65ch` reading measure on longer policy/FAQ text.
- **Accounts** use PBKDF2 password hashes: passwords of 10+ characters, lockout after 5 failed attempts, and 10 sign-in requests a minute per address. Token signing keys are kept in the database, so a restart or backup restore doesn't sign anyone out.
- **Password reset** (`/api/auth/forgot`, `/api/auth/reset`) emails a link that works once, for an hour, and also clears a lockout. The answer never reveals whether an account exists, and the link always uses `App__WebAddress`, never the request's Host header. Email goes through Brevo when `Email__BrevoApiKey` and `Email__Sender` are set; with `Email__PickupDirectory` it's written to a folder instead (the walk-through reads it from there); with neither, nothing is sent.
- **Deleting an account** (`/api/me/delete`) asks for the password again, then erases the account, its forecast state and its push subscriptions. Every `/api/me` request checks the account still exists, so tokens held by other devices stop working at once.
- **The contact form** (`/api/contact`) emails each message to `Contact__ForwardTo`, a private server setting, with Reply-To set to the writer, so no address appears on the site. It allows 3 messages an hour per address, has a hidden field that catches bots, and refuses header-injection attempts.
- **Storage** holds accounts and each user's forecast state as JSON. `ConnectionStrings__Salus` picks the database: a `postgresql://` address for Postgres (live, `salus` schema), or a SQLite file (development, default `salus.db`). `crates/salus-api/src/storage.rs` creates and validates the schema on startup.

## Next steps

- [x] Rust backend & forecasting core (`crates/salus-core` + `crates/salus-api`) with Supabase pooler resilience
- [x] Lightweight Svelte 5 + Vite + TypeScript PWA (`web/`) with `cargo-chef` Docker builds
- [x] Hosting with HTTPS (Cloudflare Pages, Render and Supabase, all free), deployed on every push to `main`
- [x] Password reset by email, account deletion, Help & FAQ, privacy policy and contact form
- [ ] Weekday vs weekend personal patterns (personal estimates are currently by hour of day only)
- [ ] Tune context factors per user the same way rule trust is tuned

Baseline rules describe general patterns and are not medical advice.

Salus doesn't screen anyone or lock anyone out. A Find support page is one tap away, and opening it isn't recorded. The wording rules are in [docs/step-1-plan.md](docs/step-1-plan.md), and `crates/salus-core/tests/wording_and_tips_tests.rs` checks the ones a test can.
