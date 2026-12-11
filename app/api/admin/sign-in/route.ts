import { clientIp, readFormBody, seeOther } from "@/lib/server/api";
import { isAdminPassword, setAdminCookie } from "@/lib/server/auth";
import { checkRateLimit, RATE_LIMITS } from "@/lib/server/rate-limit";

export const dynamic = "force-dynamic";

/** The operator signs in to /admin with ADMIN_PASSWORD (ADR 0030). */
export async function POST(req: Request) {
  if (!checkRateLimit(`admin-sign-in:${clientIp(req.headers)}`, RATE_LIMITS.adminSignIn)) return seeOther("/admin?error=slow_down");
  if (!isAdminPassword((await readFormBody(req)).get("password"))) return seeOther("/admin?error=wrong_password");
  await setAdminCookie();
  return seeOther("/admin");
}
