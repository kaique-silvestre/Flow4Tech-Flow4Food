import { readFileSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";

const vercel = JSON.parse(readFileSync(resolve(__dirname, "../vercel.json"), "utf8")) as {
  rewrites: { source: string; destination: string }[];
  headers: { headers: { key: string; value: string }[] }[];
};

describe("vercel.json of the control front", () => {
  it("sends the five API routes of the realm control to the API before the catch-all", () => {
    const indiceDoCoringa = vercel.rewrites.findIndex((r) => r.destination === "/index.html");
    const daApi = vercel.rewrites.findIndex((r) => r.destination.startsWith("https://"));
    expect(daApi).toBeGreaterThanOrEqual(0);
    expect(daApi).toBeLessThan(indiceDoCoringa);
    for (const rota of ["login", "renovar", "sair", "trocar-senha", "eu"]) {
      expect(vercel.rewrites[daApi]?.source).toContain(rota);
    }
  });

  it("sends the audit data routes to the API, never the screen (`/control/auditoria` is the SPA's)", () => {
    const indiceDoCoringa = vercel.rewrites.findIndex((r) => r.destination === "/index.html");
    const daAuditoria = vercel.rewrites.findIndex((r) => r.source.startsWith("/control/auditoria/"));
    expect(daAuditoria).toBeGreaterThanOrEqual(0);
    expect(daAuditoria).toBeLessThan(indiceDoCoringa);
    expect(vercel.rewrites[daAuditoria]?.source).toContain("registros");
    expect(vercel.rewrites[daAuditoria]?.source).toContain("verificar");
    expect(vercel.rewrites.some((r) => r.source === "/control/auditoria")).toBe(false);
  });

  it("sends the global parameters and their two sub-routes to the API, not to the SPA screen /configuracoes", () => {
    const daApi = vercel.rewrites.filter((r) => r.destination.startsWith("https://"));
    expect(daApi.map((r) => r.source).join(" ")).toContain("parametros");
    expect(daApi.some((r) => r.source === "/control/parametros/:sub(historico|restaurar)")).toBe(true);
  });

  it("keeps the security headers of the app", () => {
    const chaves = vercel.headers.flatMap((h) => h.headers.map((x) => x.key));
    expect(chaves).toEqual(
      expect.arrayContaining([
        "X-Content-Type-Options",
        "X-Frame-Options",
        "Referrer-Policy",
        "Permissions-Policy",
        "Content-Security-Policy",
      ]),
    );
  });
});
