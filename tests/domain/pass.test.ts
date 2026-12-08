import { describe, expect, it } from "vitest";
import {
  canSendPass,
  formatAdminTime,
  formatPassCode,
  normalizeEmail,
  normalizePassCode,
  PASS_CODE_LENGTH,
  passNotice,
  passStage,
  passTimeLeft,
  redeemErrorMessage,
  type PassRecord,
} from "@/lib/domain/pass";

describe("normalizePassCode", () => {
  it("accepts a code however it was typed or linked", () => {
    expect(normalizePassCode("ABCD-EFGH")).toBe("ABCDEFGH");
    expect(normalizePassCode(" abcd efgh ")).toBe("ABCDEFGH");
    expect(normalizePassCode("abcdefgh")).toBe("ABCDEFGH");
  });

  it("refuses anything that cannot be a code", () => {
    expect(normalizePassCode("ABCDEFG")).toBeNull();
    expect(normalizePassCode("ABCDEFGHJ")).toBeNull();
    expect(normalizePassCode("ABCDEFG0")).toBeNull(); // no zero: it looks like O
    expect(normalizePassCode(null)).toBeNull();
    expect(normalizePassCode(12345678)).toBeNull();
  });
});

describe("formatPassCode", () => {
  it("splits a code in two halves, which normalizePassCode reads back", () => {
    expect(formatPassCode("ABCDEFGH")).toBe("ABCD-EFGH");
    expect(normalizePassCode(formatPassCode("ABCDEFGH"))).toBe("ABCDEFGH");
    expect(PASS_CODE_LENGTH % 2).toBe(0);
  });
});

describe("normalizeEmail", () => {
  it("trims and lower-cases an email address", () => {
    expect(normalizeEmail("  Ana@Example.COM ")).toBe("ana@example.com");
  });

  it("refuses what is not one", () => {
    for (const input of ["", "ana", "ana@", "ana@example", "a b@example.com", `${"a".repeat(250)}@x.com`, null, 3]) {
      expect(normalizeEmail(input)).toBeNull();
    }
  });
});

const pass = (over: Partial<PassRecord> = {}): PassRecord => ({
  id: "p1", email: "ana@example.com", status: "requested", requestedAt: "2026-12-08T10:00:00Z",
  decidedAt: null, redeemedAt: null, expiresAt: null, ...over,
});

describe("passStage and canSendPass", () => {
  const now = Date.parse("2026-12-08T12:00:00Z");

  it("follows a pass from request to its end", () => {
    expect(passStage(pass(), now)).toBe("waiting");
    expect(passStage(pass({ status: "sent" }), now)).toBe("sent");
    expect(passStage(pass({ status: "sent", redeemedAt: "x", expiresAt: "2026-12-09T11:00:00Z" }), now)).toBe("in use");
    expect(passStage(pass({ status: "sent", redeemedAt: "x", expiresAt: "2026-12-08T11:00:00Z" }), now)).toBe("ended");
    expect(passStage(pass({ status: "declined" }), now)).toBe("declined");
  });

  it("lets the operator send a waiting request, or a new code for a pass never used", () => {
    expect(canSendPass(pass())).toBe(true);
    expect(canSendPass(pass({ status: "sent" }))).toBe(true);
    expect(canSendPass(pass({ status: "sent", redeemedAt: "x" }))).toBe(false);
    expect(canSendPass(pass({ status: "declined" }))).toBe(false);
  });
});

describe("passTimeLeft", () => {
  it("says roughly how long a pass has left", () => {
    expect(passTimeLeft(30)).toBe("under a minute");
    expect(passTimeLeft(40 * 60 - 5)).toBe("about 40 min");
    expect(passTimeLeft(60 * 60)).toBe("about 1 hour");
    expect(passTimeLeft(23 * 60 * 60 + 100)).toBe("about 23 hours");
  });
});

describe("notices", () => {
  it("have words for what the routes send back, and nothing for anything else", () => {
    expect(passNotice("requested")).toMatch(/Check your email/);
    expect(passNotice("invalid_email")).toMatch(/email address/);
    expect(passNotice("toString")).toBeNull();
    expect(passNotice(undefined)).toBeNull();
    expect(redeemErrorMessage("expired")).toMatch(/ended/);
    expect(redeemErrorMessage("nope")).toBeNull();
  });
});

describe("formatAdminTime", () => {
  it("shows a time in the operator's time zone", () => {
    expect(formatAdminTime("2026-12-08T19:05:00Z")).toMatch(/Dec 8.*2:05/);
  });
});
