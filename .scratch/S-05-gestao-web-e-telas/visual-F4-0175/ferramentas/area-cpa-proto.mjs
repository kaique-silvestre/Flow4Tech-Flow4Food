import { mkdirSync } from "node:fs";
import { chromium, openProto, OUT as BASE_OUT } from "./proto-lib.mjs";
const OUT = `${BASE_OUT}/area-cpa`;
mkdirSync(OUT, { recursive: true });
const W = "m=web&profile=dono";
const shots = [
  ["proto-cardapio-categorias", `${W}&screen=cardapio&ctab=cat`, "desktop", null],
  ["proto-cardapio-novo", `${W}&screen=cardapio&ctab=prod`, "desktop", async f => f.getByRole("button", { name: "Novo produto" }).click()],
  ["proto-cardapio-1440-rodape", `${W}&screen=cardapio&ctab=prod`, "desktop", async f => f.locator("#content").evaluate(e => e.scrollTop = 99999)],
  ["proto-cardapio-1440-dark", `${W}&screen=cardapio&ctab=prod`, "desktop", null, "dark"],
  ["proto-usuarios-permissoes", `${W}&screen=usuarios&user=u3&tab=sim`, "desktop", null],
  ["proto-usuarios-convidar", `${W}&screen=usuarios`, "desktop", async f => f.getByRole("button", { name: "Convidar pessoa" }).click()],
  ["proto-perfis-matriz-dark", `${W}&screen=perfis&view=matriz`, "desktop", null, "dark"],
  ["proto-agenda-rodape", `${W}&screen=configuracoes&unit=centro&ctab=agenda`, "desktop", async f => f.locator("#content").evaluate(e => e.scrollTop = 99999)],
  ["proto-agenda-excecao", `${W}&screen=configuracoes&unit=centro&ctab=agenda`, "desktop", async f => { await f.locator('[data-cfa="xnew"]').click(); }],
  ["proto-mobile-mais", "m=mobile&profile=dono&tab=more", "phone", null],
  ["proto-entry-chooser", "m=web&entry=1", "desktop", null],
];
const browser = await chromium.launch();
for (const [name, hash, res, step, theme] of shots) {
  try {
    const { ctx, page, f } = await openProto(browser, hash, res, theme || "light");
    if (step) { await step(f); await page.waitForTimeout(600); }
    await page.screenshot({ path: `${OUT}/${name}.png` });
    console.log("ok", name);
    await ctx.close();
  } catch (e) { console.log("fail", name, e.message.split("\n")[0]); }
}
// measurements
const measure = async (hash, sels, res = "desktop") => {
  const { ctx, f } = await openProto(browser, hash, res);
  const r = await f.evaluate((sels) => sels.map((s) => { const e = document.querySelector(s); if (!e) return [s, null]; const b = e.getBoundingClientRect(), c = getComputedStyle(e); return [s, { x: Math.round(b.x), y: Math.round(b.y), w: Math.round(b.width), h: Math.round(b.height), fs: c.fontSize, fw: c.fontWeight, lh: c.lineHeight, pad: c.padding, br: c.borderRadius, bg: c.backgroundColor, gap: c.gap, ls: c.letterSpacing }]; }), sels);
  console.log("MEASURE", hash); for (const x of r) console.log(JSON.stringify(x)); await ctx.close();
};
await measure(`${W}&screen=cardapio&ctab=prod`, ["#content", ".topbar", ".crumbs", ".head h1", ".head p", ".head .btn", ".tabs", ".tab", ".sum", ".stat", ".stat .v", ".acc-q", ".chip", "#cd-cat", "#cd-list", "#cd-list th", "#cd-list tbody tr", "#cd-list tbody td", ".cd-th", ".acc-pgb", ".side", ".nav a", ".badge", ".btn--sm"]);
await measure(`${W}&screen=cardapio&ctab=prod&produto=12`, ["#cdpd", "#cdpd .acc-d__h", "#cdpd h2", "#cdpd .tab", "#cdpd .acc-d__b", "#cdpd .acc-s", "#cdpd .field", "#cdpd .field-label"]);
await measure(`${W}&screen=usuarios`, [".acc-q", ".chip", "#acc-list th", "#acc-list tbody tr", ".avatar", ".acc-tag", ".acc-go", ".stat"]);
await measure(`${W}&screen=perfis&perfil=garcom`, [".seg", ".seg button", ".acc-pl", ".acc-pn", ".acc-pc", ".acc-pc.on", ".acc-pd", ".acc-pdh h2", ".acc-g", ".acc-g summary", ".acc-q", ".chip", ".banner"]);
await measure(`${W}&screen=perfis&view=matriz`, [".acc-mx", ".acc-m th", ".acc-m th.c", ".acc-m td", ".acc-mg td", ".acc-m code", ".acc-q"]);
await measure(`${W}&screen=configuracoes&unit=centro&ctab=agenda`, [".cfx", ".cfx-nav", ".cfx-i", ".cfx-main", ".cf-card", ".cf-row", ".cf-gh", ".cfa-r", ".cfa-t .field", ".cfa-x", ".switch__track", ".head h1", ".cfx-main h1"]);
await browser.close();
