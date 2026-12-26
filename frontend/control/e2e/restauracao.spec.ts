import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, test } from "@playwright/test";
import { simularApi } from "./api-simulada";

/** F4-0319: the support's window to ask an archived month back, axe (strict) in both themes. `SHOTS_DIR` also writes the screenshots. */
test("restore an archived month", async ({ page }) => {
  await simularApi(page);
  await page.route(
    (url) => url.pathname === "/control/eu",
    (route) =>
      route.fulfill({
        json: {
          id: "a1",
          nome: "Marina Alves",
          email: "marina@flow4tech.com.br",
          perfil: "Super admin",
          permissoes: ["plataforma:ver", "organizacao:ver", "exportacao_dados:cliente"],
          ip: "203.0.113.10",
          ambiente: "producao",
        },
      }),
  );
  await page.goto("/control/organizacoes/o1");
  await page.getByRole("button", { name: "Restaurar mês arquivado" }).click();
  await expect(page.getByRole("dialog", { name: "Restaurar mês arquivado" })).toBeVisible();
  await page.addStyleTag({
    content: "*, *::before, *::after { transition: none !important; animation: none !important; }",
  });
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    const pasta = process.env["SHOTS_DIR"];
    if (pasta) {
      await page.screenshot({ path: join(pasta, `control-restaurar-${tema}.png`) });
    }

    const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(resultado.violations.map((v) => v.id)).toEqual([]);
  }
});
