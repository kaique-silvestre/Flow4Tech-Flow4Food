import { chromium, OUT, SIZES } from "./lib.mjs";
export { chromium, OUT };
export const PROTO = new URL("../../../S-00-novo-sistema/prototipos/index.html", import.meta.url).href;
/** Opens one prototype screen in a fresh context (nothing persisted between shots). Returns { ctx, page, f: frame of the active app }. */
export async function openProto(browser, hash, res = "desktop", theme = "light") {
  const mobile = hash.startsWith("m=mobile");
  const phone = res === "phone";
  const ctx = await browser.newContext({ viewport: SIZES[res], locale: "pt-BR", timezoneId: "America/Sao_Paulo", colorScheme: theme, isMobile: phone, hasTouch: phone, deviceScaleFactor: 1, reducedMotion: "reduce" });
  ctx.setDefaultTimeout(6000);
  const page = await ctx.newPage();
  const errors = [];
  page.on("pageerror", (e) => errors.push(e.message));
  // hide only the prototype-only configuration bubble (outer page)
  await page.addInitScript(() => addEventListener("DOMContentLoaded", () => { if (window === top) { const s = document.createElement("style"); s.textContent = "#cfg-root{display:none!important}"; document.head.appendChild(s); } }));
  await page.goto(`${PROTO}#${hash}&theme=${theme}`);
  const f = await (await page.$(`#app-${mobile ? "mobile" : "web"} iframe`)).contentFrame();
  await f.waitForLoadState("load");
  await ready(page, f);
  return { ctx, page, f, errors };
}
export async function ready(page, f) {
  await page.evaluate(() => document.fonts.ready.then(() => true));
  await f.evaluate(() => document.fonts.ready.then(() => true)).catch(() => {});
  await page.waitForTimeout(900);
}
export const dump = (target) => target.evaluate(() => {
  const vis = (e) => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(e).visibility !== "hidden"; };
  const root = [...document.querySelectorAll("[role=dialog],dialog,[aria-modal=true]")].filter(vis).at(-1) ?? document.querySelector("main") ?? document.body;
  return { h: [...root.querySelectorAll("h1,h2,h3")].filter(vis).map((e) => e.textContent.trim()).slice(0, 8), c: [...root.querySelectorAll("button,a,[role=tab],input,select,textarea")].filter(vis).map((e) => (e.getAttribute("aria-label") || e.textContent || e.placeholder || "").trim().replace(/\s+/g, " ").slice(0, 30)).slice(0, 70) };
});
