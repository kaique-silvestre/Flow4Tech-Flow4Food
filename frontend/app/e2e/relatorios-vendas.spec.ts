import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, type Route, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0228: the sales reports (per waiter, per product, peak) at the four resolutions (1440x900, 820x1180, 390x844, 360x740), both themes,
 * with axe (strict) and no horizontal overflow. The API is answered inside the browser. `SHOTS_DIR` also writes the screenshots.
 */
test.use({ serviceWorkers: "block" });

const wcag = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const CARLOS = "0197e2e0-0000-7000-8000-0000000000b2";
const MARINA = "0197e2e0-0000-7000-8000-0000000000b1";
const periodo = { de: "2026-12-09", ate: "2026-12-09", unidadeId: "u1" };
const anterior = { de: "2026-12-08", ate: "2026-12-08" };
const ORIGEM_NOVA = { origem: "novo", diasImportados: 0, incluiLegado: false, completo: true, motivo: null };
const tamanhos = [
  { w: 1440, h: 900 },
  { w: 820, h: 1180 },
  { w: 390, h: 844 },
  { w: 360, h: 740 },
];
const pasta = process.env["SHOTS_DIR"];
if (pasta) {
  mkdirSync(pasta, { recursive: true });
}

const garcons = {
  ...periodo,
  origem: ORIGEM_NOVA,
  comandas: 18,
  totalCentavos: 1_284_550,
  ticketMedioCentavos: 71_364,
  itens: 96,
  receitaDosItensCentavos: 1_284_550,
  anterior: {
    ...anterior,
    origem: ORIGEM_NOVA,
    comandas: 20,
    totalCentavos: 1_100_000,
    itens: 110,
    receitaDosItensCentavos: 1_100_000,
    variacaoDoTotalPontosBase: 1677,
    variacaoDosItensPontosBase: -1273,
  },
  garcons: [
    {
      garcomId: CARLOS,
      comandas: 11,
      totalCentavos: 820_000,
      ticketMedioCentavos: 74_545,
      itens: 61,
      receitaDosItensCentavos: 820_000,
    },
    {
      garcomId: MARINA,
      comandas: 6,
      totalCentavos: 410_550,
      ticketMedioCentavos: 68_425,
      itens: 30,
      receitaDosItensCentavos: 410_550,
    },
    {
      garcomId: null,
      comandas: 1,
      totalCentavos: 54_000,
      ticketMedioCentavos: 54_000,
      itens: 5,
      receitaDosItensCentavos: 54_000,
    },
  ],
};
const produtos = {
  ...periodo,
  origem: ORIGEM_NOVA,
  ordem: "quantidade",
  totalDeProdutos: 3,
  quantidade: 96,
  receitaCentavos: 1_284_550,
  anterior: {
    ...anterior,
    origem: ORIGEM_NOVA,
    quantidade: 110,
    receitaCentavos: 1_100_000,
    variacaoDaQuantidadePontosBase: -1273,
    variacaoDaReceitaPontosBase: 1677,
  },
  produtos: [
    {
      produtoId: "p1",
      produtoNome: "Chopp 300ml",
      quantidade: 52,
      receitaCentavos: 650_000,
      participacaoPontosBase: 5060,
    },
    {
      produtoId: "p2",
      produtoNome: "Porção de batata com cheddar e bacon",
      quantidade: 30,
      receitaCentavos: 450_000,
      participacaoPontosBase: 3503,
    },
    {
      produtoId: "p3",
      produtoNome: "Caipirinha de limão",
      quantidade: 14,
      receitaCentavos: 184_550,
      participacaoPontosBase: 1437,
    },
  ],
};
const pico = {
  ...periodo,
  origem: ORIGEM_NOVA,
  comandas: 18,
  comandasSemHorario: 2,
  pico: { diaDaSemana: 5, hora: 21, comandas: 7, totalCentavos: 520_000 },
  celulas: [{ diaDaSemana: 5, hora: 21, comandas: 7, totalCentavos: 520_000 }],
  porHora: Array.from({ length: 24 }, (_, hora) => {
    const comandas = [12, 13, 19, 20, 21, 22].includes(hora) ? (hora === 21 ? 7 : 2) : 0;
    return { hora, comandas, totalCentavos: comandas * 70_000 };
  }),
  porDiaDaSemana: [0, 1, 2, 3, 4, 5, 6].map((d) => ({
    diaDaSemana: d,
    comandas: d === 5 ? 9 : d === 6 ? 7 : 0,
    totalCentavos: d === 5 ? 700_000 : d === 6 ? 584_550 : 0,
  })),
};

type Cenario = { permissoes: string[]; vazio?: boolean; lento?: boolean; erro?: boolean };

async function preparar(page: Page, c: Cenario) {
  await simularApi(page);
  const responde = (corpo: unknown) => async (route: Route) => {
    if (c.lento) {
      await new Promise((r) => setTimeout(r, 4000));
    }

    return c.erro ? route.fulfill({ status: 500, json: {} }) : route.fulfill({ json: corpo });
  };
  await page.route(
    (u) => u.pathname === "/sessao/permissoes",
    (r) => r.fulfill({ json: { permissoes: c.permissoes } }),
  );
  await page.route(
    (u) => u.pathname === "/contas",
    (r) =>
      r.fulfill({
        json: [
          { id: CARLOS, nome: "Carlos Alves", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
          { id: MARINA, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
        ],
      }),
  );
  await page.route(
    (u) => u.pathname === "/cardapio/categorias",
    (r) =>
      r.fulfill({
        json: [
          { id: "k1", nome: "Chopes", ativa: true, versao: 1, categoriaPaiId: null },
          { id: "k2", nome: "Porções", ativa: true, versao: 1, categoriaPaiId: null },
        ],
      }),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/vendas-por-garcom",
    responde(
      c.vazio
        ? { ...garcons, comandas: 0, totalCentavos: 0, ticketMedioCentavos: null, itens: 0, garcons: [] }
        : garcons,
    ),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/vendas-por-produto",
    responde(c.vazio ? { ...produtos, produtos: [], totalDeProdutos: 0, quantidade: 0, receitaCentavos: 0 } : produtos),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/pico-de-vendas",
    responde(c.vazio ? { ...pico, comandas: 0, pico: null, porHora: [], celulas: [] } : pico),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/exportar",
    (r) =>
      r.fulfill({
        body: "a;b",
        headers: { "content-type": "text/csv", "content-disposition": 'attachment; filename="x.csv"' },
      }),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/vendas-do-dia" || u.pathname === "/relatorios/historico-de-comandas",
    (r) => r.fulfill({ status: 500, json: {} }),
  );
}

async function conferir(page: Page) {
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(
    true,
  );
  await semAnimacao(page);
  const r = await new AxeBuilder({ page }).withTags(wcag).analyze();
  expect(r.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

/** One 24px gap between the tab row and the period control, the same on every tab. */
async function folgaDoPeriodo(page: Page) {
  const caixas = await page.evaluate(() => {
    const lista = document.querySelector(".relatorios-abas > .f4-tablist")?.getBoundingClientRect();
    const barra = Array.from(document.querySelectorAll(".relatorios-periodo"))
      .find((e) => e.getBoundingClientRect().height > 0)
      ?.getBoundingClientRect();
    return { fim: lista?.bottom ?? 0, inicio: barra?.top ?? 0 };
  });
  expect(Math.round(caixas.inicio - caixas.fim)).toBe(24);
}

/** The filter bar and the summary cards are always 24px apart, with or without the right to export, and the tabs stay on one row. */
async function folgaDaBarra(page: Page) {
  const medidas = await page.evaluate(() => {
    const barra = document.querySelector(".relatorios-barra-vendas")?.getBoundingClientRect();
    const resumo = document
      .querySelector('[role="tabpanel"][data-state="active"] .f4-statgrid')
      ?.getBoundingClientRect();
    const abas = Array.from(document.querySelectorAll(".relatorios-abas > .f4-tablist [role=tab]")).map((t) =>
      Math.round(t.getBoundingClientRect().top),
    );
    return { folga: Math.round((resumo?.top ?? 0) - (barra?.bottom ?? 0)), linhas: new Set(abas).size };
  });
  expect(medidas.folga).toBe(24);
  expect(medidas.linhas).toBe(1);
}

async function foto(page: Page, nome: string) {
  if (pasta) {
    await page.screenshot({ path: join(pasta, `${nome}.png`), fullPage: true });
  }
}

const TUDO = ["relatorio:ver-vendas", "relatorio:exportar"];

for (const tema of ["light", "dark"] as const) {
  for (const { w, h } of tamanhos) {
    test.describe(`${tema} ${w}x${h}`, () => {
      test.beforeEach(async ({ page }) => {
        await page.setViewportSize({ width: w, height: h });
        await page.emulateMedia({ colorScheme: tema });
      });

      test("waiter, product and peak with export", async ({ page }) => {
        await preparar(page, { permissoes: TUDO });
        await page.goto("/gestao/relatorios");

        await page.getByRole("tab", { name: "Por garçom" }).click();
        await expect(page.getByRole("region", { name: "Resumo das vendas por garçom" })).toBeVisible();
        await expect(page.getByText("Sem garçom registrado").first()).toBeVisible();
        await folgaDoPeriodo(page);
        await folgaDaBarra(page);
        await conferir(page);
        await foto(page, `garcom-${tema}-${w}`);
        await page.getByRole("button", { name: "Exportar CSV" }).hover();
        await foto(page, `garcom-hover-exportar-${tema}-${w}`);
        await page.keyboard.press("Tab");
        await page.getByLabel("Garçom", { exact: true }).focus();
        await page.keyboard.press("Tab");
        await foto(page, `garcom-foco-forma-${tema}-${w}`);
        await page.keyboard.press("Tab");
        await page.keyboard.press("Tab");
        await expect(page.getByRole("button", { name: "Exportar CSV" })).toBeFocused();
        await foto(page, `garcom-foco-${tema}-${w}`);
        await page.getByLabel("Forma de pagamento").selectOption("pix");
        await expect(page.getByRole("button", { name: "Limpar 1 filtro" })).toBeVisible();
        await foto(page, `garcom-filtrado-${tema}-${w}`);
        await page.getByRole("button", { name: "Exportar CSV" }).click();
        await expect(page.getByText(/Arquivo CSV gerado/)).toBeVisible();
        await page.mouse.move(0, 0);
        await conferir(page);
        await foto(page, `garcom-exportado-${tema}-${w}`);

        await page.getByRole("tab", { name: "Produtos" }).click();
        await expect(page.getByRole("region", { name: "Resumo das vendas por produto" })).toBeVisible();
        await folgaDoPeriodo(page);
        await conferir(page);
        await folgaDaBarra(page);
        await foto(page, `produtos-${tema}-${w}`);

        await page.getByRole("tab", { name: "Pico de vendas" }).click();
        await expect(page.getByRole("list", { name: "Vendas por horário" })).toBeVisible();
        await folgaDoPeriodo(page);
        await conferir(page);
        await folgaDaBarra(page);
        await foto(page, `pico-${tema}-${w}`);
      });

      test("without the right to export", async ({ page }) => {
        await preparar(page, { permissoes: ["relatorio:ver-vendas"] });
        await page.goto("/gestao/relatorios");
        await page.getByRole("tab", { name: "Produtos" }).click();
        await expect(page.getByText("Chopp 300ml")).toBeVisible();
        await expect(page.getByRole("button", { name: "Exportar CSV" })).toHaveCount(0);
        await folgaDaBarra(page);
        await conferir(page);
        await foto(page, `produtos-sem-exportar-${tema}-${w}`);
      });

      test("empty, loading, error and no permission", async ({ page }) => {
        await preparar(page, { permissoes: TUDO, vazio: true });
        await page.goto("/gestao/relatorios");
        await page.getByRole("tab", { name: "Por garçom" }).click();
        await expect(page.getByText("Nenhuma venda neste período.")).toBeVisible();
        await expect(page.getByRole("region", { name: "Resumo das vendas por garçom" })).toHaveCount(0);
        await expect(page.getByRole("button", { name: "Exportar CSV" })).toBeDisabled();
        await expect(page.getByRole("button", { name: "Exportar CSV" })).toHaveAttribute(
          "title",
          "Não há vendas para exportar neste período.",
        );
        await conferir(page);
        await foto(page, `garcom-vazio-${tema}-${w}`);
        await page.getByLabel("Forma de pagamento").selectOption("pix");
        await expect(page.getByText("Nenhuma venda com esses filtros.")).toBeVisible();
        await conferir(page);
        await foto(page, `garcom-vazio-filtrado-${tema}-${w}`);
        await page.getByRole("tab", { name: "Produtos" }).click();
        await expect(page.getByText("Nenhuma venda com esses filtros.")).toBeVisible();
        await foto(page, `produtos-vazio-${tema}-${w}`);
        await page.getByRole("tab", { name: "Pico de vendas" }).click();
        await expect(page.getByText("Nenhuma venda com esses filtros.")).toBeVisible();
        await foto(page, `pico-vazio-${tema}-${w}`);

        const lento = await page.context().newPage();
        await lento.setViewportSize({ width: w, height: h });
        await lento.emulateMedia({ colorScheme: tema });
        await preparar(lento, { permissoes: TUDO, lento: true });
        await lento.goto("/gestao/relatorios");
        await lento.getByRole("tab", { name: "Por garçom" }).click();
        await expect(lento.getByRole("status", { name: /Carregando as vendas por garçom/ }).first()).toBeVisible();
        await foto(lento, `garcom-carregando-${tema}-${w}`);
        await lento.close();

        const falha = await page.context().newPage();
        await falha.setViewportSize({ width: w, height: h });
        await falha.emulateMedia({ colorScheme: tema });
        await preparar(falha, { permissoes: TUDO, erro: true });
        await falha.goto("/gestao/relatorios");
        await falha.getByRole("tab", { name: "Por garçom" }).click();
        await expect(falha.getByText("Não foi possível carregar as vendas por garçom.")).toBeVisible();
        await conferir(falha);
        await foto(falha, `garcom-erro-${tema}-${w}`);
        await falha.close();

        const negado = await page.context().newPage();
        await negado.setViewportSize({ width: w, height: h });
        await negado.emulateMedia({ colorScheme: tema });
        await preparar(negado, { permissoes: ["comanda:ver"] });
        await negado.goto("/gestao/relatorios");
        await expect(negado.getByText("Você não tem permissão para ver os relatórios.")).toBeVisible();
        await conferir(negado);
        await foto(negado, `sem-permissao-${tema}-${w}`);
        await negado.close();
      });
    });
  }
}
