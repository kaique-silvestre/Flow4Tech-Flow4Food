// Read-only extra captures for area comanda-detalhe (POST /rodadas is mocked, nothing is written).
import { chromium, context, login, settle, ids, OUT } from "./lib.mjs";
import { openProto, ready } from "./proto-lib.mjs";
import { mkdirSync } from "node:fs";
const D = `${OUT}/extra-comanda`;
mkdirSync(D, { recursive: true });
const browser = await chromium.launch();
for (const res of ["desktop", "phone"]) {
  const ctx = await context(browser, res, "light");
  const page = await ctx.newPage();
  await login(page, "dono@bar-a.test");
  const path = `/salao/comanda/${ids().comandas.mesa1.id}`;
  try {
    await page.goto(path); await settle(page);
    await page.getByRole("button", { name: "Repetir última rodada" }).click(); await page.waitForTimeout(700);
    await page.screenshot({ path: `${D}/app-repetir-${res}.png` });
    await page.keyboard.press("Escape");
  } catch (e) { console.log("repeat", res, e.message.split("\n")[0]); }
  try {
    await page.route("**/comandas/*/rodadas", async (route) => {
      const b = route.request().postDataJSON();
      await route.fulfill({ status: 201, contentType: "application/json", body: JSON.stringify({ id: b.rodadaId, comandaId: ids().comandas.mesa1.id, enviadaEm: new Date().toISOString(), desfeitaEm: null, comandaVersao: b.versao, itens: [] }) });
    });
    await page.goto(path); await settle(page);
    await page.getByRole("button", { name: "Adicionar Chope Pilsen 500ml" }).first().click();
    await page.getByRole("button", { name: "Enviar", exact: true }).click(); await page.waitForTimeout(500);
    await page.getByRole("button", { name: "Enviar agora" }).click(); await page.waitForTimeout(800);
    await page.screenshot({ path: `${D}/app-desfazer-${res}.png` });
  } catch (e) { console.log("undo", res, e.message.split("\n")[0]); }
  await ctx.close();
}
const shots = [
  ["proto-enviado-desktop", "m=web&profile=dono&open=3", "desktop", async (f, p) => { await f.locator("button:visible", { hasText: "Chope Pilsen 500ml" }).last().click(); await f.locator("[data-send]").click(); }],
  ["proto-desfazer-phone", "m=mobile&profile=garcom&c=12&pend=1&sheet=send", "phone", async (f) => { await f.locator("button:visible", { hasText: "Enviar agora" }).click(); }],
  ["proto-fechar-pendente-desktop", "m=web&profile=dono&open=3", "desktop", async (f) => { await f.locator("button:visible", { hasText: "Chope Pilsen 500ml" }).last().click(); await f.locator("[data-back]").click(); }],
  ["proto-comanda-tablet", "m=web&profile=dono&open=3", { width: 800, height: 1000 }, async () => {}],
];
for (const [name, hash, res, step] of shots) {
  let o;
  try {
    o = await openProto(browser, hash, typeof res === "string" ? res : "desktop", "light");
    if (typeof res !== "string") await o.page.setViewportSize(res);
    await o.page.waitForTimeout(500); await step(o.f, o.page); await o.page.waitForTimeout(700);
    await ready(o.page, o.f); await o.page.screenshot({ path: `${D}/${name}.png` });
  } catch (e) { console.log(name, e.message.split("\n")[0]); } finally { await o?.ctx.close(); }
}
await browser.close();
