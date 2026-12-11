/**
 * A browser for the integration tests: it keeps its own cookies, like a real one, so a
 * test can be a main screen and several phones at once.
 */
import type { SessionState } from "@/lib/domain/types";

const APP_URL = process.env.APP_URL;
if (!APP_URL) throw new Error("APP_URL is not set: run these through npm run test:integration");

const DESKTOP = "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36";
const PHONE = "Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1";
export const VIDEO_ID = "dQw4w9WgXcQ";

type Answer = { status: number; body: { ok?: boolean; result?: string; error?: string; code?: string; waitSeconds?: number } };

let lastAddress = 0;
/** A documentation address of its own for each browser, unless it shares one, like a private window. */
const nextAddress = () => `198.51.100.${++lastAddress}`;

export class Browser {
  private cookies = new Map<string, string>();

  private constructor(
    private readonly userAgent: string,
    /** The address the app sees, as Vercel's proxy would report it. */
    readonly ip: string,
  ) {}

  static screen(ip = nextAddress()) {
    return new Browser(DESKTOP, ip);
  }

  static phone(ip = nextAddress()) {
    return new Browser(PHONE, ip);
  }

  /** A cookie as this browser holds it, to read or to tamper with. */
  cookie(name: string) {
    return this.cookies.get(name);
  }

  setCookie(name: string, value: string) {
    this.cookies.set(name, value);
  }

  async request(method: string, path: string, body?: unknown): Promise<Response> {
    const res = await fetch(APP_URL + path, {
      method,
      redirect: "manual",
      headers: {
        "user-agent": this.userAgent,
        "x-forwarded-for": this.ip,
        accept: "application/json",
        ...(body === undefined ? {} : { "content-type": "application/json" }),
        ...(this.cookies.size ? { cookie: [...this.cookies].map(([k, v]) => `${k}=${v}`).join("; ") } : {}),
      },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    this.keepCookies(res);
    return res;
  }

  /** Posts a plain form, as the start page, the pass page and the admin page do; answers where it sends the browser. */
  async postForm(path: string, fields: Record<string, string>): Promise<{ status: number; location: string | null }> {
    const res = await fetch(APP_URL + path, {
      method: "POST",
      redirect: "manual",
      headers: {
        "user-agent": this.userAgent,
        "x-forwarded-for": this.ip,
        "content-type": "application/x-www-form-urlencoded",
        ...(this.cookies.size ? { cookie: [...this.cookies].map(([k, v]) => `${k}=${v}`).join("; ") } : {}),
      },
      body: new URLSearchParams(fields),
    });
    this.keepCookies(res);
    return { status: res.status, location: res.headers.get("location") };
  }

  private keepCookies(res: Response) {
    for (const line of res.headers.getSetCookie()) {
      const [pair, ...attributes] = line.split(";");
      const [name, value] = [pair.slice(0, pair.indexOf("=")), pair.slice(pair.indexOf("=") + 1)];
      const expired = attributes.some((a) => /^\s*max-age=0\s*$/i.test(a)) || value === "";
      if (expired) this.cookies.delete(name);
      else this.cookies.set(name, value);
    }
  }

  private async answer(method: string, path: string, body?: unknown): Promise<Answer> {
    const res = await this.request(method, path, body);
    return { status: res.status, body: await res.json().catch(() => ({})) };
  }

  /** Asks to start a session as its main screen. */
  tryStartSession() {
    return this.answer("POST", "/api/sessions");
  }

  /** Starts a session as its main screen; returns its code. */
  async startSession(): Promise<string> {
    const { status, body } = await this.tryStartSession();
    if (status !== 200 || !body.code) throw new Error(`could not start a session: ${status} ${JSON.stringify(body)}`);
    return body.code;
  }

  async state(code: string): Promise<SessionState> {
    const res = await this.request("GET", `/api/sessions/${code}`);
    if (res.status !== 200) throw new Error(`state ${code}: ${res.status}`);
    return res.json();
  }

  add(code: string, title: string, name: string) {
    return this.answer("POST", `/api/sessions/${code}/queue`, { videoId: VIDEO_ID, title, name, channel: "Test", durationSeconds: 200 });
  }

  remove(code: string, itemId: string) {
    return this.answer("DELETE", `/api/sessions/${code}/queue/${itemId}`);
  }

  move(code: string, itemId: string, afterId: string | null) {
    return this.answer("PATCH", `/api/sessions/${code}/queue/${itemId}`, { afterId });
  }

  playback(code: string, action: "play" | "pause" | "next", expectedItemId?: string) {
    return this.answer("POST", `/api/sessions/${code}/playback`, { action, expectedItemId });
  }

  takeRemote(code: string) {
    return this.answer("POST", `/api/sessions/${code}/remote`);
  }

  freeRemote(code: string) {
    return this.answer("DELETE", `/api/sessions/${code}/remote`);
  }

  /** The remote, while the main screen is away: a one-time link secret to move it. */
  async startHandoff(code: string) {
    const res = await this.request("POST", `/api/sessions/${code}/handoff`);
    return { status: res.status, body: (await res.json()) as { token?: string; error?: string } };
  }

  takeOver(code: string, token: string) {
    return this.answer("POST", `/api/sessions/${code}/host`, { token });
  }

  settings(code: string, settings: Record<string, unknown>) {
    return this.answer("PATCH", `/api/sessions/${code}`, settings);
  }

  end(code: string) {
    return this.answer("DELETE", `/api/sessions/${code}`);
  }
}

/** Titles of the waiting songs, in order. */
export const titles = (state: SessionState) => state.queue.map((item) => item.title).join(",");
/** The id of the song with this title, waiting or current. */
export const idOf = (state: SessionState, title: string) =>
  [state.current, ...state.queue].find((item) => item?.title === title)?.id ?? "";

/** Runs one query against the test database. */
export async function query<T>(sql: string, values: unknown[] = []): Promise<T[]> {
  const { default: pg } = await import("pg");
  const client = new pg.Client({ connectionString: process.env.DATABASE_URL });
  await client.connect();
  try {
    return (await client.query(sql, values)).rows as T[];
  } finally {
    await client.end();
  }
}

/** Moves one of a session's clocks in the test database to `secondsAgo`. */
async function setClock(code: string, column: "host_seen_at" | "created_at", secondsAgo: number) {
  const { default: pg } = await import("pg");
  const client = new pg.Client({ connectionString: process.env.DATABASE_URL });
  await client.connect();
  try {
    await client.query(`update karaoke.sessions set ${column} = now() - make_interval(secs => $2) where code = $1`, [code, secondsAgo]);
  } finally {
    await client.end();
  }
}

/** Makes a session's main screen last seen `secondsAgo`. */
export const mainScreenSeen = (code: string, secondsAgo: number) => setClock(code, "host_seen_at", secondsAgo);

/** Makes a session look as if it started `secondsAgo`. */
export const sessionStarted = (code: string, secondsAgo: number) => setClock(code, "created_at", secondsAgo);
