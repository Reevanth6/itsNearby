# Taking the pictures

The journey pages are written from two things: the pictures these scripts take, and one line of text a step
in [`journeys/`](journeys). This page says how to run the scripts and how to add a step.

## What is here

| File | What it does |
|---|---|
| `01-…mjs` to `11-…mjs` | One web journey each, in order. Each step ends in `shot(page, id, note)` |
| `lib.mjs` | Opens a browser for one person, signs in with a code from the test inbox, takes a picture at both widths |
| `cast.mjs` | The people and their businesses |
| `owner.mjs`, `staff.mjs` | Steps several journeys repeat: adding a business, a staff member's authenticator |
| `android-pictures.mjs` | Turns the app's PNGs into WebP |
| `build-pages.mjs` | Writes the pages from `journeys/*.txt` and `../img`, and checks that nothing is missing |
| `journeys/*.txt` | The text of each step: what to do, what to see, known problems |
| `stack/` | A stack of its own for the walkthrough: database and file storage on other ports |
| `mobile/tool/walkthrough/*.dart` | The Android journeys (in the app's folder, so they use its code) |

## A stack of its own

The walkthrough changes data: it creates accounts, suspends a business, deletes an account. Never run it
against a stack someone else is using. `stack/compose.yml` starts a database on port 55432 and file storage on
9100, under the name `uxwalk`, beside whatever else runs.

From the repository's root, in Git Bash:

```bash
docker compose -f Docs/testing/workflows/tools/stack/compose.yml up -d

# The API and the worker, built once, with the stack's settings.
dotnet build backend -c Release
source Docs/testing/workflows/tools/stack/env.sh
(cd backend/src/Host.Api && ASPNETCORE_URLS=http://localhost:5190 dotnet bin/Release/net10.0/ItsNearby.Api.dll) &
(cd backend/src/Host.Worker && dotnet bin/Release/net10.0/ItsNearby.Worker.dll) &

# The web, built for this API.
cd web && pnpm install
NEXT_PUBLIC_API_BASE_URL=http://localhost:5190 NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN=http://localhost:9100 pnpm build
WEB_QR_STANDEE=on WEB_SITE_URL=http://localhost:3210 WEB_SERVER_API_BASE_URL=http://localhost:5190 pnpm start -p 3210 &
```

`env.sh` raises the sign-in and request limits for this stack only: one machine signs in as twelve people.
When you are done: stop the three processes, then `docker compose -f …/stack/compose.yml down -v`.

## Running the web journeys

Start from an empty database, and run the scripts in order from `web/` (they use its Playwright):

```bash
cd web
export WALK_WORKER_DIR=../backend/src/Host.Worker/bin/Release/net10.0   # for the staff-role commands
for script in ../Docs/testing/workflows/tools/0[1-9]-*.mjs ../Docs/testing/workflows/tools/10-*.mjs; do
  node "$script" || break
done
```

Then the Android journeys (below), then the last one, which withdraws a claim the Android journey needs. It also claims a
listing nobody owns, which only an import could make (ST-083): a small SQL file makes one.

```bash
docker compose -f ../Docs/testing/workflows/tools/stack/compose.yml exec -T postgres \
  psql -U itsnearby -d itsnearby < ../Docs/testing/workflows/tools/stack/listing-without-owner.sql
node ../Docs/testing/workflows/tools/11-less-common-cases.mjs
```

- A script that stops prints where, saves a picture named `failed-<person>`, and can go on from a part:
  `node …/06-owners-run-the-shop.mjs --from=7`.
- `WALK_DEBUG=1` writes each page's outline (roles and names) to `img/outlines/`: use it to find the name of a
  button for a new step.
- Sign-ins are kept in `tools/.state/` between scripts. Delete the folder with the database.
- The whole run takes about 20 minutes. A sign-in code can be used once and an authenticator code once every
  30 seconds, so the staff steps wait for the next code.

## Running the Android journeys

No phone is needed. From `mobile/`:

```bash
flutter test tool/walkthrough/customer_walk_test.dart tool/walkthrough/provider_walk_test.dart
cd ../web && node ../Docs/testing/workflows/tools/android-pictures.mjs
```

Not before the web's 10: two owners have no claim yet, and the report the customer sends stops journey 09.

A picture must show the app as it is: the run loads only the fonts the app brings, and changes nothing the API
answers. If a fault stops the run, correct it with a `--dart-define` that is named beside the pictures, and take it
out with the fix.

## Adding or changing a step

1. In the journey's script, do the step as a person would, by the names on the screen
   (`getByRole("button", { name: "Publish branch" })`), wait for what the step should show, then
   `await shot(page, "w06-03-published", "Published: customers can see the branch")`.
   An id is the journey, a number that keeps the order, and two or three words.
2. Wait for the state, not for time. A picture taken while the page is still loading, or with a fold still
   closed, is named for something it doesn't show. Three such pictures were found by looking at every one.
3. Run the script. Look at the two new pictures.
4. Add the step's line to `journeys/<journey>.txt`:
   `w06-03-published | Press "Publish branch". | "Now: Published. Customers can find this branch now." | UX-35`
5. `node Docs/testing/workflows/tools/build-pages.mjs` and commit the script, the pictures, the line and the
   page together. `--check` writes nothing and fails when the pages are out of date.

Pictures are WebP at the browser's own size: about 40 KB for a desktop screen. The folder is about 22 MB.
