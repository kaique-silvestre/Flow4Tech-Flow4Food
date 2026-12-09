import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, test } from "@playwright/test";
import { cabecalhoDoCelularEmOrdem, semAnimacao, simularApi } from "./api-simulada";
import { alvosMenoresQue44, axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0197: stock items at /gestao/estoque, computer, tablet and phones, light and dark, the API answered inside the browser. It sets its own viewports, so it runs in one project only.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=estoque.
 */
test.use({ serviceWorkers: "block", isMobile: false, deviceScaleFactor: 1 });

type Insumo = components["schemas"]["InsumoDto"];

const insumo = (id: string, nome: string, extra: Partial<Insumo> = {}): Insumo => ({
  id,
  nome,
  categoria: "Mercearia",
  unidadeBase: "g",
  codigoDeBarras: null,
  controlaEstoque: true,
  ativo: true,
  versao: 1,
  embalagens: [{ nome: "Saco", quantidade: 25000 }],
  custo: { valorEmEstoqueCentavos: 12340, custoMedioCentavos: 617, custoMedioPor: "kg" },
  saldo: { quantidade: 20000, reservado: 0, disponivel: 20000, divergente: false },
  ...extra,
});
const LISTA = [
  insumo("i1", "Farinha de trigo especial para massa de longa fermentação", { codigoDeBarras: "7891234567895" }),
  insumo("i2", "Gelo", { controlaEstoque: false, custo: null, embalagens: [] }),
  insumo("i3", "Xarope antigo", { ativo: false, unidadeBase: "ml", custo: null }),
];
const TUDO = [
  "comanda:ver",
  "estoque:ver",
  "estoque:ver-custo",
  "insumo:criar",
  "insumo:editar",
  "insumo:desativar",
  "estoque:entrada-manual",
  "estoque:estornar-movimento",
  "estoque:registrar-perda",
  "estoque:consumo-interno",
  "estoque:alerta-configurar",
  "estoque:transferir",
];
const ALERTA = {
  tipo: "geral",
  valor: null,
  ideal: 10000,
  limite: 2000,
  percentualGeral: 20,
  silenciado: false,
  versao: 1,
  historico: [{ versao: 1, tipo: "geral", valor: null, ideal: 10000, quem: "Bruno", quando: "2026-12-08T15:00:00Z" }],
};

const EXTRATO: components["schemas"]["ExtratoDeEstoqueDto"] = {
  movimentos: [
    {
      id: "m1",
      sequencia: 1,
      tipo: "entrada-manual",
      quantidade: 20000,
      saldoQuantidade: 20000,
      motivo: "Compra sem nota, entrega do fornecedor de sempre",
      quem: "Bruno Costa",
      quando: "2026-12-08T15:00:00Z",
      estornaId: null,
      estornadoPorId: null,
      valorCentavos: 12340,
      saldoValorCentavos: 12340,
      itemDeComandaId: null,
      baixaId: null,
    },
    {
      id: "m2",
      sequencia: 2,
      tipo: "saida-cortesia",
      quantidade: -200,
      saldoQuantidade: 19800,
      motivo: "Fechamento da comanda #007",
      quem: "Bruno Costa",
      quando: "2026-12-08T18:00:00Z",
      estornaId: null,
      estornadoPorId: null,
      valorCentavos: -123,
      saldoValorCentavos: 12217,
      itemDeComandaId: "it1",
      baixaId: null,
    },
  ],
  proxima: null,
};

const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`estoque ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho, hasTouch: tamanho.width < 1000 });

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        // The browser job runs close to its limit: CI keeps the computer and the small phone in light; the full matrix runs with CAPTURAS=1.
        const amostra = tema === "light" && (tamanho.width === 1440 || tamanho.width === 360);
        test.skip(!!process.env["CI"] && !process.env["CAPTURAS"] && !amostra, "full matrix: set CAPTURAS=1");
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
        await page.route(
          (url) => url.pathname.startsWith("/estoque/"),
          (route) =>
            route.request().method() === "GET"
              ? route.fulfill({
                  json: route.request().url().includes("/movimentos")
                    ? EXTRATO
                    : route.request().url().endsWith("/alerta")
                      ? ALERTA
                      : route.request().url().includes("/destinos")
                        ? [{ id: "u2", nome: "Filial do bairro" }]
                        : LISTA,
                })
              : route.fulfill({ status: 409, json: { codigo: "nome-em-uso" } }),
        );
      });

      const foto = async (page: import("@playwright/test").Page, nome: string) => {
        await semAnimacao(page);
        await page.screenshot({
          path: join(
            import.meta.dirname,
            "..",
            "e2e-results",
            "screenshots",
            `estoque-${nome}-${tema}-${tamanho.width}.png`,
          ),
        });
        await semRolagemLateral(page);
        await axe(page);
      };

      test("lists, searches by barcode, opens an item and registers one, axe strict", async ({ page }) => {
        await permitir(page, TUDO);
        await page.goto("/gestao/estoque");
        await expect(page.getByText("Gelo")).toBeVisible();
        if (tamanho.width < 500) {
          await cabecalhoDoCelularEmOrdem(page, "Estoque", ".f4-page-header-actions");
        }
        await foto(page, "lista");

        await page.getByRole("searchbox", { name: "Buscar insumo" }).fill("7891234567895");
        await expect(page.getByText("Gelo")).toBeHidden();
        await page.getByText("Farinha de trigo especial").first().click();
        const ficha = page.getByRole("dialog");
        await expect(ficha.getByRole("button", { name: "Entrada", exact: true })).toBeVisible();
        await expect(ficha.getByText("Compra sem nota", { exact: false })).toBeVisible();
        await foto(page, "resumo");
        await ficha.getByRole("tab", { name: "Extrato" }).click();
        await expect(ficha.getByRole("button", { name: /Estornar/ })).toBeVisible();
        await foto(page, "extrato");
        await ficha.getByRole("tab", { name: "Alerta" }).click();
        await expect(ficha.getByRole("button", { name: "Salvar alerta" })).toBeVisible();
        await foto(page, "alerta");
        await ficha.getByRole("button", { name: "Entrada", exact: true }).click();
        await expect(page.getByRole("dialog", { name: "Entrada manual" })).toBeVisible();
        await foto(page, "entrada");
        await page.keyboard.press("Escape");
        await ficha.getByRole("button", { name: "Transferir" }).click();
        await expect(page.getByRole("dialog", { name: "Transferir para outra unidade" })).toBeVisible();
        await foto(page, "transferir");
        await page.keyboard.press("Escape");
        await ficha.getByRole("button", { name: "Consumo", exact: true }).click();
        await expect(page.getByRole("dialog", { name: "Consumo interno" })).toBeVisible();
        await foto(page, "consumo");
        await page.keyboard.press("Escape");
        await ficha.getByRole("tab", { name: "Cadastro" }).click();
        await expect(ficha.getByRole("button", { name: "Salvar" })).toBeVisible();
        await foto(page, "ficha");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(ficha)).toEqual([]);
        }
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Novo insumo" }).click();
        const novo = page.getByRole("dialog", { name: "Novo insumo" });
        await novo.getByLabel("Nome", { exact: true }).fill("Gelo");
        await novo.getByLabel("Categoria").fill("Mercearia");
        await novo.getByRole("button", { name: "Adicionar embalagem" }).click();
        await novo.getByLabel("Nome da embalagem 1").fill("Caixa");
        await novo.getByLabel("Quantidade da embalagem 1").fill("12");
        await novo.getByRole("button", { name: "Criar insumo" }).click();
        await expect(novo.getByRole("alert")).toHaveText("Já existe um insumo com este nome.");
        await foto(page, "novo");
      });

      test("shows no cost and no writing action to who only looks, axe strict", async ({ page }) => {
        await permitir(page, ["comanda:ver", "estoque:ver"]);
        await page.goto("/gestao/estoque");
        await expect(page.getByText("Gelo")).toBeVisible();
        await expect(page.getByText("Custo médio")).toHaveCount(0);
        await expect(page.getByRole("button", { name: "Novo insumo" })).toHaveCount(0);
        await foto(page, "consulta");
      });
    });
  }
}
