/**
 * Day passes through the real app and a real database (ADR 0030): asked for on the start page,
 * sent from the admin page, caught on its way to Resend, used on a screen, and a session started
 * there is not held to two hours.
 */
import { createServer, type Server } from "node:http";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { Browser, query } from "./browser";

const EMAIL = "pass-test@example.com";
const screen = Browser.screen();
const admin = Browser.screen();
const phone = Browser.phone();
const other = Browser.screen();
let fakeResend: Server;
const emails: { to: string[]; text: string }[] = [];
let code = "";

beforeAll(async () => {
  // Stands in for Resend: the app posts the email here (RESEND_API_URL, set by scripts/test-integration.sh).
  fakeResend = createServer((req, res) => {
    let body = "";
    req.on("data", (chunk) => (body += chunk));
    req.on("end", () => {
      emails.push(JSON.parse(body));
      res.writeHead(200, { "content-type": "application/json" }).end(JSON.stringify({ id: "fake" }));
    });
  });
  await new Promise<void>((resolve) => fakeResend.listen(Number(process.env.FAKE_RESEND_PORT), "127.0.0.1", resolve));
});

afterAll(() => new Promise<void>((resolve) => fakeResend.close(() => resolve())));

describe("a day pass", () => {
  it("is asked for on the start page", async () => {
    expect(await screen.postForm("/api/passes", { email: ` ${EMAIL.toUpperCase()} ` })).toMatchObject({
      status: 303, location: "/?pass=requested#day-pass",
    });
    const rows = await query<{ status: string }>("select status from karaoke.passes where email = $1", [EMAIL]);
    expect(rows).toEqual([{ status: "requested" }]);
  });

  it("cannot be sent by anyone not signed in to the admin page", async () => {
    const [{ id }] = await query<{ id: string }>("select id from karaoke.passes where email = $1", [EMAIL]);
    expect(await screen.postForm(`/api/admin/passes/${id}`, { action: "send" })).toMatchObject({ location: "/admin" });
    expect(await screen.postForm("/api/admin/sign-in", { password: "wrong-password-123456" })).toMatchObject({
      location: "/admin?error=wrong_password",
    });
    expect(emails).toEqual([]);
  });

  it("is sent from the admin page, by email, with a code the database keeps only as a hash", async () => {
    expect(await admin.postForm("/api/admin/sign-in", { password: process.env.ADMIN_PASSWORD! })).toMatchObject({ location: "/admin" });
    const [{ id }] = await query<{ id: string }>("select id from karaoke.passes where email = $1", [EMAIL]);
    expect(await admin.postForm(`/api/admin/passes/${id}`, { action: "send" })).toMatchObject({ location: "/admin?done=sent" });

    expect(emails).toHaveLength(1);
    expect(emails[0].to).toEqual([EMAIL]);
    const match = emails[0].text.match(/Code: ([A-Z0-9]{4})-([A-Z0-9]{4})/);
    expect(match).not.toBeNull();
    code = match![1] + match![2];
    expect(emails[0].text).toContain(`/pass/${code}`);
    const [{ pass_hash }] = await query<{ pass_hash: string }>("select pass_hash from karaoke.passes where id = $1", [id]);
    expect(pass_hash).toBeTruthy();
    expect(pass_hash).not.toContain(code);
  });

  it("is not started by a phone, nor by a wrong code", async () => {
    expect(await phone.postForm("/api/passes/redeem", { code })).toMatchObject({ location: "/pass" });
    expect(await screen.postForm("/api/passes/redeem", { code: "ABCD-EFGH" })).toMatchObject({ location: "/pass?error=not_found" });
    const [{ redeemed_at }] = await query<{ redeemed_at: Date | null }>("select redeemed_at from karaoke.passes where email = $1", [EMAIL]);
    expect(redeemed_at).toBeNull();
  });

  it("starts its day on the screen that uses it", async () => {
    expect(await screen.postForm("/api/passes/redeem", { code: `${code.slice(0, 4)}-${code.slice(4)}` })).toMatchObject({
      location: "/?pass=on#day-pass",
    });
    expect(screen.cookie("kp")).toBe(code);
  });

  it("lets that screen start a session that lasts as long as the pass, not two hours", async () => {
    const session = await screen.startSession();
    const state = await screen.state(session);
    expect(state.onPass).toBe(true);
    expect(state.limitInSeconds).toBeGreaterThan(86_000);
  });

  it("leaves other screens with two hours", async () => {
    const state = await other.state(await other.startSession());
    expect(state.onPass).toBe(false);
    expect(state.limitInSeconds).toBeLessThanOrEqual(7200);
  });
});
