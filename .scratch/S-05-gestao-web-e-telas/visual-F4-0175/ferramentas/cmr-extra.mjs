import { mkdirSync } from "node:fs";
import { chromium, openProto, OUT } from "./proto-lib.mjs";
const D = `${OUT}/cmr-extra`;
mkdirSync(D, { recursive: true });
const b = await chromium.launch();
async function shot(name, hash, res = "desktop", step) {
  const { ctx, page, f } = await openProto(b, hash, res);
  try { if (step) { await step(f, page); await page.waitForTimeout(500); } await page.screenshot({ path: `${D}/${name}.png` });
    const m = await f.evaluate(() => {
      const q = (s) => { const e = document.querySelector(s); if (!e) return null; const c = getComputedStyle(e), r = e.getBoundingClientRect(); return { s, w: Math.round(r.width), h: Math.round(r.height), x: Math.round(r.x), y: Math.round(r.y), fs: c.fontSize, fw: c.fontWeight, pad: c.padding, br: c.borderRadius, gap: c.gap }; };
      return [".content", ".head h1", ".head p", ".head .btn", ".tabs", ".tab", ".sum", ".stat", ".stat .v", ".fn-two", ".acc-t th", ".acc-t td", ".chip", ".sal-split", ".sal-grid", ".sal-m", ".sal-d", ".mm-grid", ".mm-m", ".chips .chip", ".top h1", ".sheet", "dialog#amod", ".banner", ".card.acc-s", ".cd-ul li", ".sidebar", ".topbar"].map(q).filter(Boolean);
    }).catch(() => []);
    console.log(name, JSON.stringify(m));
  } catch (e) { console.log(name, "ERR", e.message.split("\n")[0]); }
  await ctx.close();
}
const w = "m=web&profile=dono&screen=caixa";
await shot("proto-caixa-turnos", w + "&jtab=turnos");
await shot("proto-caixa-dia", w + "&jtab=dia");
await shot("proto-caixa-turno-detalhe", w + "&jtab=turnos&turno=t5");
await shot("proto-caixa-agora-op", "m=web&profile=caixa&screen=caixa");
await shot("proto-caixa-abrir", w, "desktop", async (f) => { const b2 = f.getByRole("button", { name: "Abrir caixa" }).first(); if (await b2.count()) await b2.click(); });
await shot("proto-caixa-sangria", "m=web&profile=caixa&screen=caixa", "desktop", async (f) => f.getByRole("button", { name: "Sangria" }).first().click());
await shot("proto-caixa-aprovar", w + "&jtab=aprov", "desktop", async (f) => f.getByRole("button", { name: "Aprovar diferença" }).first().click());
await shot("proto-mesas-web", "m=web&profile=dono&screen=mesas&mesa=12");
await shot("proto-mesas-1100", "m=web&profile=dono&screen=mesas&mesa=12", "desktop", async (f, page) => page.setViewportSize({ width: 1100, height: 900 }));
await shot("proto-mesas-m", "m=mobile&profile=garcom&tab=more&sub=mesas", "phone");
await shot("proto-calendario", "m=web&profile=dono&screen=calendario&cal=agenda");
await shot("proto-comandas-reservas", "m=web&profile=dono&screen=comandas", "desktop", async (f) => f.getByRole("button", { name: /Reservas/ }).first().click());
await shot("proto-comandas-reservas-m", "m=mobile&profile=dono", "phone", async (f) => f.getByRole("button", { name: /Reservas/ }).first().click());
await shot("proto-nova-comanda-m", "m=mobile&profile=dono&sheet=keypad", "phone");
await b.close();
