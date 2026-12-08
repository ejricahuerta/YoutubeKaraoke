import type { Metadata } from "next";
import { adminNotice, canSendPass, formatAdminTime, passStage, type PassRecord } from "@/lib/domain/pass";
import { isAdmin, isAdminConfigured } from "@/lib/server/auth";
import { isEmailConfigured } from "@/lib/server/email";
import { listPasses } from "@/lib/server/session-store";

export const metadata: Metadata = { title: "Admin", robots: { index: false } };
export const dynamic = "force-dynamic";

const BUTTON = "h-10 rounded-full px-5 text-sm font-semibold transition active:scale-[0.98]";

/** The operator's page (ADR 0030): day pass requests, and buttons to send or decline them. */
export default async function AdminPage({ searchParams }: { searchParams: Promise<{ done?: string; error?: string }> }) {
  const { done, error } = await searchParams;
  const notice = adminNotice(done ?? error);

  if (!isAdminConfigured()) {
    return (
      <>
        <h1 className="font-display text-4xl font-extrabold tracking-tight">Admin</h1>
        <p className="mt-4 text-ink-muted">Set ADMIN_PASSWORD (16 characters or more) on the server to turn this page on. See .env.example.</p>
      </>
    );
  }

  if (!(await isAdmin())) {
    return (
      <>
        <h1 className="font-display text-4xl font-extrabold tracking-tight">Admin</h1>
        {notice ? <p role="alert" className="mt-6 rounded-row bg-notice-ground p-4 text-sm font-semibold text-notice">{notice}</p> : null}
        <form action="/api/admin/sign-in" method="post" className="mt-6 flex flex-wrap gap-3">
          <input
            type="password"
            name="password"
            required
            autoComplete="current-password"
            aria-label="Admin password"
            placeholder="Password"
            className="h-[3.25rem] min-w-0 flex-[1_1_14rem] rounded-full border-[1.5px] border-line-strong bg-stage-200 px-5 text-base text-ink focus:border-spotlight focus:outline-none"
          />
          <button type="submit" className="h-[3.25rem] rounded-full bg-encore px-8 font-bold text-on-encore transition hover:bg-encore-hover">
            Sign in
          </button>
        </form>
      </>
    );
  }

  const passes = await listPasses().catch((err) => {
    console.error("Could not list day passes:", err);
    return null;
  });
  const waiting = passes?.filter((p) => p.status === "requested") ?? [];
  const others = passes?.filter((p) => p.status !== "requested") ?? [];

  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-4">
        <h1 className="font-display text-4xl font-extrabold tracking-tight">Day passes</h1>
        <form action="/api/admin/sign-out" method="post">
          <button type="submit" className={`${BUTTON} bg-stage-300 hover:bg-line`}>Sign out</button>
        </form>
      </div>
      {!isEmailConfigured() ? (
        <p role="alert" className="mt-6 rounded-row bg-notice-ground p-4 text-sm font-semibold text-notice">
          Email is not set up: set RESEND_API_KEY and PASS_EMAIL_FROM, or passes you send will not arrive.
        </p>
      ) : null}
      {notice ? <p role="status" className="mt-6 rounded-row bg-stage-200 p-4 text-sm font-semibold">{notice}</p> : null}
      {passes === null ? (
        <p role="alert" className="mt-6 text-notice">The database didn&apos;t answer. Reload to try again.</p>
      ) : (
        <>
          <PassList title={`Waiting (${waiting.length})`} passes={waiting} empty="No requests waiting." />
          <PassList title="Sent and declined, last 30 days" passes={others} empty="None yet." />
        </>
      )}
    </>
  );
}

function PassList({ title, passes, empty }: { title: string; passes: PassRecord[]; empty: string }) {
  return (
    <section className="mt-10">
      <h2 className="text-xs font-bold uppercase tracking-[0.1em] text-ink-muted">{title}</h2>
      {passes.length === 0 ? <p className="mt-3 text-sm text-ink-faint">{empty}</p> : null}
      <ul className="mt-3 space-y-2">
        {passes.map((pass) => (
          <li key={pass.id} className="flex flex-wrap items-center gap-x-4 gap-y-2 rounded-row bg-stage-100 px-4 py-3">
            <div className="min-w-0 flex-[1_1_14rem]">
              <p className="truncate font-semibold">{pass.email}</p>
              <p className="text-sm text-ink-muted">
                Asked {formatAdminTime(pass.requestedAt)} · {passStage(pass)}
                {pass.expiresAt ? ` until ${formatAdminTime(pass.expiresAt)}` : ""}
              </p>
            </div>
            {canSendPass(pass) ? (
              <form action={`/api/admin/passes/${pass.id}`} method="post" className="flex gap-2">
                <button type="submit" name="action" value="send" className={`${BUTTON} bg-encore text-on-encore hover:bg-encore-hover`}>
                  {pass.status === "requested" ? "Send" : "Send again"}
                </button>
                {pass.status === "requested" ? (
                  <button type="submit" name="action" value="decline" className={`${BUTTON} bg-stage-300 hover:bg-line`}>Decline</button>
                ) : null}
              </form>
            ) : null}
          </li>
        ))}
      </ul>
    </section>
  );
}
