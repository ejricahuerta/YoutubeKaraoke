/**
 * Day passes (ADR 0030): a code, emailed on request, that lifts the two-hour limit for a day
 * from its first use. The database decides what a pass allows (migration 0020); this is the
 * shape of codes and email addresses, and the words around them.
 */
import { SESSION_CODE_ALPHABET } from "./session-code";

/** Same alphabet as session codes: read off an email, typed on a TV remote or keyboard. */
export const PASS_CODE_ALPHABET = SESSION_CODE_ALPHABET;
/** 31^8 is about 8.5 × 10^11 codes; redeeming is rate-limited, so guessing one is hopeless. */
export const PASS_CODE_LENGTH = 8;
/** How long a pass lasts from its first use. The database is the authority (pass_length()). */
export const PASS_HOURS = 24;
/** Longest email address we accept; request_pass checks it too. */
export const EMAIL_MAX_LENGTH = 254;

/** Upper-cases a typed or linked code, ignoring spaces and dashes; null if it cannot be one. */
export function normalizePassCode(input: unknown): string | null {
  if (typeof input !== "string") return null;
  const code = input.replace(/[\s-]/g, "").toUpperCase();
  if (code.length !== PASS_CODE_LENGTH) return null;
  for (const ch of code) {
    if (!PASS_CODE_ALPHABET.includes(ch)) return null;
  }
  return code;
}

/** "ABCD-EFGH": easier to read off an email and type. */
export function formatPassCode(code: string): string {
  const half = PASS_CODE_LENGTH / 2;
  return `${code.slice(0, half)}-${code.slice(half)}`;
}

const EMAIL_PATTERN = /^[^@\s]+@[^@\s]+\.[^@\s]+$/;

/** A trimmed, lower-case email address, or null if it does not look like one. */
export function normalizeEmail(input: unknown): string | null {
  if (typeof input !== "string") return null;
  const email = input.trim().toLowerCase();
  return email.length <= EMAIL_MAX_LENGTH && EMAIL_PATTERN.test(email) ? email : null;
}

/** A request or pass on the admin page, as list_passes returns it. Times are ISO strings. */
export type PassRecord = {
  id: string;
  email: string;
  status: "requested" | "sent" | "declined";
  requestedAt: string;
  decidedAt: string | null;
  redeemedAt: string | null;
  expiresAt: string | null;
};

/** Where a pass stands, in a word for the admin page. */
export function passStage(pass: PassRecord, now = Date.now()): "waiting" | "sent" | "in use" | "ended" | "declined" {
  if (pass.status === "requested") return "waiting";
  if (pass.status === "declined") return "declined";
  if (!pass.expiresAt) return "sent";
  return Date.parse(pass.expiresAt) > now ? "in use" : "ended";
}

/** The operator may send a pass that is waiting, or send a new code for one never used. */
export function canSendPass(pass: PassRecord): boolean {
  return pass.status === "requested" || (pass.status === "sent" && pass.redeemedAt === null);
}

const SECONDS_PER_MINUTE = 60;
const SECONDS_PER_HOUR = 60 * 60;

/** "about 23 hours", "about 40 min", "under a minute": how long a pass has left. */
export function passTimeLeft(seconds: number): string {
  if (seconds < SECONDS_PER_MINUTE) return "under a minute";
  if (seconds < SECONDS_PER_HOUR) return `about ${Math.ceil(seconds / SECONDS_PER_MINUTE)} min`;
  const hours = Math.round(seconds / SECONDS_PER_HOUR);
  return `about ${hours} ${hours === 1 ? "hour" : "hours"}`;
}

/** The start page's notice after `?pass=…`; null for anything unknown. */
const PASS_NOTICES: Record<string, string> = {
  requested: "Thanks! Check your email soon.",
  invalid_email: "Check your email address.",
  busy: "Too many requests. Try later.",
  slow_down: "Too many requests. Try in a minute.",
  unavailable: "Something went wrong. Try again.",
};

export function passNotice(code: string | undefined): string | null {
  return code && Object.hasOwn(PASS_NOTICES, code) ? PASS_NOTICES[code] : null;
}

/** The pass page's notice after `?error=…`; null for anything unknown. */
const REDEEM_ERRORS: Record<string, string> = {
  not_found: "That code doesn't work.",
  expired: "That pass has ended.",
  slow_down: "Too many tries. Try in a minute.",
  unavailable: "Something went wrong. Try again.",
};

export function redeemErrorMessage(code: string | undefined): string | null {
  return code && Object.hasOwn(REDEEM_ERRORS, code) ? REDEEM_ERRORS[code] : null;
}

/** The admin page's notice after `?done=…` or `?error=…`; null for anything unknown. */
const ADMIN_NOTICES: Record<string, string> = {
  sent: "Sent. The code is on its way.",
  declined: "Declined.",
  email_failed: "Email didn't send. Check the Resend settings, then Send again.",
  stale: "Someone already dealt with that one.",
  not_found: "That request no longer exists.",
  unavailable: "The database didn't answer. Try again in a moment.",
  wrong_password: "That's not the password.",
  slow_down: "Too many tries. Wait a minute, then try again.",
};

export function adminNotice(code: string | undefined): string | null {
  return code && Object.hasOwn(ADMIN_NOTICES, code) ? ADMIN_NOTICES[code] : null;
}

/** The operator is in Ontario (OPERATOR.location): the admin page shows times there. */
export const ADMIN_TIME_ZONE = "America/Toronto";

/** "Dec 8, 2:05 p.m." in the operator's time zone. */
export function formatAdminTime(iso: string): string {
  return new Date(iso).toLocaleString("en-CA", { timeZone: ADMIN_TIME_ZONE, month: "short", day: "numeric", hour: "numeric", minute: "2-digit" });
}
