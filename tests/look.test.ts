import { readdirSync, readFileSync } from "node:fs";
import path from "node:path";
import { describe, expect, it } from "vitest";

/**
 * Habits that, piled together, make a screen look machine-made (docs/CONVENTIONS.md, "Look").
 * Each one is easy to add without noticing, so this reads the screens' source and names the lines.
 */
const ROOT = path.resolve(import.meta.dirname, "..");

function sourceFiles(dir: string, extensions: string[]): string[] {
  return readdirSync(path.join(ROOT, dir), { recursive: true, encoding: "utf8" })
    .filter((file) => extensions.some((ext) => file.endsWith(ext)))
    .map((file) => path.join(dir, file));
}

const SCREENS = [...sourceFiles("components", [".tsx", ".ts"]), ...sourceFiles("app", [".tsx"])];
const STYLES = sourceFiles("app", [".css"]);

/** Every line of `files` that matches `pattern` and is not excused by `unless`, as "file:line: text". */
function offending(files: string[], pattern: RegExp, unless?: RegExp): string[] {
  return files.flatMap((file) =>
    readFileSync(path.join(ROOT, file), "utf8")
      .split("\n")
      .flatMap((line, i) => (pattern.test(line) && !unless?.test(line) ? [`${file}:${i + 1}: ${line.trim()}`] : [])),
  );
}

describe("the screens' look", () => {
  it("has no small all-caps labels over headings", () => {
    // Session codes are typed in capitals, so a code field may be uppercase.
    expect(offending(SCREENS, /\buppercase\b/, /font-mono/)).toEqual([]);
  });

  it("does not join words with middle dots", () => {
    // A browser tab title is not part of the page.
    expect(offending(SCREENS, /·/, /title:/)).toEqual([]);
  });

  it("has no pulsing dots", () => {
    expect(offending(SCREENS, /animate-(pulse|ping)\b/)).toEqual([]);
  });

  it("has no blurred glows", () => {
    expect(offending(SCREENS, /\bblur-|drop-shadow-\[0_0/)).toEqual([]);
    expect(offending(STYLES, /blur\(/)).toEqual([]);
  });
});
