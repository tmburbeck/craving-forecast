# Step 1: plain wording and an easy way to find support

Salus is for people who are tired of counting and tracking. Step 1 makes the wording match that and puts help one tap away. Nobody is screened, scored, labeled or locked out.

## Rules
- Hunger always means eat. Nothing in Salus asks a person to resist, delay or distract themselves from hunger.
- No portions, limits, calories or ranking of foods.
- No diagnosis, treatment, weight loss or other health promise.
- Support is a reference. Opening it asks nothing, saves nothing and changes nothing.

## Done when
- [ ] `CLAUDE.md` covers the test commands, both migrations, the wording rules and that merging deploys
- [ ] This spec is in the repository
- [ ] The main branch is protected (a GitHub setting)
- [ ] A Find support page opens with or without signing in
- [ ] It is one tap from the welcome screen, sign-up, check-in, Insights and Help
- [ ] "Eating feels harder lately" on Today opens it
- [ ] Every nudge tip follows the rules above
- [ ] The hunger note is on check-in, and every nudge says to eat if hungry
- [ ] People read "craving window", never "danger zone" or "at risk"
- [ ] No page labels the reader or promises a health result
- [ ] Sign-up asks people to confirm they are 18 or older
- [ ] The privacy policy, help page and minimum age match
- [ ] Accounts saved before this change load with the same check-ins and forecast
- [ ] Tests pass on SQLite and Postgres, and the browser walk-through finishes
- [ ] A fresh reviewer has checked the change against this list
- [ ] One pull request is open and unmerged

## Edge cases
- Signed-out visitors can open `/support` directly.
- Support numbers fit on the first screen of a phone.
- A person in a craving window who is hungry is told to eat before anything else.
- Creating an account without the 18+ box explains what is missing and keeps what was typed.

## Not in this step
- The phone app's own copies of the wording, and its support page. They follow in a second pull request.
- Words instead of the 1 to 10 scale and percentages, and asking about hunger separately from cravings.
