import { join } from "node:path";
import { expect, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0319: archived months and the request to restore one, computer and phone, both themes, with axe (strict) and no sideways scroll.
 * The API is answered inside the browser. `SHOTS_DIR` also writes the screenshots.
 */
test.use({ serviceWorkers: "block" });

const pasta = process.env["SHOTS_DIR"];
const semDatas = { pedidaEm: null, restauradaEm: null, expiraEm: null };
const itens = [
  { ...semDatas, mes: "2024-04", situacao: "pedida", pedidaEm: "2026-12-20T12:00:00Z" },
  { ...semDatas, mes: "2024-03", situacao: "restaurada", expiraEm: "2027-01-25T12:00:00Z" },
  { ...semDatas, mes: "2024-02", situacao: "falhou" },
  { ...semDatas, mes: "2024-01", situacao: "arquivado" },
];

for (const viewport of [
  { width: 1440, height: 900 },
  { width: 390, height: 844 },
]) {
  test(`archived months ${viewport.width}`, async ({ page }) => {
    test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
    await page.setViewportSize(viewport);
    await simularApi(page);
    await permitir(page, ["dados:restaurar-arquivo"]);
    await page.route(
      (url) => url.pathname === "/dados/arquivos",
      (route) => route.fulfill({ json: { itens } }),
    );
    await page.goto("/gestao/relatorios");
    await expect(page.getByRole("list", { name: "Meses arquivados" })).toBeVisible();
    await semAnimacao(page);
    for (const tema of ["light", "dark"] as const) {
      await page.emulateMedia({ colorScheme: tema });
      if (pasta) {
        await page.screenshot({ path: join(pasta, `arquivo-${tema}-${viewport.width}.png`), fullPage: true });
      }

      await semRolagemLateral(page);
      await axe(page);
    }
  });
}
