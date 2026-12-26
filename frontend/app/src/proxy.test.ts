import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";

const raiz = resolve(__dirname, "../../..");
const fonte = readFileSync(resolve(raiz, "frontend/app/vite.config.ts"), "utf8");
const caminhos = new RegExp(/const apiPaths =\s*"([^"]+)"/.exec(fonte)?.[1] ?? "(?!)");
const openapi = JSON.parse(readFileSync(resolve(raiz, "backend/src/Api/openapi.json"), "utf8")) as {
  paths: Record<string, unknown>;
};
const prefixos = [...new Set(Object.keys(openapi.paths).map((p) => p.split("/")[1] ?? ""))].filter(
  (p) => p && p !== "control",
); // /control/* is served by the control project, not the app's

/**
 * vercel.json and the Caddyfile have their own guard (vercel.test.ts); this one covers the dev and preview proxy and the service worker's denylist, which share
 * `apiPaths`. Without it the screen gets the app's own page instead of the API's answer. Vite and Workbox match the path WITH its query string (F4-0338).
 */
describe("dev and preview proxy", () => {
  it.each(prefixos)("sends /%s to the API (the path, its sub-paths and a query string)", (prefixo) => {
    for (const caminho of [
      `/${prefixo}`,
      `/${prefixo}/x`,
      `/${prefixo}?de=2026-12-01`,
      `/${prefixo}/x?de=2026-12-01`,
    ]) {
      expect(caminhos.test(caminho), caminho).toBe(true);
    }
  });

  it.each([
    "/",
    "/gestao/calendario",
    "/gestao/reservas?de=2026-12-01",
    "/salao/caixa",
    "/contasx",
    "/calendario-novo",
  ])("keeps %s in the app", (caminho) => {
    expect(caminhos.test(caminho)).toBe(false);
  });
});
