# DOMAIN.md

Domain concepts for KRAFT.Results — a powerlifting competition results management system for the Icelandic Powerlifting Federation (KRAFT). This document covers concepts that are non-obvious or have implementation trade-offs worth recording.

---

## Club

### Club vs Team naming

**Club** is the correct domain term — athletes compete for clubs affiliated with KRAFT. The server entity is `Club` (`Club.cs`); the legacy term **Team** survives in the database (`dbo.Teams`, `TeamId`), the `/teams` routes and the team-competition feature. Use **Club** in new naming and UI copy.

### Club identity fields

A club has a full title and a **short name** (`TitleShort` on the entity). The short name is the display form used in dense contexts such as the results entry table.

### Country clubs

Some clubs are countries (for example Norway): they stand in for the club of a guest athlete who competed for a foreign country, and they stay. There is no country club for Iceland: an Icelandic lifter always has their own club. The `iceland` club the old system used for results without a known club was removed by the `MoveResultsOffIcelandClub` migration (§ Club results and seasons). There were no clubs before KRAFT joined ÍSÍ in 2009, so no history covers the international results from before then and they stay without a club.

Restoring a production dump (`restore-db.sh`) brings back the old system's data, `iceland` club included, and replays every migration, which rebuilds the club histories from results, so history entries made here are lost, and removes the `iceland` club again.

### Club logo

A club's logo is **optional** — `LogoImageFilename` holds a blob filename resolved against the configured `ImageBaseUrl` (rendered by the `ClubLogo` component using a pinned legacy image variant — see *Legacy image host*). Display fallback rules:

- **Meet result tables** (public results on the meet page) — the club short name as text, linking to the club page when the club has a slug, with no logo. No club → empty cell. On an international meet the result tables, the points ranking and the registration list show the athlete's nationality instead of the club: the `CountryFlag` component's flag, centered under the column header "Land" (see *Domestic and international meets*).
- **Results entry table** (`EntryRow`, only on the results-entry page) — logo when available, otherwise the club short name as text. Any unusable logo (missing, unsafe filename, or runtime 404) degrades to the short name. At an international meet the column is "Land" and shows the flag.
- **Club-centric views** (clubs index, club details, team-competition standings) — logo shown beside the name; with no logo, or when the logo fails to load, a shield-shaped placeholder holding the club short name stands in (`ClubLogo` with `Shield`); with an empty short name, the shield icon.
- **Athlete-centric views** (athlete details hero) — the club appears as a pill under the athlete's name: one link to the club page holding the small logo (the pinned `?width=64&height=64&crop=auto` variant, scaled by CSS) or, without a logo, the club short name as a round monogram, followed by the club's full name. A club without a slug renders the same pill as plain text, not a link. No club → no pill. The logo never replaces the name.
- **Registered lifters list** ("Skráðir keppendur", `MeetRegistrations`) — the small logo (the pinned `?width=64&height=64&crop=auto` variant, scaled by CSS to 2rem, empty alt) in front of the name, with the year of birth and the club short name kept as text under it. A lifter with no club, a club with no logo, or a logo that fails to load gets an empty slot of the same size, with no shield or text, so the names line up. A participation uses its own club; a registration uses the club from the lifter's history on the meet's start date. International meets show the flag and no logo slot. The logo never replaces the name.

### Club members and activity

A club's **members** are the athletes whose current club it is: the club of their latest club-history entry starting on or before today (UTC), see § Club history.

A member **competed** in a year when they have a participation with at least one attempt, for **any** club, in a meet with `PublishedResults` whose start date is not in the future (UTC date). A registration for an upcoming meet, a participation without attempts and a meet with unpublished results do not count. A member who transferred clubs keeps their results from other clubs for this purpose: the member list is about the person, not the club the results were recorded for.

A member is **active** when they competed in the current or previous calendar year. The server decides activity: `GET /teams/{slug}` returns each member's last year competed (`LastCompetedYear`, null when never) and `IsActive`, plus `ActiveFromYear` (the previous calendar year) for the "kepptu {ActiveFromYear} eða {ActiveFromYear + 1}" caption. The member meet count (`ParticipationCount`) stays the number of participations, counted without these filters.

### Club history

Each athlete has a **club history** (`Athlete.ClubHistory`, table `dbo.ClubHistory`): entries with a club (required), a start date, an **estimated** mark (`IsEstimated`, the start date is a guess) and a **board exemption** mark (`HasBoardExemption`). An athlete's **current club** is the club of their latest entry whose start date is today (UTC) or earlier, so a future entry takes effect by itself on its date; an athlete with no such entry has no club. One athlete never has two entries with the same start date (a unique index) or two entries in a row with the same club (guarded by `Athlete`). Every reader of the current club goes through one helper (`CurrentClub.WithCurrentClub`).

- `POST /athletes` gives the new athlete one entry for its club starting on `ClubStartDate` ("Í félaginu frá" on the form, preset to 1 January of the current year), or 1 January of the current year (UTC) when the request has none. `PUT /athletes/{slug}` takes no club; the club changes only through the history endpoints below, from the athlete page.
- A **switch** is every entry except the athlete's oldest one; the oldest is the **joining**. KRAFT allows one switch per calendar year unless its board grants an exemption ("Reglugerð um félagsaðild innan KRAFT", approved 2025-01-14, § Um félagaskipti, linked from https://kraft.is/um-kraft/reglur/). The 30-day delay in that section is not checked: the admin enters the date the switch took effect.
- `POST /athletes/{slug}/clubhistory` (Admin) records an entry (`ClubId`, `StartDate`, `HasBoardExemption`; future dates allowed) and answers 201. After inserting it, the switches starting in its calendar year are counted, existing exempted ones included; above one, the request needs `HasBoardExemption` or is refused with 409 `ClubHistory.OneSwitchPerYear`. An entry that becomes the oldest, or the first of an empty history, is a joining and never refused. The entry keeps the exemption mark only when the rule needed it.
- `PUT /athletes/{slug}/clubhistory/{id}` (Admin, or a club admin as below) corrects an entry's club and start date and clears its estimated mark; the exemption mark stays and the yearly rule is not checked. `DELETE /athletes/{slug}/clubhistory/{id}` (Admin, 204) removes an entry; when the entries before and after it then have the same club, the newer of the two is removed too and the older keeps its date and marks. Removing the oldest entry makes the next one the joining; the only entry cannot be removed (409 `ClubHistory.OnlyEntry`).
- Adding and correcting are refused with 409 `ClubHistory.DuplicateStartDate` when another entry starts that day, and with 409 `ClubHistory.SameClubInARow` when two entries in a row would have the same club. An unknown club answers 400 `Teams.ClubDoesNotExist`; an unknown athlete, or an entry id that is not the athlete's, 404.
- `GET /athletes/{slug}/clubhistory/entries` (Admin) lists every entry, future ones included, newest first, with its id, club, exact start date, marks and the same years as below. Admins see the "Félög" section, even empty, with each entry's start date ("Frá {dd.MM.yyyy}", "(áætlað)" when estimated, "Undanþága stjórnar" when exempted), "Breyta" per entry and "Skrá félagaskipti".
- `GET /athletes/{slug}/clubhistory` (anonymous; 404 for an unknown slug, `[]` for no history) lists the entries starting today or earlier, newest first, each with its club and years only: `StartYear`, and `EndYear` as the year of the day before the next newer entry starts (null for the current club). A future entry stays hidden until its date. The athlete page shows them in its "Félög" section as "{StartYear}–{EndYear}", "{StartYear}" when both years are equal, or "{StartYear}–" for the current club; the section and its menu link are left out when the list is empty.
- **Result club**: a participation stores a copy of the club the history gives on the meet's start date (`Participation.ClubId`, docs/adr/0006-participation-stores-club-copy.md), at domestic and international meets alike. `POST /meets/{meetId}/participants` sets it from the history (no club before the first entry) and takes no club; `PATCH /meets/{meetId}/participations/{participationId}` keeps it. Adding, correcting or removing an entry sets the club on the athlete's results whose club on the meet date differs between the history before and after the change, in the same transaction (`ResultClubSync`), and changes no other result. A change that would leave such a result that has a club without one (removing the oldest entry, or moving it later, past that result) is refused with 409 `ClubHistory.ResultWouldLoseClub` and nothing changes. Changing a meet's start date sets the club of its participations again from the history on the new date, keeping the stored club where the history gives none. Club is not an input to places, points or records, so none of this recalculates anything.
- `GET /athletes/{slug}/clubhistory/preview?clubId=&startDate=[&hasBoardExemption=]`, `GET /athletes/{slug}/clubhistory/{id}/preview?clubId=&startDate=` and `GET /athletes/{slug}/clubhistory/{id}/removal-preview` (Admin) run the matching add, correct or remove without saving and answer `ChangedResultCount`, the number of results that would get another club, or the error the save would answer. The dialogs show it above their actions: "{n} úrslit frá þessum degi fá félagið {club}." (add), "{n} úrslit fá annað félag." (correct, and removal after the first click on "Fjarlægja úr félagasögu"), "Engin úrslit breytast." when none change; on an error they show the message and keep "Vista" off.
- **Club admin's athlete**: when the athlete's linked user (§ Athlete claims) is an active club admin, adding, correcting or removing an entry is refused with 409 `ClubHistory.AthleteIsClubAdmin` when, after the change, the athlete would not stay in the administered club (§ Club admin). The check runs before the result clubs are set, so nothing changes, and the previews answer the same error. Its description is the dialog text: "{name} er stjórnandi félagsins {club}. Taka þarf það hlutverk af áður en skipt er um félag." A change that keeps the athlete in the club from today on, such as correcting an old date, is saved; after the user is no longer a club admin, the switch is saved.
- `GET /athletes?search=&meetDate=` returns each athlete's club on `meetDate`, or the current club without it. The results-entry add bar shows it in a disabled "Félag" dropdown ("Ekkert félag" when none) at domestic meets.
- **What a club may do**: club switches stay with global admins. A club admin (§ Club admin; a global admin passes every check below) may only:
  - add a new lifter to their own club with `POST /teams/{slug}/athletes` (201 with the athlete's id and slug): `Kennitala`, `FirstName`, `LastName`, `Gender`, `CountryCode` and `ClubStartDate`, all required. A missing `ClubStartDate` answers 400 `ClubHistory.StartDateRequired`. A global admin may use it too; their date is not marked and may be in the future, as on the admin endpoints. The date of birth is read from the kennitala. Another club answers 403 `ClubAdmins.Forbidden`. The checks run in this order: an invalid kennitala answers 400 `Kennitala.Invalid`; a kennitala on an athlete whose current club is the club answers 409 `Athletes.KennitalaInClub` ("Þessi keppandi er þegar í félaginu."); one on any other athlete, in another club or with none, 409 `Athletes.KennitalaInOtherClub` ("Þessi keppandi er skráður í annað félag. Hafðu samband við KRAFT til að skrá félagaskipti."); an athlete with the same name and date of birth (or none), 409 `Athletes.AlreadyExists` ("Þessi keppandi er þegar skráður. Hafðu samband við KRAFT."). The kennitala check and the insert run under the kennitala write lock. The registration page offers it as "Bæta við nýjum keppanda" in every window state; a lifter added after the deadline is created but not registered by the club.
  - correct the start date of a lifter's only entry, when it is for their own club, through `PUT /athletes/{slug}/clubhistory/{id}` with that club. Any other entry, another club or a lifter with more than one entry answers 403 `ClubAdmins.Forbidden`; the result club rule and the club admin's athlete rule apply as above. The registration page offers it as "Leiðrétta dagsetningu" on lifters refused for time in a club (`ClubLifter.CorrectableEntry`). The previews stay Admin-only.
  - A club's start date after today (UTC) is refused with 400 `ClubHistory.StartDateInFuture` ("Dagsetningin má ekki vera í framtíðinni."); global admins may still record future dates.
- **Entered by a club**: an entry whose start date a club entered carries a mark: who and when (`EnteredByClubBy`, `EnteredByClubOn`), and the start date before the club's first change (`EnteredByClubPreviousStartDate`, null when the club created the entry). A later club change keeps that earlier date; a global admin's correction clears the mark; removing another entry leaves it. Only global admins see it: `GET /athletes/{slug}/clubhistory/entries` answers it as `ClubEntered`, and "Félög" shows "Skráð af félagi í félaginu frá {dd.MM.yyyy}, var {dd.MM.yyyy} · {user}, {dd.MM.yyyy}"; `GET /meets/{slug}/nominations/all` answers it on a registration when the entry that gives the lifter's joining date for the meet carries it, shown the same way without who and when. The anonymous history and the club's own registration page carry none of it.
- **Stamps**: every entry added or changed from 2026-12-24 on keeps who created it and when (`CreatedBy`, `CreatedOn`) and who last changed it and when (`ChangedBy`, `ChangedOn`, null while never changed). Older entries have none.
- A club that appears anywhere in a club history, past or future, cannot be deleted (409 `Teams.HasAthletes`); the foreign key to `Teams` does not cascade. Deleting an athlete deletes their history.

The `AddClubHistory` migration built the histories from results: every participation with a club other than `iceland` (a placeholder for lifters with no known club), dated by the meet's start date, one club per athlete and date (the higher `ParticipationId` wins). The first result gives an entry on its meet date; each later result with another club gives an entry on its meet date, or on 1 January of its year when the previous result with a club is from an earlier year. An athlete whose stored club (not `iceland`) differed from their last entry, or who had none, got one more entry for it, marked estimated, starting on the later of the dates of `CreatedOn` and `ModifiedOn` and no earlier than the day after their last result with a club. The `iceland` club never enters a history; the later `MoveResultsOffIcelandClub` migration removed it (§ Club results and seasons).

### Club admin

A **club admin** ("Stjórnandi félags" on screen) is a user appointed by a global admin to act for one Icelandic club. The appointment is its own record (`ClubAdmin`, table `dbo.ClubAdmins`) linking user and club, not a role: a role has no club. The login token carries nothing about the club: every request that needs club admin rights reads the active record (`ClubAdminAccess`, docs/adr/0007-club-admin-rights-from-database.md), so a removed admin's next request is refused although their token has not expired.

- Only a club whose country is Iceland can be chosen; any other answers 400 `ClubAdmins.ClubNotIcelandic`. Changing a club's country later leaves its admins as they are.
- A user is admin of at most one club at a time (a unique index on `UserId` over records without `EndedOn`). Any number of users can be admins of the same club. A global admin can appoint themselves, although they still cannot change their own "Stjórnandi" switch.
- `PUT /users/{userId}/club-admin` (Admin, or a club admin as below) with `ClubId` and `Confirmed` appoints, moves or removes (null `ClubId`). The same club as the active one changes nothing. Moving ends the old record and starts a new one in the same transaction. 404 for an unknown user or club.
- Removing or moving a club's **last admin**, or deleting their account (`DELETE /users/{userId}`), answers 409 `ClubAdmins.LastClubAdmin` unless the request is confirmed (`Confirmed`, or `?confirmed=true` on delete). The user edit page then shows "Félagið verður án stjórnanda" and resends after "Fjarlægja samt". The check and the change run in one serializable transaction, so two simultaneous requests cannot both leave the club without an admin unconfirmed. Global admins can always act for a club without an admin.
- **A club admin's athlete stays in the club**: a user belongs to one club. When a user has both a linked athlete (§ Athlete claims) and an active appointment, the athlete must **stay in** the administered club: their current club is that club today (UTC), and every club-history entry starting later has it too (`ClubTimeline.StaysIn`). To switch clubs, a club admin steps down first. Every check below uses this one rule:
  - Appointing or moving a linked user to a club the athlete does not stay in answers 409 `ClubAdmins.AthleteNotInClub`; this includes an athlete with no club today or with a recorded switch to another club at a later date. Removing an appointment (null `ClubId`) is never refused by the rule, so a club admin can always step down.
  - The user edit page offers a linked user only the athlete's club and "Ekkert félag", with the hint "Tengdur keppandanum {name}. Getur aðeins verið stjórnandi í félagi keppandans." When the athlete has a later switch the picker is off with "Keppandinn skiptir um félag {dd.MM.yyyy}. Getur orðið stjórnandi eftir það.", and when the athlete has no club today with "Keppandinn {name} er ekki í félagi. Getur ekki verið stjórnandi félags." An active appointment always stays offered beside "Ekkert félag". `GET /users/{userId}/edit` answers `LinkedAthleteName`, `LinkedAthleteClubId` (only when the athlete stays in it) and `LinkedAthleteNextSwitch`.
  - Approving a claim of a user who is an active club admin answers 409 `AthleteClaims.ClubAdminOfOtherClub` when the athlete does not stay in that club, and the claim keeps waiting. "Beiðnir" then shows "Notandinn er stjórnandi annars félags en keppandinn er í. Taka þarf það hlutverk af áður en beiðnin er samþykkt." Claims of users without an appointment are approved as before.
  - Club history changes are refused as § Club history describes.
  - A user whose link is undone stays club admin and is no longer bound by the athlete's club. Appointments and links that broke the rule before it existed are left as they are; the next change must satisfy it. The appointment and approval checks run inside their serializable transactions; a history change racing a simultaneous appointment is accepted under that same rule. Ending an appointment when a lifter switches club is not done by itself.
- **What a club admin may do** ("Mitt félag", `/my-club`, in the menu only for club admins; others see "Þessi síða er aðeins fyrir stjórnendur félaga."). Each check compares the caller's active appointment with the club of the resource: a claim's or link's athlete's current club, or the club a user is appointed to or removed from. A global admin passes every check; anyone else gets 403 `ClubAdmins.Forbidden`, and a caller with no active appointment gets it before the resource is read.
  - `GET /users/me` answers `AdministeredClub` (slug and title) or none. `GET /teams/{slug}/admin-panel` answers the club's waiting claims (claims on athletes whose current club is the club, as on "Beiðnir"), its active admins with when and by whom they were appointed, and the other users with an approved claim on an athlete of the club (not its admins), with email and the athlete's birth year.
  - `POST /claims/{id}/approve`, `/reject` and `/undo` are open to the admins of the athlete's club. A club admin cannot approve their own claim (403 `AthleteClaims.OwnClaim`); a global admin can.
  - `PUT /users/{userId}/club-admin`: a club admin may appoint to their own club a user who has an approved claim on an athlete of the club and administers no club, and may remove any admin of their club, themselves included ("Taka af", "Hætta sem stjórnandi"). Anything else answers 403. `Confirmed` is ignored for them: removing the club's last admin always answers 409 `ClubAdmins.LastClubAdmin`, and the page disables the button with "Félagið verður að hafa stjórnanda. Gerðu annan að stjórnanda fyrst." When two admins remove each other at once, one succeeds and the other gets 409 (the deadlock victim of the serializable transaction), or 403 when it runs after the first. After stepping down the menu item goes away and the page closes.
  - "Beiðnir" (global admins) splits waiting claims into "Bíða svars frá KRAFT", where the athlete has no club or the club has no active admin, and "Bíða svars frá félagi" (`WaitingAthleteClaim.WaitsOnClub`). Global admins answer both. "Bíða svars frá KRAFT" also lists lifters' waiting (not lapsed) requests to be registered whose club on the meet's start date has no active admin (`GET /nomination-requests/waiting-on-kraft`, global admins only, earliest answer deadline first, then oldest first, then by id), under the subheading "Skráning á mót" above the claims under "Tenging við keppanda" (each subheading only when it has rows; "Engar beiðnir bíða" when neither has). Each request row reads "{birth year} · {club, left out when none} · {meet}, {date} · Svara í síðasta lagi {last day}" and is answered there as on the registration page (§ Registration). The count beside the heading includes them.
- **Waiting numbers.** `GET /users/me/waiting-requests` counts what waits on the caller: `Club`, what "Mitt félag" lists for the club they administer, and `Kraft`, what "Bíða svars frá KRAFT" lists on "Beiðnir" for a global admin; each is null for a caller who cannot answer it, and lapsed requests are not counted. The menu shows them beside "Mitt félag" and "Beiðnir", the phone menu button their sum, and the front page a notice ("{n} beiðnir bíða svars í þínu félagi" / "frá KRAFT") with the next deadline. They are **live**: a club admin's or global admin's open page keeps `GET /users/me/waiting-requests/stream` open, which sends the numbers at once and again whenever they change (docs/adr/0008-live-updates-over-server-sent-events.md). A committed save of a registration or request, a claim, a club admin, a club history entry, a meet or a user makes every open stream count again within about a second; every stream also counts again at least every 5 minutes, which catches a request lapsing. Each count reads club admin rights from the database. The stream ends when the caller's login expires, and an ended or refused stream never signs the user out or leaves the page. The answer also carries `Revision`, a short fingerprint (truncated SHA-256) of the sorted ids of every claim and request the caller can answer: for a club admin, the waiting claims on the club's athletes and the club's unlapsed requests ("Mitt félag"); for a global admin, every waiting claim and every unlapsed request, so also those waiting on clubs ("Bíða svars frá félagi" and the registration pages); the union for a caller who is both. It changes when that set changes even though no number does, as when one request arrives while another is answered, and the stream then sends an event too (§ Registration, live lists). The numbers are also read again on every page opened and after every answer. Visitors open no stream; nor does a user who is neither kind of admin and has no athlete, waiting claim or unseen answer (§ Registration, "Svör til keppanda").
- A record is never deleted. Ending it keeps who appointed it and when (`AppointedBy`, `AppointedOn`) and sets who ended it and when (`EndedBy`, `EndedOn`). Usernames are stored as text; deleting an account ends its active record first, then sets `UserId` to null, and the record keeps `Username`.
- A club with any club admin record, active or ended, cannot be deleted (409 `Teams.HasAdmins`).

### Club results and seasons

A club's **results** are the participations recorded for that club (`Participation.ClubId`, the club the athlete competed for at the time of the meet), with at least one attempt, in a meet with `PublishedResults` whose start date is not in the future (UTC date). A lifter who later changes clubs leaves those results with the old club, so a lifter in a club's season can be missing from its member list, and a member's results for another club do not count for this one.

International results store the club from the history (§ Club history) and count for it. The `MoveResultsOffIcelandClub` migration filled the club of the results stored before that: every participation of the `iceland` club, and every participation without a club at an international meet, got the club the history gives on the meet's start date, or the athlete's first club when the meet is before their first entry but in the same calendar year, and otherwise none. Before that it removed the `iceland` entries from the histories (the newer of two same-club neighbours goes, as on `DELETE`), and last it deleted the `iceland` club. Domestic participations without a club and participations of other clubs were left as they were. The same-year rule belongs to that migration only: `POST /meets/{meetId}/participants` still gives no club before the first entry.

A **club season** is a calendar year in which the club has such results. `GET /teams/{slug}` lists the season years (`SeasonYears`, newest first); `GET /teams/{slug}/seasons/{year}` returns the season: the top five women and men by their best IPF GL points from classic powerlifting totals that year (no nationality filter; disqualified results and totals of 0 excluded; ties go to the lower body weight, then the earlier participation), and one row per meet with the club's lifters there. Medals count non-disqualified places 1 to 3. Place, total and points are those of `GET /meets/{slug}/participations`.

The season also carries the strip counts over those results: athletes (distinct, the same number as the timeline bar), meets (distinct) and the summed medals of its meet rows. Its `Standings` hold the club's place in each team competition table of the year (`f` and `m` from 2015, one `combined` table before), with the rank, the number of ranked clubs and the points exactly as `GET /team-competition/{year}` computes them; a club without team points that year has none.

A club is **active** when it has such results in the current or previous calendar year (UTC date). Activity depends on the club's results, not on its members, so an active club can have no active members, for example after its lifters transferred. `GET /teams` lists the Icelandic clubs with `IsActive`, the number of active members (`ActiveMemberCount`, § Club members and activity), the number of seasons won (`TeamCompetitionWinCount`, § Final team competition season) and the same `SeasonYears` as `GET /teams/{slug}`, oldest first and empty for a club without results. The clubs index shows active clubs as cards ordered by active members, most first, with one bar per year on an axis shared by every card and ending at the current year; the other clubs are listed under "Önnur félög" with their first and last year with results.

### Final team competition season

A team competition season is **final** when its calendar year has ended (UTC date), or when every meet counting toward the team competition (`IsInTeamCompetition`) on the year's latest such start date — published or not, past or future — has `PublishedResults` **and** has actual results (see § Has actual results). `PublishedResults` alone is not enough, because it is true from the moment a meet is created. A year without team competition meets is final only once it has ended, as is a year whose last team competition meet was cancelled and left without results.

A club **wins** a year when the season is final and the club is ranked first, shared or alone, in the women's, men's or combined table. `GET /teams/{slug}` flags such years (`IsTeamCompetitionWinner`) and the season timeline marks them in gold. A club leading a season that is not final has a rank but no win.

### Standings after a meet

The team competition **season strip** lists every meet of the year counting toward the team competition (`IsInTeamCompetition`) — published or not, past or future — ordered by start date, then meet id. A strip meet is **selectable** when it has `PublishedResults` **and** has actual results (see § Has actual results); the others show dimmed and cannot be chosen.

The **standings after a meet** are the team competition standings computed exactly as the year's final standings (per meet a club's best 5 team points, best 6 before 2012; ties broken by the counts of 12, 9, 8 … 1 points; equal clubs share a rank), over the team points of that meet and every earlier strip meet only. `GET /team-competition/{year}` returns one snapshot per selectable meet; the snapshot after the last selectable meet equals the final standings. Each club in a snapshot also carries its **counted points** at that meet (its best N, highest first). A strip meet's **points given** are its counted points summed over every club and table of the year.

The page's leader panel reads "Sigurvegari {year}" when the season is final (§ Final team competition season) and the last selectable meet is chosen; otherwise "Efst eftir n af N mótum", where n is the chosen meet's place in the strip and N the number of strip meets.

### Team competition seasons

`GET /team-competition/years` lists each year from 2010 that has team points (as counted by § Standings after a meet), oldest first, with its winners: every club that wins the year (§ Final team competition season) in the women's and men's tables from 2015, or in the combined table before. A season that is not final lists no winners. `GET /team-competition` without a year returns the latest year that has team points, or the current UTC year when none has, so the page is not empty before a new year's first results.

### Club records

A club's **current records** are the record rows that `GET /athletes/{slug}/records` would show as current (`IsCurrent` and the current era, see § Record slot), set by an attempt whose participation is recorded for that club (`Participation.ClubId`, the club at the time of the meet). A record standard without an attempt has no lifter and belongs to no club; a standard with an attempt counts like any other row. `TotalWilks` and `TotalIpfPoints` rows are left out, as on the records board. There is no year filter: the records section and the "Gildandi Íslandsmet" count ignore the selected season. A record set for a former club stays with that club, so a holder can be missing from the member list.

`GET /teams/{slug}/records` groups the rows by holder: the holder's distinct base lifts (as § Record holder), and every record row, since one lift can hold many record slots (§ Record cascade). Holders are ordered by record count, most first, then by name; a holder's records list classic before equipped, then by lift, weight class and age category.

---

## Legacy Image Host

All images (club logos, athlete photos, meet photos) are served by the legacy production site at `ImageBaseUrl` (`https://results.kraft.is/azure/images`). Its dynamic resizer is **broken**: it can serve only resize variants already in its per-file cache — the variants the old site's own pages have historically requested. Any other query string returns a slow (~30s) HTTP 500, which triggers the `onerror` fallback.

### Servable variant contract

The cache matches the **exact literal query string** — parameter order matters (`?height=64&width=64` is cached; `?width=64&height=64` is not). The only servable variants are the ones the old site (Ferrum.Web views/scripts) emits:

| Image type | Query string | Old-site consumer |
|---|---|---|
| Club logo | `?width=64&height=64&crop=auto` | clubs index |
| Club logo | `?width=128&height=128` | club details |
| Club logo | `?height=64&width=64` | team competition |
| Athlete photo | `?width=64&height=64&crop=auto` | club member list |
| Athlete photo | `?width=300&height=200&crop=auto` | athlete details |
| Meet photo | `?height=50&width=50` | meet results thumbs |
| Meet photo | `?height=75&width=75&quality=60` | gallery thumbs |
| Meet photo | `?width=600&height=500&quality=80` | gallery main |
| Meet photo | `?height=125&width=125` | gallery prev/next |

Rules that follow:

- **Never invent a query string** — new display sizes are achieved by CSS scaling of a pinned variant (`object-fit`), not by new resize parameters.
- **No hi-DPI srcset** — no 2x variants exist in the cache; a srcset pointing at an invented variant breaks the image entirely on high-DPI displays.
- **Pin variants as constants** (the `MeetPhotoSizes` pattern), copied verbatim from the table above — never computed from width/height numbers.
- The bare, query-less URL is unusable — it 302-redirects to a malformed storage URL.

The athlete photo and club logo variants, and the filename check that decides whether a file can be requested at all, live in `LegacyImage`; `AthletePhoto`, `ClubLogo` and the link previews all use it.

### Link previews

The meet, athlete and club pages put a `description` meta tag and Open Graph tags (`og:title`, `og:description`, `og:type` = `website`, `og:url`, `og:image`) in the first HTML response, for shared links and search results. Every value is one the page shows a signed-out visitor:

- **Meet** — the title, and the header's line of dates and place (for example `15.03.2025, Reykjavík`); the image is the site logo. A meet with unpublished results gets no tags.
- **Athlete** — the name, and "Keppandi í kraftlyftingum, {club}." (without the club when it is unknown); the image is the large athlete photo, otherwise the site logo.
- **Club** — the full title as both title and description; the image is the large club logo, otherwise the site logo.

`og:url` is the page address without a query string (a club season page keeps its year). A page that is not found or fails to load gets no tags.

---

## Meet

### Meet category vs discipline

A meet's **category** (`MeetCategory` — e.g. powerlifting, bench-only) classifies the competition itself and is a different concept from **Discipline** (Squat/Bench/Deadlift — the individual lifts). `MeetSummary.Category` carries the category's display name; the field was renamed from `Discipline` to resolve the naming collision with the `Discipline` enum in the same Contracts assembly.

### Registration vs competitor count

A meet carries a single `ParticipantCount`, but its meaning follows the meet's registration window, worked out on the server like the upcoming flag. A **registration** by a club (§ Registration) is a different record from a participation: it holds the weight class the lifter aims for and no body weight. Registrations become public when registration closes, as KRAFT does:

- **Registration open** (`IsRegistrationOpen` on `MeetSummary` and `MeetDetails`): a meet with an opening day, from that day through the day registration closes (§ Registration opening and championships), both included. Nothing about who is registered is public: the count is 0, `GET /meets/{slug}/registered-lifters` answers `[]` to everyone but global admins, and `GET /meets/{slug}/participations` and `/team-points` answer empty to everyone but global admins (`Meet.WithholdsResultsFrom`), because the results entry page reads the participations. The meet page tells everyone but global admins "Skráning er opin til {close day}. Listi yfir keppendur birtist þegar henni lýkur." and shows no list and no count in its header. **Exception for global admins (KRAFT):** `registered-lifters` answers them the list it answers after registration closes, and the meet page shows them, from the opening day, the notice "Skráning er opin til {close day}. Aðeins KRAFT sér listann þar til henni lýkur." above "Skráðir keppendur", its section link and "n skráðir" in the header, or the notice and "Enginn skráður enn." when nobody is on the list; it leaves out "Úrslit eru ekki birt", since such a meet has no results yet. `IsRegistrationOpen`, `ShowsRegistrations` and `ParticipantCount` stay the same for them. The server render is anonymous, so the list appears once the page is interactive.
- **Registrations listed** (`ShowsRegistrations`): a meet with an opening day, from the day after registration closes until the meet **has actual results** (§ Has actual results), however long after the meet that is; it is worked out on every read, so deleting every attempt brings the list back. The count is the number of lifters on the list below, labeled "skráðir", also after the meet has started.
- Otherwise — a meet without an opening day (every international meet), before the opening day, or once there are results — the count is the meet's participations, labeled "skráðir" for an upcoming meet and "keppendur" otherwise.

`GET /meets/{slug}/registered-lifters` (anonymous) is the list "Skráðir keppendur": while registrations are listed, and to global admins while registration is open, every active registration and every participation, one row per lifter. A lifter with both is listed by the participation, whose class comes from body weight and whose club is the one results use; a registration lists its age category and weight class and the club the lifter's history gives on the meet's start date (empty when unknown). A row carries the name, slug, gender, year of birth, age category, weight class, club, country and best result (below), never a kennitala, who registered or withdrew whom, or withdrawn registrations. On an upcoming meet that lists no registrations it answers the participations, withheld from visitors of an unpublished meet; on any other meet `[]`.

A row's **best result** is the lifter's best result in the weight class the row lists: the participation's class for a row from a participation, the registered class for one from a registration. Only participations in that `WeightCategoryId`, in meets with the same `IsRaw` as this meet, count, in any age class. The result is the sum of the lifts this meet contests, taken from one earlier participation in a meet that contested all of them: `Total` from powerlifting meets for a powerlifting meet; `Benchpress` from powerlifting, bench press and push-pull meets for a bench press meet; `Deadlift` from powerlifting, deadlift and push-pull meets for a deadlift meet; `Benchpress` + `Deadlift` from powerlifting and push-pull meets for a push-pull meet. A participation that is disqualified, is in a meet without `PublishedResults` or starting on or after this meet's start date, or lacks a contested lift (0, as when it has no attempts) does not count, so this meet's own results never do. The highest result from a meet starting in the 12 months before this meet's start date (`StartDate >= meetStart.AddMonths(-12)`, the window of IPF Technical Rules § 6.1 (c)) is the current result (`BestResult.Year` null); without one, the highest older result counts with the year of the earliest meet that reached it (`BestResult.Year`). `BestResult` is null when nothing counts. The window follows the meet date, not today. Unlike the deadlift ranking (§ Rankings), push-pull meets count for a deadlift meet. `RegisteredLifterBestResults` reads the earlier participations of every listed lifter in one query.

A lifter's request to be registered (§ Registration, "Beiðni um skráningu") is never counted or listed in any public number or answer, waiting, lapsed or declined; only an approved request is a registration.

The meet list (`/meets` and `/meets/{year}`) shows the count on each row as "n keppendur" or "n skráðir" by the rule above, with the singular "keppandi" / "skráður" when n ends in 1 but not 11 (`DisplayFormat.AthleteCount` and `DisplayFormat.RegistrationCount`). A row shows no count at zero.

On the meet page, a non-empty list shows under **"Skráðir keppendur"** (registered athletes), grouped by gender, age category and weight class (by its upper limit), with no attempts, ranks or points, and the header counts it as "n skráðir". Each row shows the best result right of the name (`DisplayFormat.Weight`), an older one muted with its year under the number, and the row is capped in width so the number stays near the name. Within a class the order is current results descending, then older results descending (an older result ranks below every current one, also when it is higher), then lifters without a result; ties and lifters without a result go by name in Icelandic order. When at least one lifter on the list has a result, one line under the heading reads "Besti árangur í þyngdarflokknum síðustu 12 mánuði fyrir mótið. Ártal fylgir eldri árangri." and a lifter without one shows "–"; when nobody has one, neither the line nor any dash shows. The admin lists "Skráningar" and "Skrá keppendur" and the weigh-in list keep name order and show no result. While registrations are listed this holds after the meet too and when its results are not published, so visitors see the list instead of "no results" while results are being typed. When registration has closed with nobody on the list, an upcoming meet shows its date and a past one falls back to the states in § PublishedResults vs. having results.

### Upcoming flag

Whether a meet is upcoming is **server-derived** (`MeetSummary.IsUpcoming` and `MeetDetails.IsUpcoming`, computed as `StartDate > today` at query time in the projection). The client performs no date comparison — this keeps the meets index, dashboard split, and card states on one source of truth.

### Ongoing meet

A meet is **ongoing** from its start date through its last day: its end date, or its start date when the end date is unset (stored as `0001-01-01` or as the start date). Like the upcoming flag it is **server-derived** (`MeetSummary.IsOngoing` and `MeetDetails.IsOngoing`, computed in the projection against the server's UTC date, which is Icelandic time), and a meet is never both ongoing and upcoming. A single-day meet is ongoing on its day only. The meet list marks an ongoing row "Í gangi", on `/meets` and on year pages. An ongoing meet's count reads "keppendur", because it is not upcoming.

`/meets` opens on two lists from `GET /meets/overview`. **"Framundan"** holds the ongoing and upcoming meets that are published in the calendar (`PublishedInCalendar`), ongoing first, then by start date and meet id; it shows five and a button reveals the rest. **"Nýjustu úrslit"** holds the ten newest meets whose last day is before today and that meet the rule in § Dashboard eligibility for past meets, newest first.

### Meet card states

The meet list (`/meets` and `/meets/{year}`) no longer uses card states: it shows calendar rows (`MeetRow`) in one panel per month, and an upcoming meet or a meet without participants is neither dimmed nor badged there. The states below apply to the dashboard's `MeetCard`.

Meet cards render through the shared entity-card layout (`EntityStatCard`) like every other entity card. A meet card is in one of three states derived from `(IsRegistrationOpen, ParticipantCount > 0)` (§ Registration vs competitor count):

- **Active** (`meet-card--active`) — registration is open, from the opening day through the day it closes, whether or not anyone is registered; highlighted card background plus the "Skráning opin" status badge. Its count is 0, so it shows none.
- **Ghost** (`meet-card--ghost`) — registration not open and a count of 0, upcoming or past; dimmed card background. The dimming is the **sole** signal — ghost cards carry no status badge (the former "Væntanlegt" badge was deliberately removed).
- **Plain** — registration not open and a count above 0: a past meet with participants, or an upcoming meet listing its registrations after the deadline.

Every meet card links to its meet page for all visitors, and the whole card is clickable. A card with no participants shows no participant count, for admins too.

The dashboard shows a ghost meet without its dashed border (`--meet-card-ghost-border: 0`); the rows are flat inside the widget card.

### Domestic and international meets

`Meet.IsInternational` says who runs the meet and who the lifters compete for, not where it is held. A meet is **international** when an international body runs it (e.g. IPF, EPF, NPF) **or its lifters compete for their countries instead of clubs**, wherever it takes place: a Nordic championship held in Iceland is international, and so are the Reykjavík International Games meets `RIG`, `rig-2017`, `rig-2023` and `reykjavik-international-games-2024`, which the `MarkReykjavikInternationalGamesInternational` migration marked (and, by the rule below, took out of the team competition). The Reykjavík International Games of 2011 and 2012 stay domestic: most lifters there competed for clubs. Every other meet is **domestic**, the default.

On an international meet the public meet page shows each lifter's nationality, `Athlete.Country`, as a flag (`/images/flags/{alpha-2 in lower case}.svg`) where the club would stand, without the country code, with the Icelandic country name as tooltip and screen-reader text; the stored club is not shown. Countries without a flag file (`ANT`, `XEA`, `001`) show an outlined empty box of the flag's size. The nationality is the athlete's current country, not one stored per meet, so a foreign citizen who lifted for Iceland shows the flag of their own country. Domestic meets show the club column when any lifter has a club.

Admins set it with the "Alþjóðlegt mót" switch in the meet form. Existing meets were filled once by the `AddMeetIsInternational` migration, which marks a meet international when its title contains a whole word `IPF`, `EPF`, `NPF`, `WEPF`, `IWGA`, `World`, `European` or `Nordic`; or contains `Heimsmeist`, `Heimsleik`, `Evrópum`, `Norðurlanda`, `Smáþjóð`, `Sheffield`, `Special Olympics` or `Arnold`; or its place contains `Norway`, `Sweden`, `Denmark`, `Danmörk`, `Scotland`, `England`, `USA` or `Kingdom` (all case-insensitive). The rule is a guess; admins correct wrong meets in the form. Restoring the database from the old system replays the fill and drops those corrections.

An international meet, or a meet with `CalcPlaces` off, is never in the team competition (`IsInTeamCompetition`) and never shows team points (`ShowTeamPoints`): team standings come from automatic places, and an international meet is not part of the Icelandic team competition. `POST /meets` and `PUT /meets/{slug}` refuse such a combination with 400 (`Meets.TeamSettingsOnInternationalMeet`, checked first, or `Meets.TeamSettingsWithoutCalcPlaces`) and never correct it silently. The meet form locks the "Telur í liðakeppni ársins" and "Sýna stöðu félaga á mótssíðunni" switches off with the reason "Á ekki við um alþjóðleg mót" or, for a domestic meet, "Krefst sjálfvirkra úrslita"; undoing the cause before saving gives the switches back the values they had. `ShowTeamPoints` may be on while `IsInTeamCompetition` is off: a meet can show its own standings without counting in the yearly competition. `IsInternational` never changes `CalcPlaces`. The `ClearTeamSettingsOnInternationalAndManualPlacesMeets` migration switched both settings off on the meets stored before the rule; it recalculated no places.

### Registration opening and championships

`Meet.RegistrationOpensOn` is the day clubs can start registering lifters for a meet ("Skráning opnar" in the meet form, panel "Skráning"). Empty means the meet takes no registrations. An international meet takes none: `POST /meets` and `PUT /meets/{slug}` refuse a date on it with 400 (`Meets.RegistrationOnInternationalMeet`), and the form disables the field with "Á ekki við um alþjóðleg mót" and clears it when "Alþjóðlegt mót" is switched on.

Two deadlines follow from the meet's start date (KRAFT's competition regulation of 11 June 2026, articles 8, 11, 14 and 19):

- **Registration closes** 21 days before the start date. That day is included: clubs can register through the end of it. A meet on 06.02.2027 closes registration on 16.01.2027.
- **Weight class changes close** 14 days before the start date, also included: 23.01.2027 for the same meet.

`RegistrationDeadlines.For(startDate)` in `Contracts` is the one place that works them out; the API validates with it and the meet form shows both deadlines in the hint under "Skráning opnar". The opening day must be no later than the day registration closes; the API refuses a later one with 400 (`Meets.RegistrationOpensAfterDeadline`), also when only the start date changes, and the form shows "Skráning þarf að opna í síðasta lagi {date}, 21 degi fyrir mót." under the field. There is no earliest opening day. Dates are the server's UTC date, which is Icelandic time.

On the create page, choosing a start date fills in the opening day one calendar month before it, for a domestic meet whose field the admin has not touched. Editing a meet never fills it in. Existing meets have no opening day.

`Meet.IsChampionship` ("Meistaramót") marks a championship: lifters must have been in a club for 3 months before the meet instead of 1. It may be set on any meet, domestic or international. On the create page the switch follows the title, on when it starts with "Íslandsmeistaramót", "Bikarmeistaramót" or "Bikarmót" (ignoring case and leading spaces), until the admin changes the switch. The `AddMeetRegistrationOpensOnAndIsChampionship` migration marked the existing domestic meets whose titles start that way (ignoring case); the title is never read again, so a typo cannot change who may compete.

### Registration

A club admin registers the club's lifters for a meet on "Skrá keppendur" (`/meets/{slug}/registrations`). On screen the word is **skráning**; in code it is `Nomination` (the word in `docs/ipf-technical-rules-2026.md` § 5), because `Participation` is taken. A registration links a meet and an athlete with an age category and a weight class (table `dbo.Nominations`). It counts at once; KRAFT approves nothing. It stores **no club**: the page finds a club's registrations from the club history on the meet's start date, so a lifter who switches club before the meet moves to the new club's list, which then manages the registration.

- `GET /meets/{slug}/nominations?club={clubSlug}` (the caller's club when omitted) answers the meet, both deadlines (§ Registration opening and championships), the window (`NotTaken`, `NotOpenYet`, `Open`, `Closed`), the club's registered lifters, and its other lifters with status, refusal codes and, for those who can be registered, the age categories and weight classes offered. The lifters are those whose club on the meet's start date is the club. Others are listed registrable first, then those lacking only a kennitala and/or a date of birth, then the refused; within each, recent lifters first, then by name in Icelandic order.
- **Recent lifter.** `ClubLifter.IsRecent` is set, for every other lifter whatever their status, when the lifter competed (`Competed.On`, for any club, disqualified or not) in a meet that started on or after 1 January of the previous year, or when the club-history entry that gives their club on the meet's start date started then and is not estimated (`IsEstimated`). Today is the server's UTC date. `NominationQueries.GetRecentAthleteIdsAsync` works it out.
- **The club admin's page.** While registration is open it shows the dates line ("Skráningu lýkur", "Þyngdarflokkum má breyta til" and a link "{n} skráðir" / "1 skráður" to "Skráðir"), the reminder, "Beiðnir frá keppendum", then "Keppendur í félaginu" with "Bæta við nýjum keppanda" and a search field "Leita að nafni", then "Skráðir" and "Fjarlægðar skráningar". In any other window "Skráðir" and "Fjarlægðar skráningar" come before "Keppendur í félaginu", there is no count link and no "Skrá". Each other lifter belongs to one list (`ClubLifterLists.Of`):
  - **Open** ("Keppendur í félaginu"): a registrable recent lifter; a lifter lacking only a kennitala and/or a date of birth; and a refused lifter whose refusals are only `MembershipTooShort`, `DateOfBirthMissing` and `KennitalaMissing`, `MembershipTooShort` among them, with a joining date the club may correct (`CorrectableEntry`). The last two are open whether recent or not, because the club can fix them. An empty list says "Engir keppendur til að skrá".
  - **"Hafa ekki keppt nýlega ({n})"**, folded and left out when empty: registrable lifters who are not recent.
  - **Hidden**: every other refused lifter, for example a banned one, or one outside the meet's age groups (such as anyone but masters on a masters-only meet).
  - Search matches a trimmed text anywhere in the full name, ignoring case but not accents (is-IS). Matches show in the open list's card in this order: open, folded, hidden, registered and requesting lifters. A refused lifter is a grey row with the reasons and no buttons; a registered one shows "{age category} · {class} kg", "Skráð", "Breyta" and "Afturkalla" as allowed; one with a waiting request is a grey row "Hefur óskað eftir skráningu". The fold is hidden while searching.
  - "Skrá" registers one lifter with one tap. While it is sent only that row is busy; every other row, "Bæta við nýjum keppanda" and the dialogs stay usable. A lifter registered from the list stays in their row until the page is opened again, showing "{age category} · {class} kg", "Skráð", "Breyta" and "Afturkalla", and is also under "Skráðir" and in its count. Withdrawing them puts the row back in their list.
- **Suggested class.** For each lifter who can be registered, `ClubLifter` carries `SuggestedWeightCategoryId` and `SuggestedFromMeetOn`: the weight class of the lifter's latest recent result and the start date of its meet. A result counts when the lifter competed in it (§ Club members and activity, `Competed.On`: at least one attempt, published results, a start date not after today), for any club, it is not disqualified and its meet started on or after 1 January of the previous year; today is the server's UTC date. The latest is the one with the latest start date, ties going to the highest participation id; when the meet does not offer its class, no older result is tried. Both fields are empty when no result counts. `NominationQueries.GetSuggestedWeightCategoriesAsync` works it out for the page and for `RequestableMeet` (only when it has no refusals). The server sends the class even when the meet does not offer it; the page and the request dialog prefill it only when it is among the classes of the preselected age category (the first offered, which stays the lifter's own age group when the meet offers it, otherwise the open class), so "Skrá" works with one tap. Without a prefilled class an open row says, after the birth year, "Engin nýleg úrslit, veldu þyngdarflokk" when no result counts and "Veldu þyngdarflokk" when the meet does not offer the class, and "Skrá" stays off until a class is chosen. The suggestion only sets the starting value: choosing another age category keeps the class when that category offers it and clears it otherwise, and a cleared class does not come back. The request dialog shows "Úr síðasta mótinu þínu, {dd.MM.yyyy}." under "Þyngdarflokkur" while the prefilled class is chosen.
- `POST /meets/{slug}/nominations` (`AthleteSlug`, `AgeCategorySlug`, `WeightCategoryId`) answers 201. `DELETE /meets/{slug}/nominations/{id}` withdraws ("Afturkalla", after confirming) and answers 204; it is refused with 409 `Nominations.MeetStarted` from the meet's start date, and before that with 409 `Nominations.HasParticipation` when a participation is attached. After a withdrawal before the deadline the lifter can be registered again; after it the dialog says "Skráningu er lokið, svo aðeins KRAFT getur skráð keppandann aftur."
- Access goes through `ClubAdminAccess` (§ Club admin): a club admin acts only for their club, and a lifter whose club on the meet date is another answers 403 `Nominations.AthleteNotInClub`; a global admin passes; anyone else gets 403 `ClubAdmins.Forbidden`.
- Registering is open from `RegistrationOpensOn` through the day registration closes (21 days before the start, included). A meet with no opening day, or an international meet, takes none: 409 `Nominations.MeetTakesNoRegistrations` ("Mótið tekur ekki við skráningum"); before opening 409 `Nominations.RegistrationNotOpen` ("Skráning opnar {d}"), after closing 409 `Nominations.RegistrationClosed` ("Skráningu lauk {d}"). Dates are the server's UTC date.
- Who may compete (KRAFT's competition regulation of 11 June 2026, articles 3, 6, 8, 18 and 19) is one rule set, `NominationRules`, used by the page and the API. The API checks in this order and answers the first failure; the page shows every failure, joined by " · ":
  1. Club on the meet date is not the caller's (403, never listed).
  2. 409 `Nominations.MembershipTooShort`: the **joining date** is the start of the latest unbroken run of Icelandic club-history entries on or before the meet date (a switch between Icelandic clubs keeps the run; a country club entry breaks it). It must be no later than the start date minus 1 calendar month, or 3 for a championship (`IsChampionship`). "Byrjaði í félagi {d}. Þarf að hafa verið í félagi frá {d}."
  3. 409 `Nominations.AthleteBanned`: an active ban on the meet's start date. "Í keppnisbanni á mótsdegi."
  4. 409 `Nominations.TooYoung`: meet year minus birth year is 13 or less. "Verður 13 ára eða yngri á mótsárinu."
  5. 409 `Nominations.DateOfBirthMissing`. "Fæðingardag vantar"
  6. 409 `Nominations.AgeGroupNotOffered`: none of `AgeCategory.ResolveEligibleSlugs` is in the meet's age groups (§ Meet age groups). "Mótið er aðeins fyrir {unglinga / opinn flokk / öldunga, joined by "og"}."
  7. 409 `Nominations.AlreadyRegistered`: an active registration or a participation in the meet, also when the unique index refuses a simultaneous request. "Er þegar skráður á mótið."
  8. 409 `Nominations.KennitalaMissing` (§ Kennitala). "Kennitala þarf að vera skráð"
  9. The window, as above.
  10. 400 `Nominations.AgeCategoryNotOffered`: the category is not among the eligible slugs limited to the meet's age groups.
  11. 400 `Nominations.WeightCategoryNotOffered`: the class is not an era class valid on the meet date for the lifter's gender, with juniors-only classes only for `subjunior` and `junior` (the filter `WeightCategoryResolver` uses, `WeightCategoryQueries`).
- A lifter who lacks only a kennitala and/or a date of birth gets "Skrá kennitölu", a dialog with one field that saves through `PUT /athletes/{slug}/kennitala`; saving it fills a missing date of birth, and the checks run again. The club's page shows no kennitala.
- The page reminds: "Sendu nöfn aðstoðarmanna í tölvupósti til mótshaldara, með afriti á kraft@kraft.is." and, for a championship only, "Félög með 5 keppendur eða fleiri þurfa líka að útvega dómara."
- "Breyta" on a registered lifter opens "Breyta skráningu" with "Aldursflokkur" and "Þyngdarflokkur", offering the choices registering offers and preselected with the current ones; choosing another age category clears a weight class it does not offer. `PUT /meets/{slug}/nominations/{id}` (`AgeCategorySlug`, `WeightCategoryId`) answers 204. It is open from the day the registration exists through the day weight class changes close (14 days before the start, included), also when only the age category changes; after it 409 `Nominations.WeightClassChangesClosed` ("Þyngdarflokkum mátti breyta til {d}"). A registration with an attached participation (§ Weight class) cannot be changed: 409 `Nominations.HasParticipation` ("Keppandinn er þegar skráður í úrslit mótsins"). The classes are checked as in steps 10 and 11; access as for withdrawing; membership, ban, age and kennitala are not checked again. A withdrawn registration, one of another meet or none answers 404. The page shows "Breyta" only while the change is allowed (`RegisteredLifter.CanChange`).
- "Mitt félag" starts with "Beiðnir frá keppendum" (id `beidnir-keppendur`, with a count) when the club's lifters have waiting requests: `WaitingRequests` on `GET /teams/{slug}/admin-panel`, the unanswered requests for meets open for registration today (lapsed ones left out) whose lifter's club on the meet's start date is the club, the same requests "Næstu mót" counts per meet, across all meets, earliest answer deadline first, then oldest first, then by id. Each row reads "{birth year} · {meet}, {date} · Svara í síðasta lagi {last day}" and is answered as on the registration page. Without waiting requests the section is not shown.
- Then "Næstu mót": every domestic meet open for registration today, and every meet not yet started with an active registration whose lifter's club on the meet date is the club, by start date. An open meet reads "Skráningu lýkur {d} · {n skráðir}" with "Skrá keppendur"; a closed one "Skráningu lauk {d} · {n skráðir}", followed by " · þyngdarflokkum má breyta til {d}" while changes are allowed, with "Skoða skráningu". With none it says "Engin mót eru opin fyrir skráningu" and "Næst opnar {title} {d}" for the domestic meet whose opening day comes first after today (ties by start date, then title). The data is `UpcomingMeets` and `NextOpening` on `GET /teams/{slug}/admin-panel`.
- The meet page shows a club admin "{club}: {n skráðir}" with "Skráningu lýkur {d}" (or "Skráningu lauk {d}") and "Skrá keppendur" on a meet that takes registrations, from its opening day until it starts. The count is the club's registered lifters from `GET /meets/{slug}/nominations`.
- **Global admins** (KRAFT) handle the exceptions, under the regulation's article 1, which leaves exceptions to KRAFT's board, and article 19, which closes registration to clubs. `/meets/{slug}/registrations` shows a global admin, also one who administers a club, every club's active registrations from `GET /meets/{slug}/nominations/all` (global admins only), sorted by name in Icelandic order: "{club} · {age category} · {class} kg · {kennitala}", with "Ekkert félag" when the lifter has no club on the meet date. The page title is "Skráningar" with the register button ("Skrá keppanda" / "Skrá keppanda eftir frest", only while registering is allowed) beside it at the top. Under the dates line "Þarf að skoða ({n})" (a toggle with `aria-pressed`, disabled at 0) shows only the lifters who are "Ekki lengur hlutgengur" or "Kennitölu vantar"; "Leita að nafni" (trimmed, anywhere in the name, ignoring case but not accents, is-IS) and a club picker ("Öll félög ({n})", one entry per club with its count, "Ekkert félag" last) filter too. The three filters combine, the count reads "{shown} af {total}" while any is on, and no match reads "Enginn skráður fannst". The filters are client-side and survive reloads after "Breyta" or "Fjarlægja". "Skráð eftir frest" is a neutral pill (also on the club's page). The meet page bar shows a global admin "Öll félög: {n skráðir}" with the deadline line and "Sýsla með skráningar" (to `/meets/{slug}/registrations`) on a domestic meet with an opening day, at any date; a club admin's own bar keeps "Skrá keppendur".
  - A global admin registers any lifter (`POST /meets/{slug}/nominations`) from the opening day until the meet starts; before opening 409 `Nominations.RegistrationNotOpen`, from the start date 409 `Nominations.RegistrationClosed`. After the deadline the button reads "Skrá keppanda eftir frest" (before it "Skrá keppanda"), and the registration is stored with `RegisteredAfterDeadline`, shown as "Skráð eftir frest" (the double fee applies). A missing kennitala does not refuse a global admin; the registration shows "Kennitölu vantar" until the lifter has one. The dialog picks a lifter through `GET /athletes?search=&meetDate=` and checks them through `GET /meets/{slug}/nominations/check?athlete={slug}` (global admins only), which lists the refusals and offers the classes.
  - "Undanþága stjórnar" (`HasBoardExemption` on the command) lets a global admin past `Nominations.MembershipTooShort` (which also covers a lifter with no club, or a guest from a country club) and `Nominations.TooYoung` (article 3's written consent for a lifter under 14 is kept outside the system). The box shows only when the lifter's refusals are all of these two. A ban, the meet's age groups, a missing date of birth and an existing registration or result are never bypassed. The mark is stored only when a rule needed it. A club admin who sends it gets 403 `ClubAdmins.Forbidden`. Both marks are fixed when saved; moving the meet does not change them.
  - A global admin changes the age category and weight class (`PUT`) at any date, also after the meet, while no participation is attached; a late change is not marked "Skráð eftir frest".
  - "Fjarlægja" (`POST /meets/{slug}/nominations/{id}/removal`, global admins only, any date) takes a reason, trimmed, 1–200 characters (else 400 `Nominations.RemovalReasonRequired`), and is refused with 409 `Nominations.HasParticipation` while a participation is attached. It withdraws the registration and keeps the reason (`RemovalReason`). The club's page lists, under "Fjarlægðar skráningar", each of the club's lifters whose latest removed registration is not followed by an active one, with "Fjarlægð af KRAFT" and the reason. The global admin view offers only "Fjarlægja", not "Afturkalla".
  - "Keppti ekki" (`NominationMarks.DidNotCompete`) marks each active registration with no attached participation, for global admins and on the club's page, once the meet's last day (§ Ongoing meet) is before today (server UTC date) and the meet has actual results (§ Has actual results). Before that it shows nothing, since results are often typed days later. It is worked out on every read.
  - "Ekki lengur hlutgengur" is worked out on every read, for global admins and on the club's page: the rules run again on each active registration, and every refusal but an existing registration and a missing kennitala is shown with its page text, joined by " · ". A rule the board exempted the lifter from is left out. So a new ban, a corrected club date or a moved meet shows at once. Club admins see all the marks on their own lifters and cannot set them.
- **"Beiðni um skráningu"** (a lifter's request to be registered): a user whose athlete claim is approved asks their club to register them, and the club approves. The request is a `Nomination` row with `RequestedOn`/`RequestedBy`; until it is answered `RegisteredOn`/`RegisteredBy` hold the same time and requester.
  - A row is a **registration** when it is not withdrawn and either made directly or approved: `WithdrawnOn IS NULL AND (RequestedOn IS NULL OR ApprovedOn IS NOT NULL)` (`NominationQueries.IsRegistration`, `Nomination.IsActive`). Every count and list of registrations reads that one predicate, so requests count nowhere and are in no public answer (§ Registration vs competitor count). An **unanswered** request is a row with `RequestedOn` set and neither `ApprovedOn` nor `WithdrawnOn`; the filtered unique index on `[WithdrawnOn] IS NULL` therefore allows one registration or unanswered request per athlete and meet.
  - `POST /meets/{slug}/nominations/requests` (`AgeCategorySlug`, `WeightCategoryId`, optional `Kennitala`) answers 201. Checks, first failure answered: 403 `Nominations.NoLinkedAthlete` without an approved claim; 404 for an unknown meet; 409 `Nominations.NoClub` when the lifter has no club on the meet's start date ("Þú ert ekki í félagi á mótsdegi."); a sent kennitala is saved first when the lifter has none, through `PUT /athletes/{slug}/kennitala`'s rules (which fill a missing date of birth); 409 `Nominations.AlreadyRegistered` for an unanswered request; then steps 2–8 above; then the window, `Open` only (no global admin extension); then steps 10–11.
  - The last day to answer is the day registration closes (21 days before the start, included). From the next day an unanswered request has **lapsed** ("Rann út"). It is worked out on every read from the meet's current start date; nothing is written and no job runs. A lapsed request cannot be approved, declined or withdrawn (409 `Nominations.RegistrationClosed`) and is no longer shown to answer.
  - The club that answers is the one the lifter's history gives on the meet's start date, so a club switch moves the request to the new club; undoing the claim changes nothing. Access goes through `ClubAdminAccess`; a global admin answers too, and a club admin may approve their own request. A request waits on KRAFT when that club has no active admin (§ Club admin, "Beiðnir").
  - `POST /meets/{slug}/nominations/{id}/approval` (`AgeCategorySlug`, `WeightCategoryId`) answers 204: steps 2–8 and 10–11 run again with the club's classes and the first failure is answered while the request keeps waiting. Approving sets `ApprovedOn`/`ApprovedBy` and `RegisteredOn`/`RegisteredBy` to the answerer and time and keeps `RequestedOn`/`RequestedBy`: the same row becomes the registration. `POST /meets/{slug}/nominations/{id}/decline` (optional `Reason`, trimmed, at most 200 characters, else 400 `Nominations.DeclineReasonTooLong`) answers 204; it withdraws the row and sets `DeclinedOn`/`DeclinedBy`/`DeclineReason`, which the lifter sees. Answering a request no longer unanswered answers 409 `Nominations.RequestNotWaiting`. The approval also names the classes the lifter asked for as the club saw them (`RequestedAgeCategorySlug`, `RequestedWeightCategoryId`); when the request now holds other classes because the lifter changed it, the approval answers 409 `Nominations.RequestChanged`, writes nothing and the request keeps waiting. A change back to the classes the club saw counts as no change, and the club's own classes may differ from the lifter's freely. The club's list then says "Keppandinn breytti beiðninni. Skoðaðu hana aftur." and the reloaded row is preselected with the new classes, dropping the club's unsent choice. Declining has no such check.
  - `DELETE /meets/{slug}/nominations/requests/{id}` lets the user who asked withdraw an unanswered, unlapsed request (404 for anyone else); it then shows as if never made, and the lifter may ask again, as after a declined request, while registration is open.
  - `PUT /meets/{slug}/nominations/requests/{id}` (`AgeCategorySlug`, `WeightCategoryId`) lets the user who asked change the classes of an unanswered request and answers 204; it is checked in the order of withdrawing: 404 `Nominations.NotFound` for anyone else, 409 `Nominations.RequestNotWaiting` once answered, 409 `Nominations.RegistrationClosed` once lapsed, then the classes as in steps 10 and 11 (400 `Nominations.AgeCategoryNotOffered`/`Nominations.WeightCategoryNotOffered`). The other rules are not checked, since approval checks them again, and the kennitala cannot be changed. The change sets `ChangedOn`/`ChangedBy`; `RequestedOn` stays. A change and an approval at the same moment run in serializable transactions, so one of them is refused (the approval with `Nominations.RequestChanged`, the change with `Nominations.RequestNotWaiting`) and neither is silently lost. A registration, an approved request included, cannot be changed by the lifter; the club changes it.
  - A direct registration (`POST /meets/{slug}/nominations`) of a lifter with an unanswered request converts that row instead of inserting: a club admin's before the deadline, a global admin's late one after it (with `RegisteredAfterDeadline` and `HasBoardExemption` as for any registration).
  - `GET /meets/{slug}/nominations` and `/nominations/all` add `Requests`, the waiting (unlapsed) requests with name, birth year, club, request day, the classes asked for and the classes the club may choose. The registration page shows them first, under "Beiðnir frá keppendum" with a count, as "{birth year} · Óskaði {d}" (the global admin's view adds the club) with "Aldursflokkur" and "Þyngdarflokkur" preselected with the lifter's choice, "Samþykkja" and "Hafna", which opens "Hafna beiðni" with "Ástæða (valfrjáls, keppandinn sér hana)". An age category with a single option is shown as text beside "Þyngdarflokkur" instead of a select. The same row answers requests on "Mitt félag" and "Beiðnir" through the request's own meet (`/meets/{slug}/nominations/{id}/approval` and `/decline`): a refused approval shows its message ("Beiðninni hefur þegar verið svarað. Listinn hefur verið uppfærður.", "Skráningu er lokið, svo aðeins KRAFT getur skráð keppandann aftur." or "Keppandinn uppfyllir ekki skilyrði til að keppa á mótinu."), and after any answer the list reloads, so the answered row leaves it, and the menu numbers are read again. `WaitingNominationRequest` carries the birth year, the classes asked for and the classes that may be chosen, as `NominationRequest` does. A lifter with a waiting request is not repeated under "Keppendur í félaginu" (only a search shows them there). "Næstu mót" on "Mitt félag" adds "{n} beiðni" / "{n} beiðnir" (singular when n ends in 1 but not 11) to an open meet with waiting requests of the club's lifters (`ClubUpcomingMeet.WaitingRequestCount`), and lists those meets first.
  - `GET /users/me/nominations/requestable` (linked user, else 403 `Nominations.NoLinkedAthlete`) answers each domestic meet open for registration today without a registration or unanswered request of the lifter: the last day, the club, whether a kennitala is saved, the refusal codes (all failing rules but a missing kennitala, plus `Nominations.NoClub`) and, without refusals, the classes to ask for. The meet page shows "Viltu keppa?" to everyone while registration is open on a domestic meet, with one next step: a visitor reads "Skráðu þig inn til að óska eftir skráningu." with "Skrá inn", which returns to the meet after signing in (`/login?returnUrl=`); a signed-in user without an athlete finds and claims one, or waits for their claim (§ Athlete claims); international meets and closed registration show visitors and unlinked users no card. It shows the linked user "Viltu keppa?" with "Félagið þitt, {club}, samþykkir og skráir þig í síðasta lagi {d}." and "Óska eftir skráningu", which opens a dialog with "Aldursflokkur", "Þyngdarflokkur" and, only without a kennitala, "Kennitala" ("Aðeins beðið um hana í fyrsta sinn. KRAFT og stjórnendur félagsins sjá hana."), "Hætta við" and "Senda beiðni". A lifter who fails a rule sees "Þú getur ekki keppt á þessu móti" with each reason in the second person, joined by " · " (for example "Þú byrjaðir í félagi {d}. Á meistaramóti þarf að hafa verið í félagi frá {d}."). A waiting request shows "Bíður samþykkis félags", the classes, "félagið þarf að svara í síðasta lagi {d}", "Breyta" and "Draga til baka"; a registration "Skráð" with no "Breyta". "Breyta" opens the request dialog as "Breyta beiðni", preselected with the request's classes, without "Kennitala" or the latest-meet line; "Senda beiðni" sends the change. When the change is refused because the request was answered or lapsed meanwhile, the dialog says "Villa kom upp. Reyndu aftur síðar." and the card reloads.
  - **Live lists.** While "Mitt félag", "Beiðnir" or a meet's registration page is open, its lists of waiting requests and claims follow what waits without rows moving under the admin's finger. Whenever the live numbers (§ Club admin, waiting numbers) change, including only their `Revision`, the page fetches its own endpoint again and merges each list by id (`NominationId`, `ClaimId`): a row already shown keeps its place and takes the fresh data (a lifter's change shows the new classes and replaces an unsent choice of the admin's; the classes an admin picked on an unchanged request stay); a request or claim the admin can answer that is new goes at the bottom of its list, in the server's order, outlined until the page is opened again; one that no longer waits — answered by someone else, withdrawn or lapsed — stays where it was, greyed, with a neutral "Þegar svarað" pill and no controls. A claim that moves between the sections of "Beiðnir" is greyed in the one and added to the other. Heading counts count only rows still waiting, so they match the menu, and a section shown because it has rows stays while it holds greyed rows. The admin's own answer reloads the list and removes that row, as before; it is never greyed (an event arriving first may grey it until the reload lands). Other sections (upcoming meets, admins, linked users, answered claims, the registered and member lists) stay as shown. Opening the page again shows the server's order with no greyed rows: requests by answer deadline, claims oldest first.
- **"Mínar skráningar"**: a user whose athlete claim is approved (§ Athlete claims) sees their own registrations on their own athlete page, under the top card; nobody else sees the section, global admins included. `GET /users/me/nominations` answers only for the caller's linked athlete, 401 when signed out and 403 `Nominations.NoLinkedAthlete` without one. It lists meets that have not ended (§ Ongoing meet), one row per meet: the active registration, otherwise the unanswered request, otherwise the latest declined request, otherwise the latest withdrawn one (a request the lifter withdrew is left out); by start date, then title. A row shows the date tile, the meet, "{age category} · {class} kg" and, when active, "Skráð" with "hafðu samband við félagið til að breyta", plus "Ekki lengur hlutgengur" and its reasons as the club sees them (the other marks are not shown). A withdrawn one shows "Fjarlægð af KRAFT" with the reason when KRAFT removed it, otherwise "Afturkölluð af félagi". A waiting request shows "Bíður samþykkis félags", "félagið þarf að svara í síðasta lagi {d}", "Breyta" (the dialog as on the meet page) and "Draga til baka"; the row carries the request's age category slug and weight class id, and the classes it may be changed to (`MyRegistration.Options`, the classes the lifter may ask for, empty unless waiting); a lapsed one "Rann út" with "félagið svaraði ekki í síðasta lagi {d}"; a declined one "Hafnað" with the reason when given. Every meet from `GET /users/me/nominations/requestable` is listed too, merged by date, with "Skráning er opin til {d}" and "Óska eftir skráningu", or the refusal text instead; a declined row offers "Óska eftir skráningu" again while open. Only with nothing at all it says "Engar skráningar". The lifter cannot change or withdraw a registration; the club does. Only a waiting request can be changed by the lifter.
- **"Svör til keppanda"** (answers to the athlete): the front page tells a user each answer to them as an athlete that they have not seen, and "Mín síða" (on phones, in the menu; on desktop, in the user menu, whose button carries the same number) and the phone menu button show how many. Registration answers come from the row "Mínar skráningar" shows for each meet that has not ended (one per meet, so only the current state counts, and the notice drops once the meet has ended, seen or not); each notice has "Mínar skráningar" linking to the user's own athlete page:

  | Row | Answered at | Title | Detail |
  |---|---|---|---|
  | Skráð | `ApprovedOn`, else `RegisteredOn` | "Þú ert skráð(ur) á {meet}" | "{age category} · {class} kg · {dd.MM.yyyy}" |
  | Hafnað | `DeclinedOn` | "Félagið hafnaði beiðni þinni" | "{meet}, {date}" and " · {reason}" when given |
  | Rann út | 00:00 UTC the day after registration closes | "Beiðnin rann út" | "{meet}, {date} · félagið svaraði ekki í síðasta lagi {d}" |
  | Fjarlægð af KRAFT | `WithdrawnOn` | "KRAFT fjarlægði skráningu þína" | "{meet}, {date} · {reason}" |
  | Afturkölluð af félagi | `WithdrawnOn` | "Félagið afturkallaði skráningu þína" | "{meet}, {date}" |

  The user's latest claim adds one more (§ Athlete claims). An answer is **unseen** when made after the user's `Users.AnswersSeenOn` by someone other than the user (`ApprovedBy`, `RegisteredBy`, `DeclinedBy`, `WithdrawnBy`, `AnsweredBy`), so the user's own actions raise none; a lapse has no maker and always counts. `AnswersSeenOn` was set to the time the column was added for existing users, so answers from before then raise none, and a new user's starts at `CreatedOn`. They come as `Answers` (newest first) in `GET /users/me/waiting-requests` and its stream (§ Club admin, waiting numbers), which every signed-in user reads; the stream stays open for an admin, a linked athlete, a user with a waiting claim and a user with unseen answers, and a lapse or a meet ending is picked up by the periodic recount. `POST /users/me/answers-seen` (authenticated, 204; 401 signed out) sets `AnswersSeenOn` to now without changing `ModifiedOn`/`ModifiedBy`; the Web host calls it once "Mínar skráningar" has loaded with answers waiting, or when the athlete page a claim answer links to opens. A user's save is among those that make the streams count again, so the notices clear live on the user's other devices. A user who is also an admin sees the admin notices first, then the answers.
- Withdrawn registrations are kept with who registered and withdrew them and when (`RegisteredBy`, `RegisteredOn`, `WithdrawnBy`, `WithdrawnOn`, usernames as text); a change keeps who made the last one and when (`ChangedBy`, `ChangedOn`; empty when never changed). A filtered unique index allows one active registration per athlete and meet. A meet or an athlete with an active registration cannot be deleted (409 `Meets.HasNominations`, `Athletes.HasNominations`); withdrawn ones are deleted with them. A registration KRAFT removed is a withdrawn one with a `RemovalReason`.

### Meet age groups

`Meet.AgeGroups` says which **age groups** a meet is for ("Mótið er fyrir" in the meet form, panel "Skráning"). There are three fixed groups, stored as one flags value (`MeetAgeGroups` in `Contracts`): **juniors** ("Unglinga" in the form), the **open class** ("Opinn flokk") and **masters** ("Öldunga"). Any combination may be saved, on domestic and international meets alike, and it is stored as checked. Existing meets have none set (the `AddMeetAgeGroups` migration).

A meet with no group or all three is **open to everyone**. A meet with one or two groups is **limited**, and shows one label per group, in the order "Unglingar", "Opinn flokkur", "Öldungar": as pills on the front page cards and the meet list rows, and as tags in the meet page header (and in the form's preview, as the boxes are checked). An open meet shows no label.

Each group maps to the age-category slugs (§ Age-category slug) it covers: juniors to `subjunior` and `junior`, open to `open`, masters to `masters1`–`masters4`. A meet open to everyone covers all seven. `MeetAgeGroupsExtensions` in `Contracts` is the one place that holds the labels and the mapping.

---

### Unknown body weights

For many old meets the lifters' exact body weights are unknown, so the class limit was stored as the body weight. `Meet.ShowBodyWeight` is false only for these meets (192 of them, all from 2008 or earlier); every other meet has it true. When it is false, the public meet page shows only the year of birth under a lifter's name in the results table and phone list, with no body weight. The points ranking is unchanged, since it shows the age and weight class, not the body weight. The rankings page (`/rankings`) shows no body weight for these results: `GET /rankings` returns `BodyWeight` null for them, while their points are still calculated from the stored weight, as before. The strength map on that page leaves them off (`GET /rankings/map` returns no dot for them) and keeps them in the list. The results-entry page shows and edits body weight for every meet. No form or endpoint sets it: `POST /meets` always stores true and `PUT /meets/{slug}` keeps the stored value. `GET /meets/{slug}` still returns it. Should real weights turn up for such a meet, the value is changed in the database.

### Weight class

A participation's weight class is the era weight category valid on the meet start date, for the athlete's gender, with the smallest upper limit at or above the body weight. Juniors-only classes count only for the `subjunior` and `junior` age categories. The class is set on add and derived again only when an update changes the body weight or the age category. Places, team points and the record slots of both classes are then recalculated. If no class fits, the API answers 400 `Meets.NoMatchingWeightCategory` and changes nothing. Stored classes are not backfilled.

A lifter with an active registration (§ Registration) weighs in only in the registered class (`docs/ipf-technical-rules-2026.md` § 5 items 4 and 6). The class the body weight gives with the participation's age category must be the registration's weight class; a body weight exactly on the class limit is inside it. Otherwise `POST /meets/{meetId}/participants` answers 409 `Meets.OutsideRegisteredWeightClass` and changes nothing, whether the body weight is heavier or lighter. Adding the lifter attaches the registration to the participation (`Nominations.ParticipationId`, one participation per registration by a filtered unique index), in the same transaction; the attach is a conditional update, so of two admins weighing in the same lifter at once the second gets 409 `Meets.AthleteAlreadyRegistered` and nothing of theirs is kept. Without an age category in the command the registered one is used. Removing the participation clears the link (`ON DELETE SET NULL`), which puts the lifter back among those waiting for the weigh-in. A lifter without a registration is not limited to a class. A class registered by mistake is corrected by a global admin on the registration page ("Breyta"), which is allowed while no participation is attached. The `AddNominationParticipation` migration attached each active registration to the participation its lifter already had in the meet.

### Correcting a participation

On the results-entry page each lifter has one "Breyta" button. Its dialog "Breyta keppanda" corrects the body weight and age category together, and removes the lifter after a second click on "Fjarlægja keppanda". `PATCH /meets/{meetId}/participations/{participationId}` saves both in one request: all or nothing, with one recalculation when the body weight or the age category changes.

- **Age category**: absent keeps the stored one. The lifter may be moved to the categories `AgeCategory.ResolveEligibleSlugs` gives for their date of birth and the meet date (only `open` without a date of birth); `MeetParticipation.EligibleAgeCategorySlugs` lists them. Sending the stored category is accepted even when the lifter is no longer eligible for it. Any other category answers 400 `Meets.AgeCategoryNotEligible`; an unknown slug answers 404 `Meets.AgeCategoryNotFound`.
- **Club**: "Breyta keppanda" takes no club; the club comes from § Club history. At a domestic meet the dialog shows the stored club as text ("Ekkert félag" when none) with the link "Breyta á síðu keppanda" to `/athletes/{slug}`; at an international meet it shows no club.
- **Registered class**: when a registration is attached (§ Weight class), a body weight or age category that would give another class than the registered one is refused with 409 `Meets.OutsideRegisteredWeightClass` and nothing changes; the dialog stays open and shows "{body weight} kg er utan {class} kg flokks" (body weight with two decimals and a comma, e.g. "82,45 kg er utan 74 kg flokks"). `MeetParticipation.RegisteredWeightCategory` holds the registered class, null without a registration. Saving unchanged details is never refused. The registration's own age category and class do not change.
- **Weight class**: derived again by § Weight class. Before saving, the dialog asks `GET .../weight-category?bodyWeight=&ageCategorySlug=` for the class the update would set, which changes nothing, and shows "Fer úr {X} kg í {Y} kg flokk" when the class would change.

### Results entry

Admins type finished results from a score sheet on `/meets/{slug}/results`. Lifters are grouped by age category and gender, then weight class, as on the public meet page, but within a class they are listed by name in Icelandic order, so a row never moves while results are typed; the place changes in its column. Each discipline of the meet has three open fields per lifter, empty until an attempt is typed. A field is saved when it is left changed; emptying a filled field deletes the attempt. A field shows the weight to the hundredth, as it is stored, so a saved 102,25 is neither rounded nor saved again.

- **Unreadable** — a value that is not a weight above zero is not saved: "Ekki gild þyngd".
- **Order** — a changed round lower than an earlier round, or higher than a later one, of the same discipline (failed rounds included) is not saved, and the message names that round and weight, e.g. "Lægra en 1. tilraun (210,0)". When a change to another round makes it valid, it is saved.
- **Warnings** — a saved weight that is not a multiple of 2,5 kg, or more than 50 kg above the previous round, is marked but saved. The jump wins when both apply.

A field is **unsaved** once it is left with a value the server has not confirmed: a save still waiting or on its way, a failed save, or a value that fails the checks above. A status above the table reads "Vista…" while a save is on its way, otherwise "{n} óvistuð" (a count ending in 1 but not in 11) or "{n} óvistaðar", and "Allt vistað" when nothing is unsaved. A save or delete that cannot reach the server, times out or gets a 5xx answer keeps the typed value, marks the field ("Ekki vistað enn" when focused) and is tried again up to three times, after about 1, 2 and 4 seconds, in the lifter's save order; after that "Reyna aftur" sends every such field once more. A 4xx answer is not tried again: the message shows under the field ("Tilraunin er ekki í réttri röð" for an order the server refuses, otherwise "Villa kom upp. Reyndu aftur síðar."), and a 401 is left to the session-expired login redirect. Leaving the page with unsaved fields asks for confirmation, except for that redirect; a removed lifter's fields no longer count.

**Bíða vigtunar** lists, below the add bar, every active registration without an attached participation, from `GET /meets/{slug}/nominations/awaiting-weigh-in` (admins, and meet operators by § Meet operator): name, then "{class} kg · {age category} · {club}" (the club on the meet's start date, "Ekkert félag" when none), sorted by name in Icelandic order, with a count. It lists them however long after the meet, since results are often typed days later, and is left out when nobody waits. Each row has a body weight field and "Skrá vigt", which sends the registered age category to `POST /meets/{meetId}/participants`; the lifter then moves to the results table. A refused body weight shows "{body weight} kg er utan {class} kg flokks" under the row, keeps the typed value and the row stays; an unreadable one shows "Ekki gild þyngd". Under the list: "Keppendur sem mæta ekki eða ná ekki vigt verða hér áfram og fá engin úrslit." with "Breyta skráningu", a link to `/meets/{slug}/registrations`. Adding a registered lifter through the add bar attaches the registration by the same rule and shows the same message.

**Úr leik** shows on the entry page when the lifter is banned on the meet date (see *Active ban*), or when all three rounds of one discipline are saved as failed. `Disqualified` alone does not show it: it is also true for a lifter with no good lift yet, such as one with failed rounds and empty fields left. Place shows only when the lifter is not disqualified and has one; total and IPF points show only when the lifter is not disqualified and has a total.

### Result modes

`Meet.ResultModeId` sets how a meet's age classes are ranked.

- **1, `Normal` ("Venjuleg")**: each age class is ranked on its own. A lifter appears once, in their own age class, with the stored `Place`.
- **2, `AgeCategoriesAndOpen` ("Opinn flokkur og aldursflokkar")**: everyone competes in the open class, and juniors, masters and sub-juniors are also placed in their own age class. The stored `Place` is the open-class place. The national championships of 2009 to 2014 use this mode. When the meet calculates places, the stored `Place` and team points are given within meet and weight class across all age categories, by higher total, then lower body weight, then lower lot number; disqualified lifters and those without a total get no place and no points. Changing the result mode ranks the meet again.

In mode 2 the public meet page lists, per gender, "Opinn flokkur" first with every lifter of that gender, whatever their age category, ranked by the stored `Place`; it is shown even when nobody is registered in the open category. Each other age class then lists its own lifters again, ranked by their place within gender, age class and weight class: higher total first, then lower body weight, then lower lot number; disqualified lifters and those without a total get no place. `GET /meets/{slug}/participations` computes that place at read time as `AgeCategoryPlace` and stores nothing. The age filter always offers "Opinn flokkur"; choosing it shows only the open class with everyone, and choosing another class shows only that class. The shown count and the points ranking count each lifter once. The results-entry page, athlete pages and medal counts use the stored `Place` in both modes.

### Live meet page

While the meet last read is ongoing (§ Ongoing meet), its page updates by itself: a saved, changed or deleted attempt, participation or meet, and a finished record rebuild, reach every open page within a few seconds, without a reload, keeping the chosen filters and the scroll position. This holds in every state of the page, so the first saved attempt turns **"Skráðir keppendur"** into results, and an unpublished meet keeps showing "Úrslit hafa ekki verið birt." The header shows the tag **"Í beinni"** first among its tags, the results count line adds **" · Uppfærist sjálfkrafa"**, and a row whose attempts, total, place, points or record marks changed (or that is new) is highlighted for 5 seconds. A meet that is not ongoing shows none of these and opens no stream. When a read finds the meet no longer ongoing, the page keeps that data and drops the tag, the suffix and the stream.

`GET /meets/{slug}/stream` (anonymous; not found unless the meet is ongoing) sends server-sent events that say only that the meet changed and carry no results (docs/adr/0008-live-updates-over-server-sent-events.md). Every viewer reads the results through the meet endpoints, so `Meet.WithholdsResultsFrom` stays the only rule on who sees them. The Web host holds one stream per meet however many pages show it and reads the meet once per change, in the view of a signed-out visitor, for every viewer who is not an admin; changes within one second share one read. An admin reads again with their own sign-in, so they keep unpublished results. The Web host reconnects a dropped stream with a growing wait and reads again, and reads at least every 5 minutes, which also covers writes that bypass `SaveChanges`. Results typed days after a meet are not live.

## Meet Visibility

### PublishedResults vs. having results

`PublishedResults` is a **manually set flag** on the Meet — an editorial decision to make the meet's results page public. It defaults to `true` at meet creation and says nothing about whether result data exists. A meet can be published yet empty.

For an unpublished meet, `GET /meets/{slug}/participations` and `GET /meets/{slug}/team-points` withhold the results from everyone but admins: they answer 200 with an empty list and empty standings. The meet page then tells visitors "Úrslit hafa ekki verið birt." and shows admins the results under the notice "Úrslit eru ekki birt. Aðeins stjórnendur sjá þau." For visitors an upcoming meet shows its date first, so the upcoming message wins over the unpublished one, and the unpublished one over "Engin úrslit hafa verið skráð." Open registration and the list of registered lifters (§ Registration vs competitor count) come before all three. Everywhere else the flag applies to every role, admins included: an unpublished meet sets no records, and it is left out of an athlete's participations, personal bests and latest weight class, of rankings and of team competition. Publishing a meet rebuilds the record slots its results reach, so its records appear then; unpublishing removes them and the previous record in each slot is current again. A new public read over participations filters on `Meet.PublishedResults` the same way; reads of record rows need no filter of their own.

### Has actual results

A meet **has actual results** when at least one of its participations has at least one recorded attempt. This is a **data-existence check**, independent of `PublishedResults`. A meet where every lifter bombed out (all totals 0) still has actual results — the attempts happened.

The strictness ladder, for reference: has participants (registrations only) < has recorded attempts (**the chosen definition**) < has a valid total (`Total > 0`, the idiom used for individual-athlete result checks in rankings and records).

### Dashboard eligibility for past meets

The dashboard's recent-meets list shows only past meets (`StartDate <= today`) that are published (`PublishedResults`) **and** have actual results. The filter is role-agnostic — admins see the same list; empty past meets remain reachable via the meets index, which deliberately lists all meets.

The meets page's **"Nýjustu úrslit"** uses the same published-and-has-actual-results rule and order, with its own date filter: the meet's last day is before today (§ Ongoing meet). So the dashboard can already show a multi-day meet's results while `/meets` still marks it "Í gangi".

The same rule selects the **spotlight meet** (the newest eligible meet) and the **previous meets** (the next three). Eligible meets are ordered by `StartDate` descending, then `MeetId` descending, so two meets on the same date have a stable order.

### Season year

The **season year** is chosen by the server: the current year once it has at least one eligible past meet (see above), otherwise the previous year. The dashboard's season stats, top rankings and team standings all use it, so in early January they show the previous year until the first meet of the new year has results. The client does no date logic; it renders the year it receives. The rankings page uses it too: with no year in its address, `GET /rankings` ranks the season year and returns it, and the page names it in its heading ("Stigatöflur 2026"). `year=all` ranks every year and returns no year.

### Best lifter

A meet's **best lifter**, per gender, is the participation with the highest IPF points among the meet's participations that are not disqualified and have `Total > 0`. Ties break on lower body weight, then on the earlier participation. IPF points follow the meet page's rule: powerlifting meets score the total, bench meets score the bench press, other meet categories score 0. The dashboard shows it as "Stigahæst" for women and "Stigahæstur" for men. The same eligibility and order give each eligible participation its **points rank** within its gender; the best lifter is points rank 1. The meet page shows the rank-1 lifters in its header and ranks everyone in its "Stig" view when the meet calculates places and has IPF points. This is not the official IPF best-lifter award, which has its own rules (`docs/ipf-technical-rules-2026.md` § 1.2, item 6).

### Record holder

A **record holder** of a meet is an athlete with at least one record set at that meet (the lifters the meet page's records filter shows). An athlete counts once however many record rows they hold (progressive records, several age categories). They are listed with the distinct base lifts: a "(stök grein)" category folds into its base lift, in the order Hnébeygja, Bekkpressa, Réttstöðulyfta, Samtala.

---

## Age Categories

### Age-category slug

The **slug** is the canonical machine code for an age category: `open`, `subjunior`, `junior`, `masters1`–`masters4`. It is the value stored on the `AgeCategory` reference row (7 fixed rows), used in routes (`/records/{gender}/{ageCategory}`), form option values, and API filters. The DB `Title` column ("Open", "Masters 3") is an English legacy label inherited from the old system and is never shown in the UI.

### Icelandic age-category label

The user-facing name, produced solely by `DisplayNames.ToAgeCategoryLabel(slug, gender)` in Contracts: `open` → "Opinn flokkur", `junior` → "Unglingaflokkur", `masters1`–`masters4` → "Öldungaflokkur 1–4", and `subjunior` → "Drengjaflokkur" (male) / "Stúlknaflokkur" (female) — the only gender-dependent label, so gender must always be passed when the slug can be `subjunior`. Unknown input yields `string.Empty`, not the input. The Icelandic names are an invention of this codebase; the old system displayed English titles.

### Translation boundary convention

Age-category **display fields in DTOs carry the finished Icelandic label, translated server-side in the handler** (from slug + gender, falling back to the raw `Title` when translation yields empty). The client renders DTO display fields verbatim. Client-side calls to `ToAgeCategoryLabel` are reserved for slug-as-data cases where no DTO display field exists: route parameters and the age-category strip (`RecordBoardPage`), form option values (`AddParticipantForm`, `EditParticipantDialog`), and client-computed slugs (`BirthYear`). Fields carrying a slug are named `*Slug` (e.g. `AgeCategorySlug`); a field named `AgeCategory` in a DTO is always the Icelandic label.

### Slug cascade

A record set in a more specific category can also count in broader ones. `AgeCategory.GetCascadeSlugs` expands a biological slug (from `AgeCategory.ResolveSlug(dateOfBirth, meetDate)`, per IPF age bands) into all categories the lift competes in; the meet results list every category a lift or total set a record in (`MeetAttemptRecords`), open first.

---

## Bans and Disqualification

### Ban

A **Ban** is a period during which an athlete is prohibited from competing. It is defined by `FromDate` and `ToDate`. Comparisons are made at **date granularity** (time-of-day is ignored).

### Active ban

A ban is **active** on a given date when that date falls within `[FromDate, ToDate]` inclusive. Multiple bans may overlap — removing one does not clear the active status if another covers the same date.

### Meet date used for ban checks

The meet's start date is used as the reference date when evaluating whether an athlete has an active ban. This is a pragmatic approximation (see WADA note below).

### Disqualification derivation

A participation's disqualification status is **derived**, never set manually. It is recomputed whenever attempts are recorded. The formula is:

> Disqualified = bombed out OR has active ban on meet date

where:

- **Bombed out** — the athlete has zero good lifts in any discipline the meet category requires (Squat, Bench, Deadlift for Powerlifting; Bench for Benchpress; Deadlift for Deadlift; Bench and Deadlift for PushPull)
- **Rounds counted** — only attempts in rounds 1-3 count toward bests and totals; a round 4 attempt changes neither
- **Has active ban** — the athlete has at least one ban whose date range covers the meet's start date

### Preserved values for banned athletes

Banned athletes keep their computed Total, Wilks, and IpfPoints values. Only the disqualification flag is set. This distinguishes the two disqualification causes:

| Condition | Disqualified | Total |
|---|---|---|
| Bomb-out | yes | 0 |
| Active ban | yes | > 0 |

### Downstream effects

All views — rankings, personal bests, team points, meet display — filter on the disqualification flag. Setting it at the source propagates correctness everywhere without additional special-casing.

### Retroactive cascade

When a ban is added through the Athlete aggregate root (`Athlete.AddBan`), a domain event is raised. The event handler runs a retroactive cascade for all participations whose meet falls within the ban period. Ban removal has no write path yet, and no endpoint calls `AddBan` yet; bans present in the database were inserted directly and never ran the cascade.

1. Recompute totals and disqualification status
2. Recompute meet placements, excluding disqualified athletes from ranked positions
3. Rebuild record slots for affected age/weight/discipline combinations

---

## Athlete

### Latest weight class

An athlete's **latest weight class** (`AthleteDetails.LatestWeightCategory`) is the weight category of their most recent non-disqualified participation, by meet start date. It is resolved on the API and shown verbatim in the athlete hero; it is `null` when the athlete has no valid participation.

### Active athlete

An athlete is **active** when both hold:

1. They competed in the current or previous calendar year (UTC), by the rule in § Club members and activity: a participation with at least one attempt, for any club, in a meet with `PublishedResults` whose start date is not in the future. A disqualified result still counts as having competed.
2. They are Icelandic by nationality (`Athlete.Country`) or their current club's country is Iceland. A foreign guest at an Icelandic meet whose club is foreign, or who has no club, is not active; a foreign national competing for an Icelandic club is.

The "competed" rule is one predicate (`Competed.On`) shared by club member activity and the athletes page, so the two never disagree on the year window. `GET /athletes/overview` returns `ActiveFromYear` (the previous calendar year) and only the active athletes, sorted as in § Name matching, so the athletes page opens on them; former athletes are reached through search or the letter pages. The rule is one expression (`ActiveAthleteRule.On`) shared by the overview and `GET /athletes`, whose rows carry `AthleteSummary.IsActive`.

### Recent weight classes

An active athlete's **recent weight classes** (`ActiveAthlete.RecentWeightCategories`) are the distinct weight categories of their non-disqualified participations with at least one attempt, in started meets with published results, since 1 January of `ActiveFromYear`, most recent first (by meet start date, then participation). The list can be empty, for an athlete whose recent results were all disqualified.

It differs from the **latest weight class**, which is a single category taken from the athlete's whole career, needs no attempt and has no date window. A weight class belongs to a result, not an athlete, so an athlete who moved between classes has several recent ones.

### Name matching

`GET /athletes?search=` matches on the athlete's name, never the slug. Name and query are folded the same way: whitespace collapsed and trimmed, lower-cased, `ð` to `d`, `þ` to `th`, `æ` to `ae`, then accents removed. The query is split on whitespace and every word must occur in the folded name, in any order. A query that folds to nothing counts as blank and returns every athlete.

Names are returned with whitespace collapsed and sorted with an `is-IS` comparer (A, Á, B … Þ, Æ, Ö), then by date of birth (unknown first), then by slug.

### Initial letter

An athlete's **initial letter** is the first character of their name with whitespace collapsed and trimmed, upper-cased in `is-IS`. Á, Í, Ó, Ú, Ý and Ö are letters of their own, apart from A, I, O, U, Y and O. `GET /athletes/overview` returns `AthleteCount` (every athlete in the register, active or not) and `Letters`, the count per initial letter, listing only letters with athletes, in `is-IS` order. `GET /athletes?letter=` keeps the athletes under one letter; the letter is upper-cased in `is-IS` first, and a value that is no initial returns an empty list.

---

### Athlete claims

A logged-in user claims that an athlete is them with "Þetta er ég" on the athlete's page; on screen the claim is a **beiðni**. A global admin approves or rejects it on "Beiðnir" (`/claims`, Admin). An approved claim is the **link** between the account and the athlete, shown to the user as "Mín síða" in the menu and the top bar. The admins of the athlete's club answer it too, on "Mitt félag" (§ Club admin). The record is `AthleteClaim` (table `dbo.AthleteClaims`), with status `Waiting`, `Approved`, `Rejected`, `Withdrawn` or `Undone`.

- A user has at most one waiting or approved claim (a unique index on `UserId` over those statuses), and an athlete at most one approved claim (a unique index on `AthleteId` over `Approved`). Any number of users can wait for the same athlete; "Beiðnir" says how many ("2 vilja þennan keppanda").
- The page offers "Ert þetta þú?" only to a logged-in user without an athlete or a waiting claim, on an athlete without a user. `GET /athletes/{slug}/claim` (authenticated) answers `CanClaim`, `Waiting` (the caller's own claim), `Mine` or `NotOffered`; visitors never call it, so no public answer says whether an athlete has a user.
- `GET /users/me` answers the caller's own waiting claim as `WaitingClaim` (athlete slug, name and `WaitsOnClub`: the athlete's current club has an active club admin, the rule "Beiðnir" uses to sort claims), and null once it is approved, rejected or withdrawn. No other answer carries it.
- **The meet page** offers the claim too, as the first step to compete (§ Registration). While registration is open on a domestic meet (`MeetDetails.IsRegistrationOpen`), "Viltu keppa?" shows a signed-in user without an athlete or a waiting claim, global admins included, "Finndu þig á listanum til að byrja.", a search ("Leita að nafni", from 2 trimmed characters, `GET /athletes?search=`, rows "{name}" over "{birth year} · {club}" without the missing parts) and "Finnurðu þig ekki? Biddu félagið þitt að bæta þér við.". Picking a row asks `GET /athletes/{slug}/claim`: `CanClaim` offers "Þetta er ég", which opens the same dialog as on the athlete page, and anything else says "Ekki er hægt að tengjast þessum keppanda. Hafðu samband við KRAFT.". With a waiting claim the card says "Félagið þitt þarf fyrst að samþykkja að þú sért {name}." ("KRAFT þarf fyrst …" when the claim does not wait on a club), the name linking to the athlete page; a rejected claim brings the search back. The search answer (`AthleteSummary`) has no user or claim field, so a visitor's calls say nothing about who has a user.
- A waiting claim from a self-registered account (§ Self-registered accounts) is marked "Óstaðfest netfang" on "Beiðnir" and "Mitt félag", after "{n} vilja þennan keppanda" when both apply. Approving it first asks "Samþykkja tengingu": "{name} stofnaði aðganginn án þess að netfangið væri staðfest. Hafðu samband við keppandann, til dæmis í síma, og fáðu staðfest að þetta sé rétt manneskja. Notandinn sér kennitölu keppandans.", {name} being the account's name. Only its "Samþykkja" approves; "Hætta við" changes nothing. The mark warns and never blocks approval. Claims from admin-created accounts are not marked, and a deleted user's claim is no longer waiting. The flag travels as `WaitingAthleteClaim.UserIsSelfRegistered`, in `GET /claims/waiting` and the club admin panel.
- Approving a claim rejects every other waiting claim on the same athlete in the same serializable transaction. Answering a claim that is no longer waiting answers 409 `AthleteClaims.NotWaiting`, so the second of two admins answering at once is refused and the list reloads.
- The user withdraws a waiting claim ("Draga til baka") and ends a link ("Þetta er ekki ég", after confirming); a global admin ends one with "Rjúfa tengingu" under "Afgreiddar", and a club admin on "Mitt félag". A rejected, withdrawn or undone claim does not stop the user from claiming again, and an undone athlete can be claimed again.
- The answer to the user's latest claim is told on the front page until seen (§ Registration, "Svör til keppanda"), answered at `AnsweredOn`: approved, "Þú ert tengd(ur) við {athlete}" with "Mín síða"; rejected, "Beiðni þinni um að vera {athlete} var hafnað" with "Skoða keppanda", linking to the claimed athlete's page, and opening that page marks it seen. A withdrawn or undone claim raises none.
- "Afgreiddar" lists approved, rejected and undone claims, newest answer first, 20 at a time. Withdrawn claims were never answered and are not listed.
- A claim is never deleted when it ends. It keeps who asked, answered, withdrew or undid it and when, with usernames stored as text. Deleting a user withdraws their waiting claim and undoes their approved one, then sets `UserId` to null.
- An athlete with a waiting or approved claim cannot be deleted (409 `Athletes.HasActiveClaim`); ended claims are deleted with the athlete.

### Kennitala

An athlete's **kennitala** is the Icelandic national id. It is optional, stored on the athlete (`Athletes.Kennitala`, `char(10)`) and seen by very few. KRAFT requires one when a club registers a lifter for a meet, so registration refuses a lifter without one (§ Registration). The value object is `Kennitala` (`ValueObjects/Kennitala.cs`).

- It is ten digits, typed with or without a hyphen after the sixth and stored without it; it is shown as `DDMMYY-NNNN`. Digits 1–6 are the day, month and year of birth, and the tenth gives the century: 8 → 1800s, 9 → 1900s, 0 → 2000s. Ten digits that form no real date of birth (a company's day + 40, another last digit, a date in the future) are refused with `Kennitala.Invalid`.
- The check digit (the ninth) is not validated: Þjóðskrá issues kennitölur without a valid check digit (<https://www.skra.is/folk/eg-i-thjodskra/um-kennitolur/kennitolur-an-vartolu/>).
- A global admin, the athlete's linked user (an approved claim) and the active club admins of the athlete's current club read and save it. Everyone else gets 403. Once saved, the linked user and club admins can still read it, but only a global admin changes or removes it.
- No two athletes have the same kennitala: a filtered unique index on `Kennitala`, answered as 409 `Kennitala.Taken` ("Þessi kennitala er þegar skráð. Hafðu samband við KRAFT.").
- Its date must equal the athlete's date of birth, or it is refused with `Kennitala.DateOfBirthMismatch` ("Kennitalan passar ekki við fæðingardaginn. Hafðu samband við KRAFT."). An athlete without a date of birth gets it from the kennitala, which raises `AthleteResultInputsChangedEvent` and recalculates results as when an admin edits the date of birth. Removing the kennitala keeps the date of birth.
- `GET /athletes/{slug}/kennitala` returns it, and `PUT /athletes/{slug}/kennitala` saves it (null removes it). The one other read is `GET /meets/{slug}/nominations/all`, for global admins only, which carries each registered lifter's kennitala (null when missing) so the registration page needs one request. It never appears in a route, a query string, a log or an error description.
- The athlete page shows the card "Kennitala" only to global admins and to the linked user (claim state `Mine`): "Ekki skráð" with "Skrá kennitölu", or the kennitala, with "Breyta" for global admins.
- Undoing a claim leaves the kennitala on the athlete.

## Records

### Record slot

A **record slot** is one current-record position keyed by equipment era × discipline (record category) × age category × weight category. `IsCurrent` marks the row holding the slot; superseded rows are retained as history. The athlete details page shows only current-era slots (`Era.EndDate` in the future) the athlete currently holds.

### Record standard

A **record standard** (`Record.IsStandard`) is the weight a lift in that record slot must exceed to set a record. The federation sets it, with or without a lifter: a standard with a lifter credits that lifter's attempt; one without a lifter reads as "Íslenski staðallinn". A **0 kg standard** is a placeholder and reads as no record: the slot shows "Ekkert met", and the record page lists no entry for it.

### Record page

A **record page** shows one record slot at a lasting address, `/records/{gender}/{ageCategory}/{weightClass}/{lift}` with `equipmentType` and `era` (omitted for the current era), where `{weightClass}` is the `WeightCategory.Slug` and `{lift}` is `squat`, `bench`, `deadlift`, `total`, `bench-single` or `deadlift-single`. It shows the record the board shows for the slot (heaviest row, then latest `RecordId`) and every row above 0 kg, ordered by date, then weight. The address never uses a `RecordId`, because record recomputation can delete rows.

### Record cascade

A **single successful attempt can set multiple records at once**. Two axes cascade independently:

- **Age categories** — the attempt counts in every age category the athlete qualifies for on the meet date, cascading toward the open category. A masters lifter cascades down through the younger masters bands (e.g. M4 → M3 → M2 → M1 → O); a junior lifter cascades up (e.g. sub-junior → junior → O).
- **Record type** — a lift can take both the full-meet (within-powerlifting) record and the single-lift record for that discipline.

Example ceiling: an M4 deadlift record cascading to open can be **8 different records** (O, M1, M2, M3, M4 across single-lift and full-meet types).

UI displaying "this result is a record" must therefore handle one result mapping to many record slots.

### Equipment era

Records are scoped by equipment: **classic** (raw) vs. **equipped**, and by era (`Era` date range). Only slots in the current era are "current records".

### Single-lift and discipline flags

- **Single-lift record** (`IsSingleLift`) — set in a single-lift meet (e.g. bench-only). Marked "SL" in the UI.
- **Within-powerlifting record** (`IsWithinPowerlifting`) — a bench/deadlift record achieved during a full powerlifting meet.
- **Standalone-discipline record** (`IsStandaloneDiscipline`) — the discipline is contested as its own event.

### Personal best vs. record

A **personal best** is the athlete's best result per equipment × discipline × single-lift combination. A personal best may simultaneously hold multiple current record slots (via the record cascade). Which slots a PB holds is server-derivable knowledge — the record rows stem from the same result — and is computed on the API, not re-derived client-side.

### Current record disciplines (of a participation)

**Current record disciplines (of a participation)**: the disciplines (the total = `Discipline.None`) in which a participation's attempts hold a current, current-era record slot. The API computes them (`AthleteParticipation.CurrentRecordDisciplines`); the list is empty for disqualified or superseded results. The athlete career table highlights these lifts as "Íslandsmet sett á mótinu, enn í gildi".

---

## Rankings

### Points per discipline

The rankings page (`/rankings`) ranks each Icelandic lifter once, by their best IPF points in the chosen discipline, year, equipment and gender. Total uses the IPF GL powerlifting formula on the total, and bench press the bench-press formula, both labelled "IPF stig". The IPF publishes no formula for squat or deadlift alone, so these two rankings score the lift's share of the total's IPF points: the powerlifting formula applied to the single lift. They are labelled "Stig úr samtölu" with the line "Hluti lyftunnar í IPF stigum samtölunnar". results.kraft.is lists the totals in its squat and deadlift rankings; that is deliberately not followed, so this is an exception to matching the live site's values.

The rankings page also draws a **strength map** per gender: a dot per ranked lifter with body weight across and lifted weight up, under dashed lines of equal points from the same formula, at 40, 60, 80 and 100 points for total and bench press and 20, 30 and 40 for squat and deadlift. `GET /rankings/map` returns the dots, with their list ranks, and the lines; the lines are worked out on the server by `IpfPoints.LiftFor`, the inverse of the formula, so the client holds no copy of it. The map needs one formula, so equipment "Allt" draws no map (`Rankings.MapNeedsEquipment`). With "Öll ár" only the top 200 lifters on the map are drawn; the list still reaches everyone.

---

## User

### Account identification

An account is identified by its **username** (`Users.Username`) or its **email** (`Users.Email`, optional). Both are unique ignoring letter case.

- `POST /users/login` takes one identifier, labelled "Notandanafn eða tölvupóstfang" on the login page, and accepts either a username or an email, ignoring letter case.
- A username match wins over an email match: an account whose username equals another account's email is the one logged in. An account without an email logs in only with its username.
- An unknown username or email and a wrong password both answer the same 401 `Users.InvalidUsernameOrPassword`.
- A new username cannot contain `@` (400 `Users.UserNameContainsAt`). Older usernames with `@` keep working, because the username is matched first.
- A new user's email cannot equal an existing username, ignoring letter case (409 `Users.EmailExists`). Changing an existing user's email checks only that no other account has that email.

### Meet operator

A **meet operator** ("Mótsstjóri", role `MeetOperator`) is a person at the scoring table who prepares and runs domestic meets without the rights to users, clubs, records and old meets that an admin (`Admin`, "Stjórnandi") has. An admin gives the role once, on the user edit page under "Hlutverk", with the switch "Mótsstjóri" ("Getur undirbúið og keyrt mót þar til þeim lýkur") under "Stjórnandi". A user can hold both roles, one or none; `PATCH /users/{id}/role` accepts exactly `Admin` and `MeetOperator`. The role is not tied to one meet, so a replacement can step in at the last minute.

- **Meet access** — for a meet, an admin always passes. A meet operator passes while the server's UTC date is on or before the meet's last day (the end date, or the start date when the end date is unset, as in § Ongoing meet); after that day they get 403 `MeetOperators.MeetEnded`. Anyone else gets 403 `MeetOperators.Forbidden`. An admin who is also a meet operator keeps every admin right after the meet ends.
- **What a meet operator may do** — read the lifters awaiting weigh-in (`GET /meets/{slug}/nominations/awaiting-weigh-in`), for any meet, and weigh in a lifter (`POST /meets/{meetId}/participants`), only one with an active registration in a domestic meet; any other lifter, or any lifter of an international meet, answers 403 `MeetOperators.Forbidden`. Every other admin endpoint, such as changing a meet (`PUT /meets/{slug}`) and the results entry page, stays admin only.
- **Removal** — roles live in the login token, so removing the role takes effect when the token is renewed or runs out, at most 60 minutes later (§ Login renewal).

### Login attempt limits

Every `POST /users/login` request counts as an attempt, whether it succeeds or not. Both limits use a fixed one-minute window and answer 429 when reached; the login page then shows "Of margar tilraunir. Reyndu aftur eftir eina mínútu."

- **Per account and address:** 5 attempts a minute for one account from one visitor address (`RateLimiting:Auth:PermitLimit`). The account is the submitted identifier, trimmed and ignoring letter case. Another account from the same address, or the same account from another address, is not affected, so a stranger cannot lock someone out.
- **Per address:** 30 attempts a minute from one visitor address across all accounts (`RateLimiting:AuthAddress:PermitLimit`), so people sharing one address, such as a venue's Wi-Fi, do not block each other at 5.
- Changing a password keeps its own limit of 5 a minute per logged-in user.
- The **visitor address** is the API's connection address after forwarded headers. The web host sends the visitor's address in `X-Forwarded-For` on every API call; it captures the address from the visitor's first HTTP request and carries it into the interactive circuit. Without the header (a local run, tests) the connection address counts.

### Self-registered accounts

Anyone can create an account on `/register` (`POST /users/register`, no login needed); until then only an admin could (`POST /users`). The email is not verified.

- The form takes first name, last name, username, email and password, all required. The username follows § Account identification (no `@`, unique), the email must be unique and must not equal an existing username, and the password needs at least 8 characters. A taken username or email answers 409 `Users.UserNameExists` or `Users.EmailExists`, and the form says which one.
- A self-registered account has no role, is its own creator (`CreatedBy` is its own username) and is marked **self-registered** (`Users.IsSelfRegistered`). The mark cannot change later. Accounts an admin creates, and every account from before registration opened, are not self-registered. Nobody has checked who a self-registered account belongs to, so a stranger can register under another person's name or email.
- On success the API returns a token and the page signs the user in and sends them to `returnUrl` when it is a local path (starts with `/`, not `//`), otherwise to `/`. A signed-in user opening `/register` is sent there at once. The login page links to it ("Ertu ekki með aðgang? Stofna aðgang") and it links back ("Ertu með aðgang? Skrá inn"), both passing `returnUrl` on.
- **Limit:** 20 registrations an hour from one visitor address (`RateLimiting:Register:PermitLimit`, `RateLimiting:Register:WindowMinutes`), counted whether they succeed or not; the 21st answers 429 and the page shows "Of margar tilraunir. Reyndu aftur eftir eina klukkustund."

### Login renewal

A login token lasts **60 minutes** (`Jwt:ExpirationInMinutes`). While a page is open, it replaces the token with a new 60-minute one when under **10 minutes** remain (`POST /users/renew`), without a redirect or a reload, so someone entering results during a meet is not signed out.

- The token carries the time of the login it descends from (`auth_time`); a renewed token keeps it. Renewal is refused (401) **12 hours** after the login, after a password change since the login (`Users.PasswordChangedOn`, compared in whole seconds), for a deleted user, and for a token from before the login time was recorded. A refused renewal leaves the current token to run out, and the usual session-expired flow then sends the user to log in again.
- A renewed token carries the roles in the database at the time of renewal, so a removed role lasts at most one token lifetime (`docs/adr/0007-club-admin-rights-from-database.md`). When the roles and name are unchanged the page is not re-rendered, so fields keep their values and focus.
- Changing the password and resetting it through a password reset link set the password-changed time; hashing a legacy plain-text password at login does not.
- The token stays in `sessionStorage`, so closing the tab still logs out. A page asleep past the token's expiry, such as on a closed laptop, logs in again.

### Password reset links

Someone who has forgotten their password gets a **password reset link** from an admin. Until KRAFT sends email, the admin passes the link on.

- An admin creates it on the user edit page ("Búa til hlekk", `POST /users/{userId}/password-reset-link`). The link `/reset-password/{token}` is shown **once**, with "Afrita" and the time it expires; nobody can see it again later.
- A link works for **24 hours** and **once**. Creating a new link for a user deletes their older links, so only the newest one works. Deleting the user deletes their links.
- The token is 32 random bytes; only its **SHA-256 hash** is stored (`PasswordResetLinks.TokenHash`), and the token and its hash are never logged. The API takes the token in the request body, never the path. The web host leaves `/reset-password` requests out of its traces.
- On the reset page the user types the new password twice; it needs **at least 8 characters**. A successful reset sets the password and the password-changed time (so earlier logins can no longer be renewed, see Login renewal), uses up the link, logs out the browser and sends the user to the login page with "Lykilorði hefur verið breytt. Skráðu þig inn með nýja lykilorðinu." A logged-in user can use a link too.
- An unknown, replaced, used or expired link answers one error, `Users.PasswordResetLinkDead`, and the page shows "Hlekkurinn er útrunninn eða hefur þegar verið notaður. Hafðu samband við KRAFT til að fá nýjan." A failed reset, such as mismatched passwords, leaves the link working.
- Checking and using a link (`POST /users/password-reset/check`, `POST /users/password-reset`) is anonymous and limited to **30 requests a minute** per visitor address each, as logins are (`RateLimiting:AuthAddress:PermitLimit`).
- The login page says "Gleymt lykilorð? Hafðu samband við KRAFT."

## WADA / IPF Reference

KRAFT (Icelandic Powerlifting Federation) follows IPF rules, which implement the WADA Code. Anti-doping oversight for Icelandic athletes is handled by **Lyfjaeftirlit Islands** (Icelandic Anti-Doping Authority). KRAFT does not maintain independent ban rules.

### Competition vs. Event under WADA

Under the WADA Code, a **Competition** is a single lifting session; an **Event** is the multi-day championship. Ban eligibility is evaluated per Competition (i.e., per lifting session), not per Event.

The system approximates this by using the meet's start date for all participants, regardless of which session they lifted in. Icelandic meets are typically 1-2 days, making this edge case negligible in practice. If a per-session date is ever added to participations, the ban check is a one-line change.
