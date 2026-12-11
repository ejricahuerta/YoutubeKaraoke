# 0029. Sessions last two hours at most

- Status: Accepted, amended by 0030 (a day pass lifts the limit)
- Date: 2026-12-07
- Amends: 0025 (sessions last an hour at most, then a 15-minute wait)

## Context
Since 0025 every session ended an hour after it started. That record said to revisit when
hosts want to carry on past the hour, and named lengthening `max_length()` as one answer.
The owner asked for the maximum to be two hours.

## Decision
- A session ends **two hours after it started**. Migration 0019 changes
  `karaoke.max_length()`, still the one place the length is written; `closes_at`,
  `get_state`'s `limitInSeconds` and the wait in `start_session` follow it.
- Everything else in 0025 and 0026 stands: the limit counts from `created_at` and nothing
  extends it, a song playing at the end is cut off, every screen is warned in the last
  10 minutes, and the browser and network that started a session which ran its full length
  wait 15 minutes before starting another.
- The screens and the policies say two hours ("Sessions last two hours at most, so this one
  ends in about 9 min.", "reached its two-hour limit").
- Sessions running when the migration ships get the second hour. A session that had already
  ended at its hour stays ended, and no longer makes its browser or network wait.

## Why
- Two hours still stops a session running all night, which is what 0025 was for.
- Changing the one number keeps the database the only authority (0002) and needs no new
  mechanism. A follow-on session that copies the queue, the other answer 0025 named, is
  more to build and still makes guests scan a new code.

## Consequences
- The wait now follows only sessions that ran two hours, so it applies less often.
- A party longer than two hours still has to start a new session, with a new code and an
  empty queue, and the last song can still stop mid-way.
- The names from 0025 keep saying "hour": the file names of migrations 0016 and 0017, and
  that record's title.

## Revisit when
- Hosts ask to carry on past two hours, or to keep their queue into a new session.
- Two hours turns out too long or too short: change `max_length()` again.
