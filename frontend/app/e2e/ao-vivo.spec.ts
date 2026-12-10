import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0237: the live panel at 1280x800, 820x1180, 390x844 and 360x740, both themes, with axe (strict), no horizontal overflow, no label broken in the middle of a word, nothing hidden under the
 * phone tab bar, and every state (loading, empty, error, no permission, reconnecting, stale). The API and the SSE stream are answered inside the browser. `SHOTS_DIR` also writes the screenshots.
 */
test.use({ serviceWorkers: "block" });

const wcag = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const GARCOM = "0197e2e0-0000-7000-8000-0000000000b1";
const tamanhos = [
  { w: 1280, h: 800 },
  { w: 820, h: 1180 },
  { w: 390, h: 844 },
  { w: 360, h: 740 },
];
const pasta = process.env.SHOTS_DIR;
if (pasta) {
  mkdirSync(pasta, { recursive: true });
}

const completo = (custos: boolean, extra: object = {}) => ({
  geradoEm: "2026-12-09T20:00:03Z",
  hoje: "2026-12-09",
  consolidado: false,
  unidadeId: "u1",
  faturamento: {
    diaCentavos: 1_284_550,
    horaCentavos: 430_000,
    comandasDaHora: 3,
    ticketMedioCentavos: 31_330,
    ...(custos
      ? { custoCentavos: 402_000, cmvPontosBase: 3130, lucroEstimadoCentavos: 882_550, custoCompleto: true }
      : {}),
  },
  comandas: {
    abertas: 7,
    paradas: 2,
    fechadasHoje: 41,
    maisAntigas: [
      { comandaId: "c1", numero: 12, garcomId: GARCOM, abertaEm: "2026-12-09T18:00:00Z", minutosAberta: 192 },
      { comandaId: "c2", numero: 7, garcomId: null, abertaEm: "2026-12-09T19:30:00Z", minutosAberta: 102 },
    ],
    atalho: "/salao",
  },
  caixa: { abertos: 2, divergenciasPendentes: 1, abertoDesde: "2026-12-09T15:00:00Z", atalho: "/salao/caixa" },
  estoque: {
    total: 2,
    itens: [
      {
        unidadeId: "u1",
        insumoId: "i1",
        nome: "Barril de chopp 50 litros",
        unidadeBase: "L",
        disponivel: 0,
        limite: 50,
      },
      { unidadeId: "u2", insumoId: "i2", nome: "Limão", unidadeBase: "kg", disponivel: 3, limite: 8 },
    ],
    atalho: "/gestao/estoque",
  },
  ...extra,
});

type Cenario = {
  permissoes: string[];
  painel?: unknown;
  lento?: boolean;
  erro?: boolean;
  /** Stream: "painel" answers the panel and ends (the app reopens it), "cai" answers 503. */
  fluxo?: "painel" | "cai";
  painelDoFluxo?: () => unknown;
};

async function preparar(page: Page, c: Cenario) {
  await simularApi(page);
  await page.route(
    (u) => u.pathname === "/sessao/permissoes",
    (r) => r.fulfill({ json: { permissoes: c.permissoes } }),
  );
  await page.route(
    (u) => u.pathname === "/sessao/contexto",
    (r) => r.fulfill({ json: { organizacao: "Bar do Zé", unidade: "Unidade Centro", usuario: "Marina" } }),
  );
  await page.route(
    (u) => u.pathname === "/unidades",
    (r) =>
      r.fulfill({
        json: [
          { id: "u1", nome: "Unidade Centro" },
          { id: "u2", nome: "Unidade Praia" },
        ],
      }),
  );
  await page.route(
    (u) => u.pathname === "/contas",
    (r) =>
      r.fulfill({
        json: [
          { id: GARCOM, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
        ],
      }),
  );
  await page.route(
    (u) => u.pathname === "/relatorios/ao-vivo",
    async (r) => {
      if (c.lento) {
        await new Promise((ok) => setTimeout(ok, 5000));
      }

      return c.erro ? r.fulfill({ status: 500, json: {} }) : r.fulfill({ json: c.painel });
    },
  );
  await page.route(
    (u) => u.pathname === "/relatorios/ao-vivo/fluxo",
    (r) => {
      if (c.erro || c.fluxo === "cai") {
        return r.fulfill({ status: 503, body: "" });
      }

      const corpo =
        c.fluxo === "painel"
          ? `event: painel\ndata: ${JSON.stringify((c.painelDoFluxo ?? (() => c.painel))())}\n\n`
          : ": aberto\n\n";
      return r.fulfill({ status: 200, contentType: "text/event-stream", body: corpo });
    },
  );
}

/** No horizontal overflow, nothing clipped, no word of the screen broken across two lines, axe clean. */
async function conferir(page: Page) {
  expect(
    await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),
  ).toBeLessThanOrEqual(0);
  const largos = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".av *")]
      .filter((e) => e.getBoundingClientRect().right > document.documentElement.clientWidth + 1)
      .slice(0, 6)
      .map((e) => `${e.tagName}.${e.className}`),
  );
  expect(largos).toEqual([]);
  const quebradas = await page.evaluate(() => {
    const achadas: string[] = [];
    const nos = document.createTreeWalker(document.querySelector(".av") ?? document.body, NodeFilter.SHOW_TEXT);
    for (let no = nos.nextNode(); no; no = nos.nextNode()) {
      const texto = no.textContent ?? "";
      for (const palavra of texto.matchAll(/\S+/g)) {
        const faixa = document.createRange();
        faixa.setStart(no, palavra.index);
        faixa.setEnd(no, palavra.index + palavra[0].length);
        if (faixa.getClientRects().length > 1) {
          achadas.push(palavra[0]);
        }
      }
    }

    return achadas;
  });
  expect(quebradas).toEqual([]);
  await semAnimacao(page);
  const r = await new AxeBuilder({ page }).withTags(wcag).analyze();
  expect(r.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

/** The last thing on the screen is reachable: scrolled to the end it is not under the phone tab bar. */
async function fimAcessivel(page: Page) {
  const ultimo = page.locator(".av-cartoes > *").last();
  await ultimo.scrollIntoViewIfNeeded();
  await page.evaluate(() => {
    for (const e of document.querySelectorAll<HTMLElement>("*")) {
      if (e.scrollHeight > e.clientHeight + 1 && /(auto|scroll)/.test(getComputedStyle(e).overflowY)) {
        e.scrollTop = e.scrollHeight;
      }
    }
    window.scrollTo(0, document.documentElement.scrollHeight);
  });
  const barra = page.locator(".app-tabbar");
  if (await barra.isVisible()) {
    const a = await ultimo.boundingBox();
    const b = await barra.boundingBox();
    expect(a && b && a.y + a.height <= b.y + 1).toBe(true);
  }
}

/** Two viewport shots (never full page: the tab bar and sticky header would be painted mid-page): the top, then after scrolling to the very end. */
async function foto(page: Page, nome: string) {
  if (pasta) {
    await semAnimacao(page);
    await page.evaluate(() => window.scrollTo(0, 0));
    await page.screenshot({ path: join(pasta, `${nome}.png`) });
    await page.evaluate(() => {
      for (const e of document.querySelectorAll<HTMLElement>("*")) {
        if (e.scrollHeight > e.clientHeight + 1 && /(auto|scroll)/.test(getComputedStyle(e).overflowY)) {
          e.scrollTop = e.scrollHeight;
        }
      }
      window.scrollTo(0, document.documentElement.scrollHeight);
    });
    await page.screenshot({ path: join(pasta, `${nome}-fim.png`) });
  }
}

const GESTOR = [
  "painel-ao-vivo:ver",
  "relatorio:ver-vendas",
  "comanda:ver",
  "caixa:ver-todos",
  "estoque:alerta-receber",
];

for (const tema of ["light", "dark"] as const) {
  for (const { w, h } of tamanhos) {
    test.describe(`${tema} ${w}x${h}`, () => {
      const erros: string[] = [];
      test.beforeEach(async ({ page }) => {
        erros.length = 0;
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

      test("live, every section with costs", async ({ page }) => {
        await preparar(page, {
          permissoes: [...GESTOR, "relatorio:ver-custos"],
          painel: completo(true),
          fluxo: "painel",
        });
        await page.goto("/gestao/ao-vivo");
        await expect(page.getByRole("region", { name: "Faturamento", exact: true })).toBeVisible();
        await expect(page.getByText("Ao vivo", { exact: true })).toBeVisible();
        await expect(page.getByText("Recebido hoje", { exact: true })).toBeVisible();
        await expect(page.getByText("Contas fechadas nesta hora", { exact: true })).toBeVisible();
        await expect(page.getByText("Lucro estimado", { exact: true })).toBeVisible();
        await expect(page.getByText("Marina Lopes")).toBeVisible();
        await conferir(page);
        await fimAcessivel(page);
        await foto(page, `ao-vivo-${tema}-${w}`);
      });

      test("without costs and without the sections the profile cannot see", async ({ page }) => {
        const parcial = completo(false, { caixa: undefined, estoque: undefined });
        await preparar(page, {
          permissoes: ["painel-ao-vivo:ver", "relatorio:ver-vendas"],
          painel: parcial,
          fluxo: "painel",
        });
        await page.goto("/gestao/ao-vivo");
        await expect(page.getByRole("region", { name: "Faturamento", exact: true })).toBeVisible();
        for (const nome of ["Caixa", "Estoque crítico"]) {
          await expect(page.getByRole("region", { name: nome })).toHaveCount(0);
        }
        await expect(page.getByText("Lucro estimado", { exact: true })).toHaveCount(0);
        await expect(page.getByText("Custo", { exact: true })).toHaveCount(0);
        await conferir(page);
        await foto(page, `parcial-${tema}-${w}`);
      });

      test("updates by itself when the stream brings a new panel", async ({ page }) => {
        let dia = 1_284_550;
        await preparar(page, {
          permissoes: GESTOR,
          painel: completo(false),
          fluxo: "painel",
          painelDoFluxo: () =>
            completo(false, {
              faturamento: { diaCentavos: dia, horaCentavos: 430_000, comandasDaHora: 3, ticketMedioCentavos: 31_330 },
            }),
        });
        await page.goto("/gestao/ao-vivo");
        await expect(page.getByText("R$ 12.845,50")).toBeVisible();
        dia = 1_500_000;
        await expect(page.getByText("R$ 15.000,00")).toBeVisible({ timeout: 10_000 });
      });

      test("a seven digit figure is not clipped", async ({ page }) => {
        await preparar(page, {
          permissoes: GESTOR,
          painel: completo(false, {
            faturamento: {
              diaCentavos: 1_234_567_890,
              horaCentavos: 987_654_321,
              comandasDaHora: 3,
              ticketMedioCentavos: 31_330,
            },
          }),
          fluxo: "painel",
        });
        await page.goto("/gestao/ao-vivo");
        await expect(page.getByText("R$ 12.345.678,90")).toBeVisible();
        const cortados = await page.evaluate(() =>
          [...document.querySelectorAll<HTMLElement>(".f4-stat, .f4-stat-value")]
            .filter((e) => e.scrollWidth > e.clientWidth + 1)
            .map((e) => e.textContent),
        );
        expect(cortados).toEqual([]);
        await conferir(page);
        await foto(page, `valor-grande-${tema}-${w}`);
      });

      test("consolidated view: the switch asks the server for all units", async ({ page }) => {
        const pedidos: string[] = [];
        await preparar(page, {
          permissoes: [...GESTOR, "painel-ao-vivo:ver-consolidado"],
          painel: completo(false),
          fluxo: "painel",
        });
        page.on("request", (q) => q.url().includes("/relatorios/ao-vivo") && pedidos.push(q.url()));
        await page.goto("/gestao/ao-vivo");
        await page.getByRole("button", { name: "Todas as unidades" }).click();
        await expect(page.getByRole("button", { name: "Todas as unidades" })).toHaveAttribute("aria-pressed", "true");
        await expect.poll(() => pedidos.some((u) => u.includes("consolidado=true"))).toBe(true);
        await expect(page.getByText(/Unidade Praia · /)).toBeVisible();
        await expect(page.getByText(/Unidade Centro · \d/)).toBeVisible();
        await expect(page.getByText(/Outra unidade/)).toHaveCount(0);
        await conferir(page);
        await foto(page, `consolidado-${tema}-${w}`);
      });

      test("the stream drops: reconnecting, with the time of the numbers on screen", async ({ page }) => {
        await preparar(page, { permissoes: GESTOR, painel: completo(false), fluxo: "cai" });
        await page.goto("/gestao/ao-vivo");
        await expect(page.getByText("Reconectando", { exact: true })).toBeVisible();
        await expect(page.getByText(/Números das \d\d:\d\d:\d\d, podem estar desatualizados/)).toBeVisible();
        await conferir(page);
        await foto(page, `reconectando-${tema}-${w}`);
      });

      test("the device is offline: says so and keeps the last numbers", async ({ page }) => {
        await preparar(page, { permissoes: GESTOR, painel: completo(false), fluxo: "painel" });
        await page.goto("/gestao/ao-vivo");
        await expect(page.getByText("Ao vivo", { exact: true })).toBeVisible();
        await page.context().setOffline(true);
        await expect(page.getByText("Sem conexão", { exact: true })).toHaveCount(1);
        await expect(page.getByText(/Números das \d\d:\d\d:\d\d, podem estar desatualizados/)).toBeVisible();
        await expect(page.getByRole("region", { name: "Faturamento", exact: true })).toBeVisible();
        await foto(page, `sem-rede-${tema}-${w}`);
        await page.context().setOffline(false);
      });

      test("keyboard focus is visible on a shortcut", async ({ page }) => {
        await preparar(page, { permissoes: GESTOR, painel: completo(false), fluxo: "painel" });
        await page.goto("/gestao/ao-vivo");
        const atalho = page.getByRole("link", { name: "Abrir caixa" });
        await expect(atalho).toBeVisible();
        await atalho.focus();
        await expect(atalho).toBeFocused();
        const anel = await atalho.evaluate(
          (e) => getComputedStyle(e).outlineStyle !== "none" || getComputedStyle(e).boxShadow !== "none",
        );
        expect(anel).toBe(true);
        const alvo = await atalho.boundingBox();
        expect(alvo?.height).toBeGreaterThanOrEqual(44);
        await foto(page, `foco-${tema}-${w}`);
      });

      test("empty, loading, error and no permission", async ({ page }) => {
        await preparar(page, {
          permissoes: ["painel-ao-vivo:ver"],
          painel: { geradoEm: "2026-12-09T20:00:00Z", hoje: "2026-12-09", consolidado: false },
          fluxo: "painel",
        });
        await page.goto("/gestao/ao-vivo");
        await expect(page.getByText("Nada para mostrar por aqui.")).toBeVisible();
        await conferir(page);
        await foto(page, `vazio-${tema}-${w}`);

        const lento = await page.context().newPage();
        await lento.setViewportSize({ width: w, height: h });
        await lento.emulateMedia({ colorScheme: tema });
        await preparar(lento, { permissoes: GESTOR, painel: completo(false), lento: true });
        await lento.goto("/gestao/ao-vivo");
        await expect(lento.getByRole("status", { name: "Carregando o painel ao vivo" })).toBeVisible();
        await expect(lento.getByText("Reconectando", { exact: true })).toHaveCount(0);
        await expect(lento.getByText("Conectando", { exact: true })).toHaveCount(0);
        await foto(lento, `carregando-${tema}-${w}`);
        await lento.close();

        const falha = await page.context().newPage();
        await falha.setViewportSize({ width: w, height: h });
        await falha.emulateMedia({ colorScheme: tema });
        await preparar(falha, { permissoes: GESTOR, erro: true });
        await falha.goto("/gestao/ao-vivo");
        await expect(falha.getByText("Não foi possível carregar o painel ao vivo.")).toBeVisible({ timeout: 15_000 });
        await expect(falha.getByRole("link", { name: "Ir para as comandas" })).toBeVisible();
        await expect(falha.getByText("Reconectando", { exact: true })).toHaveCount(0);
        await conferir(falha);
        await foto(falha, `erro-${tema}-${w}`);
        await falha.close();

        const negado = await page.context().newPage();
        await negado.setViewportSize({ width: w, height: h });
        await negado.emulateMedia({ colorScheme: tema });
        await preparar(negado, { permissoes: ["comanda:ver"] });
        await negado.goto("/gestao/ao-vivo");
        await expect(negado.getByText("Você não tem permissão para ver o painel ao vivo.")).toBeVisible();
        await expect(negado.getByRole("link", { name: "Ir para as comandas" })).toBeVisible();
        await conferir(negado);
        await foto(negado, `sem-permissao-${tema}-${w}`);
        await negado.close();
      });
    });
  }
}

test("the phone reaches the panel through Mais", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await preparar(page, { permissoes: [...GESTOR, "comanda:ver"], painel: completo(false), fluxo: "painel" });
  await page.goto("/salao");
  await page.getByRole("link", { name: "Mais" }).click();
  await page.getByRole("link", { name: "Painel ao vivo" }).click();
  await expect(page.getByRole("region", { name: "Faturamento", exact: true })).toBeVisible();
});
