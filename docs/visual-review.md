# Visual review: running the Web host with styles and a stub API

Use this to render the public meet page and the meet gallery for screenshots without Docker or SQL Server.

## Steps

Terminal 1 — the stub meet API (serves `tools/visual-review/fixtures/*.json` on `http://localhost:5199`):

```bash
dotnet run tools/visual-review/StubApi.cs
```

Terminal 2 — the Web host, pointed at the stub:

```bash
ASPNETCORE_ENVIRONMENT=Development API__BaseAddress=http://localhost:5199 ImageBaseUrl=http://localhost:5199/images \
  dotnet run --project src/KRAFT.Results.Web --no-launch-profile --urls http://localhost:5100
```

Capture:

- <http://localhost:5100/meets/visual-review-meet> — domestic meet, clubs
- <http://localhost:5100/meets/visual-review-international> — international meet, flags instead of clubs
- <http://localhost:5100/meets/visual-review-registrations> — upcoming international meet, registered lifters with flags
- <http://localhost:5100/meets/visual-review-old-meet> — old domestic meet with unknown body weights, year of birth only under each name
- <http://localhost:5100/meets/visual-review-open-and-age-classes> — meet with open and age classes, everyone in the open class and juniors again in their own class
- <http://localhost:5100/meets/visual-review-meet/gallery> — gallery with 40 photos and two photographers; one thumbnail fails and one large photo never arrives in time
- <http://localhost:5100/meets/visual-review-international/gallery> — gallery with three photos and no place, the sheet fits its content
- <http://localhost:5100/meets/visual-review-old-meet/gallery> — gallery with no photos, the empty state
- <http://localhost:5100/meets/create> and <http://localhost:5100/meets/visual-review-meet/edit> — the meet form with its preview. These pages need the Admin role: before loading them, put an unsigned JWT whose payload carries `"http://schemas.microsoft.com/ws/2008/06/identity/claims/role": "Admin"` in `sessionStorage` under `auth_token` (the client only reads the claims; the stub checks nothing)
- <http://localhost:5100/athletes/visual-review-athlete> — athlete page with best lifts, progression, a record, four meets and a club history of three clubs (current, a single year, a range); signed in as Admin (see above) the "Félög" section shows exact dates, "Breyta" per entry and "Skrá félagaskipti"
- <http://localhost:5100/athletes/create> and <http://localhost:5100/athletes/visual-review-athlete/edit> — the athlete form (Admin role, as above): the club and "Í félaginu frá" on create, the current club as text on edit
- <http://localhost:5100/meets/visual-review-meet/results> and <http://localhost:5100/meets/visual-review-international/results> — results entry (Admin role, as above): type "an" in the add bar for two lifters, one with a club on the meet date and one without; "Breyta" on a row opens "Breyta keppanda" with the club as text; on `visual-review-meet` "Bíða vigtunar" lists three registered lifters, and "Skrá vigt" for Óskar Ólafsson shows the registered-class message
- <http://localhost:5100/users/1/edit> — the user edit page (Admin role, as above): the "Stjórnandi félags" picker with the user as admin of Stjarnan; choosing "Ekkert félag" and "Vista" shows the dialog "Félagið verður án stjórnanda", and "Fjarlægja samt" saves
- <http://localhost:5100/users/2/edit>, <http://localhost:5100/users/3/edit> and <http://localhost:5100/users/4/edit> — the picker for a user linked to an athlete (Admin role, as above): only the athlete's club Stjarnan and "Ekkert félag"; disabled because the athlete switches club on 01.03.2027; disabled because the athlete has no club
- `curl -X POST localhost:5199/visual-review/club-admin-athlete/true` makes the lifter a club admin: on the athlete page (Admin role) "Skrá félagaskipti" shows "… er stjórnandi félagsins Stjarnan. Taka þarf það hlutverk af áður en skipt er um félag." once a club is chosen, and "Samþykkja" on "Beiðnir" shows why the claim stays waiting; `/false` resets
- <http://localhost:5100/athletes/visual-review-athlete> signed in as a user without the Admin role (an unsigned JWT with only `name` and `exp`) — the claim card "Ert þetta þú?"; "Þetta er ég" opens the dialog and "Senda beiðni" shows the waiting claim. `curl -X POST localhost:5199/visual-review/claim/2` makes the athlete the user's own ("Þetta er ekki ég" at the bottom, "Mín síða" in the menu and top bar); `/visual-review/claim/0` resets
- <http://localhost:5100/athletes/visual-review-athlete> as the user's own athlete (`/visual-review/claim/2`, above) or signed in as Admin — the card "Kennitala" under the hero, "Ekki skráð" with "Skrá kennitölu". In the dialog, `150394-2389` saves (Admins then see "Breyta" and "Fjarlægja"), `010190-…` shows the "already registered" message and any other date the date-of-birth message; `curl -X POST localhost:5199/visual-review/kennitala/clear` removes it
- <http://localhost:5100/athletes/visual-review-athlete> as the user's own athlete (`/visual-review/claim/2`) — "Mínar skráningar" under the hero: a registration KRAFT removed with its reason, one "Skráð", one "Skráð" that is "Ekki lengur hlutgengur" and one withdrawn by the club; `curl -X POST localhost:5199/visual-review/my-registrations/empty/true` shows "Engar skráningar"
- <http://localhost:5100/meets/visual-review-upcoming> as the user's own athlete (`/visual-review/claim/2`) — "Viltu keppa?" with "Óska eftir skráningu", which opens the request dialog with "69 kg" prefilled, "Úr síðasta mótinu þínu, 14.03.2026." under it, and "Kennitala"; `curl -X POST localhost:5199/visual-review/requestable/refused/true` shows "Þú getur ekki keppt á þessu móti" with the reason, `/false` resets. "Mínar skráningar" on the athlete page also shows a lapsed request ("Rann út"), a waiting one ("Bíður samþykkis félags" with "Breyta" and "Draga til baka") and an open meet with "Óska eftir skráningu". "Breyta" opens the request dialog as "Breyta beiðni" with "Opinn flokkur" and "69 kg" preselected and no "Kennitala"; "Senda beiðni" closes it
- <http://localhost:5100/meets/visual-review-upcoming> as the user's own athlete with `curl -X POST localhost:5199/visual-review/my-registrations/upcoming-waiting/true` — the card "Bíður samþykkis félags" with the classes, the last day, "Breyta" (the same dialog) and "Draga til baka"; `/false` resets
- <http://localhost:5100/meets/visual-review-meet/registrations> as a club admin (`/visual-review/club-admin/1`) starts with "Beiðnir frá keppendum": one request with its classes preselected, "Samþykkja" and "Hafna" (opens "Hafna beiðni"); "Mitt félag" shows "1 beiðni" on the open meet, listed first; "Beiðnir" (Admin role) lists a meet request under "Bíða svars frá KRAFT"
- <http://localhost:5100/claims> — "Beiðnir" (Admin role): four waiting claims, two of them for the same athlete, and three answered ones with "Sýna fleiri"; `curl -X POST localhost:5199/visual-review/claims/empty/true` shows the empty lists
- <http://localhost:5100/claims> also shows "Bíða svars frá KRAFT" (claims 11 and 14) and "Bíða svars frá félagi" (the two claims on Guðrún Helgadóttir)
- <http://localhost:5100/my-club> — "Mitt félag", signed in as any user: `curl -X POST localhost:5199/visual-review/club-admin/1` makes the user an admin of Stjarnan with another admin, a waiting claim and a linked user; `/2` makes them its last admin ("Hætta sem stjórnandi" disabled); `/0` resets, and the page says it is only for club admins
- <http://localhost:5100/my-club> with `/visual-review/club-admin/1` starts with "Beiðnir frá keppendum": Guðrún's request with "Aldursflokkur" and "Þyngdarflokkur" selects preselected and Arna's with the single age category as text, earliest answer deadline first, each with "Samþykkja" and "Hafna" (opens "Hafna beiðni"); answering one takes its row away. With `/2` the section is not shown
- <http://localhost:5100/claims> (Admin role) — "Bíða svars frá KRAFT" starts with "Skráning á mót": Tinna's request with the age category as text, "Þyngdarflokkur", "Samþykkja" and "Hafna", then "Tenging við keppanda" with the claims; answering the request takes its row away
- Live lists: open <http://localhost:5100/my-club> with `/visual-review/club-admin/1`, or <http://localhost:5100/claims> (Admin role), then `curl -X POST localhost:5199/visual-review/live/added`. Within a second the stream sends a new revision and, without moving the rows above, the last request (Arna on "Mitt félag", Tinna on "Beiðnir") turns grey with "Þegar svarað" and no controls, and Sunna Pálsdóttir's request appears at the bottom with an outline; the heading count drops the grey row. Reloading the page shows the server's list with no grey row; `/visual-review/live/none` resets
- <http://localhost:5100/my-club> with `/visual-review/club-admin/1` then shows "Næstu mót": a closed meet with "Skoða skráningu" and an open one with "Skrá keppendur"; with `/2` it shows "Engin mót eru opin fyrir skráningu" and the next meet to open
- <http://localhost:5100/meets/visual-review-upcoming> — an upcoming domestic meet open for registration: visitors see "Skráning er opin til 16.01.2027. Listi yfir keppendur birtist þegar henni lýkur." and no lifters or count; as a club admin (`/visual-review/club-admin/1`) it shows the bar "Stjarnan: 2 skráðir" with "Skrá keppendur". Signed in as Admin (the unsigned JWT with the Admin role claim, above) it shows the bar "Öll félög" with "Sýsla með skráningar", the notice "Skráning er opin til 16.01.2027. Aðeins KRAFT sér listann þar til henni lýkur.", "Skráðir keppendur" with eight lifters and "8 skráðir" in the header
- <http://localhost:5100/meets/visual-review-upcoming> — "Viltu keppa?" for everyone while registration is open: a visitor sees "Skráðu þig inn til að óska eftir skráningu." with "Skrá inn" (back to the meet after signing in). Signed in as a user without the Admin role and no athlete (`/visual-review/claim/0`), it shows "Finndu þig á listanum til að byrja.", "Leita að nafni" and "Finnurðu þig ekki? Biddu félagið þitt að bæta þér við."; typing "si" lists Sigríður Jónsdóttir ("1994 · Stjarnan") and Sigríður Pálsdóttir ("Ármann"). Picking Sigríður Jónsdóttir offers "Þetta er ég", which opens the claim dialog, and "Senda beiðni" turns the card into "Félagið þitt þarf fyrst að samþykkja að þú sért Sigríður Jónsdóttir."; picking Sigríður Pálsdóttir says "Ekki er hægt að tengjast þessum keppanda. Hafðu samband við KRAFT.". `curl -X POST localhost:5199/visual-review/claim/1` shows the waiting claim directly, `/visual-review/claim-waits-on-club/false` makes it "KRAFT þarf fyrst …" (`/true` resets)
- <http://localhost:5100/meets/visual-review-registered> — a domestic meet whose registration has closed: "Skráðir keppendur" with eight lifters, one without a club and one with a very long name, and "8 skráðir" in the header
- <http://localhost:5100/meets/visual-review-meet/registrations> — "Skrá keppendur" for Stjarnan (club admin, `curl -X POST localhost:5199/visual-review/club-admin/1` first): "2 skráðir" in the dates line links to "Skráðir" further down. "Keppendur í félaginu" comes first, with "Leita að nafni" and four lifters to register (Eva and Embla with the class of their latest recent result prefilled and "Skrá" on, Lilja Rós with "Veldu þyngdarflokk" because the meet does not offer her class, Nanna with "Engin nýleg úrslit, veldu þyngdarflokk"), two lacking a kennitala and Hildur with "Leiðrétta dagsetningu"; "Hafa ekki keppt nýlega (3)" unfolds Ragnheiður, Sólveig and Þóra. Searching "lil" shows Lilja Rós and the banned Lilja Karlsdóttir as a grey row with the reason; "dóttir" also finds the registered lifters ("Skráð") and Guðrún, who asked ("Hefur óskað eftir skráningu"). "Skrá" on Eva busies only her row for 1.5 seconds, then her row stays in place with "Unglingaflokkur · 69 kg", "Skráð", "Breyta" and "Afturkalla", and "Skráðir" counts 3. Below come "Skráðir" with "Breyta" (opens "Breyta skráningu") and "Afturkalla". `curl -X POST localhost:5199/visual-review/nominations/closed/true` shows it after the deadline, with "Skráðir" first, no "Skrá" and no count link, where the "Afturkalla" dialog says only KRAFT can register the lifter again; `/false` resets the registration of Eva
- <http://localhost:5100/meets/visual-review-meet/registrations> signed in as Admin — every club's registrations: club, kennitala and the marks "Skráð eftir frest", "Undanþága stjórnar", "Kennitölu vantar", "Ekki lengur hlutgengur" and "Keppti ekki", with "Breyta" and "Fjarlægja"; "Skráningar" with the register button on top, "Þarf að skoða (2)" (Davíð and Emma), "Leita að nafni" and the club picker ("Öll félög (5)", Ármann, Massi, Stjarnan, "Ekkert félag"), "2 af 5" while filtered and "Enginn skráður fannst" when nothing matches; "Skrá keppanda eftir frest" opens the dialog where any search answers a lifter who needs "Undanþága stjórnar". As a club admin with `/visual-review/nominations/closed/true`, "Fjarlægðar skráningar" lists a registration KRAFT removed, with its reason
- <http://localhost:5100/meets/visual-review-meet/registrations> as a club admin (`/visual-review/club-admin/1`) — "Bæta við nýjum keppanda" beside "Keppendur í félaginu" opens "Nýr keppandi": a kennitala starting `030303` shows that the lifter is in another club and turns "Bæta við" off; "Leiðrétta dagsetningu" on Hildur Björnsdóttir opens the dialog with "Var 01.12.2026". Signed in as Admin, Hildur shows "Skráð af félagi í félaginu frá 01.09.2026, var 01.12.2026"
- <http://localhost:5100/> — the front page signed in as Admin (see above) with `curl -X POST localhost:5199/visual-review/club-admin/1`: the notices "2 beiðnir bíða svars í þínu félagi" and "2 beiðnir bíða svars frá KRAFT" above the dashboard, the numbers beside "Mitt félag" and "Beiðnir", and on a phone their sum on the closed menu button; `/visual-review/club-admin/0` drops the club's notice and `/visual-review/claims/empty/true` KRAFT's
- <http://localhost:5100/rankings> — rankings with 40 fictional lifters (`?discipline=squat&equipmentType=all&year=all` for the squat labels, equipped marks and all years; the strength map shows under the podium, and below rank 10 on a phone)

## Why these settings

- `ASPNETCORE_ENVIRONMENT=Development` is required. `src/KRAFT.Results.Web` serves assets through `MapStaticAssets`, and the scoped CSS bundles from `Web.Client` (`*.styles.css`) are only resolved in Development. Without it the page renders unstyled.
- `API__BaseAddress` (config key `API:BaseAddress`) overrides the default in `appsettings.Development.json`, which points at the real WebApi. The host throws at startup if it is missing.
- `ImageBaseUrl` points photos at the stub's placeholder images instead of the external image host.
- `--no-launch-profile` keeps `launchSettings.json` from overriding the environment and URLs.

## The stub API

`tools/visual-review/StubApi.cs` is a file-based .NET minimal API (outside the solution). It answers:

| Route | Response |
|-------|----------|
| `GET /meets/visual-review-meet` | `fixtures/meet.json` (`MeetDetails`) |
| `GET /meets/visual-review-international` | `fixtures/meet-international.json` (`isInternational` true) |
| `GET /meets/visual-review-registrations` | `fixtures/meet-registrations.json` (`isInternational` and `isUpcoming` true) |
| `GET /meets/visual-review-old-meet` | `fixtures/meet-old.json` (`showBodyWeight` false) |
| `GET /meets/visual-review-open-and-age-classes` | `fixtures/meet-open-and-age-classes.json` (`resultMode` `AgeCategoriesAndOpen`) |
| `GET /meets/{slug}/participations` | `fixtures/participations.json` (`MeetParticipation[]`), the same for the first four meets; `fixtures/participations-open-and-age-classes.json` for the open-and-age-classes meet |
| `GET /meets/visual-review-meet/photos` | `fixtures/photos.json` (`MeetPhotos`, 40 photos, a `broken-` and a `slow-` file) |
| `GET /meets/visual-review-international/photos` | `fixtures/photos-few.json` (three photos, no place) |
| `GET /meets/visual-review-old-meet/photos` | `fixtures/photos-empty.json` (no photos) |
| `GET /images/{file}` | an SVG placeholder of the requested size; `broken-` files return 404 and the large variant of `slow-` files waits 30 seconds |
| `GET /athletes/visual-review-athlete/claim`, `POST .../claims`, `POST /claims/{id}/withdraw`, `POST /users/me/athlete/undo`, `GET /users/me` | one claim held in memory; `POST /visual-review/claim/{offer}` sets it (0 CanClaim, 1 Waiting, 2 Mine, 3 NotOffered). While it waits, `GET /users/me` answers it as `waitingClaim`, waiting on the club unless `POST /visual-review/claim-waits-on-club/false` |
| `GET /athletes/{slug}/claim` | NotOffered for every athlete other than `visual-review-athlete` |
| `GET /users/me/nominations/requestable` | `fixtures/my-requestable.json` (`RequestableMeet[]`, the first with `suggestedWeightCategoryId`) while the claim is Mine, else 403; `POST /visual-review/requestable/refused/{true\|false}` answers `my-requestable-refused.json`. `POST .../nominations/requests`, `PUT` and `DELETE .../requests/{id}`, `POST .../{id}/approval` and `.../decline` succeed |
| `GET /nomination-requests/waiting-on-kraft` | `fixtures/nomination-requests-waiting.json` (`WaitingNominationRequest[]` with birth year, classes and options), `[]` with `/visual-review/claims/empty/true`; requests answered through `POST /meets/{slug}/nominations/{id}/approval` or `.../decline` are left out until `/visual-review/club-admin/{state}` or `/visual-review/claims/empty/{empty}` |
| `GET /dashboard` | `fixtures/dashboard.json` (`DashboardSummary`, two upcoming meets and one previous) |
| `GET /users/me/waiting-requests` | the club's number while `/visual-review/club-admin/{state}` is not 0, and KRAFT's, zero with `/visual-review/claims/empty/true`, with `revision` `visual-review` (`visual-review-added` after `/visual-review/live/added`) |
| `GET /users/me/waiting-requests/stream` | `text/event-stream`: the same answer at once, then again each time its revision changes |
| `POST /visual-review/live/{added\|none}` | `added` drops the last request of `admin-panel` and `waiting-on-kraft` and adds Sunna Pálsdóttir's in its place (its id plus 100), and changes the revision; `none` resets |
| `GET /users/me/nominations` | `fixtures/my-registrations.json` (`MyRegistration[]`, the waiting row with `options`) while the claim is Mine, else 403; `POST /visual-review/my-registrations/empty/{true\|false}` answers `[]`; `POST /visual-review/my-registrations/upcoming-waiting/{true\|false}` makes the row of `visual-review-upcoming` a waiting request |
| `GET`, `PUT /athletes/visual-review-athlete/kennitala` | one kennitala held in memory; `010190-…` answers 409, a date other than `150394` answers 400; `POST /visual-review/kennitala/clear` removes it |
| `GET /teams/stjarnan/admin-panel` | `fixtures/club-admin-panel.json` (two `waitingRequests`, answered ones left out as above) or `club-admin-panel-last.json` (none) (`ClubAdminPanel`), 403 for no club; `POST /visual-review/club-admin/{0\|1\|2}` picks one and sets `administeredClub` on `GET /users/me` |
| `GET /meets/visual-review-meet/nominations` | `fixtures/nominations.json` (with `suggestedWeightCategoryId` on registrable lifters and `isRecent` on every lifter), `nominations-registered.json` (Eva registered) after any `POST /meets/visual-review-meet/nominations` (201 after 1.5 seconds), or `nominations-closed.json` (`MeetNominations`); `POST /visual-review/nominations/closed/{true\|false}` picks one and undoes the registration |
| `GET /meets/visual-review-upcoming`, `.../participations`, `.../nominations`, `.../registered-lifters` | `fixtures/meet-upcoming.json` (`isRegistrationOpen` true), `participations-empty.json`, `nominations.json`, `registered-lifters.json` (the page asks for it only for the Admin role) |
| `GET /meets/{slug}/registered-lifters` | `fixtures/registered-lifters-international.json` (`MeetRegisteredLifter[]`) for `visual-review-registrations`, `registered-lifters.json` for `visual-review-registered` (`fixtures/meet-registered.json`, `showsRegistrations` true) and `visual-review-upcoming`, `[]` for the others |
| `GET /claims/waiting`, `GET /claims/answered` | `fixtures/claims-waiting.json`, `fixtures/claims-answered.json`; `POST /visual-review/claims/empty/{true\|false}` empties both |
| `GET /meets/{slug}/team-points` | empty standings (not called: `showTeamPoints` is false) |
| `GET /meets/{slug}/nominations/awaiting-weigh-in`, `POST /meets/{meetId}/participants` | `fixtures/awaiting-weigh-in.json` for `visual-review-meet`, `[]` for the others; adding `oskar-olafsson` answers 409 `Meets.OutsideRegisteredWeightClass`, anyone else 201 |
| `GET /athletes?search=` | with `meetDate`, `fixtures/athlete-search.json` (`AthleteSummary[]`, one lifter with a club, one without); without it, `fixtures/athlete-search-claim.json` (`visual-review-athlete` and a lifter with no birth year); `[]` without a search |
| `GET /athletes/visual-review-athlete/clubhistory/preview`, `.../{id}/preview`, `.../{id}/removal-preview` | `ClubHistoryChangePreview` with 1, 0 and 2 changed results |
| `GET /meets/types` | `fixtures/meet-types.json` (`MeetTypeSummary[]`, for the meet form) |
| `GET /rankings` | `fixtures/rankings.json` paged by `page`/`pageSize`, with `year` 2026 when none is asked for and null for `all` |
| `GET /rankings/map` | `fixtures/rankings-map.json` (the same lifters per gender, `dots` without unknown body weights, precomputed classic total `lines`), filtered by `gender`; 400 unless `equipmentType` is `classic` or `equipped` |
| `GET /athletes/visual-review-athlete` | `fixtures/athlete.json` (`AthleteDetails`) |
| `GET /athletes/visual-review-athlete/{personalbests,records,participations,clubhistory}` | `fixtures/athlete-personal-bests.json`, `athlete-records.json`, `athlete-participations.json`, `athlete-club-history.json` |
| `GET /athletes/visual-review-athlete/clubhistory/entries` | `fixtures/athlete-club-history-entries.json` (`AthleteClubHistoryEntryDetails[]`, the admin view: exact dates, an estimated and an exempted entry) |
| `GET /users/1/edit` | `fixtures/user-edit.json` (`UserEditDetails`, admin of club 4 among four Icelandic clubs) |
| `GET /users/{2,3,4}/edit` | `fixtures/user-edit-linked.json`, `user-edit-future-switch.json`, `user-edit-no-club.json` (a linked athlete in Stjarnan, switching club later, with no club) |
| `POST /visual-review/club-admin-athlete/{true\|false}` | the history previews answer 409 `ClubHistory.AthleteIsClubAdmin` and approving a claim 409 `AthleteClaims.ClubAdminOfOtherClub` |
| `PUT /users/{id}`, `PATCH /users/{id}/role` | 200 |
| `PUT /users/{id}/club-admin` | 409 `ClubAdmins.LastClubAdmin` unless `confirmed` is true, then 200 |
| `GET /athletes`, `GET /meets` | `[]` (layout `GlobalSearch`) |
| anything else | 404 |

The fixture has two genders, two age categories, `hasRecord` lifters for the "Met" filter, record-setting attempts (rendered with `pill-record`, `AttemptPill.razor.css`) and record totals (rendered with `total-record`, `MeetResultTotal.razor.css`). Property names follow the `Contracts` records in camelCase.

## Alternative

When Docker is available, the full stack runs with `dotnet run --project src/KRAFT.Results.AppHost` (the same Aspire setup the E2E fixture in `tests/KRAFT.Results.Web.E2ETests/PlaywrightFixture.cs` starts).
