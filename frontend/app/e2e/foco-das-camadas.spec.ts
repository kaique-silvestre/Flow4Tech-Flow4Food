import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0166: closing a sheet, panel or window gives the focus back to the control that opened it (DESIGN.md, "focus"). A real browser, phone and computer, light and dark;
 * the API is answered inside the browser (no backend). It sets its own viewports, so it runs in one project only.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

const shots = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-05-gestao-web-e-telas", "shots", "F4-0166");
const tamanhos = [
  { width: 1440, height: 900 },
  { width: 390, height: 844 },
] as const;

async function axe(page: Page) {
  const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
  expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`foco das camadas ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho });

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
        await page.route(
          (url) => url.pathname === "/sessao/permissoes",
          (route) => route.fulfill({ json: { permissoes: ["comanda:ver", "comanda:abrir", "comanda:renomear"] } }),
        );
      });

      test("Escape returns to the opener, also after one sheet replaced another", async ({ page }) => {
        const erros: string[] = [];
        page.on("pageerror", (e) => erros.push(e.message));
        await page.goto("/salao");

        const nova = page.getByRole("button", { name: "Nova comanda" });
        await nova.focus();
        await page.keyboard.press("Enter");
        await expect(page.getByRole("dialog")).toBeVisible();
        await page.keyboard.press("Escape");
        await expect(page.getByRole("dialog")).toHaveCount(0);
        await expect(nova).toBeFocused();

        // On the computer the comanda is itself a window: it is the one dialog left when its sheets close.
        const janelas = tamanho.width >= 1000 ? 1 : 0;
        await page.goto("/salao/comanda/c7");
        const mais = page.getByRole("button", { name: "Mais", exact: true });
        await mais.focus();
        await page.keyboard.press("Enter");
        await page.getByRole("list", { name: "Ações da comanda" }).getByRole("button", { name: "Renomear" }).focus();
        await page.keyboard.press("Enter");
        // The name becomes a field in the title (F4-0190): Escape leaves the field and nothing else.
        const renomear = page.getByRole("form", { name: "Renomear comanda" });
        await expect(renomear.getByLabel("Nome da comanda")).toBeFocused();
        await semAnimacao(page);
        await axe(page);
        await page.keyboard.press("Escape");
        await expect(renomear).toHaveCount(0);
        await expect(page.getByRole("dialog")).toHaveCount(janelas);
        await expect(mais).toBeFocused();

        mkdirSync(shots, { recursive: true });
        await page.screenshot({ path: join(shots, `foco-de-volta-${tema}-${tamanho.width}x${tamanho.height}.png`) });
        await axe(page);
        expect(erros).toEqual([]);
      });
    });
  }
}
