import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, type Route, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0231: the dashboard and its widget configuration at the four resolutions (390x844, 360x740, 820x1180, 1440x900), both themes, with axe (strict) and no horizontal overflow.
 * The API is answered inside the browser. `SHOTS_DIR` also writes the screenshots (full page).
 */
test.use({ serviceWorkers: "block" });

const wcag = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const MARINA = "0197e2e0-0000-7000-8000-0000000000b1";
const RAFAEL = "0197e2e0-0000-7000-8000-0000000000b2";
const GERENTE = "0197e2e0-0000-7000-8000-0000000000c1";
const CAIXA = "0197e2e0-0000-7000-8000-0000000000c2";
const tamanhos = [
  { w: 1440, h: 900 },
  { w: 820, h: 1180 },
  { w: 390, h: 844 },
  { w: 360, h: 740 },
];
const pasta = process.env.SHOTS_DIR;
if (pasta) {
  mkdirSync(pasta, { recursive: true });
}

const calor = [
  { diaDaSemana: 5, hora: 19, comandas: 8, totalCentavos: 120000 },
  { diaDaSemana: 5, hora: 20, comandas: 14, totalCentavos: 210000 },
  { diaDaSemana: 5, hora: 21, comandas: 11, totalCentavos: 160000 },
  { diaDaSemana: 6, hora: 20, comandas: 16, totalCentavos: 250000 },
  { diaDaSemana: 6, hora: 22, comandas: 9, totalCentavos: 100000 },
  { diaDaSemana: 3, hora: 19, comandas: 3, totalCentavos: 40000 },
  { diaDaSemana: 0, hora: 13, comandas: 6, totalCentavos: 90000 },
];

const completo = (custos: boolean) => ({
  hoje: "2026-12-09",
  unidadeId: "u1",
  widgets: [
    "placar",
    "saude-do-dia",
    "comandas-abertas",
    "por-hora",
    "mapa-de-calor",
    "formas-de-pagamento",
    "garcons",
    "top-produtos",
    "estoque-atencao",
    "compras-agendadas",
    "cortesias-e-perdas",
    "comissoes",
    "historico-diario",
    "resumo-anual",
  ],
  placar: {
    hojeCentavos: 1_284_550,
    ontemCentavos: 1_912_000,
    mesCentavos: 18_450_075,
    mesAnteriorCentavos: 31_208_900,
  },
  saudeDoDia: {
    liquidoCentavos: 1_284_550,
    comandasFechadas: 41,
    ticketMedioCentavos: 31_330,
    ...(custos
      ? { custoCentavos: 402_000, cmvPontosBase: 3130, lucroEstimadoCentavos: 882_550, custoCompleto: true }
      : {}),
  },
  comandas: {
    abertas: 7,
    fechadasHoje: 41,
    maisAntigas: [
      { comandaId: "c1", numero: 12, garcomId: MARINA, abertaEm: "2026-12-09T18:00:00Z", minutosAberta: 192 },
      { comandaId: "c2", numero: 7, garcomId: RAFAEL, abertaEm: "2026-12-09T19:30:00Z", minutosAberta: 102 },
      { comandaId: "c3", numero: 31, garcomId: null, abertaEm: "2026-12-09T20:30:00Z", minutosAberta: 41 },
    ],
  },
  porHora: [12, 13, 19, 20, 21, 22].map((hora, i) => ({
    hora,
    comandas: 3 + i * 2,
    totalCentavos: 60_000 + i * 90_000,
  })),
  mapaDeCalor: calor,
  formasDePagamento: [
    {
      metodo: "pix",
      pagamentos: 20,
      estornos: 0,
      aplicadoCentavos: 700_000,
      estornadoCentavos: 0,
      gorjetaCentavos: 0,
      liquidoCentavos: 700_000,
    },
    {
      metodo: "credito",
      pagamentos: 12,
      estornos: 1,
      aplicadoCentavos: 420_000,
      estornadoCentavos: 10_000,
      gorjetaCentavos: 0,
      liquidoCentavos: 410_000,
    },
    {
      metodo: "dinheiro",
      pagamentos: 6,
      estornos: 0,
      aplicadoCentavos: 174_550,
      estornadoCentavos: 0,
      gorjetaCentavos: 0,
      liquidoCentavos: 174_550,
    },
  ],
  garcons: {
    doDia: [
      { garcomId: MARINA, comandas: 18, totalCentavos: 612_000 },
      { garcomId: RAFAEL, comandas: 12, totalCentavos: 402_000 },
    ],
    topDoMes: [{ garcomId: MARINA, comandas: 310, totalCentavos: 9_812_000 }],
  },
  topProdutos: [
    {
      produtoId: "p1",
      nome: "Chopp 300ml",
      quantidade: 96,
      receitaCentavos: 134_400,
      ...(custos ? { cmvPontosBase: 2450 } : {}),
    },
    {
      produtoId: "p2",
      nome: "Porção de batata com cheddar e bacon",
      quantidade: 25,
      receitaCentavos: 130_000,
      ...(custos ? { cmvPontosBase: null } : {}),
    },
  ],
  estoqueEmAtencao: {
    total: 2,
    itens: [
      { insumoId: "i1", nome: "Barril de chopp 50L", unidadeBase: "L", disponivel: 0, limite: 50 },
      { insumoId: "i2", nome: "Limão", unidadeBase: "kg", disponivel: 3, limite: 8 },
    ],
  },
  comprasAgendadas: {
    total: 1,
    proximas: [{ compraId: "k1", numero: 214, fornecedorId: "f1", previstoPara: "2026-12-10T12:00:00Z" }],
  },
  cortesiasEPerdas: {
    cortesias: 4,
    valorDeTabelaDasCortesiasCentavos: 12_800,
    perdas: 3,
    ...(custos ? { valorDasPerdasCentavos: 7_450 } : {}),
  },
  comissoes: { abertaCentavos: 91_235, garcons: 4 },
  historicoDiario: [
    { dia: "2026-12-05", liquidoCentavos: 2_410_000 },
    { dia: "2026-12-06", liquidoCentavos: 2_880_000 },
    { dia: "2026-12-08", liquidoCentavos: 1_912_000 },
  ],
  resumoAnual: [
    { mes: 10, liquidoCentavos: 28_000_000 },
    { mes: 11, liquidoCentavos: 31_208_900 },
    { mes: 12, liquidoCentavos: 18_450_075 },
  ],
  pendencias: [
    {
      tipo: "estoque-baixo",
      quantidade: 2,
      valorCentavos: null,
      rota: "/gestao/estoque",
      desde: "2026-12-08T10:00:00Z",
    },
    { tipo: "contas-atrasadas", quantidade: 1, valorCentavos: 184_000, rota: "/gestao/financeiro", desde: null },
    {
      tipo: "divergencias-a-aprovar",
      quantidade: 3,
      valorCentavos: 4_500,
      rota: "/salao/caixa",
      desde: "2026-12-08T03:00:00Z",
    },
    { tipo: "comissoes-a-pagar", quantidade: 4, valorCentavos: 91_235, rota: "/gestao/equipe", desde: null },
  ],
});

/** A cashier's view: only the widgets of the profile and the to-do items they may solve; every other section is absent. */
const parcial = {
  hoje: "2026-12-09",
  unidadeId: "u1",
  widgets: ["comandas-abertas"],
  comandas: {
    abertas: 3,
    fechadasHoje: 12,
    maisAntigas: [
      { comandaId: "c1", numero: 12, garcomId: MARINA, abertaEm: "2026-12-09T18:00:00Z", minutosAberta: 192 },
    ],
  },
  pendencias: [
    {
      tipo: "caixa-aberto-ha-muito-tempo",
      quantidade: 1,
      valorCentavos: null,
      rota: "/salao/caixa",
      desde: "2026-12-08T22:00:00Z",
    },
  ],
};

const catalogo = [
  ["placar", "relatorio:ver-vendas"],
  ["saude-do-dia", "relatorio:ver-vendas"],
  ["comandas-abertas", "comanda:ver"],
  ["por-hora", "relatorio:ver-vendas"],
  ["mapa-de-calor", "relatorio:ver-vendas"],
  ["formas-de-pagamento", "relatorio:ver-vendas"],
  ["garcons", "relatorio:ver-vendas"],
  ["top-produtos", "relatorio:ver-vendas"],
  ["estoque-atencao", "estoque:ver"],
  ["compras-agendadas", "fornecedor:ver"],
  ["cortesias-e-perdas", "relatorio:ver-perdas"],
  ["comissoes", "comissao:ver"],
  ["historico-diario", "relatorio:ver-vendas"],
  ["resumo-anual", "relatorio:ver-vendas"],
].map(([id, permissao]) => ({ id, permissao }));

type Cenario = {
  permissoes: string[];
  painel?: unknown;
  lento?: boolean;
  erro?: boolean;
  salvarFalha?: boolean;
};

async function preparar(page: Page, c: Cenario) {
  await simularApi(page);
  const atraso = async () => {
    if (c.lento) {
      await new Promise((r) => setTimeout(r, 5000));
    }
  };
  await page.route(
    (u) => u.pathname === "/sessao/permissoes",
    (r) => r.fulfill({ json: { permissoes: c.permissoes } }),
  );
  await page.route(
    (u) => u.pathname === "/sessao/contexto",
    (r) => r.fulfill({ json: { organizacao: "Bar do Zé", unidade: "Unidade Centro", usuario: "Marina" } }),
  );
  await page.route(
    (u) => u.pathname === "/contas",
    (r) =>
      r.fulfill({
        json: [
          { id: MARINA, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
          { id: RAFAEL, nome: "Rafael Souza", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
        ],
      }),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/dashboard",
    async (r: Route) => {
      await atraso();
      return c.erro ? r.fulfill({ status: 500, json: {} }) : r.fulfill({ json: c.painel });
    },
  );
  await page.route(
    (u) => u.pathname === "/relatorios/dashboard/widgets",
    async (r) => {
      await atraso();
      return c.erro
        ? r.fulfill({ status: 500, json: {} })
        : r.fulfill({
            json: {
              catalogo,
              porPerfil: [{ perfilId: CAIXA, widgets: ["comandas-abertas"], atualizadoEm: "2026-12-01T12:00:00Z" }],
            },
          });
    },
  );
  await page.route(
    (u) => u.pathname.startsWith("/relatorios/dashboard/widgets/"),
    (r) =>
      c.salvarFalha
        ? r.fulfill({ status: 400, json: { codigo: "invalido" } })
        : r.request().method() === "DELETE"
          ? r.fulfill({ status: 204, body: "" })
          : r.fulfill({ json: { perfilId: GERENTE, widgets: [], atualizadoEm: "2026-12-09T12:00:00Z" } }),
  );
  await page.route(
    (u) => u.pathname === "/perfis",
    (r) =>
      r.fulfill({
        json: [
          { id: GERENTE, nome: "Gerente", modelo: null, acompanhaModelo: false, regras: [] },
          { id: CAIXA, nome: "Caixa", modelo: null, acompanhaModelo: false, regras: [] },
        ],
      }),
  );
}

async function conferir(page: Page) {
  const largos = await page.evaluate(() =>
    document.documentElement.scrollWidth <= document.documentElement.clientWidth
      ? []
      : [...document.querySelectorAll<HTMLElement>("body *")]
          .filter(
            (e) =>
              !e.parentElement?.closest(".dash-calor, .f4-table-scroll") &&
              e.getBoundingClientRect().right > document.documentElement.clientWidth + 1,
          )
          .slice(0, 6)
          .map((e) => `${e.tagName}.${e.className} ${Math.round(e.getBoundingClientRect().right)}`),
  );
  expect(largos).toEqual([]);
  expect(
    await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),
  ).toBeLessThanOrEqual(0);
  // Nothing is clipped inside a card: no element is wider inside than its box, unless it scrolls on purpose or ends in an ellipsis.
  const cortados = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".dash *")]
      .filter((e) => {
        if (e.closest(".f4-visually-hidden")) {
          return false;
        }

        const css = getComputedStyle(e);
        return (
          e.scrollWidth > e.clientWidth + 1 &&
          e.clientWidth > 0 &&
          css.textOverflow !== "ellipsis" &&
          !/(auto|scroll)/.test(css.overflowX) &&
          css.display !== "inline"
        );
      })
      .slice(0, 6)
      .map(
        (e) => `${e.tagName}.${e.className} ${e.scrollWidth}>${e.clientWidth}: ${(e.textContent ?? "").slice(0, 30)}`,
      ),
  );
  expect(cortados).toEqual([]);
  await semAnimacao(page);
  const r = await new AxeBuilder({ page }).withTags(wcag).analyze();
  expect(r.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

async function foto(page: Page, nome: string) {
  if (pasta) {
    await semAnimacao(page);
    await page.screenshot({ path: join(pasta, `${nome}.png`), fullPage: true });
    await page.screenshot({ path: join(pasta, `${nome}-viewport.png`) });
  }
}

/** No figure is cut in the middle: every amount is on one line. */
async function valoresEmUmaLinha(page: Page) {
  const quebrados = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".f4-stat-value, .dash-valor, .f4-num")]
      .filter((e) => e.getClientRects().length > 1)
      .map((e) => e.textContent),
  );
  expect(quebrados).toEqual([]);
}

const GESTOR = ["dashboard:ver", "dashboard:configurar", "relatorio:ver-vendas", "comanda:ver"];

for (const tema of ["light", "dark"] as const) {
  for (const { w, h } of tamanhos) {
    test.describe(`${tema} ${w}x${h}`, () => {
      const erros: string[] = [];
      test.beforeEach(async ({ page }) => {
        erros.length = 0;
        // A 500 the test asks for shows up as a console line about the resource; only script errors count.
        page.on("pageerror", (e) => erros.push(e.message));
        page.on(
          "console",
          (m) => m.type() === "error" && !m.text().startsWith("Failed to load resource") && erros.push(m.text()),
        );
        await page.setViewportSize({ width: w, height: h });
        await page.emulateMedia({ colorScheme: tema });
      });
      test.afterEach(() => {
        expect(erros).toEqual([]);
      });

      test("every widget, with costs", async ({ page }) => {
        await preparar(page, { permissoes: [...GESTOR, "relatorio:ver-custos"], painel: completo(true) });
        await page.goto("/gestao/dashboard");
        await expect(page.getByRole("region", { name: "A fazer" })).toBeVisible();
        await expect(page.getByText("31,3%").first()).toBeVisible();
        await expect(page.getByText("Lucro estimado")).toBeVisible();
        await valoresEmUmaLinha(page);
        await conferir(page);
        await foto(page, `completo-${tema}-${w}`);
      });

      test("without the right to see costs: the cost fields are not drawn", async ({ page }) => {
        await preparar(page, { permissoes: GESTOR, painel: completo(false) });
        await page.goto("/gestao/dashboard");
        await expect(page.getByRole("region", { name: "Saúde do dia", exact: true })).toBeVisible();
        await expect(page.getByText("Lucro estimado")).toHaveCount(0);
        await expect(page.getByText("Valor das perdas")).toHaveCount(0);
        await conferir(page);
        await foto(page, `sem-custos-${tema}-${w}`);
      });

      test("partial widgets: absent sections are not drawn", async ({ page }) => {
        await preparar(page, { permissoes: ["dashboard:ver", "comanda:ver", "caixa:ver"], painel: parcial });
        await page.goto("/gestao/dashboard");
        await expect(page.getByRole("region", { name: "Comandas abertas", exact: true })).toBeVisible();
        await expect(page.getByRole("region", { name: "Faturamento" })).toHaveCount(0);
        await expect(page.getByRole("link", { name: "Configurar widgets" })).toHaveCount(0);
        await conferir(page);
        await foto(page, `parcial-${tema}-${w}`);
      });

      test("keyboard focus is visible on the link of a to-do item", async ({ page }) => {
        await preparar(page, { permissoes: GESTOR, painel: completo(false) });
        await page.goto("/gestao/dashboard");
        await expect(page.getByRole("region", { name: "A fazer" })).toBeVisible();
        const ver = page.getByRole("region", { name: "A fazer" }).getByRole("link").first();
        await ver.focus();
        await page.keyboard.press("Shift+Tab");
        await page.keyboard.press("Tab");
        await expect(ver).toBeFocused();
        const anel = await ver.evaluate(
          (e) => getComputedStyle(e).outlineStyle !== "none" || getComputedStyle(e).boxShadow !== "none",
        );
        expect(anel).toBe(true);
        await foto(page, `foco-${tema}-${w}`);
      });

      test("empty, loading, error and no permission", async ({ page }) => {
        await preparar(page, {
          permissoes: GESTOR,
          painel: { hoje: "2026-12-09", unidadeId: "u1", widgets: [], pendencias: [] },
        });
        await page.goto("/gestao/dashboard");
        await expect(page.getByText("Nada para mostrar por aqui.")).toBeVisible();
        await expect(page.getByText("Tudo em dia")).toHaveCount(0);
        await conferir(page);
        await foto(page, `vazio-${tema}-${w}`);

        const lento = await page.context().newPage();
        await lento.setViewportSize({ width: w, height: h });
        await lento.emulateMedia({ colorScheme: tema });
        await preparar(lento, { permissoes: GESTOR, painel: completo(false), lento: true });
        await lento.goto("/gestao/dashboard");
        await expect(lento.getByRole("status", { name: "Carregando o dashboard" })).toBeVisible();
        await foto(lento, `carregando-${tema}-${w}`);
        await lento.close();

        const falha = await page.context().newPage();
        await falha.setViewportSize({ width: w, height: h });
        await falha.emulateMedia({ colorScheme: tema });
        await preparar(falha, { permissoes: GESTOR, erro: true });
        await falha.goto("/gestao/dashboard");
        await expect(falha.getByText("Não foi possível carregar o dashboard.")).toBeVisible();
        await conferir(falha);
        await foto(falha, `erro-${tema}-${w}`);
        await falha.close();

        const negado = await page.context().newPage();
        await negado.setViewportSize({ width: w, height: h });
        await negado.emulateMedia({ colorScheme: tema });
        await preparar(negado, { permissoes: ["comanda:ver"] });
        await negado.goto("/gestao/dashboard");
        await expect(negado.getByText("Você não tem permissão para ver o dashboard.")).toBeVisible();
        await conferir(negado);
        await foto(negado, `sem-permissao-${tema}-${w}`);
        await negado.close();
      });

      test("widget configuration: default, edited, saved, refused and no permission", async ({ page }) => {
        await preparar(page, { permissoes: GESTOR, painel: completo(false) });
        await page.goto("/gestao/dashboard/configurar");
        await expect(page.getByRole("checkbox", { name: "Faturamento", exact: true })).toBeChecked();
        await expect(page.getByRole("button", { name: "Salvar escolha" })).toBeDisabled();
        await conferir(page);
        await foto(page, `config-padrao-${tema}-${w}`);

        await page.getByRole("checkbox", { name: "Estoque em atenção" }).uncheck();
        await expect(page.getByRole("button", { name: "Salvar escolha" })).toBeEnabled();
        await conferir(page);
        await foto(page, `config-editada-${tema}-${w}`);
        await page.getByRole("button", { name: "Salvar escolha" }).click();
        await expect(page.getByText("Escolha salva para o perfil Gerente.")).toBeVisible();
        await conferir(page);
        await foto(page, `config-salva-${tema}-${w}`);

        await page.getByLabel("Perfil", { exact: true }).selectOption({ label: "Caixa (personalizado)" });
        await expect(page.getByRole("button", { name: "Voltar ao padrão" })).toBeEnabled();
        await expect(page.getByRole("checkbox", { name: "Faturamento", exact: true })).not.toBeChecked();
        await conferir(page);
        await foto(page, `config-personalizado-${tema}-${w}`);

        const recusa = await page.context().newPage();
        await recusa.setViewportSize({ width: w, height: h });
        await recusa.emulateMedia({ colorScheme: tema });
        await preparar(recusa, { permissoes: GESTOR, painel: completo(false), salvarFalha: true });
        await recusa.goto("/gestao/dashboard/configurar");
        await recusa.getByRole("checkbox", { name: "Estoque em atenção" }).uncheck();
        await recusa.getByRole("button", { name: "Salvar escolha" }).click();
        await expect(
          recusa.getByText("Algum dos widgets escolhidos não existe mais. Atualize a página."),
        ).toBeVisible();
        await conferir(recusa);
        await foto(recusa, `config-erro-${tema}-${w}`);
        await recusa.close();

        const negado = await page.context().newPage();
        await negado.setViewportSize({ width: w, height: h });
        await negado.emulateMedia({ colorScheme: tema });
        await preparar(negado, { permissoes: ["dashboard:ver"] });
        await negado.goto("/gestao/dashboard/configurar");
        await expect(negado.getByText("Você não tem permissão para configurar o dashboard.")).toBeVisible();
        await conferir(negado);
        await foto(negado, `config-sem-permissao-${tema}-${w}`);
        await negado.close();
      });
    });
  }
}
