import type { Metadata } from "next";
import { headers } from "next/headers";
import { PassCodeForm, PassOnPhone } from "@/components/PassCodeForm";
import { normalizePassCode } from "@/lib/domain/pass";
import { siteOrigin } from "@/lib/server/api";
import { isPhone } from "@/lib/server/device";

export const metadata: Metadata = { title: "Day pass", robots: { index: false } };
export const dynamic = "force-dynamic";

/**
 * The link in the day pass email (ADR 0030). Opening it changes nothing: the pass's day starts
 * only when the person presses the button, since mail scanners open links too.
 */
export default async function PassLinkPage({ params }: { params: Promise<{ code: string }> }) {
  const code = normalizePassCode((await params).code);
  const headerList = await headers();
  if (isPhone(headerList)) return <PassOnPhone code={code} origin={siteOrigin(headerList)} />;
  return <PassCodeForm code={code} error={null} />;
}
