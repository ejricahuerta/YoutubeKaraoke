import { normalizeEmail } from "@/lib/domain/pass";
import { clientIp, readFormBody, seeOther } from "@/lib/server/api";
import { checkRateLimit, RATE_LIMITS } from "@/lib/server/rate-limit";
import { requestPass } from "@/lib/server/session-store";

export const dynamic = "force-dynamic";

/** Back to the start page's day pass card, with what happened (lib/domain/pass.ts passNotice). */
const toStartPage = (outcome: string) => seeOther(`/?pass=${outcome}#day-pass`);

/** Someone asks for a day pass (ADR 0030); the operator sees it on /admin. */
export async function POST(req: Request) {
  if (!checkRateLimit(`pass-request:${clientIp(req.headers)}`, RATE_LIMITS.passRequest)) return toStartPage("slow_down");
  const email = normalizeEmail((await readFormBody(req)).get("email"));
  if (!email) return toStartPage("invalid_email");
  try {
    const result = await requestPass(email);
    return toStartPage(result === "ok" ? "requested" : result === "queue_full" ? "busy" : "invalid_email");
  } catch (err) {
    console.error("Could not take a day pass request:", err);
    return toStartPage("unavailable");
  }
}
