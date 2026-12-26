import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0230: the DRE tab of the reports at four resolutions, both themes, with axe (strict) and no horizontal overflow, in every state
 * (complete, cost hidden, cost incomplete, empty, loading, error, no permission). `SHOTS_DIR` also writes the screenshots.
 */
test.use({ serviceWorkers: "block" });

const wcag = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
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

/** The same figures read by the chart of accounts (F4-0304); a cost nobody may see, or that is incomplete, comes null. */
const plano = (p: Record<string, unknown>) => ({
  receitaBrutaCentavos: p["receitaBrutaCentavos"],
  descontosCentavos: 0,
  cortesiasCentavos: 0,
  estornosCentavos: p["estornosCentavos"],
  taxasDeOperadoraCentavos: 0,
  outrasDeducoesCentavos: 0,
  deducoesCentavos: p["estornosCentavos"],
  receitaLiquidaCentavos: p["receitaLiquidaCentavos"],
  cmvCentavos: p["cmvCentavos"] ?? null,
  margemDeContribuicaoCentavos: p["lucroBrutoCentavos"] ?? null,
  despesasCentavos: p["despesasCentavos"],
  grupos: [
    { grupo: "ocupacao", totalCentavos: 402_000 },
    { grupo: "pessoal", totalCentavos: 250_000 },
    { grupo: "marketing", totalCentavos: 50_000 },
  ],
  resultadoCentavos: p["resultadoCentavos"] ?? null,
});
const periodo = (de: string, ate: string, extra: Record<string, unknown> = {}) => {
  const p = numeros(de, ate, extra);
  return { ...p, plano: plano(p) };
};
const numeros = (de: string, ate: string, extra: Record<string, unknown>): Record<string, unknown> => ({
  de,
  ate,
  origem: { origem: "novo", diasImportados: 0, incluiLegado: false, completo: true, motivo: null },
  receitaBrutaCentavos: 1_284_000,
  estornosCentavos: 18_000,
  receitaLiquidaCentavos: 1_266_000,
  comandasFechadas: 212,
  cmvCentavos: 389_000,
  custoCompleto: true,
  lucroBrutoCentavos: 877_000,
  despesasCentavos: 702_000,
  despesas: [
    { categoriaId: "c1", categoria: "Aluguel e condomínio", totalCentavos: 320_000, pagamentos: 1 },
    { categoriaId: "c2", categoria: "Folha de pagamento", totalCentavos: 250_000, pagamentos: 2 },
    { categoriaId: "c3", categoria: "Energia e água", totalCentavos: 82_000, pagamentos: 2 },
    { categoriaId: "c4", categoria: "Marketing", totalCentavos: 50_000, pagamentos: 1 },
  ],
  resultadoCentavos: 175_000,
  ...extra,
});
const SEM_CUSTOS = {
  cmvCentavos: undefined,
  custoCompleto: undefined,
  lucroBrutoCentavos: undefined,
  resultadoCentavos: undefined,
};
const INCOMPLETO = { custoCompleto: false, lucroBrutoCentavos: undefined, resultadoCentavos: undefined };
const VAZIO = {
  receitaBrutaCentavos: 0,
  estornosCentavos: 0,
  receitaLiquidaCentavos: 0,
  comandasFechadas: 0,
  despesasCentavos: 0,
  despesas: [],
  ...SEM_CUSTOS,
};
const dre = (atual: Record<string, unknown> = {}, anterior: Record<string, unknown> = {}) => ({
  unidadeId: "u1",
  regimeDaReceita: "competencia",
  regimeDasDespesas: "caixa",
  atual: periodo("2026-12-09", "2026-12-09", atual),
  anterior: periodo("2026-12-08", "2026-12-08", {
    receitaLiquidaCentavos: 1_100_000,
    receitaBrutaCentavos: 1_120_000,
    despesasCentavos: 744_000,
    ...anterior,
  }),
  anoAnterior: periodo("2025-12-09", "2025-12-09", anterior),
  unidades: [],
  porUnidade: [],
});

type Cenario = { permissoes: string[]; corpo?: unknown; lento?: boolean; erro?: boolean };
const DRE = ["financeiro:ver-dre"];

const cenarios = new WeakMap<Page, Cenario>();

async function preparar(page: Page, c: Cenario) {
  cenarios.set(page, c);
  await simularApi(page);
  await page.route(
    (u) => u.pathname === "/sessao/permissoes",
    (r) => r.fulfill({ json: { permissoes: c.permissoes } }),
  );
  await page.route(
    (u) => u.pathname === "/contas",
    (r) => r.fulfill({ json: [] }),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/dre",
    async (r) => {
      if (c.lento) {
        await new Promise((ok) => setTimeout(ok, 4000));
      }

      return c.erro ? r.fulfill({ status: 500, json: {} }) : r.fulfill({ json: c.corpo ?? dre() });
    },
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

/** One 24px gap between the tab row and the period control. */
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

/** The tab strip is one row on every width (it scrolls, it does not wrap). */
async function abasEmUmaLinha(page: Page) {
  const tops = await page.evaluate(() =>
    Array.from(document.querySelectorAll(".relatorios-abas > .f4-tablist [role=tab]")).map((t) =>
      Math.round(t.getBoundingClientRect().top),
    ),
  );
  expect(new Set(tops).size).toBe(1);
}

const folgasDoCabecalho = new Map<string, number>();

/** Page header to the first block of the report: the tab row when there is one, else the period control. */
async function folgaDoCabecalho(page: Page) {
  return page.evaluate(() => {
    const visivel = (e: Element) => e.getBoundingClientRect().height > 0;
    const cabeca = document.querySelector(".f4-page-header")?.getBoundingClientRect();
    const primeiro =
      document.querySelector(".relatorios-abas > .f4-tablist") ??
      Array.from(document.querySelectorAll(".relatorios-periodo")).find(visivel);
    return Math.round((primeiro?.getBoundingClientRect().top ?? 0) - (cabeca?.bottom ?? 0));
  });
}

async function foto(page: Page, nome: string) {
  if (pasta) {
    await page.screenshot({ path: join(pasta, `${nome}.png`), fullPage: true });
  }
}

async function abrir(page: Page) {
  await page.goto("/gestao/relatorios");
  // A person who may see only the DRE gets no tab row: the one report is already open.
  if (cenarios.get(page)?.permissoes.includes("relatorio:ver-vendas")) {
    await page.getByRole("tab", { name: "DRE" }).click();
  }
}

for (const tema of ["light", "dark"] as const) {
  for (const { w, h } of tamanhos) {
    test.describe(`${tema} ${w}x${h}`, () => {
      test.beforeEach(async ({ page }) => {
        await page.setViewportSize({ width: w, height: h });
        await page.emulateMedia({ colorScheme: tema });
      });

      test("complete DRE with the regime and the previous period", async ({ page }) => {
        await preparar(page, { permissoes: [...DRE, "relatorio:ver-vendas", "relatorio:ver-custos"] });
        await abrir(page);
        await expect(page.getByRole("region", { name: "Resumo do DRE" })).toBeVisible();
        await expect(page.getByText(/Receita por competência/)).toBeVisible();
        await folgaDoPeriodo(page);
        folgasDoCabecalho.set(`${tema}${w}`, await folgaDoCabecalho(page));
        await abasEmUmaLinha(page);
        await conferir(page);
        await foto(page, `completo-${tema}-${w}`);
        // Keyboard focus ring on the tab.
        await page.keyboard.press("Tab");
        await page.getByRole("tab", { name: "DRE" }).focus();
        await page.keyboard.press("Shift+Tab");
        await page.keyboard.press("Tab");
        await foto(page, `foco-${tema}-${w}`);
      });

      test("cost hidden and cost incomplete are said in words", async ({ page }) => {
        await preparar(page, { permissoes: DRE, corpo: dre(SEM_CUSTOS, SEM_CUSTOS) });
        await abrir(page);
        await expect(page.getByText(/permissão de ver custos/)).toBeVisible();
        await expect(page.getByText("Resultado do período")).toHaveCount(0);
        await conferir(page);
        await foto(page, `custo-oculto-${tema}-${w}`);

        const incompleto = await page.context().newPage();
        await incompleto.setViewportSize({ width: w, height: h });
        await incompleto.emulateMedia({ colorScheme: tema });
        await preparar(incompleto, {
          permissoes: [...DRE, "relatorio:ver-custos"],
          corpo: dre(INCOMPLETO, { ...INCOMPLETO }),
        });
        await abrir(incompleto);
        await expect(incompleto.getByText(/produtos vendidos sem custo cadastrado/)).toBeVisible();
        await conferir(incompleto);
        await foto(incompleto, `custo-incompleto-${tema}-${w}`);
        await incompleto.close();
      });

      test("empty, loading, error and no permission", async ({ page }) => {
        await preparar(page, { permissoes: DRE, corpo: dre(VAZIO) });
        await abrir(page);
        await expect(page.getByText("Nenhuma venda nem despesa paga neste período.")).toBeVisible();
        // Without the tab row (DRE is the only report) the period control sits where the tab row sits with it.
        expect(await folgaDoCabecalho(page)).toBe(folgasDoCabecalho.get(`${tema}${w}`));
        await conferir(page);
        await foto(page, `vazio-${tema}-${w}`);

        const lento = await page.context().newPage();
        await lento.setViewportSize({ width: w, height: h });
        await lento.emulateMedia({ colorScheme: tema });
        await preparar(lento, { permissoes: [...DRE, "relatorio:ver-vendas", "relatorio:ver-custos"], lento: true });
        await abrir(lento);
        await expect(lento.getByRole("status", { name: /Carregando o DRE/ })).toBeVisible();
        const altura = () => lento.evaluate(() => document.documentElement.scrollHeight);
        const carregando = await altura();
        // The first thing under the page header sits at the same distance with or without the tab row.
        expect(await folgaDoCabecalho(lento)).toBe(folgasDoCabecalho.get(`${tema}${w}`));
        await foto(lento, `carregando-${tema}-${w}`);
        await expect(lento.getByRole("region", { name: "Resumo do DRE" })).toBeVisible({ timeout: 10_000 });
        // The skeleton takes the room of the loaded screen: the page does not jump when the data arrives.
        expect(Math.abs((await altura()) - carregando)).toBeLessThanOrEqual(24);
        await lento.close();

        const falha = await page.context().newPage();
        await falha.setViewportSize({ width: w, height: h });
        await falha.emulateMedia({ colorScheme: tema });
        await preparar(falha, { permissoes: [...DRE, "relatorio:ver-vendas"], erro: true });
        await abrir(falha);
        await expect(falha.getByText("Não foi possível carregar o DRE.")).toBeVisible();
        await conferir(falha);
        await foto(falha, `erro-${tema}-${w}`);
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
