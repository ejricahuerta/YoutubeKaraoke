import Link from "next/link";
import { passTimeLeft } from "@/lib/domain/pass";

/**
 * The start page's day pass card (ADR 0030): what this screen's pass has left, or a form to ask
 * for one by email. `notice` is what happened to the last request or use, from `?pass=…`.
 */
export function DayPassCard({ secondsLeft, notice }: { secondsLeft: number | null; notice: string | null }) {
  return (
    <section id="day-pass" className="rounded-card bg-stage-100 p-6">
      <h2 className="text-xs font-bold uppercase tracking-[0.1em] text-ink-muted">
        {secondsLeft !== null ? "Day pass on" : "Party going longer?"}
      </h2>
      {secondsLeft !== null ? (
        <p className="mt-3 text-[0.9375rem] leading-normal text-ink-muted">
          No time limit. <strong className="font-semibold text-ink">{passTimeLeft(secondsLeft)} left.</strong>
        </p>
      ) : (
        <>
          <p className="mt-3 text-[0.9375rem] leading-normal text-ink-muted">Get a day pass: no time limit for 24 hours.</p>
          {notice ? <p role="status" className="mt-3 text-sm font-semibold text-ink">{notice}</p> : null}
          <form action="/api/passes" method="post" className="mt-3 flex flex-wrap gap-2">
            <input
              type="email"
              name="email"
              required
              autoComplete="email"
              placeholder="you@example.com"
              aria-label="Email address"
              className="h-[3.25rem] min-w-0 flex-[1_1_12rem] rounded-full border-[1.5px] border-line-strong bg-stage-200 px-5 text-base text-ink placeholder:text-ink-faint focus:border-spotlight focus:outline-none"
            />
            <button type="submit" className="h-[3.25rem] rounded-full bg-stage-300 px-7 text-base font-semibold transition hover:bg-line active:scale-[0.98]">
              Get pass
            </button>
          </form>
          <p className="mt-3 text-sm text-ink-faint">
            <Link href="/pass" className="font-semibold text-ink underline underline-offset-2 hover:text-encore">Have a code?</Link>
          </p>
        </>
      )}
    </section>
  );
}
