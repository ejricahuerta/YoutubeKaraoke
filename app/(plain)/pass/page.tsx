import type { Metadata } from "next";
import { headers } from "next/headers";
import { PassCodeForm, PassOnPhone } from "@/components/PassCodeForm";
import { redeemErrorMessage } from "@/lib/domain/pass";
import { siteOrigin } from "@/lib/server/api";
import { isPhone } from "@/lib/server/device";

export const metadata: Metadata = { title: "Day pass", robots: { index: false } };
export const dynamic = "force-dynamic";

/** Type a day pass code (ADR 0030). The emailed link goes to /pass/CODE, which fills it in. */
export default async function PassPage({ searchParams }: { searchParams: Promise<{ error?: string }> }) {
  const headerList = await headers();
  if (isPhone(headerList)) return <PassOnPhone code={null} origin={siteOrigin(headerList)} />;
  return <PassCodeForm code={null} error={redeemErrorMessage((await searchParams).error)} />;
}
