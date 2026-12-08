-- Day passes (migration 0020): asked for by email, sent by the operator, good for a day from
-- their first use, and a session started with one is not held to two hours.
-- Runs in a transaction that is rolled back.
begin;

create function pg_temp.pass_id(p_email text) returns uuid language sql as $$
  select id from karaoke.passes where email = p_email order by created_at desc limit 1;
$$;

-- Asking for a pass.
do $$
declare
  v_list jsonb;
begin
  assert karaoke.request_pass('  Ana@Example.com ') = 'ok', 'anyone can ask with an email address';
  assert (select count(*) from karaoke.passes where email = 'ana@example.com' and status = 'requested') = 1,
    'it is kept trimmed and in lower case, waiting for the operator';
  assert karaoke.request_pass('ana@example.com') = 'ok', 'asking twice is fine';
  assert (select count(*) from karaoke.passes where email = 'ana@example.com') = 1, 'but makes no second request';
  assert karaoke.request_pass('not an email') = 'invalid';
  assert karaoke.request_pass('') = 'invalid';
  assert karaoke.request_pass(null) = 'invalid';
  assert karaoke.request_pass(repeat('a', 250) || '@x.com') = 'invalid', 'nor anything too long';

  v_list := karaoke.list_passes();
  assert v_list->0->>'email' = 'ana@example.com' and v_list->0->>'status' = 'requested', 'the admin page lists it';
  assert v_list->0->'redeemedAt' = 'null'::jsonb;
end $$;

-- Too many requests waiting at once are refused, so a flood cannot fill the table.
do $$
begin
  insert into karaoke.passes (email)
    select 'flood' || n || '@example.com' from generate_series(1, karaoke.max_waiting_requests()) n;
  assert karaoke.request_pass('one.more@example.com') = 'queue_full';
  delete from karaoke.passes where email like 'flood%';
end $$;

-- Sending, declining, and using a pass.
do $$
declare
  v_id uuid := pg_temp.pass_id('ana@example.com');
  v_answer jsonb;
begin
  assert karaoke.redeem_pass('code-1')->>'result' = 'not_found', 'a code that was never sent does nothing';

  v_answer := karaoke.send_pass(v_id, 'code-1');
  assert v_answer->>'result' = 'ok' and v_answer->>'email' = 'ana@example.com', 'sending answers where to email it';
  assert (select status = 'sent' and decided_at is not null and redeemed_at is null from karaoke.passes where id = v_id);
  assert karaoke.send_pass(gen_random_uuid(), 'code-x')->>'result' = 'not_found';
  assert karaoke.send_pass(v_id, '')->>'result' = 'invalid', 'a pass needs a code';
  assert karaoke.decline_pass(v_id) = 'stale', 'a sent pass cannot be declined';

  -- The email went astray: a new code replaces the old one.
  assert karaoke.send_pass(v_id, 'code-2')->>'result' = 'ok', 'an unused pass can be sent again';
  assert karaoke.redeem_pass('code-1')->>'result' = 'not_found', 'and the first code no longer works';

  v_answer := karaoke.redeem_pass('code-2');
  assert v_answer->>'result' = 'ok', 'the code works';
  assert (v_answer->>'expiresInSeconds')::int between 86395 and 86400, 'for a day from its first use';
  assert karaoke.send_pass(v_id, 'code-3')->>'result' = 'stale', 'a used pass is not sent again';

  -- Using it again, on another screen, does not start the day over.
  update karaoke.passes set redeemed_at = now() - interval '23 hours', expires_at = now() + interval '1 hour' where id = v_id;
  v_answer := karaoke.redeem_pass('code-2');
  assert (v_answer->>'expiresInSeconds')::int between 3595 and 3600, 'a second use counts down the same day';

  update karaoke.passes set expires_at = now() - interval '1 second' where id = v_id;
  assert karaoke.redeem_pass('code-2')->>'result' = 'expired', 'after the day it has ended';

  -- Declining.
  perform karaoke.request_pass('ben@example.com');
  assert karaoke.decline_pass(pg_temp.pass_id('ben@example.com')) = 'ok';
  assert karaoke.decline_pass(pg_temp.pass_id('ben@example.com')) = 'stale', 'declining twice is harmless';
  assert karaoke.decline_pass(gen_random_uuid()) = 'not_found';
  assert karaoke.send_pass(pg_temp.pass_id('ben@example.com'), 'code-b')->>'result' = 'stale', 'a declined request is never sent';
  assert karaoke.request_pass('ben@example.com') = 'ok', 'but they can ask again';
  assert (select count(*) from karaoke.passes where email = 'ben@example.com') = 2;
end $$;

-- A session started with a live pass is not held to two hours, and nobody waits after it.
do $$
declare
  v_state jsonb;
begin
  perform karaoke.request_pass('cy@example.com');
  perform karaoke.send_pass(pg_temp.pass_id('cy@example.com'), 'code-cy');
  perform karaoke.redeem_pass('code-cy');

  assert karaoke.start_session('PASS22', 'h1', 'cy', 'net-cy', 'code-cy')->>'result' = 'ok';
  v_state := karaoke.get_state('PASS22', 'h1', null);
  assert (v_state->>'onPass')::boolean, 'the screens know it runs on a pass';
  assert (v_state->>'limitInSeconds')::int between 86390 and 86400, 'and that it lasts as long as the pass';

  -- Four hours in, busy, the main screen there: still on.
  perform karaoke.add_item('PASS22', 'ana', 'Ana', 'dQw4w9WgXcQ', 'A1', '', '', 200);
  update karaoke.sessions set created_at = now() - interval '4 hours' where code = 'PASS22';
  v_state := karaoke.get_state('PASS22', 'h1', null);
  assert not (v_state->>'archived')::boolean, 'past two hours, a session on a pass goes on';

  -- Idle and main-screen-away endings still apply.
  update karaoke.sessions set host_seen_at = now() - interval '16 minutes' where code = 'PASS22';
  assert (karaoke.get_state('PASS22', null, 'ana')->>'archived')::boolean, 'without its main screen it still ends';

  -- It ended at four hours: no wait, though it ran past two hours.
  assert karaoke.start_session('PASS23', 'h2', 'cy', 'net-cy', null)->>'result' = 'ok',
    'a session on a pass never makes its browser wait';

  -- When the pass ends, so does the session.
  assert karaoke.start_session('PASS24', 'h3', 'cy', 'net-cy', 'code-cy')->>'result' = 'ok';
  update karaoke.sessions set created_at = now() - interval '5 hours', pass_until = now() - interval '1 second' where code = 'PASS24';
  assert (karaoke.get_state('PASS24', 'h3', null)->>'archived')::boolean, 'a session on a pass ends with the pass';

  -- A pass ending soon still gives a new session its two hours.
  update karaoke.passes set expires_at = now() + interval '10 minutes' where pass_hash = 'code-cy';
  assert karaoke.start_session('PASS25', 'h4', 'cy', 'net-cy', 'code-cy')->>'result' = 'ok';
  assert (karaoke.get_state('PASS25', 'h4', null)->>'limitInSeconds')::int between 7195 and 7200,
    'a pass never makes a session shorter';

  -- An ended pass is no pass.
  update karaoke.passes set expires_at = now() - interval '1 second' where pass_hash = 'code-cy';
  assert karaoke.start_session('PASS26', 'h5', 'cy', 'net-cy', 'code-cy')->>'result' = 'ok';
  assert not (karaoke.get_state('PASS26', 'h5', null)->>'onPass')::boolean, 'an ended pass starts an ordinary session';
  assert karaoke.start_session('PASS27', 'h6', 'cy', 'net-cy', 'made-up')->>'result' = 'ok';
  assert not (karaoke.get_state('PASS27', 'h6', null)->>'onPass')::boolean, 'and so does a made-up one';
end $$;

-- A live pass skips the wait after an ordinary session that ran its full two hours.
do $$
begin
  assert karaoke.start_session('FULL22', 'h1', 'dan', 'net-dan', null)->>'result' = 'ok';
  update karaoke.sessions set created_at = now() - interval '122 minutes' where code = 'FULL22';
  assert karaoke.start_session('FULL23', 'h2', 'dan', 'net-dan', null)->>'result' = 'wait', 'without a pass, the wait stands';
  assert karaoke.start_session('FULL24', 'h2', 'dan', 'net-dan')->>'result' = 'wait', 'and the four-argument call still waits';

  perform karaoke.request_pass('dan@example.com');
  perform karaoke.send_pass(pg_temp.pass_id('dan@example.com'), 'code-dan');
  assert karaoke.start_session('FULL25', 'h2', 'dan', 'net-dan', 'code-dan')->>'result' = 'wait',
    'a pass that was sent but never used is no pass';
  perform karaoke.redeem_pass('code-dan');
  assert karaoke.start_session('FULL25', 'h2', 'dan', 'net-dan', 'code-dan')->>'result' = 'ok', 'with a live pass, there is no wait';
end $$;

-- Requests and passes are deleted 30 days after they were asked for or ran out.
do $$
begin
  perform karaoke.request_pass('old@example.com');
  update karaoke.passes set created_at = now() - interval '31 days' where email = 'old@example.com';
  update karaoke.passes set created_at = now() - interval '40 days', expires_at = now() - interval '29 days' where email = 'ana@example.com';
  perform karaoke.cleanup();
  assert not exists (select 1 from karaoke.passes where email = 'old@example.com'), 'an old request is deleted';
  assert exists (select 1 from karaoke.passes where email = 'ana@example.com'), 'a pass is kept 30 days after it ran out';
  update karaoke.passes set expires_at = now() - interval '31 days' where email = 'ana@example.com';
  perform karaoke.cleanup();
  assert not exists (select 1 from karaoke.passes where email = 'ana@example.com'), 'and then deleted';
end $$;

-- Only the server, with its secret key, can touch passes.
do $$
declare
  v_fn text;
  v_role text;
begin
  foreach v_fn in array array['karaoke.request_pass(text)', 'karaoke.list_passes()', 'karaoke.send_pass(uuid, text)',
    'karaoke.decline_pass(uuid)', 'karaoke.redeem_pass(text)', 'karaoke.start_session(text, text, text, text, text)'] loop
    foreach v_role in array array['anon', 'authenticated'] loop
      assert not has_function_privilege(v_role, v_fn, 'execute'), v_role || ' cannot call ' || v_fn;
    end loop;
    assert has_function_privilege('service_role', v_fn, 'execute'), 'the server can call ' || v_fn;
  end loop;
end $$;

rollback;
