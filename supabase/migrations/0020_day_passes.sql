-- Day passes: a code, emailed on request, that lifts the two-hour limit for a day (ADR 0030).
--
-- Someone asks for a pass with their email (request_pass). The operator sees the request on
-- the admin page and sends it (send_pass): the server makes a random code, emails it, and the
-- database keeps only a keyed hash of it. The first time the code is used (redeem_pass) its day
-- starts: for pass_length() it can be used on any screen. A session started with a live pass
-- (start_session's new p_pass_hash) lasts until the pass ends, or two hours, whichever is
-- later, and the browser is never made to wait after a full-length session. Idle sessions and
-- sessions whose main screen has gone still end as before.
--
-- Every new function can be called only with the server's secret key (service_role): with the
-- publishable key anyone could read the emails, or send themselves a pass.
--
-- The four-argument start_session stays, as a call to the new one without a pass, for the app
-- that is live while this deploys (ADR 0015); a later migration drops it.

create table karaoke.passes (
  id uuid primary key default gen_random_uuid(),
  email text not null,
  created_at timestamptz not null default now(),
  -- requested: waiting for the operator; sent: emailed; declined: not sent, and never will be.
  status text not null default 'requested' check (status in ('requested', 'sent', 'declined')),
  decided_at timestamptz,
  -- Keyed hash of the code (the server's SESSION_SECRET); the code itself is never stored.
  pass_hash text unique,
  -- First use; the pass lasts pass_length() from then.
  redeemed_at timestamptz,
  expires_at timestamptz
);
create index passes_email_idx on karaoke.passes (email);
alter table karaoke.passes enable row level security;

-- Sessions started with a pass end when it does (or after max_length(), if that is later).
alter table karaoke.sessions add column pass_until timestamptz;

-- Internal: how long a pass lasts from its first use.
create function karaoke.pass_length() returns interval
language sql immutable security definer set search_path = '' as $$
  select interval '24 hours'
$$;

-- Internal: how long a request or a pass is kept after it was asked for or ran out.
create function karaoke.pass_kept_for() returns interval
language sql immutable security definer set search_path = '' as $$
  select interval '30 days'
$$;

-- Internal: the most requests waiting at once, so a flood of fake ones cannot fill the table.
create function karaoke.max_waiting_requests() returns int
language sql immutable security definer set search_path = '' as $$
  select 500
$$;

-- Internal: when a session reaches its limit: max_length() after it started, or later when it
-- was started with a pass that runs longer.
create function karaoke.ends_at(p_session karaoke.sessions) returns timestamptz
language sql stable security definer set search_path = '' as $$
  -- greatest() skips nulls: a session without a pass ends after max_length().
  select greatest(p_session.created_at + karaoke.max_length(), p_session.pass_until)
$$;

-- As in migration 0016, with ends_at in place of created_at + max_length().
create or replace function karaoke.closes_at(p_session karaoke.sessions) returns timestamptz
language sql stable security definer set search_path = '' as $$
  select least(
    p_session.host_seen_at + karaoke.idle_limit(),
    karaoke.ends_at(p_session),
    case when p_session.current_item_id is null and not exists (
      select 1 from karaoke.queue_items q where q.session_id = p_session.id and q.status = 'queued'
    ) then p_session.last_active_at + karaoke.idle_after() end
  )
$$;

revoke execute on function karaoke.pass_length(), karaoke.pass_kept_for(), karaoke.max_waiting_requests(),
  karaoke.ends_at(karaoke.sessions) from public, anon, authenticated;

-- As in migration 0007, plus deleting requests and passes kept for pass_kept_for().
create or replace function karaoke.cleanup() returns void
language plpgsql security definer set search_path = '' as $$
begin
  update karaoke.sessions s
    set archived_at = now(), current_item_id = null, is_playing = false
    where s.archived_at is null and karaoke.closes_at(s) <= now();
  delete from karaoke.sessions where archived_at < now() - interval '24 hours';
  -- A pass that was used goes after it ran out; anything else after it was asked for.
  delete from karaoke.passes where coalesce(expires_at, created_at) < now() - karaoke.pass_kept_for();
end $$;

-- Someone asks for a pass. Answers 'ok' (also when that email already has a request waiting,
-- which is not repeated), 'invalid' for something that is not an email address, or
-- 'queue_full' when too many requests are waiting.
create function karaoke.request_pass(p_email text) returns text
language plpgsql security definer set search_path = '' as $$
declare
  v_email text := lower(trim(coalesce(p_email, '')));
begin
  -- The server checks the shape (lib/domain/pass.ts); this is the last line.
  if length(v_email) > 254 or v_email !~ '^[^@\s]+@[^@\s]+\.[^@\s]+$' then
    return 'invalid';
  end if;
  perform karaoke.cleanup();
  if exists (select 1 from karaoke.passes where email = v_email and status = 'requested') then
    return 'ok';
  end if;
  if (select count(*) from karaoke.passes where status = 'requested') >= karaoke.max_waiting_requests() then
    return 'queue_full';
  end if;
  insert into karaoke.passes (email) values (v_email);
  return 'ok';
end $$;

-- The admin page: every request and pass still kept, newest first.
create function karaoke.list_passes() returns jsonb
language sql stable security definer set search_path = '' as $$
  select coalesce(jsonb_agg(jsonb_build_object(
    'id', p.id, 'email', p.email, 'status', p.status, 'requestedAt', p.created_at,
    'decidedAt', p.decided_at, 'redeemedAt', p.redeemed_at, 'expiresAt', p.expires_at
  ) order by p.created_at desc), '[]'::jsonb)
  from karaoke.passes p
$$;

-- The operator sends a pass: p_pass_hash is the keyed hash of the new code. Also sends a new
-- code for a pass that was sent but never used (the email went astray), which retires the old
-- one. Answers {"result": "ok", "email": ...}, or 'not_found', or 'stale' for a declined or
-- used pass, and 'invalid' without a hash.
create function karaoke.send_pass(p_id uuid, p_pass_hash text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_pass karaoke.passes;
begin
  if coalesce(p_pass_hash, '') = '' then
    return jsonb_build_object('result', 'invalid');
  end if;
  select * into v_pass from karaoke.passes where id = p_id for update;
  if not found then
    return jsonb_build_object('result', 'not_found');
  end if;
  if v_pass.status = 'declined' or v_pass.redeemed_at is not null then
    return jsonb_build_object('result', 'stale');
  end if;
  update karaoke.passes set status = 'sent', decided_at = now(), pass_hash = p_pass_hash where id = p_id;
  return jsonb_build_object('result', 'ok', 'email', v_pass.email);
end $$;

-- The operator turns a request down. Answers 'ok', 'not_found', or 'stale' when it was already
-- sent or declined.
create function karaoke.decline_pass(p_id uuid) returns text
language plpgsql security definer set search_path = '' as $$
begin
  update karaoke.passes set status = 'declined', decided_at = now() where id = p_id and status = 'requested';
  if found then
    return 'ok';
  end if;
  return case when exists (select 1 from karaoke.passes where id = p_id) then 'stale' else 'not_found' end;
end $$;

-- A screen uses a pass. Its first use starts its day; after that it answers the time left, on any
-- screen. Answers {"result": "ok", "expiresInSeconds": n}, or 'not_found' for a code that was
-- never sent (or was replaced by a newer one), or 'expired'.
create function karaoke.redeem_pass(p_pass_hash text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_pass karaoke.passes;
begin
  select * into v_pass from karaoke.passes
    where pass_hash = p_pass_hash and status = 'sent' and coalesce(p_pass_hash, '') <> '' for update;
  if not found then
    return jsonb_build_object('result', 'not_found');
  end if;
  if v_pass.redeemed_at is null then
    update karaoke.passes set redeemed_at = now(), expires_at = now() + karaoke.pass_length()
      where id = v_pass.id returning * into v_pass;
  end if;
  if v_pass.expires_at <= now() then
    return jsonb_build_object('result', 'expired');
  end if;
  return jsonb_build_object('result', 'ok', 'expiresInSeconds', floor(extract(epoch from v_pass.expires_at - now()))::int);
end $$;

-- As in migration 0017, plus p_pass_hash: with a live pass the session lasts until the pass ends
-- (if that is after max_length()), and there is no wait. Sessions started with a pass never make
-- anyone wait.
create function karaoke.start_session(p_code text, p_host_hash text, p_guest_id text, p_network text, p_pass_hash text)
returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_free_at timestamptz;
  v_pass_until timestamptz;
begin
  if coalesce(p_guest_id, '') = '' or coalesce(p_network, '') = '' then
    return jsonb_build_object('result', 'invalid');
  end if;
  -- Ends every session past its time first, so a full-length one is archived by now.
  perform karaoke.cleanup();
  select expires_at into v_pass_until from karaoke.passes
    where pass_hash = p_pass_hash and status = 'sent' and expires_at > now() and coalesce(p_pass_hash, '') <> '';
  if v_pass_until is null then
    -- A session ran its full length when it was archived no earlier than its end.
    select max(s.created_at + karaoke.max_length() + karaoke.restart_after()) into v_free_at
      from karaoke.sessions s
      where (s.started_by = p_guest_id or s.started_from = p_network)
        and s.pass_until is null
        and s.archived_at >= s.created_at + karaoke.max_length();
    if v_free_at > now() then
      return jsonb_build_object('result', 'wait', 'waitSeconds', ceil(extract(epoch from v_free_at - now()))::int);
    end if;
  end if;
  insert into karaoke.sessions (code, host_token_hash, started_by, started_from, pass_until)
    values (p_code, p_host_hash, p_guest_id, p_network, v_pass_until);
  return jsonb_build_object('result', 'ok');
exception when unique_violation then
  return jsonb_build_object('result', 'taken');
end $$;

-- The app that is live while this deploys calls the four-argument one: the same, without a pass.
create or replace function karaoke.start_session(p_code text, p_host_hash text, p_guest_id text, p_network text)
returns jsonb
language sql security definer set search_path = '' as $$
  select karaoke.start_session(p_code, p_host_hash, p_guest_id, p_network, null)
$$;

revoke execute on function karaoke.request_pass(text), karaoke.list_passes(), karaoke.send_pass(uuid, text),
  karaoke.decline_pass(uuid), karaoke.redeem_pass(text), karaoke.start_session(text, text, text, text, text)
  from public, anon, authenticated;
grant execute on function karaoke.request_pass(text), karaoke.list_passes(), karaoke.send_pass(uuid, text),
  karaoke.decline_pass(uuid), karaoke.redeem_pass(text), karaoke.start_session(text, text, text, text, text)
  to service_role;

-- As in migration 0016, with limitInSeconds counted to ends_at, and onPass.
create or replace function karaoke.get_state(p_code text, p_host_hash text, p_guest_id text) returns jsonb
language plpgsql security definer set search_path = '' as $$
declare
  v_session karaoke.sessions;
  v_is_host boolean;
  v_archived boolean;
begin
  select * into v_session from karaoke.sessions where code = p_code;
  if not found then
    return null;
  end if;
  v_is_host := p_host_hash is not null and v_session.host_token_hash = p_host_hash;
  v_archived := karaoke.check_archived(v_session.id);
  if v_archived then
    return jsonb_build_object(
      'code', v_session.code, 'archived', true, 'isPlaying', false, 'isHost', v_is_host,
      'current', null, 'queue', '[]'::jsonb, 'played', '[]'::jsonb,
      'hostAwaySeconds', null, 'closesInSeconds', null, 'limitInSeconds', null, 'isRemote', false,
      'takeTurns', v_session.take_turns, 'remote', karaoke.remote_status(v_session.remote_guest_id),
      'remoteName', null, 'mainScreenAway', false, 'onPass', v_session.pass_until is not null);
  end if;
  -- Heartbeat: an open main screen polls this and counts as seen, written at most once a
  -- minute. It is not activity: an open screen with nothing to play still goes idle.
  if v_is_host and v_session.host_seen_at < now() - interval '1 minute' then
    update karaoke.sessions set host_seen_at = now() where id = v_session.id returning * into v_session;
  end if;
  -- With the main screen away nothing can play, so say so, and leave it paused for its return.
  if karaoke.main_screen_away(v_session) and v_session.is_playing then
    update karaoke.sessions set is_playing = false where id = v_session.id returning * into v_session;
    perform karaoke.notify(p_code);
  end if;
  -- The first guest to join becomes the remote. The main screen's own browser never does,
  -- and a call without a guest id (the search route) is not joining.
  if not v_is_host and coalesce(p_guest_id, '') <> '' and v_session.remote_guest_id is null then
    update karaoke.sessions set remote_guest_id = p_guest_id
      where id = v_session.id and remote_guest_id is null;
    select remote_guest_id into v_session.remote_guest_id from karaoke.sessions where id = v_session.id;
  end if;
  return jsonb_build_object(
    'code', v_session.code,
    'archived', false,
    'isPlaying', v_session.is_playing,
    'isHost', v_is_host,
    'takeTurns', v_session.take_turns,
    'isRemote', not v_is_host and coalesce(p_guest_id, '') <> '' and v_session.remote_guest_id = p_guest_id,
    -- Who has the remote, for everyone: 'unclaimed' (the first phone to join takes it),
    -- 'taken', or 'free' (freed: the first phone to ask takes it). The name is the remote's
    -- latest singer name, once it has added a song; its guest id is never shown.
    'remote', karaoke.remote_status(v_session.remote_guest_id),
    'remoteName', (
      select i.added_by_name from karaoke.queue_items i
      where i.session_id = v_session.id and i.guest_id = v_session.remote_guest_id
      order by i.created_at desc limit 1
    ),
    -- How long since the main screen last polled, and how long until the session closes
    -- if nothing happens. Guests use these to warn that the main screen has gone.
    'hostAwaySeconds', floor(extract(epoch from now() - v_session.host_seen_at))::int,
    'closesInSeconds', greatest(0, floor(extract(epoch from karaoke.closes_at(v_session) - now())))::int,
    -- Time left before the session reaches its limit, so the screens can say why it is ending:
    -- two hours (migration 0019), or the day pass it was started with (this migration).
    'limitInSeconds', greatest(0, floor(extract(epoch from karaoke.ends_at(v_session) - now())))::int,
    'onPass', v_session.pass_until is not null,
    -- No heartbeat for a while: nothing is playing, and phones are told (migration 0014).
    'mainScreenAway', karaoke.main_screen_away(v_session),
    'current', (
      select jsonb_build_object(
        'id', i.id, 'videoId', i.video_id, 'title', i.title, 'channel', i.channel,
        'thumbnailUrl', i.thumbnail_url, 'durationSeconds', i.duration_seconds,
        'addedBy', i.added_by_name, 'mine', i.guest_id = p_guest_id)
      from karaoke.queue_items i where i.id = v_session.current_item_id
    ),
    'queue', coalesce((
      select jsonb_agg(jsonb_build_object(
        'id', i.id, 'videoId', i.video_id, 'title', i.title, 'channel', i.channel,
        'thumbnailUrl', i.thumbnail_url, 'durationSeconds', i.duration_seconds,
        'addedBy', i.added_by_name, 'mine', i.guest_id = p_guest_id) order by i.position)
      from karaoke.queue_items i
      where i.session_id = v_session.id and i.status = 'queued'
    ), '[]'::jsonb),
    -- Finished songs, newest first. Capped so the state stays small on a long night.
    'played', coalesce((
      select jsonb_agg(jsonb_build_object(
        'id', p.id, 'videoId', p.video_id, 'title', p.title, 'channel', p.channel,
        'thumbnailUrl', p.thumbnail_url, 'durationSeconds', p.duration_seconds,
        'addedBy', p.added_by_name, 'mine', p.guest_id = p_guest_id) order by p.played_at desc nulls last, p.position desc)
      from (
        select * from karaoke.queue_items
        where session_id = v_session.id and status = 'played'
        order by played_at desc nulls last, position desc
        limit 50
      ) p
    ), '[]'::jsonb)
  );
end $$;
