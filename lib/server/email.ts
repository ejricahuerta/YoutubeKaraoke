/**
 * Sends the one email the app sends: a day pass (ADR 0030), through Resend's API. Server only;
 * RESEND_API_KEY and PASS_EMAIL_FROM come from the environment, so a missing one fails the send
 * and the admin page says so, without taking anything else down.
 */
import { formatPassCode, PASS_HOURS } from "@/lib/domain/pass";

/** Resend's API; RESEND_API_URL replaces it only for the integration tests, which catch the email (ADR 0030). */
const resendUrl = () => process.env.RESEND_API_URL || "https://api.resend.com/emails";
/** Milliseconds: the operator is waiting on the admin page. */
const SEND_TIMEOUT_MS = 10_000;

export function isEmailConfigured(): boolean {
  return Boolean(process.env.RESEND_API_KEY && process.env.PASS_EMAIL_FROM);
}

export type PassEmail = { to: string; code: string; link: string; passId: string };

const escapeHtml = (text: string) =>
  text.replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;");

/** The email's subject and bodies; exported for its test. */
export function passEmailContent({ code, link }: Pick<PassEmail, "code" | "link">) {
  const shown = formatPassCode(code);
  const subject = `Your YouOke day pass: ${shown}`;
  const lines = [
    "Here's your YouOke day pass.",
    "",
    `Code: ${shown}`,
    `Open it on the TV or laptop you'll sing on: ${link}`,
    "",
    `For ${PASS_HOURS} hours from when you first use it, sessions you start on that screen aren't limited to two hours, and you can start a new one any time.`,
    "",
    "Didn't ask for this? Ignore this email and nothing happens.",
  ];
  const html = [
    "<p>Here's your YouOke day pass.</p>",
    `<p style="font-size:24px;font-weight:bold;letter-spacing:2px;font-family:monospace">${escapeHtml(shown)}</p>`,
    `<p><a href="${escapeHtml(link)}">Open it on the TV or laptop you'll sing on</a>, or go to ${escapeHtml(new URL(link).origin)}/pass there and type the code.</p>`,
    `<p>For ${PASS_HOURS} hours from when you first use it, sessions you start on that screen aren't limited to two hours, and you can start a new one any time.</p>`,
    "<p>Didn't ask for this? Ignore this email and nothing happens.</p>",
  ].join("\n");
  return { subject, text: lines.join("\n"), html };
}

/** True once Resend has taken the email; false (and logged) if it could not be sent. */
export async function sendPassEmail(email: PassEmail): Promise<boolean> {
  if (!isEmailConfigured()) {
    console.error("Could not email a day pass: RESEND_API_KEY or PASS_EMAIL_FROM is not set.");
    return false;
  }
  try {
    const res = await fetch(resendUrl(), {
      method: "POST",
      headers: {
        Authorization: `Bearer ${process.env.RESEND_API_KEY}`,
        "Content-Type": "application/json",
        // A retry of the same code is one email; a new code for the same pass is a new one.
        "Idempotency-Key": `pass/${email.passId}/${email.code}`,
      },
      body: JSON.stringify({ from: process.env.PASS_EMAIL_FROM, to: [email.to], ...passEmailContent(email) }),
      signal: AbortSignal.timeout(SEND_TIMEOUT_MS),
    });
    if (res.ok) return true;
    console.error(`Could not email a day pass: Resend answered ${res.status} ${await res.text().catch(() => "")}`);
  } catch (err) {
    console.error("Could not email a day pass:", err);
  }
  return false;
}
