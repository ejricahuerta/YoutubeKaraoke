import { readFormBody, seeOther } from "@/lib/server/api";
import { generatePassCode, hashPassCode, isAdmin } from "@/lib/server/auth";
import { sendPassEmail } from "@/lib/server/email";
import { isUuid } from "@/lib/server/request-parsers";
import { declinePass, sendPass } from "@/lib/server/session-store";

export const dynamic = "force-dynamic";

/** Back to the admin page, with what happened (lib/domain/pass.ts adminNotice). */
const toAdmin = (done: string) => seeOther(`/admin?done=${done}`);

/**
 * The operator sends a day pass, or a new code for one never used, or declines a request
 * (ADR 0030). Sending makes a fresh code, gives the database only its keyed hash, and emails
 * the code; if the email fails the pass stays sent but unusable until it is sent again.
 */
export async function POST(req: Request, ctx: { params: Promise<{ id: string }> }) {
  if (!(await isAdmin())) return seeOther("/admin");
  const { id } = await ctx.params;
  if (!isUuid(id)) return toAdmin("not_found");
  const action = (await readFormBody(req)).get("action");
  try {
    if (action === "decline") return toAdmin(await declinePass(id) === "ok" ? "declined" : "stale");
    if (action !== "send") return toAdmin("not_found");
    const code = generatePassCode();
    const answer = await sendPass(id, hashPassCode(code));
    if (answer.result !== "ok") return toAdmin(answer.result === "not_found" ? "not_found" : "stale");
    const link = `${new URL(req.url).origin}/pass/${code}`;
    return toAdmin((await sendPassEmail({ to: answer.email, code, link, passId: id })) ? "sent" : "email_failed");
  } catch (err) {
    console.error("Could not send or decline a day pass:", err);
    return toAdmin("unavailable");
  }
}
