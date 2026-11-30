import { readFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { chromium } from "../../../../frontend/app/node_modules/@playwright/test/index.mjs";
/** The repository, four folders above this one. */
export const REPO = fileURLToPath(new URL("../../../../", import.meta.url));
/** Everything the tools write (captures, seed ids, the built front) stays outside the repository; F4V_OUT moves it. */
export const OUT = process.env.F4V_OUT ?? join(tmpdir(), "f4visual");
export const BASE = process.env.BASE ?? "http://127.0.0.1:4399";
export const SENHA = "e2e-local-throwaway-password";
export const seed = () => JSON.parse(readFileSync(`${OUT}/seed-out/seed.json`, "utf8"));
export const ids = () => JSON.parse(readFileSync(`${OUT}/data-ids.json`, "utf8"));
export { chromium };
export const SIZES = { desktop: { width: 1440, height: 900 }, phone: { width: 390, height: 844 } };
export async function context(browser, res = "desktop", theme = "light") {
  const phone = res === "phone";
  const ctx = await browser.newContext({ baseURL: BASE, viewport: SIZES[res], colorScheme: theme, locale: "pt-BR", timezoneId: "America/Sao_Paulo",
    isMobile: phone, hasTouch: phone, deviceScaleFactor: 1, serviceWorkers: "block", reducedMotion: "reduce" });
  ctx.setDefaultTimeout(8000);
  return ctx;
}
export async function login(page, user, password = SENHA) {
  await page.goto("/salao/entrar");
  await page.getByLabel("Usuário ou e-mail").fill(user);
  if (!user.includes("@")) await page.getByLabel("Código da organização").fill(seed().organizacaoA);
  await page.getByLabel("Senha", { exact: true }).fill(password);
  await page.getByRole("button", { name: "Entrar" }).click();
  await page.waitForURL((u) => !u.pathname.endsWith("/entrar"));
}
/** In-app navigation (keeps the in-memory session; a full load would also work through the refresh cookie). */
export async function go(page, path) {
  await page.goto(path);
  await settle(page);
}
export async function settle(page) {
  await page.waitForLoadState("domcontentloaded");
  // the SSE stream keeps the network busy: wait for skeletons to go and fonts instead of networkidle
  await page.waitForTimeout(350);
  await page.waitForFunction(() => document.querySelector(".f4-skeleton, [aria-busy=true]") === null, null, { timeout: 6000 }).catch(() => {});
  await page.evaluate(() => document.fonts.ready.then(() => true));
  await page.waitForTimeout(350);
}
export const dump = (page) => page.evaluate(() => {
  const vis = (e) => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
  const root = [...document.querySelectorAll("[role=dialog]")].filter(vis).at(-1) ?? document.body;
  return {
    h: [...root.querySelectorAll("h1,h2,h3")].filter(vis).map((e) => e.textContent.trim()).slice(0, 12),
    ctl: [...root.querySelectorAll("button,a,[role=tab],input,select,textarea,summary")].filter(vis).map((e) => `${e.tagName[0]}:${(e.getAttribute("aria-label") || e.labels?.[0]?.textContent || e.textContent || "").trim().replace(/\s+/g, " ").slice(0, 34)}`).slice(0, 90),
  };
});
