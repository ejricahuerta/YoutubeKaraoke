# Architecture

How YouOke is put together, and where things go. The reasons behind each choice are
in the decision records under [`adr/`](adr/README.md); this page links to them
rather than repeating them. If you change something here, check its record first:
each one says what it was protecting and when it should be reconsidered.

## The app in one paragraph

One browser (the **host**, usually a TV or laptop) starts a **session** and plays
YouTube karaoke videos. Everyone else (**guests**, on phones) opens the session by
its 6-character **code** and adds songs to a shared **queue**. Postgres holds the
sessions and queues and enforces every rule; the Next.js server is a thin layer
between browsers and the database; browsers refetch the session whenever they are
told it changed.

## Parts

```mermaid
flowchart LR
  subgraph Browsers
    Host["Host screen<br/>/s/CODE"]
    Guest["Guest phones<br/>/join/CODE"]
  end
  subgraph Next["Next.js on Vercel"]
    Pages["Pages<br/>app/**/page.tsx"]
    Api["Route handlers<br/>app/api/**"]
  end
  subgraph Supabase
    Fn["Postgres functions<br/>schema karaoke"]
    Tables[("sessions<br/>queue_items")]
    Rt["Realtime<br/>broadcast"]
  end
  YT["YouTube"]

  Host -- "state, playback, queue edits" --> Api
  Guest -- "state, search, add, remove" --> Api
  Api -- "one RPC per call" --> Fn
  Fn --> Tables
  Fn -- "session changed" --> Rt
  Rt -. "ping, then refetch" .-> Host
  Rt -. "ping, then refetch" .-> Guest
  Api -- "search, embeddable check" --> YT
  Host -- "IFrame player streams video" --> YT
```

| Part | Does | Does not |
| --- | --- | --- |
| Postgres functions (`supabase/migrations`) | Every rule: who may do what, queue order, what plays next, archiving | Know about HTTP or YouTube search |
| Route handlers (`app/api`) | Read cookies, validate input shape, rate-limit, call one database function, map its answer to HTTP | Decide permissions or queue order |
| Pages (`app/**/page.tsx`) | Validate the code in the URL, send phones to the guest view, render a screen component | Hold state |
| Screen components (`components`) | Draw the session state, call the API | Talk to the database; hold the truth about the session |
| YouTube | Search results (server), the video stream (host's browser) | Store anything of ours |

Records: [0001 Next.js monolith](adr/0001-nextjs-monolith.md),
[0002 rules in the database](adr/0002-database-functions-are-the-only-data-access.md),
[0003 ping and refetch](adr/0003-realtime-ping-then-refetch.md).

## Code layout

```
app/                    Routes only: pages and API route handlers
  api/search            GET   search YouTube (needs a live session code)
  api/csp-report        POST  browsers report what the Content-Security-Policy would block
  api/recent-songs      GET   songs sung lately in any session, for the start page (titles from YouTube)
  api/passes            POST  ask for a day pass by email (ADR 0030)
    redeem              POST  use a day pass on this screen
  api/admin/sign-in     POST  the operator signs in to /admin; sign-out, POST
  api/admin/passes/[id] POST  send or decline a day pass (operator)
  api/sessions          POST  start a session
  api/sessions/[code]   GET   session state, PATCH settings (host), DELETE end it (host)
    remote              POST  take a freed remote, DELETE free it (host or remote)
    handoff             POST  a one-time link to move an away main screen (remote)
    host                POST  open that link: this browser becomes the main screen
    playback            POST  play | pause | next        (host)
    queue               POST  add a song
    queue/[id]          DELETE remove, PATCH move, POST play it now  (PATCH, POST: host)
  s/[code]              Host screen
  join/[code]           Guest screen
  (legal)/              Terms, privacy policy and cookie policy: /terms, /privacy, /cookies
  (plain)/              /pass and /pass/CODE (use a day pass), /admin (send them)
components/             React components shared by both screens
  host/                 Only on the host screen
  guest/                Only on the guest screen
lib/
  domain/               Pure TypeScript: types, formatting, queue maths, key mapping
  server/               Runs only on the server: cookies, database, YouTube search, API plumbing
  client/               Runs only in the browser: hooks, API calls, localStorage, Realtime
supabase/
  migrations/           The schema and every database function
  tests/                SQL tests for those functions
scripts/                migrate.mts (applies migrations on a production build) and test-db.sh
tests/                  Unit tests, mirroring lib/ (plus tests/api for the route handlers)
e2e/                    Browser tests for the screens, with the session API faked
windows/                The Windows app (C#): the site in a window, and the voice without the browser's delay
docs/                   This page, conventions, decision records
```

### Layer rules

Imports point inward only. ESLint enforces this (`eslint.config.mjs`), so a
violation fails `npm run lint`.

```
app, components  ──▶  lib/client  ──▶  lib/domain
app/api, pages   ──▶  lib/server  ──▶  lib/domain
```

- `lib/domain` imports nothing from the app, React, Next, Node or Supabase. That is
  what lets all of it be tested without mocks.
- `lib/client` and `components` never import `lib/server`. Browser code reaches the
  server only through `lib/client/session-api.ts`.
- `lib/server` never imports `lib/client`, components or React.

Record: [0011 layered lib](adr/0011-layered-lib.md).

### Where does new code go?

| You are adding | Put it in |
| --- | --- |
| A rule about who may do something, or how the queue behaves | A new migration in `supabase/migrations`, with a test in `supabase/tests` |
| A calculation or wording both screens need | `lib/domain`, test first |
| A new API call | Route handler in `app/api`, body parser in `lib/server/request-parsers.ts`, database call in `lib/server/session-store.ts`, browser call in `lib/client/session-api.ts` |
| Anything that touches YouTube search | `lib/server/youtube-search.ts` only |
| A piece of one screen | `components/host` or `components/guest` |
| A value kept in the browser | A key in `STORAGE_KEYS` (`lib/client/browser-hooks.ts`), and a row in `BROWSER_STORAGE` (`lib/domain/legal.ts`) for the cookie policy |
| A cookie, a new kind of personal data, or a new service that sees visitors' requests | The matching section of `app/(legal)`, and a new `LEGAL_UPDATED_ON` in `lib/domain/legal.ts` |

## Data

Three tables in the `karaoke` schema:

- `sessions`: `code`, `host_token_hash`, `started_by` (guest id of the browser that started
  it), `started_from` (keyed hash of its network, [0026](adr/0026-server-only-session-start.md)), `current_item_id`, `is_playing`, `created_at` (the session's two hours count from it),
  `last_active_at`, `host_seen_at` (last poll from the main screen), `archived_at`, and
  `pass_until` when it was started with a day pass ([0030](adr/0030-day-passes.md)).
- `queue_items`: one row per added song with `status` `queued` → `playing` → `played`
  (with `played_at` set when it finishes),
  a floating-point `position` for ordering, the singer's name, the adder's guest id, and
  `singer`, who takes turns (`guest:<id>`, or `name:<name>` for songs the main screen adds).
  With 3 or more singers, `add_item` places each new song by turns (ADR 0016), unless the
  session's `take_turns` is off; `move_item` can still put a song anywhere.
- `passes`: day pass requests and passes: `email`, `status` `requested` → `sent` or `declined`,
  `pass_hash` (keyed hash of the code), `redeemed_at` and `expires_at` from its first use.

Neither table can be read or written directly: row level security is on with no
policies. The fourteen public functions, and six the secret key alone may call, are the whole API of the database:

| Function | Called by | Answers |
| --- | --- | --- |
| `start_session(code, host_hash, guest_id, network, pass_hash)` | `POST /api/sessions`, with the secret key ([0026](adr/0026-server-only-session-start.md)); a live day pass lifts the length limit and the wait ([0030](adr/0030-day-passes.md)). The four-argument form, without a pass, stays until a later migration | `{ result }`: `ok`, `taken` (the code is in use), `invalid`, or `wait` with `waitSeconds` after a session from this browser or network ran its full two hours ([0025](adr/0025-sessions-last-an-hour.md), [0029](adr/0029-sessions-last-two-hours.md)) |
| `get_state(code, host_hash, guest_id)` | `GET /api/sessions/[code]`, search, start page | The `SessionState` JSON (current song, queue, and the last 50 sung), or null |
| `add_item(...)` | `POST .../queue` | a result code |
| `remove_item(code, item_id, host_hash, guest_id)` | `DELETE .../queue/[id]` | a result code |
| `move_item(code, host_hash, item_id, after_id, guest_id)` | `PATCH .../queue/[id]` | a result code |
| `playback(code, host_hash, action, expected_item_id, guest_id)` | `POST .../playback` | a result code |
| `play_item(code, host_hash, item_id, expected_item_id, guest_id)` | `POST .../queue/[id]` | a result code |
| `set_take_turns(code, host_hash, on)` | `PATCH /api/sessions/[code]` | a result code |
| `free_remote(code, host_hash, guest_id)` | `DELETE .../remote` | a result code |
| `claim_remote(code, guest_id)` | `POST .../remote` | a result code |
| `start_handoff(code, guest_id, link_hash)` | `POST .../handoff` | a result code |
| `take_over(code, link_hash, new_host_hash)` | `POST .../host` | a result code |
| `end_session(code, host_hash)` | `DELETE /api/sessions/[code]` | a result code |
| `request_pass(email)`, `list_passes()`, `send_pass(id, pass_hash)`, `decline_pass(id)`, `redeem_pass(pass_hash)` | The day pass routes and pages, with the secret key only ([0030](adr/0030-day-passes.md)) | `ok`, `invalid`, `queue_full`; the passes; `{ result, email }`; a result code; `{ result, expiresInSeconds }` |
| `recently_played()` | `GET /api/recent-songs` | Video ids of songs finished in the last day, in any session, newest first, at most 24 ([0021](adr/0021-recently-sung-songs-on-the-start-page.md)) |

Result codes are `ok`, `stale`, `not_found`, `forbidden`, `invalid`, `queue_full`, `guest_limit`,
`archived`, `main_screen_away`, `main_screen_here` (`MutationResult` in `lib/domain/types.ts`). `lib/server/api.ts` maps
each to an HTTP status and the body `{ ok, result }` or `{ ok: false, error }`.

Session lifecycle: [0008](adr/0008-archive-on-access.md), [0022](adr/0022-when-the-main-screen-is-away.md),
[0025](adr/0025-sessions-last-an-hour.md), [0029](adr/0029-sessions-last-two-hours.md).

## Who is who

There are no accounts ([0004](adr/0004-anonymous-cookie-identity.md)).

- **Host**: the browser that started the session holds a random token in an httpOnly
  cookie `kh_<CODE>`. The database stores only its SHA-256 hash and compares hashes.
- **Guest**: every browser gets a random id in the httpOnly cookie `kg`, signed with
  `SESSION_SECRET` so it cannot be edited ([0026](adr/0026-server-only-session-start.md)). It marks
  which queued songs are "mine" and may be removed by that browser.
- **Day pass**: a screen that used one keeps its code in the httpOnly cookie `kp` until the pass
  ends; the database stores only a keyed hash of it ([0030](adr/0030-day-passes.md)).
- **Operator**: whoever signs in at `/admin` with `ADMIN_PASSWORD`, held in the signed httpOnly
  cookie `ka` for 12 hours. The only role with a password; it sends and declines day passes.
- **Singer name**: typed on the phone, kept in localStorage, sent with each add. It
  is a label, not an identity.
- **Room**: a guest's browser is in one room at a time, kept in localStorage next to the
  name, so all its tabs share both. A tab on another room's link asks before switching;
  the start page sends the browser back to its room ([0017](adr/0017-one-room-per-browser.md)).

Phones are always guests: the server sends a phone that opens a host URL to the
guest view ([0007](adr/0007-phones-are-guests.md)). The exception is the **remote**:
the first guest whose phone loads the session may play, pause, skip, remove and reorder
like the main screen, from the guest view. Ending the session stays with the main
screen. It is stored as `sessions.remote_guest_id` ([0014](adr/0014-first-guest-is-the-remote.md)).
The main screen or the remote can free it; then the first phone to ask takes it
([0020](adr/0020-hand-over-the-remote.md)).
Any guest may also skip their own song while it is being sung.

## How a change reaches every screen

1. A browser calls the API (say, add a song).
2. The route handler calls the database function, which changes the rows and
   broadcasts `changed` on the Realtime channel `session:<CODE>`.
3. Every screen subscribed to that channel refetches `GET /api/sessions/<CODE>`.
4. Screens also refetch on focus and every 15 seconds, so a missed ping heals itself.

The host screen is the one exception to "server is the truth": for play and pause
it trusts its own player first and tells the server after, because the video is
playing in that browser.

## Playback

Only the host screen plays video, through YouTube's IFrame player in privacy-enhanced
mode (`youtube-nocookie.com`), with YouTube's controls turned off and the app's own
TV-sized controls in their place ([0018](adr/0018-privacy-enhanced-youtube-player.md),
which supersedes [0005](adr/0005-youtube-iframe-player.md)). Four buttons sit under the
video and the rest is in a Settings menu; playing a picked song and ending the session
both ask first ([0023](adr/0023-main-screen-controls.md)). The screen is drawn on a 1920 × 1080
grid that scales with the window ([0009](adr/0009-tv-scale-grid.md)). Search runs on
the server without an API key ([0006](adr/0006-keyless-youtube-search.md)).

## The Windows app

`windows/` is a separate program, not part of the web build. It shows the same site in a
window through WebView2, and plays the singer's mic through Windows' own sound system, because
a browser adds more delay than singers can ignore ([0028](adr/0028-windows-app-for-the-voice.md)).
It does not call the API or the database itself. Its echo and reverb copy the sums in
`lib/domain/microphone.ts`, so a change to the sound belongs in both. Building, running and
measuring it: [windows/README.md](../windows/README.md).

## Limits and their homes

| Limit | Value | Enforced in |
| --- | --- | --- |
| Session code | 6 chars, no 0/O/1/I/L | `lib/domain/session-code.ts` |
| Waiting songs per session | 200 | `add_item` |
| Waiting songs per guest | 3, only once 3 or more people have songs on the list; never for the main screen | `add_item`; mirrored in `lib/domain/singers.ts` |
| Singer name | 40 chars | `add_item`; mirrored in `lib/domain/singers.ts` |
| Search query | 120 chars | `lib/domain/video.ts` |
| Session length | 2 hours from its start, whatever is happening; until its day pass ends, if later | `max_length()`, `ends_at()` (used by `closes_at`, `get_state`) |
| Day pass | 24 h from its first use; requests and passes kept 30 days; at most 500 requests waiting | `pass_length()`, `pass_kept_for()`, `max_waiting_requests()` |
| Wait before the same browser or network starts again, after a session that ran its full two hours | 15 min | `restart_after()` (used by `start_session`) |
| Inactivity before archive | 15 min | `idle_limit()` (used by `check_archived`, `cleanup`, `get_state`) |
| Archive kept for | 24 h | `cleanup` |
| Requests per minute | search 40/IP, start 10/IP, add 30/guest, day pass request 5/IP, use 10/IP, admin sign-in 5/IP | `lib/server/rate-limit.ts` ([0010](adr/0010-in-memory-limits-and-caches.md)) |

## Testing

See [0012](adr/0012-testing-strategy.md) and [CONVENTIONS.md](CONVENTIONS.md#tests).

| Layer | Tested by | Command |
| --- | --- | --- |
| `lib/domain`, `lib/server`, `lib/client/session-api` | Vitest unit tests | `npm test` |
| Route handlers | Vitest, with the database and cookies faked (`tests/api`) | `npm test` |
| Database functions | SQL assertions against a real Postgres (`supabase/tests`) | `npm run test:db` |
| Screens and whole flows | Playwright against a production build, with the session API answered by fixtures (`e2e`) | `npm run test:e2e` |
| The Windows app's sums, settings and wording | xunit (`windows/tests`), on any PC with the .NET 10 SDK; not in CI | `dotnet test windows/YouOke.slnx` |
| The app against a real Supabase project and real YouTube | Not automated | by hand, on a preview deploy |
