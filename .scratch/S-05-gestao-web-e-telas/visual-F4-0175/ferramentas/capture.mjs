// Captures every pair of screens.mjs and writes manifest.json.
//   node capture.mjs                 everything
//   node capture.mjs 20- 45-         only the ids starting with these prefixes (the manifest is merged)
//   SIDE=app|proto node capture.mjs  only one side
import { existsSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { chromium, context, login, settle, OUT, BASE, SENHA } from "./lib.mjs";
import { openProto, PROTO, ready } from "./proto-lib.mjs";
import S from "./screens.mjs";

const only = process.argv.slice(2);
const side = process.env.SIDE;
const RES = { d: ["desktop", "1440x900"], p: ["phone", "390x844"] };
mkdirSync(`${OUT}/app`, { recursive: true });
mkdirSync(`${OUT}/proto`, { recursive: true });
const resultsFile = `${OUT}/results.json`;
const results = existsSync(resultsFile) ? JSON.parse(readFileSync(resultsFile, "utf8")) : {};
const browser = await chromium.launch();
const cache = new Map();
const consoleErrors = [];

async function temporaryCredential(userId) {
  const headers = { "X-F4T-Csrf": "1", Origin: BASE, "Content-Type": "application/json" };
  const l = await (await fetch(`${BASE}/login`, { method: "POST", headers, body: JSON.stringify({ email: "dono@bar-a.test", senha: SENHA }) })).json();
  const r = await fetch(`${BASE}/contas/${userId}/redefinir-acesso`, { method: "POST", headers: { "X-F4T-Csrf": "1", Origin: BASE, Authorization: `Bearer ${l.accessToken}` } });
  return (await r.json()).credencial;
}

async function appPage(def, res, theme) {
  const key = `${def.user}|${res}|${theme}`;
  if (!def.fresh && !def.temporary && cache.has(key)) return { page: cache.get(key), landed: false };
  const ctx = await context(browser, res, theme);
  await ctx.addInitScript(() => addEventListener("DOMContentLoaded", () => { const s = document.createElement("style"); s.textContent = "*,*::before,*::after{transition:none!important;animation:none!important;caret-color:transparent!important}"; document.head.appendChild(s); }));
  const page = await ctx.newPage();
  page.on("pageerror", (e) => consoleErrors.push(`${page.url()}: ${e.message}`));
  if (def.temporary) {
    const { seed } = await import("./lib.mjs");
    await login(page, def.user, await temporaryCredential(seed().contas[def.user]));
  } else if (def.user !== null) {
    await login(page, def.user);
  }
  if (!def.fresh && !def.temporary && def.user !== null) cache.set(key, page);
  return { page, landed: true };
}

async function shootApp(s, r, theme, file) {
  const [res] = RES[r];
  const def = s.app;
  let page;
  try {
    ({ page } = await appPage(def, res, theme));
    let path = def.only?.[r] ?? def.path;
    if (typeof path === "function") path = path();
    if (path) await page.goto(path);
    await settle(page);
    for (const step of (r === "p" && def.stepsP) || def.steps) await step(page);
    if (!def.noSettle) await settle(page);
    if (!def.noSettle) await page.mouse.move(0, 0).catch(() => {});
    await page.screenshot({ path: file });
    const info = await page.evaluate(() => ({ path: location.pathname + location.search, overflowX: document.documentElement.scrollWidth - document.documentElement.clientWidth, height: document.documentElement.scrollHeight, vh: innerHeight }));
    const extra = {};
    if (info.height > info.vh + 40 && (await page.getByRole("dialog").count()) === 0) {
      extra.full = file.replace(/\.png$/, "-full.png");
      await page.screenshot({ path: extra.full, fullPage: true });
    }
    return { ok: true, ...info, ...extra };
  } catch (e) {
    if (page) await page.screenshot({ path: file.replace(/\.png$/, "-FAILED.png") }).catch(() => {});
    return { ok: false, error: e.message.split("\n").slice(0, 4).join(" ") };
  } finally {
    if (page && (def.fresh || def.temporary || def.user === null)) await page.context().close().catch(() => {});
    else if (page) {
      // a failed or finished step may leave a sheet open: the next screen navigates anyway
      await page.context().setOffline(false).catch(() => {});
    }
  }
}

async function shootProto(s, r, theme, file) {
  const [res] = RES[r];
  const [hash, ...steps] = s[r];
  let o;
  try {
    o = await openProto(browser, hash, res, theme);
    for (const step of steps) { await step(o.f, o.page); await o.page.waitForTimeout(600); }
    await ready(o.page, o.f);
    await o.page.mouse.move(0, 0);
    await o.page.screenshot({ path: file });
    const geist = await o.f.evaluate(() => document.fonts.check("500 14px Geist") && [...document.fonts].some((x) => x.family.includes("Geist") && x.status === "loaded"));
    return { ok: true, geist, errors: o.errors };
  } catch (e) {
    if (o) await o.page.screenshot({ path: file.replace(/\.png$/, "-FAILED.png") }).catch(() => {});
    return { ok: false, error: e.message.split("\n").slice(0, 4).join(" ") };
  } finally {
    await o?.ctx.close();
  }
}

for (const s of S) {
  if (only.length && !only.some((p) => s.id.startsWith(p))) continue;
  for (const r of s.res ?? ["d", "p"]) {
    for (const theme of s.dark ? ["light", "dark"] : ["light"]) {
      const [, size] = RES[r];
      const key = `${s.id}|${size}|${theme}`;
      const name = `${s.id}-${size}-${theme}.png`;
      const entry = results[key] ?? {};
      if (side !== "proto") entry.app = s.app && (!s.app.res || s.app.res.includes(r)) ? { file: `${OUT}/app/${name}`, ...(await shootApp(s, r, theme, `${OUT}/app/${name}`)) } : null;
      if (side !== "app") entry.proto = s[r] ? { file: `${OUT}/proto/${name}`, hash: s[r][0], steps: s[r].length - 1, ...(await shootProto(s, r, theme, `${OUT}/proto/${name}`)) } : null;
      results[key] = entry;
      console.log(key, "app", entry.app ? (entry.app.ok ? "ok" : "FAIL " + entry.app.error) : "-", "| proto", entry.proto ? (entry.proto.ok ? "ok" : "FAIL " + entry.proto.error) : "-");
      writeFileSync(resultsFile, JSON.stringify(results, null, 1));
    }
  }
}
await browser.close();
if (consoleErrors.length) console.log("page errors:", consoleErrors);

// ---- manifest
const probe = await chromium.launch();
const pg = await probe.newPage();
await pg.goto(`${PROTO}#m=web&profile=dono`);
const flow = await pg.evaluate(() => window.FLOW_SCREENS.map(({ id, title, app, kind, path }) => ({ id, title, app, kind: kind ?? null, path })));
await probe.close();
const { prototypeOnly, appRoutes } = await import("./coverage.mjs");

const pairs = [];
const problems = [];
for (const s of S) {
  for (const r of s.res ?? ["d", "p"]) {
    for (const theme of s.dark ? ["light", "dark"] : ["light"]) {
      const [, size] = RES[r];
      const e = results[`${s.id}|${size}|${theme}`];
      if (!e) continue;
      const notes = [s.note, r === "p" && s.p ? s.noteP : null];
      if (!e.app) notes.push("No app capture at this resolution.");
      if (!e.proto) notes.push("No prototype counterpart captured at this resolution.");
      for (const k of ["app", "proto"]) if (e[k] && !e[k].ok) { notes.push(`${k} capture failed: ${e[k].error}`); problems.push(`${s.id} ${size} ${theme} ${k}: ${e[k].error}`); }
      pairs.push({ screen: `${s.id} ${s.screen}`, resolution: size, theme, appImage: e.app?.ok ? e.app.file : "", protoImage: e.proto?.ok ? e.proto.file : "", appPath: e.app?.path ?? "", protoHash: e.proto?.hash ?? "", appFullPageImage: e.app?.full ?? "", appHorizontalOverflowPx: e.app?.overflowX ?? 0, note: notes.filter(Boolean).join(" ") });
    }
  }
}
const caveats = [
  "Data differs by design: the app shows the seeded organization 'Bar A', the prototype its own 'Bar do Zé' sample data and its own clock.",
  "Native date/time inputs render as mm/dd/yyyy and AM/PM in both app and prototype: headless Chromium behaviour, not a finding.",
  "The prototype's round assistant orb and '+' button (bottom right, web) belong to the prototype page itself; only the configuration bubble was hidden.",
  "The prototype's login screen (#entry) renders its buttons without styling (browser default grey): a defect of the prototype, do not copy it.",
  "390x844 pairs whose protoHash starts with m=web use the web prototype squeezed to phone width: the phone prototype has no such screen, so it is a weak reference.",
  "-full.png images (field appFullPageImage) are extra full-page shots of app screens taller than the viewport.",
];
writeFileSync(`${OUT}/manifest.json`, JSON.stringify({ generatedAt: new Date().toISOString(), app: BASE, caveats, prototype: ".scratch/S-00-novo-sistema/prototipos/index.html", appRoutes, pairs, prototypeScreensWithoutAppRoute: prototypeOnly(flow), flowScreens: flow, problems }, null, 2));
console.log("manifest:", pairs.length, "pairs,", problems.length, "problems");
