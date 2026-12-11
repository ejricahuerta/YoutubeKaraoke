import { seeOther } from "@/lib/server/api";
import { clearAdminCookie } from "@/lib/server/auth";

export const dynamic = "force-dynamic";

export async function POST() {
  await clearAdminCookie();
  return seeOther("/admin");
}
