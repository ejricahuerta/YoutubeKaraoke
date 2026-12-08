import { normalizePassCode } from "@/lib/domain/pass";
import { clientIp, readFormBody, seeOther } from "@/lib/server/api";
import { hashPassCode, setPassCookie } from "@/lib/server/auth";
import { isPhone } from "@/lib/server/device";
import { checkRateLimit, RATE_LIMITS } from "@/lib/server/rate-limit";
import { redeemPass } from "@/lib/server/session-store";

export const dynamic = "force-dynamic";

/**
 * Uses a day pass on this screen (ADR 0030): its first use starts its day, and this browser
 * keeps the code in a cookie for as long as the pass has left. A form post, never a GET, so a
 * mail scanner opening the link cannot start the day.
 */
export async function POST(req: Request) {
  // Passes are for the screen that starts sessions; /pass tells a phone so.
  if (isPhone(req.headers)) return seeOther("/pass");
  if (!checkRateLimit(`pass-redeem:${clientIp(req.headers)}`, RATE_LIMITS.passRedeem)) return seeOther("/pass?error=slow_down");
  const code = normalizePassCode((await readFormBody(req)).get("code"));
  if (!code) return seeOther("/pass?error=not_found");
  try {
    const answer = await redeemPass(hashPassCode(code));
    if (answer.result !== "ok") return seeOther(`/pass?error=${answer.result}`);
    await setPassCookie(code, answer.expiresInSeconds);
    return seeOther("/?pass=on#day-pass");
  } catch (err) {
    console.error("Could not use a day pass:", err);
    return seeOther("/pass?error=unavailable");
  }
}
