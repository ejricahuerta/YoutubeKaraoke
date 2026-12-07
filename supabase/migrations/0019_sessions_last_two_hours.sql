-- A session lasts two hours at most.
--
-- Before: every session ended an hour after it started (migration 0016).
--
-- Now: max_length() is two hours, so closes_at, get_state's limitInSeconds and the wait in
-- start_session all follow it (ADR 0029). Sessions running when this ships get the second
-- hour. A session that already ended at its hour stays ended, and no longer makes its
-- browser or network wait, since it did not run the two hours a full session now lasts.

-- Internal: the longest a session lasts, counted from when it started.
create or replace function karaoke.max_length() returns interval
language sql immutable security definer set search_path = '' as $$
  select interval '2 hours'
$$;
