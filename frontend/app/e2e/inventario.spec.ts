import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { alvosMenoresQue44, axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0206: blind count at /gestao/inventario, computer and phones, the API answered inside the browser. It sets its own viewports, so it runs in one project only.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=estoque (tab Inventário).
 */
test.use({ serviceWorkers: "block", isMobile: false, deviceScaleFactor: 1 });

const resumo = (situacao: string): components["schemas"]["InventarioResumoDto"] => ({
  id: situacao,
  situacao,
  abertaEm: "2026-12-08T15:00:00Z",
  abertaPor: "Bruno Costa",
  decididaPor: null,
  motivo: null,
  itens: 1,
  divergencias: situacao === "aberta" ? null : 1,
  valorCentavos: situacao === "aberta" ? null : 300,
});
const item: components["schemas"]["InventarioItemDto"] = {
  insumoId: "i1",
  nome: "Farinha de trigo especial para massa de longa fermentação",
  categoria: "Mercearia",
  unidadeBase: "g",
  embalagens: [{ nome: "Saco", quantidade: 25000 }],
  contado: 7000,
  saldo: null,
  diferenca: null,
  reservado: null,
  valorCentavos: null,
  movimentadoDepois: false,
};
const cachaca: components["schemas"]["InventarioItemDto"] = {
  ...item,
  insumoId: "i2",
  nome: "Cachaça",
  categoria: "Bebidas",
  unidadeBase: "ml",
  embalagens: [{ nome: "Garrafa", quantidade: 750 }],
  contado: null,
};

const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`inventario ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho, hasTouch: tamanho.width < 1000 });

      test("counts blind and reviews the differences, axe strict", async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        const amostra = tema === "light" && (tamanho.width === 1440 || tamanho.width === 360);
        test.skip(!!process.env["CI"] && !process.env["CAPTURAS"] && !amostra, "full matrix: set CAPTURAS=1");
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
        const salvos: unknown[] = [];
        await page.route(
          (url) => url.pathname.startsWith("/estoque/contagens"),
          (route) => {
            if (route.request().method() === "PUT") {
              salvos.push(route.request().postDataJSON());
              return route.fulfill({ status: 204 });
            }

            const [, , , id] = new URL(route.request().url()).pathname.split("/");
            const diferencas = { saldo: 10000, diferenca: -3000, reservado: 500, valorCentavos: 300 };
            return route.fulfill({
              json: id
                ? {
                    id,
                    situacao: id,
                    abertaEm: "2026-12-08T15:00:00Z",
                    itens: id === "aberta" ? [cachaca, item] : [{ ...item, ...diferencas, movimentadoDepois: true }],
                  }
                : [resumo("aberta"), resumo("enviada")],
            });
          },
        );
        const foto = async (nome: string) => {
          await semAnimacao(page);
          await page.screenshot({
            path: join(
              import.meta.dirname,
              "..",
              "e2e-results",
              "screenshots",
              `inventario-${nome}-${tema}-${tamanho.width}.png`,
            ),
          });
          await semRolagemLateral(page);
          await axe(page);
        };

        await permitir(page, ["comanda:ver", "estoque:inventario-contar", "estoque:inventario-aprovar"]);
        await page.goto("/gestao/inventario");
        await expect(page.getByRole("button", { name: "Contar" })).toBeVisible();
        await foto("lista");

        await page.getByRole("button", { name: "Contar" }).click();
        const janela = page.getByRole("dialog");
        await expect(janela.getByLabel(`Quantidade de ${item.nome}`)).toBeVisible();
        await janela.getByRole("switch", { name: "Tem garrafa aberta de Cachaça?" }).click();
        await janela.getByLabel("Garrafas fechadas de Cachaça").fill("3");
        await expect(janela.getByText("Total: 2,625 L")).toBeVisible();
        await foto("contar");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(janela)).toEqual([]);
        }
        await janela.getByRole("button", { name: "Salvar Cachaça" }).click();
        await expect(janela.getByLabel("Quantidade de Cachaça")).toBeVisible();
        expect(salvos).toEqual([{ quantidade: 3, medida: "Garrafa", aberta: { quartos: 2 } }]);
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Ver", exact: true }).click();
        await expect(janela.getByRole("button", { name: "Aprovar e ajustar" })).toBeVisible();
        await foto("diferencas");
      });
    });
  }
}
