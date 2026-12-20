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

  it("sends the data routes under /control/api to the API too, before the catch-all (a screen path is never an API path)", () => {
    const indiceDoCoringa = vercel.rewrites.findIndex((r) => r.destination === "/index.html");
    const dados = vercel.rewrites.findIndex((r) => r.source.startsWith("/control/api/"));
    expect(dados).toBeGreaterThanOrEqual(0);
    expect(dados).toBeLessThan(indiceDoCoringa);
    expect(vercel.rewrites[dados]?.destination).toBe("https://flow4tech-api-staging.up.railway.app/control/api/:path*");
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
