import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0199: the recipe tab of the product window at /salao/cardapio, computer and phone, the API answered inside the browser. Sets its own viewports, so it runs in one project only.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=cardapio&produto=12&ptab=ficha.
 */
test.use({ serviceWorkers: "block", isMobile: false, deviceScaleFactor: 1 });

const PRODUTO = {
  id: "p1",
  categoriaId: "cat1",
  codigo: "10",
  nome: "Pizza de queijo da casa",
  precoCentavos: 1000,
  moeda: "BRL",
  ativo: true,
  versao: 1,
  indisponivel: false,
  promocao: null,
  precoDaUnidadeCentavos: null,
  precoEfetivoCentavos: 1000,
};
const FICHAS: components["schemas"]["FichasDto"] = {
  insumos: [{ id: "i1", nome: "Queijo", unidadeBase: "g", ativo: true, controlaEstoque: true, disponivel: 500 }],
  fichas: [
    {
      id: "p1",
      tipo: "produto",
      nome: null,
      medida: null,
      rendimento: 1,
      versao: 1,
      itens: [{ insumoId: "i1", receitaId: null, quantidade: 200, perdaPercentual: 5, custoCentavos: 900 }],
      producao: 2,
      custoCentavos: 900,
      custoIncompleto: false,
      margemPercentual: 10,
      margemBaixa: true,
    },
  ],
};

for (const tamanho of [
  { width: 1440, height: 900 },
  { width: 360, height: 740 },
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`ficha ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho, hasTouch: tamanho.width < 1000 });

      test("shows the recipe with cost, margin and production, axe strict", async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        test.skip(!!process.env["CI"] && !process.env["CAPTURAS"] && tema === "dark", "full matrix: set CAPTURAS=1");
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
        await page.route(
          (url) => url.pathname === "/cardapio/produtos/gestao",
          (route) => route.fulfill({ json: [PRODUTO] }),
        );
        await page.route(
          (url) => url.pathname === "/cardapio/categorias",
          (route) =>
            route.fulfill({ json: [{ id: "cat1", nome: "Pratos", ativa: true, versao: 1, categoriaPaiId: null }] }),
        );
        await page.route(
          (url) => url.pathname.startsWith("/estoque/"),
          (route) => route.fulfill({ json: FICHAS }),
        );
        await permitir(page, [
          "comanda:ver",
          "produto:ver",
          "produto:gerenciar",
          "cardapio:ficha-ver",
          "cardapio:ficha-editar",
          "cardapio:custo-ver",
        ]);
        await page.goto("/salao/cardapio");
        await page.getByRole("button", { name: /^(Abrir|Editar) Pizza/ }).click();
        const janela = page.getByRole("dialog");
        await janela.getByRole("tab", { name: "Ficha técnica" }).click();
        await expect(janela.getByText("Margem baixa")).toBeVisible();
        await expect(janela.getByRole("button", { name: "Salvar ficha" })).toBeVisible();
        await semAnimacao(page);
        await page.screenshot({
          path: join(import.meta.dirname, "..", "e2e-results", "screenshots", `ficha-${tema}-${tamanho.width}.png`),
        });
        await semRolagemLateral(page);
        await axe(page);
      });
    });
  }
}
