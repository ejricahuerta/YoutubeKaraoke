import { formatPassCode, PASS_CODE_LENGTH } from "@/lib/domain/pass";

/**
 * Uses a day pass on this screen (ADR 0030). A form post, so opening the emailed link does not
 * start the pass's day by itself: a mail scanner can open links too.
 */
export function PassCodeForm({ code, error }: { code: string | null; error: string | null }) {
  return (
    <>
      <h1 className="font-display text-[clamp(2.25rem,6vw,3.25rem)] font-extrabold leading-none tracking-tight">Use your day pass</h1>
      <p className="mt-4 text-lg text-ink-muted">No time limit on this screen for 24 hours.</p>
      {error ? (
        <p role="alert" className="mt-6 rounded-row bg-notice-ground p-4 text-sm font-semibold text-notice">{error}</p>
      ) : null}
      <form action="/api/passes/redeem" method="post" className="mt-8 flex flex-wrap gap-3">
        <input
          name="code"
          required
          defaultValue={code ? formatPassCode(code) : undefined}
          // Room for the dash, and a space or two from pasting.
          maxLength={PASS_CODE_LENGTH + 4}
          autoCapitalize="characters"
          autoComplete="off"
          placeholder="ABCD-EFGH"
          aria-label="Pass code"
          className="h-[3.25rem] min-w-0 flex-[1_1_12rem] rounded-full border-[1.5px] border-line-strong bg-stage-200 px-5 font-mono text-xl uppercase tracking-[0.14em] text-ink placeholder:text-ink-faint focus:border-spotlight focus:outline-none"
        />
        <button type="submit" className="h-[3.25rem] rounded-full bg-encore px-8 text-base font-bold text-on-encore transition hover:bg-encore-hover active:scale-[0.98]">
          Start my day pass
        </button>
      </form>
    </>
  );
}

/** A phone opened the emailed link: passes are for the screen that starts sessions. */
export function PassOnPhone({ code, origin }: { code: string | null; origin: string }) {
  return (
    <>
      <h1 className="font-display text-[clamp(2.25rem,6vw,3.25rem)] font-extrabold leading-none tracking-tight">Use it on the big screen</h1>
      <p className="mt-4 text-lg text-ink-muted">
        On the TV or laptop, go to <strong className="text-ink">{origin.replace(/^https?:\/\//, "")}/pass</strong>
        {code ? " and enter:" : " and enter your code."}
      </p>
      {code ? <p className="mt-8 font-mono text-[2.5rem] font-bold tracking-[0.14em]">{formatPassCode(code)}</p> : null}
    </>
  );
}
