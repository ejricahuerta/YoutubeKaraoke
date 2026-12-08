/** The day pass routes (ADR 0030), with the database, cookies and email replaced by fakes. */
import { beforeEach, describe, expect, it, vi } from "vitest";

const store = { requestPass: vi.fn(), redeemPass: vi.fn(), sendPass: vi.fn(), declinePass: vi.fn() };
vi.mock("@/lib/server/session-store", () => store);
const auth = {
  hashPassCode: (code: string) => `pass(${code})`,
  generatePassCode: () => "NEWCODE2",
  setPassCookie: vi.fn(),
  isAdmin: vi.fn(async () => true),
  isAdminPassword: vi.fn((given: unknown) => given === "right-password-1234"),
  setAdminCookie: vi.fn(),
  clearAdminCookie: vi.fn(),
};
vi.mock("@/lib/server/auth", () => auth);
const sendPassEmail = vi.fn(async () => true);
vi.mock("@/lib/server/email", () => ({ sendPassEmail }));

const requestRoute = await import("@/app/api/passes/route");
const redeemRoute = await import("@/app/api/passes/redeem/route");
const signInRoute = await import("@/app/api/admin/sign-in/route");
const signOutRoute = await import("@/app/api/admin/sign-out/route");
const adminPassRoute = await import("@/app/api/admin/passes/[id]/route");

const DESKTOP = "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) Chrome/120.0 Safari/537.36";
const PHONE = "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) Mobile/15E148 Safari/604.1";
const PASS_ID = "3f2c1b7e-8a4d-4e6f-9b0a-1c2d3e4f5a6b";
let ipCount = 0;
/** A form post from a fresh address each time, so one test's rate limit does not leak into the next. */
function form(fields: Record<string, string>, { ip = `203.0.113.${++ipCount}`, agent = DESKTOP, url = "https://youoke.app/api" } = {}) {
  return new Request(url, {
    method: "POST",
    body: new URLSearchParams(fields),
    headers: { "content-type": "application/x-www-form-urlencoded", "x-forwarded-for": ip, "user-agent": agent },
  });
}
const location = (res: Response) => res.headers.get("location");
const ctx = (id: string) => ({ params: Promise.resolve({ id }) });

beforeEach(() => {
  vi.clearAllMocks();
  auth.isAdmin.mockResolvedValue(true);
  sendPassEmail.mockResolvedValue(true);
  vi.spyOn(console, "error").mockImplementation(() => {});
});

describe("POST /api/passes", () => {
  it("takes a request with a tidied email and says it is coming", async () => {
    store.requestPass.mockResolvedValue("ok");
    const res = await requestRoute.POST(form({ email: " Ana@Example.com " }));
    expect(res.status).toBe(303);
    expect(location(res)).toBe("/?pass=requested#day-pass");
    expect(store.requestPass).toHaveBeenCalledWith("ana@example.com");
  });

  it("refuses something that is not an email address without asking the database", async () => {
    expect(location(await requestRoute.POST(form({ email: "nope" })))).toBe("/?pass=invalid_email#day-pass");
    expect(store.requestPass).not.toHaveBeenCalled();
  });

  it("says when too many requests are waiting, or the database is down", async () => {
    store.requestPass.mockResolvedValue("queue_full");
    expect(location(await requestRoute.POST(form({ email: "a@b.co" })))).toBe("/?pass=busy#day-pass");
    store.requestPass.mockRejectedValue(new Error("down"));
    expect(location(await requestRoute.POST(form({ email: "a@b.co" })))).toBe("/?pass=unavailable#day-pass");
  });

  it("limits requests per address", async () => {
    store.requestPass.mockResolvedValue("ok");
    let last = new Response();
    for (let i = 0; i < 6; i++) last = await requestRoute.POST(form({ email: "a@b.co" }, { ip: "198.51.100.99" }));
    expect(location(last)).toBe("/?pass=slow_down#day-pass");
  });
});

describe("POST /api/passes/redeem", () => {
  it("uses the pass and keeps it on this screen for as long as it has left", async () => {
    store.redeemPass.mockResolvedValue({ result: "ok", expiresInSeconds: 86400 });
    const res = await redeemRoute.POST(form({ code: "abcd-efgh" }));
    expect(location(res)).toBe("/?pass=on#day-pass");
    expect(store.redeemPass).toHaveBeenCalledWith("pass(ABCDEFGH)");
    expect(auth.setPassCookie).toHaveBeenCalledWith("ABCDEFGH", 86400);
  });

  it("says why a code does not work, and sets nothing", async () => {
    store.redeemPass.mockResolvedValue({ result: "expired" });
    expect(location(await redeemRoute.POST(form({ code: "ABCDEFGH" })))).toBe("/pass?error=expired");
    expect(location(await redeemRoute.POST(form({ code: "short" })))).toBe("/pass?error=not_found");
    store.redeemPass.mockRejectedValue(new Error("down"));
    expect(location(await redeemRoute.POST(form({ code: "ABCDEFGH" })))).toBe("/pass?error=unavailable");
    expect(auth.setPassCookie).not.toHaveBeenCalled();
  });

  it("does not start a pass's day on a phone, which never starts sessions", async () => {
    expect(location(await redeemRoute.POST(form({ code: "ABCDEFGH" }, { agent: PHONE })))).toBe("/pass");
    expect(store.redeemPass).not.toHaveBeenCalled();
  });
});

describe("the admin page's sign-in", () => {
  it("signs in with the right password only", async () => {
    expect(location(await signInRoute.POST(form({ password: "wrong" })))).toBe("/admin?error=wrong_password");
    expect(auth.setAdminCookie).not.toHaveBeenCalled();
    expect(location(await signInRoute.POST(form({ password: "right-password-1234" })))).toBe("/admin");
    expect(auth.setAdminCookie).toHaveBeenCalled();
  });

  it("limits tries per address", async () => {
    let last = new Response();
    for (let i = 0; i < 6; i++) last = await signInRoute.POST(form({ password: "guess" }, { ip: "198.51.100.98" }));
    expect(location(last)).toBe("/admin?error=slow_down");
  });

  it("signs out", async () => {
    expect(location(await signOutRoute.POST())).toBe("/admin");
    expect(auth.clearAdminCookie).toHaveBeenCalled();
  });
});

describe("POST /api/admin/passes/[id]", () => {
  it("sends a fresh code: the database gets its hash, the email gets the code and its link", async () => {
    store.sendPass.mockResolvedValue({ result: "ok", email: "ana@example.com" });
    const res = await adminPassRoute.POST(form({ action: "send" }), ctx(PASS_ID));
    expect(location(res)).toBe("/admin?done=sent");
    expect(store.sendPass).toHaveBeenCalledWith(PASS_ID, "pass(NEWCODE2)");
    expect(sendPassEmail).toHaveBeenCalledWith({
      to: "ana@example.com", code: "NEWCODE2", link: "https://youoke.app/pass/NEWCODE2", passId: PASS_ID,
    });
  });

  it("says when the email did not go out", async () => {
    store.sendPass.mockResolvedValue({ result: "ok", email: "ana@example.com" });
    sendPassEmail.mockResolvedValue(false);
    expect(location(await adminPassRoute.POST(form({ action: "send" }), ctx(PASS_ID)))).toBe("/admin?done=email_failed");
  });

  it("emails nothing when the database refuses", async () => {
    store.sendPass.mockResolvedValue({ result: "stale" });
    expect(location(await adminPassRoute.POST(form({ action: "send" }), ctx(PASS_ID)))).toBe("/admin?done=stale");
    expect(sendPassEmail).not.toHaveBeenCalled();
  });

  it("declines a request", async () => {
    store.declinePass.mockResolvedValue("ok");
    expect(location(await adminPassRoute.POST(form({ action: "decline" }), ctx(PASS_ID)))).toBe("/admin?done=declined");
    expect(store.declinePass).toHaveBeenCalledWith(PASS_ID);
  });

  it("does nothing for anyone not signed in, or for an id that cannot be one", async () => {
    auth.isAdmin.mockResolvedValue(false);
    expect(location(await adminPassRoute.POST(form({ action: "send" }), ctx(PASS_ID)))).toBe("/admin");
    auth.isAdmin.mockResolvedValue(true);
    expect(location(await adminPassRoute.POST(form({ action: "send" }), ctx("nope")))).toBe("/admin?done=not_found");
    expect(store.sendPass).not.toHaveBeenCalled();
    expect(store.declinePass).not.toHaveBeenCalled();
  });
});
