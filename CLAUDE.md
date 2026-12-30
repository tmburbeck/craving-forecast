# Commands
- Rust tests (core, wording/daily-tip guardrails, API): `cargo test --workspace`
- Wording & daily-tip guardrail tests only: `cargo test -p salus-core --test wording_and_tips_tests`
- Run Rust API locally: `cargo run --bin salus-api` (default `http://localhost:5077`, SQLite `salus.db`)
- Svelte/TypeScript typecheck & build: `cd web && npm ci && npm run check && npm run build`
- Svelte dev server: `cd web && npm run dev` (http://localhost:5173, proxies `/api` to `127.0.0.1:5077`)
- Cloudflare Pages build & proxy tests: `bash cloudflare/build.sh http://127.0.0.1:8788` and `node --test cloudflare/test/api.test.mjs`
- Browser walk-through: see "Run it" in README.md

# Before you commit
- Merging to `main` deploys the web app and server straight to the live site. Work on a branch, open a pull request, and leave the merge to the owner.
- This repository is public. Keep business plans, personal details and secrets out of it.
- Any database change must support both SQLite and Postgres (`salus` schema) in `crates/salus-api/src/storage.rs`.
- Saved accounts must keep loading. `crates/salus-api/tests/api_tests.rs` holds real earlier formats: add new ones, don't edit them.

# Wording
Salus is for people who are tired of counting and tracking. Keep it plain and warm, not medical.
- Hunger always means eat. Never offer a distraction, a delay or a limit in place of food.
- No calories, portions, weights, streaks, scores, or good and bad foods.
- Say "craving window" to people. `DangerZone` and `RiskLevel` (`'Danger'`) are code names only.
- Nobody is screened, labeled or locked out. Name a pattern by its time of day ("Afternoon dip"), not the person. Help is a link to `/support`, which records nothing.
- `crates/salus-core/tests/wording_and_tips_tests.rs` enforces what it can across Rust core, API, and `web/src/**/*.{svelte,ts}`. If it fails, change the words, not the test.

# Gotchas
- `crates/salus-core` has zero I/O or network dependencies and is the single source of truth for forecasting rules, archetypes, nudges, and curated daily tips (`GET /api/daily-tip`).
- Web colors, fonts and textures live only in `web/public/css/theme.css` (garden) and `web/public/css/ocean.css`. Screens and artwork use their names, so a new token goes in both (except the painted garden's own, marked in `theme.css`), and a new illustration needs a check in both looks.
- Svelte 5 strips trailing whitespace inside inline elements: use `{'Label: '}` when a screen-reader span must keep a trailing space before adjacent text.
- On Today, plants follow the time of day, never what someone did. Growth isn't a reward and nothing wilts.
