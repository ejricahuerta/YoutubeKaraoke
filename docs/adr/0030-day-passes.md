# 0030. Day passes: an emailed code lifts the two-hour limit for a day

- Status: Accepted
- Date: 2026-12-08
- Amends: 0004 (no accounts: an email address, but only for a pass), 0025 and 0029 (the
  length limit and the wait), 0026 (what the secret key is used for)

## Context
Every session ends two hours after it started (0029), and a browser or network that ran a full
session waits 15 minutes before the next (0025, 0026). The owner asked for a way to give some
people unlimited use: they ask for a code, the owner looks at the request, and the code and a
link go to their email. Access should last a day.

## Decision
- **A day pass.** A random 8-character code from the session code alphabet, emailed to the person
  who asked. It is good for **24 hours from its first use** (`karaoke.pass_length()`), on any
  screen, as many times as they like within the day.
- **Asking.** The start page (big screens only) has a "Party going longer?" card: an email
  address, posted to `POST /api/passes` → `request_pass`. A second request from an email with one
  already waiting is not repeated; at most 500 can wait at once; 5 requests a minute per address.
- **Sending.** `/admin` lists requests and passes. The operator signs in with `ADMIN_PASSWORD`
  (16+ characters), which sets the signed httpOnly cookie `ka` for 12 hours; changing the
  password signs everyone out. **Send** makes the code on the server, stores only its keyed hash
  (`SESSION_SECRET`, like the network hash in 0026; there are few enough codes that plain
  SHA-256 could be reversed by trying them all), and emails it through **Resend**'s API
  (`RESEND_API_KEY`, `PASS_EMAIL_FROM`). If the email fails, the admin page says so and **Send
  again** makes a new code, which retires the old one. **Decline** turns a request down.
- **Using it.** The email links to `/pass/CODE`, which fills the code in. The pass's day starts
  only when the person presses **Start my day pass** (a form post to `POST /api/passes/redeem` →
  `redeem_pass`): mail scanners open links, and must not start the clock. A phone is told to use
  the code on the big screen instead. On success the code is kept in the httpOnly cookie `kp`
  for as long as the pass has left.
- **What it does.** `POST /api/sessions` passes the cookie's code hash to the new five-argument
  `start_session`. With a live pass there is no wait, and the session's limit is
  `pass_until`, the pass's end, or two hours if that is later (`karaoke.ends_at()`, used by
  `closes_at` and `get_state`). Such a session never makes anyone wait afterwards. Sessions still
  end when the main screen is gone or nothing is playing (0022), and with the pass at the latest.
  `get_state` reports `onPass`, and the last-10-minutes notice says the pass is ending, not two hours.
- Every pass function, like `start_session`, can be called only with the secret key.
- Requests and passes are deleted 30 days after the pass ends, or 30 days after the request if it
  was never used (`pass_kept_for()`, in `cleanup`).
- The four-argument `start_session` stays, as a call to the new one without a pass, for the app
  that is live while migration 0020 deploys; a later migration drops it.

## Why
- An emailed code is the smallest step from "no accounts" that does what was asked: nobody signs
  up, guests are untouched, and the email is used once and then deleted.
- Approving by hand keeps the pass something the owner gives, not something anyone can take.
  An admin page with one password is enough for one operator; an approve link in an email
  (the other option offered) would need the email service for the owner too.
- Resend's plain HTTP API needs no SDK and no SMTP. Supabase Auth's emails would bring accounts
  and its own login flow, which is more than a code needs.
- Counting the day from first use, not from sending, means a pass sent in the morning still
  covers that night.
- Making the pass lengthen the session (rather than lift every limit) keeps the idle and
  main-screen-away endings, which are about abandoned sessions, not about length.

## Consequences
- Three more server-only environment variables for the feature to work: `ADMIN_PASSWORD`,
  `RESEND_API_KEY`, `PASS_EMAIL_FROM` (a sender on a domain verified in Resend). Without
  them the start page still takes requests, but the admin page is off or cannot email.
- YouOke now holds email addresses, and Resend sees them: the Privacy Policy, Terms and Cookie
  Policy (`kp`, `ka`) say so.
- A code works on any screen for its day, so it can be passed on. That is accepted, and the
  Terms ask people not to share or sell it.
- A session started with a pass can run until the pass ends, up to 24 hours, as long as the main
  screen stays open and songs keep coming.
- `/pass/CODE` must not leak: analytics replaces the code (0027), and the page is not indexed.
- The admin sign-in and pass redemption are rate-limited in memory (0010), so the limits are
  per server instance.

## Revisit when
- Codes are shared widely: bind a pass to the first browser (or network) that uses it.
- Requests become too many to look at by hand: send passes automatically, perhaps after a tip.
- More than one person needs the admin page, or audit of who sent what: real accounts for operators.
