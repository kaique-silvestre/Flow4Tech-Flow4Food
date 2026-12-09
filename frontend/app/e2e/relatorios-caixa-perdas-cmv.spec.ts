import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, type Route, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0229: the cash, losses and CMV tabs of the reports at the four resolutions (390x844, 360x740, 820x1180, 1440x900), both themes,
 * with axe (strict) and no horizontal overflow. The API is answered inside the browser. `SHOTS_DIR` also writes the screenshots.
 */
test.use({ serviceWorkers: "block" });

const wcag = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const MARINA = "0197e2e0-0000-7000-8000-0000000000b1";
const periodo = { de: "2026-12-09", ate: "2026-12-09", unidadeId: "u1" };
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

const caixa = {
  ...periodo,
  esperadoCentavos: 130_000,
  contadoCentavos: 129_900,
  diferencaCentavos: -100,
  porOperador: [
    { operadorId: MARINA, turnos: 2, esperadoCentavos: 130_000, contadoCentavos: 129_900, diferencaCentavos: -100 },
  ],
  turnos: [
    {
      turnoId: "t1",
      operadorId: MARINA,
      dia: "2026-12-09",
      abertoEm: "2026-12-09T14:00:00Z",
      fechadoEm: "2026-12-09T18:00:00Z",
      fundoCentavos: 10_000,
      esperadoCentavos: 60_000,
      contadoCentavos: 59_900,
      diferencaCentavos: -100,
      situacao: "pendente",
      aprovadoPor: null,
      motivoDaAprovacao: null,
    },
    {
      turnoId: "t2",
      operadorId: MARINA,
      dia: "2026-12-09",
      abertoEm: "2026-12-09T19:00:00Z",
      fechadoEm: "2026-12-10T02:00:00Z",
      fundoCentavos: 10_000,
      esperadoCentavos: 70_000,
      contadoCentavos: 70_000,
      diferencaCentavos: 0,
      situacao: "concluida",
      aprovadoPor: null,
      motivoDaAprovacao: null,
    },
  ],
};
const perdas = (custos: boolean) => ({
  ...periodo,
  totalDeCortesias: 2,
  valorDeTabelaDasCortesiasCentavos: 5400,
  totalDePerdas: 1,
  ...(custos ? { valorDasPerdasCentavos: 900 } : {}),
  cortesias: [
    {
      itemId: "i1",
      comandaId: "c1",
      dia: "2026-12-09",
      tipo: "cortesia",
      produtoNome: "Chopp 300ml",
      quantidade: 2,
      valorDeTabelaCentavos: 2500,
      motivo: "Aniversário do cliente da mesa 4, autorizado pelo gerente",
      responsavelId: MARINA,
    },
    {
      itemId: "i2",
      comandaId: "c2",
      dia: "2026-12-09",
      tipo: "brinde",
      produtoNome: "Porção de batata",
      quantidade: 1,
      valorDeTabelaCentavos: 2900,
      motivo: "Demora na cozinha",
      responsavelId: MARINA,
    },
  ],
  perdas: [
    {
      movimentoId: "m1",
      dia: "2026-12-09",
      insumoId: "n1",
      insumoNome: "Limão",
      unidadeBase: "kg",
      quantidade: 2.5,
      ...(custos ? { valorCentavos: 900 } : {}),
      motivo: "Estragou",
      responsavelId: MARINA,
    },
  ],
});
const cmv = (custos: boolean) => ({
  ...periodo,
  receitaCentavos: 250_000,
  ...(custos ? { custoCentavos: 80_000, margemCentavos: 170_000, cmvPontosBase: 3200 } : {}),
  produtos: [
    {
      produtoId: "p1",
      produtoNome: "Caipirinha de limão",
      quantidade: 40,
      receitaCentavos: 120_000,
      ...(custos ? { custoCentavos: 30_000, margemCentavos: 90_000, cmvPontosBase: 2500, custoCompleto: true } : {}),
    },
    {
      produtoId: "p2",
      produtoNome: "Porção de batata com cheddar e bacon",
      quantidade: 25,
      receitaCentavos: 130_000,
      ...(custos ? { custoCentavos: 50_000, custoCompleto: false } : {}),
    },
  ],
});

type Cenario = {
  permissoes: string[];
  custos?: boolean;
  vazio?: boolean;
  lento?: boolean;
  erro?: boolean;
};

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
          { id: MARINA, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
        ],
      }),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/fechamento-de-caixa",
    responde(
      c.vazio
        ? { ...caixa, esperadoCentavos: 0, contadoCentavos: 0, diferencaCentavos: 0, porOperador: [], turnos: [] }
        : caixa,
    ),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/perdas-e-cortesias",
    responde(
      c.vazio
        ? { ...perdas(false), totalDeCortesias: 0, totalDePerdas: 0, cortesias: [], perdas: [] }
        : perdas(c.custos ?? false),
    ),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/cmv-por-produto",
    responde(c.vazio ? { ...cmv(false), receitaCentavos: 0, produtos: [] } : cmv(c.custos ?? false)),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/vendas-do-dia",
    (r) => r.fulfill({ status: 500, json: {} }),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/historico-de-comandas",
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
    const periodo = Array.from(document.querySelectorAll(".relatorios-periodo"))
      .find((e) => e.getBoundingClientRect().height > 0)
      ?.getBoundingClientRect();
    return { fim: lista?.bottom ?? 0, inicio: periodo?.top ?? 0 };
  });
  expect(Math.round(caixas.inicio - caixas.fim)).toBe(24);
}

async function foto(page: Page, nome: string) {
  if (pasta) {
    await page.screenshot({ path: join(pasta, `${nome}.png`), fullPage: (page.viewportSize()?.width ?? 0) > 500 });
  }
}

const TUDO = ["relatorio:ver-vendas", "relatorio:ver-caixa", "relatorio:ver-perdas", "relatorio:ver-custos"];

for (const tema of ["light", "dark"] as const) {
  for (const { w, h } of tamanhos) {
    test.describe(`${tema} ${w}x${h}`, () => {
      test.beforeEach(async ({ page }) => {
        await page.setViewportSize({ width: w, height: h });
        await page.emulateMedia({ colorScheme: tema });
      });

      test("cash, losses and CMV with costs", async ({ page }) => {
        await preparar(page, { permissoes: TUDO, custos: true });
        await page.goto("/gestao/relatorios");
        await page.getByRole("tab", { name: "Caixa" }).click();
        await expect(page.getByRole("region", { name: "Resumo do caixa" })).toBeVisible();
        await expect(page.getByText("Aguardando aprovação").first()).toBeVisible();
        await folgaDoPeriodo(page);
        await conferir(page);
        await foto(page, `caixa-${tema}-${w}`);

        await page.getByRole("tab", { name: "Perdas e cortesias" }).click();
        await expect(page.getByText("Estragou")).toBeVisible();
        await folgaDoPeriodo(page);
        await conferir(page);
        await foto(page, `perdas-${tema}-${w}`);

        await page.getByRole("tab", { name: "CMV por produto" }).click();
        await expect(page.getByRole("region", { name: "Resumo do CMV" })).toBeVisible();
        await expect(page.getByText("Custo incompleto").first()).toBeVisible();
        await folgaDoPeriodo(page);
        await conferir(page);
        await foto(page, `cmv-${tema}-${w}`);
      });

      test("CMV without the right to see costs", async ({ page }) => {
        await preparar(page, { permissoes: ["relatorio:ver-vendas", "relatorio:ver-perdas"], custos: false });
        await page.goto("/gestao/relatorios");
        await page.getByRole("tab", { name: "CMV por produto" }).click();
        await expect(page.getByText(/permissão de ver custos/)).toBeVisible();
        await expect(page.getByText("Custo incompleto")).toHaveCount(0);
        await conferir(page);
        await foto(page, `cmv-sem-custos-${tema}-${w}`);
      });

      test("empty, loading, error and no permission", async ({ page }) => {
        await preparar(page, { permissoes: TUDO, vazio: true });
        await page.goto("/gestao/relatorios");
        await page.getByRole("tab", { name: "Caixa" }).click();
        await expect(page.getByText("Nenhum turno fechado neste período.")).toBeVisible();
        await conferir(page);
        await foto(page, `caixa-vazio-${tema}-${w}`);
        await page.getByRole("tab", { name: "Perdas e cortesias" }).click();
        await expect(page.getByText("Nenhuma perda nem cortesia neste período.")).toBeVisible();
        await foto(page, `perdas-vazio-${tema}-${w}`);
        await page.getByRole("tab", { name: "CMV por produto" }).click();
        await expect(page.getByText("Nenhum produto vendido neste período.")).toBeVisible();
        await foto(page, `cmv-vazio-${tema}-${w}`);

        const lento = await page.context().newPage();
        await lento.setViewportSize({ width: w, height: h });
        await lento.emulateMedia({ colorScheme: tema });
        await preparar(lento, { permissoes: TUDO, lento: true });
        await lento.goto("/gestao/relatorios");
        await lento.getByRole("tab", { name: "Caixa" }).click();
        await expect(lento.getByRole("status", { name: /Carregando o fechamento/ }).first()).toBeVisible();
        await foto(lento, `caixa-carregando-${tema}-${w}`);
        await lento.close();

        const falha = await page.context().newPage();
        await falha.setViewportSize({ width: w, height: h });
        await falha.emulateMedia({ colorScheme: tema });
        await preparar(falha, { permissoes: TUDO, erro: true });
        await falha.goto("/gestao/relatorios");
        await falha.getByRole("tab", { name: "Caixa" }).click();
        await expect(falha.getByText("Não foi possível carregar o fechamento de caixa.")).toBeVisible();
        await conferir(falha);
        await foto(falha, `caixa-erro-${tema}-${w}`);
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
