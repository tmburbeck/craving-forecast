# Salus

[![CI](https://github.com/tmburbeck/craving-forecast/actions/workflows/ci.yml/badge.svg)](https://github.com/tmburbeck/craving-forecast/actions/workflows/ci.yml)
![Backend: Rust (Axum + SQLx)](https://img.shields.io/badge/backend-Rust%20(Axum%20%2B%20SQLx)-DEA584?logo=rust&logoColor=1E2A24)
![Clients: Blazor Web & .NET MAUI](https://img.shields.io/badge/clients-Blazor%20Web%20%26%20.NET%20MAUI-512BD4?logo=dotnet&logoColor=white)
![Database: Supabase Postgres](https://img.shields.io/badge/database-Supabase%20Postgres-3ECF8E?logo=supabase&logoColor=1E2A24)

A hunger and craving forecaster for people who are tired of counting and tracking, named for the Roman goddess of health and well-being. (The code still uses the `CravingForecast` working name.) Instead of logging food, users rate their hunger or craving (1–10) and tag the context. The app learns their personal "craving windows" and sends a nudge 30 minutes before each one, matched to the trigger: something to eat or something to do, and always to eat if they're hungry. In the evening, a short checkout asks when cravings showed up and how hungry or full they feel, and those answers help personalize the forecast.

**Use it:** https://salus-tmburbeck.pages.dev works on phones, iPads and computers. On an iPhone, open it in Safari and choose **Share → Add to Home Screen** to use it like an app. It has a [Help & FAQ](https://salus-tmburbeck.pages.dev/help), a [privacy policy](https://salus-tmburbeck.pages.dev/privacy) and a [Find support](https://salus-tmburbeck.pages.dev/support) page.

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

Salus started as an AI-assisted .NET 10 prototype and was refactored onto a **Rust backend & forecasting engine** (`crates/salus-core` and `crates/salus-api` on `axum` + `sqlx` + `tokio`), while keeping the Blazor WebAssembly and .NET MAUI clients (and the 367 cross-check tests) intact so every existing account, session, and screen works seamlessly.

**What I decided**
- **The product:** the forecasting idea, the name (Salus, the Roman goddess of health), the calm Garden and Ocean looks, and a longer, warmer welcome screen.
- **The architecture:** refactoring the live API and forecasting engine into Rust (`Dockerfile`), while preserving drop-in compatibility with existing Supabase accounts, Blazor Web, and MAUI Mobile.
- **The priorities:** a responsive web app instead of an Apple Developer account, password reset first (the most common support headache), then account deletion, notifications that ask for feedback, and a privacy policy.
- **The trade-offs:** a contact form instead of publishing an email address, no custom domain for a portfolio project, and leaving harmless test data rather than building admin tools to remove it.
- **The cloud setup:** creating the Cloudflare, Render and Supabase accounts and keeping every secret in their settings and on GitHub, never in the code or the chat.

**What the AI did, with me reviewing**
- Refactored the domain engine and HTTP API into Rust (`crates/salus-core` and `crates/salus-api` on `axum` + `sqlx`) with full compatibility for the existing Supabase `salus` schema, ASP.NET Core Identity v2/v3 PBKDF2 password hashes, saved JSON account formats, Supabase pooler resilience, and pure-Rust RFC 8291/8292 Web Push.
- Built the Blazor WebAssembly web app, .NET MAUI phone/Windows app, and subtle eye-comfort & accessibility refinements across Garden and Ocean themes.
- Wrote the test suites (Rust workspace core + API tests, 367 .NET engine/wording/API tests, Cloudflare proxy tests) and a Playwright browser walk-through that exercises sign-up, quiz, check-in, Vesta, Ocean look, password reset, backup/restore, and account deletion against the live Rust Docker container on every PR.
- Set up CI that tests Rust and .NET, builds web/iPhone/Android/Windows apps, posts phone/iPad/desktop screenshots on each pull request, and deploys to Cloudflare Pages and Render on merge to `main`.

**Timeline:** initial prototype in November 2026, moved to Cloudflare/Render/Supabase in December 2026, and refactored the backend & forecasting core into Rust with UI/UX polish in late December 2026. The pull request history shows each step.

## How the prediction works

| Layer | When it leads | What it does |
|---|---|---|
| **1. Archetypes** | Day 1 | A 9-question, ~60 second quiz scores six rule-based archetypes (Afternoon dip, Late-evening wind-down, After-work unwind, Hunger later in the day, Quiet time at home, Weekends). Each one adds craving windows based on the user's own wake time, bedtime and shift. |
| **2. Daily context** | Days 2–7 | Passive signals adjust each day: sleep (HealthKit, Health Connect or a one-tap morning question), steps, back-to-back meetings from the calendar, plus Friday-evening and Sunday-afternoon rules. Poor sleep raises the forecast across the whole day. |
| **3. Bayesian personalization** | Day 7 onward | Each hour blends baseline and personal data: `risk = (1 − w) · baseline + w · personal`, where `w = ceiling(day) × n / (n + 2)`. The ceiling is 0% on day 1, 50% on day 7 and 100% on day 14. The `n / (n + 2)` term is confidence weighting: an hour only moves to personal data once it has enough check-ins. |

**The evening checkout.** Once a day, the user taps the times of day when cravings showed up. A window in a picked part of the day counts as right, and one that ended in an unpicked part counts as missed. Every rule covering that window has a trust score, modeled as Beta(3 + accurate, 1 + 1.5 × missed). Misses count more because they carry more information. A rule whose trust drops below 40% is phased out. Answers also become weighted check-ins (×3 for a confirmed craving, ×2 for a miss), so the personal layer learns faster than it would from routine check-ins alone.

## Projects

```
crates/salus-core            Pure Rust engine (zero I/O): archetypes, context signals, blending, zones, nudges, feedback, GLP-1, weekly story.
crates/salus-api             Rust HTTP API (axum + sqlx + pure-Rust Web Push RFC 8291/8292), compatible with the Supabase `salus` schema,
                             ASP.NET Core Identity v2/v3 password hashes, and all existing Web/Mobile endpoints.
src/CravingForecast.Core     Original pure .NET 10 engine (shared by Blazor Web and MAUI Mobile).
src/CravingForecast.Api      Original ASP.NET Core minimal API (kept alongside Dockerfile.dotnet as fallback).
src/CravingForecast.Web      Blazor WebAssembly web app for phone, iPad and desktop (installable to the home screen).
cloudflare                   Serves the web app from Cloudflare Pages and passes /api on to the server (see Hosting).
src/CravingForecast.Mobile   .NET MAUI app (iOS, Android, Windows): splash, welcome, quiz, Today/Insights tabs, check-ins,
                             HealthKit, Health Connect, calendar, scheduled nudges.
tests/CravingForecast.Tests  xUnit tests for the engine, presentation rules and API (367 tests).
tests/e2e                    Playwright walk-through of the web app; also takes the screenshots.
```

## Run it

**Rust backend (default in `Dockerfile`):**

```bash
cargo test --workspace                 # core + API integration tests
cargo run --bin salus-api              # API at http://localhost:5077 (SQLite salus.db)
```

Optional: set `STATIC_DIR` to serve the built web app directly from the Rust binary, or keep Cloudflare Pages in front of it. The Rust API reads the same environment variables as the .NET server (`ConnectionStrings__Salus`, `Proxy__Key`, `Email__BrevoApiKey`, `Email__Sender`, `Contact__ForwardTo`, `Premium__Testers`, `PORT`, etc.).

**.NET solution (web, mobile, legacy API):**

Requires the .NET 10 SDK (pinned in `global.json`).

```bash
dotnet test tests/CravingForecast.Tests
cd src/CravingForecast.Api && dotnet run           # legacy API and web app at http://localhost:5077
```

Open http://localhost:5077 for the web app, or `CravingForecast.Api.http` in Rider, Visual Studio or VS Code (REST Client extension) to call the API directly.

To run the browser walk-through against it (from `tests/e2e`, with Node 22): `npm ci`, `npx playwright install chromium`, then `node walkthrough.mjs http://localhost:5077 shots`. It skips the password-reset step unless the server writes its emails to a folder: start the server with `Email__PickupDirectory` set to that folder, and the walk-through with `MAIL_DIR` set to the same one. It skips Vesta unless `VESTA_EMAIL` is set to an address that the server has in `Premium__Testers`.

### Mobile

```bash
dotnet workload install maui
dotnet build src/CravingForecast.Mobile -f net10.0-android    # emulator calls the API at 10.0.2.2:5077
```

- **Android** pull requests that touch `Platforms/Android` also open the app in an emulator, where it asks for Health Connect and reads an example night.
- **iOS** can only be built on a Mac with Xcode. Pull requests that touch the phone app or `Core` do it on GitHub's Macs: they build the app, open it in the iPhone simulator and keep screenshots on the `screenshots` branch. Installing it on a real iPhone also needs an Apple Developer account, to sign it.
- **The app talks to the hosted API** by default. To use an API running on your own computer instead, set `SALUS_API_URL` before starting the app (PowerShell: `$env:SALUS_API_URL = "http://localhost:5077/"`). An Android emulator reaches your computer at `http://10.0.2.2:5077/`; a USB phone uses `http://localhost:5077/` after `adb reverse tcp:5077 tcp:5077`.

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

Everything under `/api/me` needs a signed-in user (the apps send `Authorization: Bearer <accessToken>`; the web app uses the `salus.auth` cookie from `/api/auth/login?useCookies=true`) and only ever touches that user's data.

| Method | Path | Purpose |
|---|---|---|
| GET | `/api/health`, `/api/health/database`, `/api/health/email` | Whether the server is up, its database answers, and email can go out (or what stops it). No sign-in |
| POST | `/api/auth/register` | Create an account (email + password of 10+ characters) |
| POST | `/api/auth/login` | Sign in → `accessToken` (1 hour) + `refreshToken` |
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
| GET | `/api/me/nudges?days=7` | Upcoming nudges for the phone to schedule |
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
- **They reach the web app as Web Push notifications.** The API keeps each device's subscription and, once a minute, pushes whatever is due (catching up on any missed in the last 20 minutes, each sent once). It uses the current standard (RFC 8291 `aes128gcm`, RFC 8292 VAPID), which Apple requires; on iPhone and iPad, notifications work once Salus is added to the Home Screen (iOS 16.4+). The VAPID keys are made on first use and stored in the database. On Render's free plan the server visits its own address every 10 minutes so it doesn't sleep through a nudge.
- **In the MAUI app, nudges are local notifications** scheduled on the device from `/nudges`, so they fire when the app is closed and no APNs or FCM server is needed. The app reschedules after each sync, check-in or evening checkout. The checkout's times come with `/asks`, a week ahead. iOS allows 64 pending notifications per app, which is plenty for the week it schedules ahead.
- **A day follows the person, not the calendar.** Someone who wakes at noon or later counts as up at night: their windows past midnight, checkout and sleep question move with them, and patterns get names that fit any hour (`NightNames`).
- **Health data stays coarse.** The phone sends only `Poor / Ok / Good` and `Low / Normal / High`, never raw sleep or step counts. Calendar event details never leave the device; only a back-to-back yes/no is sent. Apple Health or Health Connect, the calendar and notifications are each off until someone turns them on, and the phone's own permission prompt comes only after that tap.
- **Sleep shows as a dot and a word**, never hours: Rested, A bit short or Short. Time asleep from a phone is sorted by the 2015 consensus of US sleep researchers: 7 hours or more, between 6 and 7, and 6 or fewer.
- **Vesta** is a warm companion for accounts with Premium; the server refuses everyone else, and the apps show them nothing. Her chats are written ahead of time in `Api/VestaChats.cs` and filled in from what the person already told Salus; no AI service is involved. `Api/VestaFoods.cs` answers what people type. An account has Premium when its saved state says so or its email is in `Premium__Testers`.
- **The painted garden.** `js/painted.js` paints the web app's garden: hills under a sky that follows the hour, the craving flower, vines, leaves and clouds, the place where Vesta stands, and the weekly story, whose hills rise and sink from one slide to the next. When someone rides the wave, the flower's petals leave and its heart rises as the sun over breathing water. It needs WebGL and the pictures in `art/`; without them the plain picture in `garden.css` and the drawn vines in `garden.js` show instead. Everything but the breathing water settles within a few seconds, and is still from the start with reduced motion. The ocean look is still drawn, so `StoryArt` gives the weekly story's hills both ways. The phone app shows the same garden from pictures the painter made ahead of time (`PaintedGarden.cs`, `PaintedFlower.cs`, `PaintedSea` in `SeaView.cs`, `Vines.cs`): the flower is one picture for every half level, and the water six pictures blended into each other. There's nothing to set up, and phones that reduce movement get no vines, no leaving petals and still water. After changing the painter, its pictures or its colors, run `node tools/paint-phone.mjs` to make the phone's pictures again (after `npm ci` in `tests/e2e`).
- **Looks.** Salus is drawn as a garden, or as an ocean for accounts with Premium (`/api/me/look`; the server refuses everyone else). `theme.css` and `ocean.css` give the same names different colors and textures, and `Core/Looks.cs` holds the shapes only the ocean has: swells for hills, and a boat that sits on the hour being looked at. The account keeps the choice and each browser remembers it, so the right look is there before the app has loaded. The phone app wears the same look: `Theme` in `Pages/UI.cs` holds both sets of colors, and the main screen is drawn again when the look changes.
- **Today says little until asked.** Below the hills there's one small question at most, then single lines that open in place, one at a time (`Fold.razor` on the web, `Fold` in `TodayView.cs` on the phone). Something new for Today is another line, not another card.
- **Daily tips** are a fixed list in `Core/DailyTips.cs`, each written from the source it links to. The rules for adding one are at the top of that file, and `DailyTipTests` checks the ones a test can.
- **Health Connect (Android)** needs Android 14 or later, where it is part of the phone (`HealthConnectSignals.cs`). Older phones keep the morning sleep tap. Before a release on Google Play, its health apps form has to say why Salus reads sleep and steps.
- **Rust API & Supabase compatibility.** `crates/salus-api` (`Dockerfile`) is the default backend deployed to Render (`Dockerfile.dotnet` preserves the legacy .NET server as a fallback). It verifies and hashes passwords using the ASP.NET Core Identity v2/v3 PBKDF2 format, uses the exact `salus` Postgres schema (and SQLite table names), preserves `SavedAccountTests` JSON snapshots, hardens `sqlx` Postgres pooling for Supabase (`statement_cache_capacity(0)`, `test_before_acquire(true)`, short idle/lifetime caps, plus transient retry in the nudge dispatcher), and implements Web Push (`aes128gcm` + VAPID) in pure Rust.
- **Accessibility, reading comfort & slow wake-up.** `index.html` and `app.css` include a keyboard jump-to-content link using theme tokens, `:focus-visible` outlines, reduced-motion instant intro dismissal, a calm wake-up note if loading takes more than 5 seconds (e.g., while Render's free tier wakes up), softer hairline borders and diffused card shadows, subtle frosted floating navigation, slightly airier body line-height (`1.55`), and a `65ch` reading measure on longer policy/FAQ text.
- **Accounts** use ASP.NET Core Identity v2/v3 PBKDF2 hashes: passwords of 10+ characters, lockout after 5 failed attempts, and 10 sign-in requests a minute per address. Token signing keys are kept in the database, so a restart or backup restore doesn't sign anyone out.
- **Password reset** (`/api/auth/forgot`, `/api/auth/reset`) emails a link that works once, for an hour, and also clears a lockout. The answer never reveals whether an account exists, and the link always uses `App:BaseUrl`, never the request's Host header. Email goes through Brevo when `Email:BrevoApiKey` and `Email:Sender` are set; with `Email:PickupDirectory` it's written to a folder instead (the walk-through reads it from there); with neither, nothing is sent.
- **Deleting an account** (`/api/me/delete`) asks for the password again, then erases the account, its forecast state and its push subscriptions. Every `/api/me` request checks the account still exists, so tokens held by other devices stop working at once.
- **The contact form** (`/api/contact`) emails each message to `Contact:ForwardTo`, a private server setting, with Reply-To set to the writer, so no address appears on the site. It allows 3 messages an hour per address, has a hidden field that catches bots, and refuses header-injection attempts.
- **Storage** holds accounts and each user's forecast state as JSON. `ConnectionStrings:Salus` picks the database: a `postgresql://` address for Postgres (live, `salus` schema), or a SQLite file (development, default `salus.db`). The Rust API (`crates/salus-api/src/storage.rs`) creates and validates the exact schema on startup; the legacy .NET server keeps matching EF Core migrations (`Migrations/` and `Migrations/Postgres/`). Set `SALUS_TEST_POSTGRES=postgresql://user:password@host:port` to run the .NET tests on Postgres.

## Next steps

- [x] Rust backend & forecasting core (`crates/salus-core` + `crates/salus-api`) with Supabase pooler resilience
- [x] Hosting with HTTPS (Cloudflare Pages, Render and Supabase, all free), deployed on every push to `main`
- [x] Password reset by email, account deletion, Help & FAQ, privacy policy and contact form
- [ ] Before any store release: the name "Salus" is crowded in health apps and trademarks, so the store listing would need a more distinctive name. The app ID is already `com.tmburbeck.salus`.
- [ ] Health Connect on a real Android phone with a watch or sleep app sending it data (so far: an emulator with an example night)
- [ ] Weekday vs weekend personal patterns (personal estimates are currently by hour of day only)
- [ ] Tune context factors per user the same way rule trust is tuned

Baseline rules describe general patterns and are not medical advice.

Salus doesn't screen anyone or lock anyone out. A Find support page is one tap away, and opening it isn't recorded. The wording rules are in [docs/step-1-plan.md](docs/step-1-plan.md), and `WordingTests` checks the ones a test can.
