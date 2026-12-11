import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { isEmailConfigured, passEmailContent, sendPassEmail } from "@/lib/server/email";

const fetchMock = vi.fn();
const EMAIL = { to: "ana@example.com", code: "ABCDEFGH", link: "https://youoke.app/pass/ABCDEFGH", passId: "p1" };

beforeEach(() => {
  vi.stubGlobal("fetch", fetchMock);
  fetchMock.mockReset();
  vi.stubEnv("RESEND_API_KEY", "re_test");
  vi.stubEnv("PASS_EMAIL_FROM", "YouOke <pass@youoke.app>");
  vi.spyOn(console, "error").mockImplementation(() => {});
});
afterEach(() => vi.unstubAllGlobals());

describe("passEmailContent", () => {
  it("gives the code, the link, and what the pass does", () => {
    const { subject, text, html } = passEmailContent(EMAIL);
    expect(subject).toBe("Your YouOke day pass: ABCD-EFGH");
    expect(text).toContain("Code: ABCD-EFGH");
    expect(text).toContain("https://youoke.app/pass/ABCDEFGH");
    expect(text).toMatch(/24 hours from when you first use it/);
    expect(html).toContain('href="https://youoke.app/pass/ABCDEFGH"');
    expect(html).toContain("https://youoke.app/pass there");
  });
});

describe("sendPassEmail", () => {
  it("posts the email to Resend with the key, and one idempotency key per code", async () => {
    fetchMock.mockResolvedValue(new Response(JSON.stringify({ id: "e1" }), { status: 200 }));
    expect(await sendPassEmail(EMAIL)).toBe(true);
    const [url, init] = fetchMock.mock.calls[0];
    expect(url).toBe("https://api.resend.com/emails");
    expect(init.headers).toMatchObject({ Authorization: "Bearer re_test", "Idempotency-Key": "pass/p1/ABCDEFGH" });
    expect(JSON.parse(init.body)).toMatchObject({ from: "YouOke <pass@youoke.app>", to: ["ana@example.com"], subject: expect.any(String) });
  });

  it("answers false when Resend refuses or cannot be reached", async () => {
    fetchMock.mockResolvedValue(new Response("bad", { status: 422 }));
    expect(await sendPassEmail(EMAIL)).toBe(false);
    fetchMock.mockRejectedValue(new Error("offline"));
    expect(await sendPassEmail(EMAIL)).toBe(false);
  });

  it("sends nothing without its settings", async () => {
    vi.stubEnv("RESEND_API_KEY", "");
    expect(isEmailConfigured()).toBe(false);
    expect(await sendPassEmail(EMAIL)).toBe(false);
    expect(fetchMock).not.toHaveBeenCalled();
  });
});
