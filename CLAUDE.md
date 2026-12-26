# Commands
- All tests: `dotnet test tests/CravingForecast.Tests`
- One test class: `dotnet test tests/CravingForecast.Tests --filter "FullyQualifiedName~WordingTests"`
- The same tests on Postgres, which the live site uses: set `SALUS_TEST_POSTGRES=postgresql://user:password@host:port`. Use a local server, never the live one: the tests create and drop databases
- Browser walk-through: see "Run it" in README.md

# Before you commit
- Merging to `main` deploys the web app and server straight to the live site. Work on a branch, open a pull request, and leave the merge to the owner.
- This repository is public. Keep business plans, personal details and secrets out of it.
- A database change needs two migrations, SQLite and Postgres. The commands are under "Storage" in README.md.
- Saved accounts must keep loading. `SavedAccountTests` holds a real earlier format: add new ones, don't edit it.

# Wording
Salus is for people who are tired of counting and tracking. Keep it plain and warm, not medical.
- Hunger always means eat. Never offer a distraction, a delay or a limit in place of food.
- No calories, portions, weights, streaks, scores, or good and bad foods.
- Say "craving window" to people. `DangerZone` and `RiskLevel.Danger` are code names only.
- Nobody is screened, labeled or locked out. Name a pattern by its time of day ("Afternoon dip"), not the person. Help is a link to `/support`, which records nothing.
- `WordingTests` enforces what it can. If it fails, change the words, not the test.

# Gotchas
- `Core` has no dependencies and is shared by the server, web and phone apps, so its wording appears in all three.
- The phone app has its own copies of some screen text in `src/CravingForecast.Mobile/Pages`.
- Web colors, fonts and textures live only in `wwwroot/css/theme.css` (garden) and `wwwroot/css/ocean.css`. Screens and artwork use their names, so a new name goes in both (except the painted garden's own, marked in `theme.css`), and a new picture needs a look at both. The phone app repeats the colors in `Theme` in `Pages/UI.cs`, and `node tools/paint-phone.mjs` makes its garden pictures from the web painter.
- On Today, plants follow the time of day, never what someone did. Growth isn't a reward and nothing wilts.
