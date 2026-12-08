import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { comanda, semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0142, merged into /salao by F4-0179: what the central de comandas did (every open comanda, server filters, cards and table) on the computer (1440x900). The API is answered inside the
 * browser (no backend). Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web and #m=web&view=table.
 */
test.use({ serviceWorkers: "block" });

const shots = join(import.meta.dirname, "..", "e2e-results", "screenshots");

async function shoot(page: Page, name: string) {
  mkdirSync(shots, { recursive: true });
  await semAnimacao(page);
  await page.screenshot({ path: join(shots, `${name}-1440x900.png`) });
}

async function axe(page: Page) {
  await semAnimacao(page);
  const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
  expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

const minutosAtras = (m: number) => new Date(Date.now() - m * 60_000).toISOString();

for (const tema of ["light", "dark"] as const) {
  test.describe(`comandas on the computer, ${tema}`, () => {
    test.beforeEach(async ({ page }) => {
      test.skip(page.viewportSize()?.width !== 1440, "computer project only");
      await page.emulateMedia({ colorScheme: tema });
      await simularApi(page);
      // The list and the central answer the same comandas, as the server does with no filter.
      await page.route(
        (url) => url.pathname === "/comandas",
        (route) =>
          route.fulfill({
            json: [
              {
                ...comanda(7, "Ana", 2500),
                quantidadeDeItens: 2,
                ultimoItem: { nome: "Chopp 300ml", quantidade: 2, lancadoEm: minutosAtras(2) },
              },
              { ...comanda(8, "Bia", 8900), contaPedidaEm: minutosAtras(3) },
              {
                ...comanda(9, "Balcão 1", 4200),
                garcomId: "conta-2",
                garcomNome: "Rafael",
                abertaEm: minutosAtras(95),
              },
            ],
          }),
      );
    });

    test("the old address lands here; filters by waiter, the table shows the same rows, axe strict", async ({
      page,
    }) => {
      await page.goto("/gestao/comandas");

      await expect(page).toHaveURL(/\/salao$/);
      await expect(page.getByRole("link", { name: "Comandas" })).toHaveAttribute("aria-current", "page");
      await expect(page.getByRole("link", { name: "Central" })).toHaveCount(0);
      await expect(page.getByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();
      await expect(page.getByRole("region", { name: "Resumo" })).toContainText("R$ 156,00");
      const contagem = page.getByRole("status").filter({ hasText: /de 3 comandas/ });
      await expect(contagem).toHaveText("3 de 3 comandas");
      const lista = page.getByRole("list", { name: "Comandas abertas" });
      await expect(lista.getByRole("link")).toHaveCount(3);
      // The list takes the whole width: no empty panel beside it.
      expect(Math.round((await page.locator(".comandas").boundingBox())?.width ?? 0)).toBeGreaterThan(1000);
      await expect(lista.getByRole("link", { name: /Ana/ })).toContainText(/2 itens.*Último: 2× Chopp 300ml/);
      await shoot(page, `central-cartoes-${tema}`);
      await axe(page);

      const filtros = page.getByRole("button", { name: /^Filtros/ });
      await filtros.click();
      const janela = page.getByRole("dialog", { name: "Filtros" });
      await janela.getByRole("combobox", { name: "Garçom" }).selectOption({ label: "Rafael" });
      await expect(contagem).toHaveText("1 de 3 comandas");
      await expect(lista.getByRole("link")).toHaveCount(1);
      await shoot(page, `central-filtros-${tema}`);
      await axe(page);
      await janela.getByRole("combobox", { name: "Garçom" }).selectOption({ label: "Todos" });
      await expect(lista.getByRole("link")).toHaveCount(3);
      await page.keyboard.press("Escape");
      await expect(janela).toHaveCount(0);
      await expect(filtros).toBeFocused();

      await page.getByRole("button", { name: "Tabela" }).click();
      const tabela = page.getByRole("table", { name: "Comandas abertas" });
      await expect(tabela.getByRole("row")).toHaveCount(4);
      await expect(page).toHaveURL(/vista=tabela/);
      await expect(page.getByRole("link", { name: "Comandas" })).toHaveAttribute("aria-current", "page");
      await expect(tabela.getByRole("columnheader", { name: /^Itens/ })).toBeVisible();
      await shoot(page, `central-tabela-${tema}`);
      await axe(page);

      // Keyboard focus rings: a toggle button, then a row of the table.
      await page.keyboard.press("Tab");
      await page.getByRole("button", { name: "Cartões" }).focus();
      await expect(page.getByRole("button", { name: "Cartões" })).toBeFocused();
      await shoot(page, `central-foco-alternador-${tema}`);
      await tabela.getByRole("row").nth(1).focus();
      await shoot(page, `central-foco-linha-${tema}`);
    });

    test("shows the empty state of a filter and clears it", async ({ page }) => {
      await page.goto("/salao");
      await page.getByRole("button", { name: /^Filtros/ }).click();
      await page.getByRole("textbox", { name: "Número" }).fill("99");
      await page.keyboard.press("Enter");

      await expect(page.getByRole("heading", { name: "Nenhuma comanda aberta com estes filtros." })).toBeVisible();
      await page.keyboard.press("Escape");
      await shoot(page, `central-vazio-${tema}`);
      await axe(page);
      await page.getByRole("button", { name: "Limpar filtros" }).click();
      await expect(page.getByRole("list", { name: "Comandas abertas" }).getByRole("link")).toHaveCount(3);
    });
  });
}
