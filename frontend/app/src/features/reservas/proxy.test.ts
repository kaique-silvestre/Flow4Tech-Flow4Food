import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";

const fonte = readFileSync(resolve(__dirname, "../../../vite.config.ts"), "utf8");
const caminhos = new RegExp(/const apiPaths =\s*"([^"]+)"/.exec(fonte)?.[1] ?? "(?!)");

/** vercel.json has its own guard; without this one the screen would get the app's own page from the dev and preview servers instead of the API. */
describe("dev and preview proxy", () => {
  it.each(["/reservas", "/reservas/r1/chegou"])("sends %s to the API", (caminho) => {
    expect(caminhos.test(caminho)).toBe(true);
  });

  it("keeps the screen's own address in the app", () => {
    expect(caminhos.test("/gestao/reservas")).toBe(false);
  });
});
