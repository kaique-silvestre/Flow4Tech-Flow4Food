import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { comanda, semAnimacao, simularApi, simularFluxo } from "./api-simulada";

/**
 * F4-0138: the critical flows of the comandas screen and the axe scan (strict, WCAG 2.1 A/AA, both themes) at the four resolutions of ADR-019:
 * 390x844, 360x740, 820x1180 and 1440x900. The API is answered inside the browser, so this runs with no backend.
 * Which flow runs where: the list and the open comanda (items, pre-bill, launching an item) run at all four; the side-by-side panel (tablet) and the shortcuts (computer)
 * stay in `salao-tablet.spec.ts` and `salao-computador.spec.ts`; the flows against the real API stay in the phone projects.
 */
test.use({ serviceWorkers: "block" });

const wcag = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];

for (const tema of ["light", "dark"] as const) {
  test.describe(`comandas at every resolution, ${tema}`, () => {
    test.beforeEach(async ({ page }) => {
      await page.emulateMedia({ colorScheme: tema });
      await simularApi(page);
    });

    test("the list shows the comandas and has no axe violation", async ({ page }) => {
      await page.goto("/salao");
      await expect(
        page.getByRole("list", { name: "Comandas abertas" }).getByRole("link", { name: /Ana/ }),
      ).toBeVisible();
      await expect(page.getByRole("group", { name: "Filtrar comandas" })).toBeVisible();
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth),
      ).toBe(true);
      await semAnimacao(page);
      const resultado = await new AxeBuilder({ page }).withTags(wcag).analyze();
      expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual(
        [],
      );
    });

    test("the sales report shows the day and has no axe violation", async ({ page }) => {
      const dia = {
        dia: "2026-12-09",
        unidadeId: "u1",
        fechado: false,
        totais: {
          aplicadoCentavos: 25_000,
          estornadoCentavos: 5000,
          liquidoCentavos: 20_000,
          gorjetaCentavos: 1500,
          pagamentos: 3,
          estornos: 1,
          comandasFechadas: 4,
          comandasCanceladas: 1,
          ticketMedioCentavos: 5000,
        },
        porMetodo: [
          {
            metodo: "pix",
            pagamentos: 2,
            estornos: 1,
            aplicadoCentavos: 15_000,
            estornadoCentavos: 5000,
            liquidoCentavos: 10_000,
            gorjetaCentavos: 1000,
          },
        ],
        porOperador: [
          {
            operadorId: "0197e2e0-0000-7000-8000-0000000000b1",
            pagamentos: 2,
            estornos: 0,
            aplicadoCentavos: 15_000,
            estornadoCentavos: 0,
            liquidoCentavos: 15_000,
            gorjetaCentavos: 1000,
          },
        ],
      };
      await page.route(
        (url) => url.pathname === "/sessao/permissoes",
        (route) =>
          route.fulfill({ json: { permissoes: ["relatorio:ver-vendas", "relatorio:reconstruir", "comanda:ver"] } }),
      );
      await page.route(
        (url) => url.pathname === "/relatorios/vendas-do-dia",
        (route) => route.fulfill({ json: dia }),
      );
      await page.route(
        (url) => url.pathname === "/relatorios/historico-de-comandas",
        (route) =>
          route.fulfill({
            json: {
              comandas: [
                {
                  comandaId: "c1",
                  unidadeId: "u1",
                  numero: 12,
                  estado: "fechada",
                  dia: "2026-12-09",
                  garcomId: null,
                  encerradaPor: null,
                  totalCentavos: 8000,
                  abertaEm: "2026-12-09T20:00:00Z",
                  encerradaEm: "2026-12-09T21:10:00Z",
                  metodos: ["pix"],
                },
              ],
              total: 1,
            },
          }),
      );
      await page.goto("/gestao/relatorios");
      await expect(page.getByRole("region", { name: "Resumo do dia" })).toBeVisible();
      await expect(page.getByText("Comandas do dia").first()).toBeVisible();
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth),
      ).toBe(true);
      await semAnimacao(page);
      const resultado = await new AxeBuilder({ page }).withTags(wcag).analyze();
      expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual(
        [],
      );
    });

    test("opens a comanda, sees its items and the pre-bill action, adds an item to the round, no axe violation", async ({
      page,
    }) => {
      await page.goto("/salao/comanda/c7");
      await expect(page.getByRole("heading", { level: 2, name: "Ana" })).toBeVisible();
      await expect(page.getByText("Chopp 300ml").first()).toBeVisible();
      await expect(page.getByRole("button", { name: "Ver pré-conta" })).toBeVisible();
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth),
      ).toBe(true);
      await page.getByRole("button", { name: "Adicionar Chopp 300ml" }).click();
      // "Enviar" on the phone and the tablet, "Enviar N itens · R$" in the card of the computer window.
      await expect(page.getByRole("button", { name: /^Enviar/ })).toBeVisible();
      await semAnimacao(page);
      const resultado = await new AxeBuilder({ page }).withTags(wcag).analyze();
      expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual(
        [],
      );
    });
  });
}

/** Long enough to overflow both the list and the panel: the round bar and the sticky panel only prove anything then. */
async function simularContaLonga(page: Page) {
  await page.route(
    (url) => url.pathname === "/comandas",
    (route) =>
      route.fulfill({ json: Array.from({ length: 20 }, (_, i) => comanda(i + 7, i ? `Mesa ${i}` : "Ana", 2500)) }),
  );
  await page.route(
    (url) => url.pathname === "/cardapio/produtos",
    (route) =>
      route.fulfill({
        json: Array.from({ length: 30 }, (_, i) => ({
          id: i ? `p${i + 1}` : "p1",
          categoriaId: "cat1",
          codigo: `C${i}`,
          nome: i ? `Produto ${i}` : "Chopp 300ml",
          precoCentavos: 1250,
          moeda: "BRL",
          ativo: true,
          versao: 1,
        })),
      }),
  );
}

/** How far the foot of the button is below the foot of the window: zero or less means it is on the screen. */
async function sobraAbaixoDaTela(page: Page, nome: string | RegExp) {
  const caixa = await page.getByRole("button", { name: nome, exact: true }).boundingBox();
  return caixa ? Math.round(caixa.y + caixa.height) - (page.viewportSize()?.height ?? 0) : Number.NaN;
}

test.describe("the actions of the round are on the screen, in the tablet panel and the computer window (F4-0178, F4-0180)", () => {
  for (const [largura, altura] of [
    [1440, 900],
    [1280, 720],
    [820, 1180],
  ] as const) {
    test(`right after opening and after staging, online and offline, at ${largura}x${altura}`, async ({
      page,
      context,
    }) => {
      // The tablet size runs on the touch project, the two computer sizes on the mouse one.
      test.skip(page.viewportSize()?.width !== (largura === 820 ? 820 : 1440), "its own project");
      await page.setViewportSize({ width: largura, height: altura });
      await simularApi(page);
      await simularContaLonga(page);
      await page.goto("/salao/comanda/c7");
      await expect(page.getByRole("button", { name: "Adicionar Produto 29" })).toBeAttached();
      await semAnimacao(page);
      await expect.poll(() => sobraAbaixoDaTela(page, "Repetir última rodada")).toBeLessThanOrEqual(0);
      // The computer window hides the page behind it from the accessibility tree; the title is still there.
      await expect(page.getByRole("heading", { level: 1, name: "Comandas", includeHidden: true })).toHaveCount(1);

      const enviar = largura === 820 ? "Enviar" : /^Enviar \d+ ite/;
      await page.getByRole("button", { name: "Adicionar Chopp 300ml" }).click();
      await expect.poll(() => sobraAbaixoDaTela(page, enviar)).toBeLessThanOrEqual(0);

      await context.setOffline(true);
      // The computer window covers the banner of the shell and shows its own.
      const janelaAberta = page.getByRole("dialog", { name: "Comanda aberta" });
      const aviso =
        largura === 820
          ? page.getByRole("group", { name: "Conexão e ações pendentes", includeHidden: true })
          : janelaAberta.getByRole("group", { name: "Conexão e ações pendentes" });
      await expect(aviso).toBeVisible();
      await expect.poll(() => sobraAbaixoDaTela(page, enviar)).toBeLessThanOrEqual(0);
      // Scrolled to the end, the panel stays below the banner; the window stays whole inside the screen.
      await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
      const painel = page.getByRole("region", { name: "Comanda aberta" });
      if (largura === 820) {
        await expect
          .poll(async () => {
            const [a, p] = await Promise.all([aviso.boundingBox(), painel.boundingBox()]);
            return a && p ? Math.round(p.y - (a.y + a.height)) : Number.NaN;
          })
          .toBeGreaterThanOrEqual(0);
      } else {
        const janela = await page.getByRole("dialog", { name: "Comanda aberta" }).boundingBox();
        expect(janela && janela.y >= 0 && janela.y + janela.height <= altura).toBe(true);
      }
      await expect.poll(() => sobraAbaixoDaTela(page, enviar)).toBeLessThanOrEqual(0);
      await context.setOffline(false);
    });
  }
});

test.describe("comandas list updates live over the stream (F4-0140)", () => {
  test("a comanda changed by someone else shows its new version with no reload", async ({ page }) => {
    await simularApi(page);
    let consumo = 2500;
    let versao = 2;
    const fluxo = await simularFluxo(page, () => [{ ...comanda(7, "Ana", consumo), versao }, comanda(8, "Bia", 8900)]);
    await page.goto("/salao");
    const ana = page.getByRole("list", { name: "Comandas abertas" }).getByRole("link", { name: /Ana/ });
    await expect(ana).toContainText("R$ 25,00");
    await page.evaluate(() => {
      (window as unknown as { marca: string }).marca = "mesma-pagina";
    });

    consumo = 4800;
    versao = 3;
    fluxo.emitir(
      "comanda",
      {
        eventoId: "e1",
        tipo: "comanda.rodada-enviada",
        em: new Date().toISOString(),
        comandas: [{ comandaId: "c7", versao: 3 }],
      },
      "e1",
    );

    await expect(ana).toContainText("R$ 48,00", { timeout: 3000 });
    expect(await page.evaluate(() => (window as unknown as { marca?: string }).marca)).toBe("mesma-pagina");
    await expect(page.getByText(/Reconectando ao vivo/)).toHaveCount(0);
  });
});

const capturas = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-05-gestao-web-e-telas", "shots", "F4-0140");

for (const tema of ["light", "dark"] as const) {
  test(`the reconnecting notice shows when the stream drops, ${tema}`, async ({ page }) => {
    await page.emulateMedia({ colorScheme: tema });
    await simularApi(page);
    const fluxo = await simularFluxo(page, () => [comanda(7, "Ana", 2500), comanda(8, "Bia", 8900)]);
    fluxo.derrubar(true);
    await page.goto("/salao");
    const aviso = page.getByText(/Reconectando ao vivo/);
    await expect(aviso).toBeVisible();
    await expect(page.getByRole("list", { name: "Comandas abertas" }).getByRole("link", { name: /Ana/ })).toBeVisible();
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth),
    ).toBe(true);
    const barra = page.getByRole("navigation").last();
    if (await barra.isVisible()) {
      const a = await aviso.boundingBox();
      const b = await barra.boundingBox();
      if (a && b) {
        expect(a.y + a.height <= b.y || b.y + b.height <= a.y || a.x + a.width <= b.x || b.x + b.width <= a.x).toBe(
          true,
        );
      }
    }

    await semAnimacao(page);
    mkdirSync(capturas, { recursive: true });
    const t = page.viewportSize();
    await page.screenshot({ path: join(capturas, `reconectando-${tema}-${t?.width}x${t?.height}.png`) });

    fluxo.derrubar(false);
    await expect(aviso).toHaveCount(0, { timeout: 10_000 });
  });
}

const provas = join(import.meta.dirname, "..", "e2e-results", "screenshots");

/** The longest of each column, so the table has to give way where it can. */
async function simularNomesLongos(page: Page) {
  await page.route(
    (url) => url.pathname === "/comandas",
    (route) =>
      route.fulfill({
        json: [
          { ...comanda(7, "Aniversário do Beto", 69400), garcomNome: "Garcom de Teste" },
          {
            ...comanda(12, "Confraternização da contabilidade", 1234567),
            garcomNome: "Maria Aparecida dos Santos",
            contaPedidaEm: new Date(Date.now() - 60_000).toISOString(),
            abertaEm: new Date(Date.now() - 155 * 60_000).toISOString(),
          },
        ],
      }),
  );
}

/** The permissions of who closes and receives, on top of the waiter's. */
async function simularQuemFecha(page: Page) {
  await page.route(
    (url) => url.pathname === "/sessao/permissoes",
    (route) =>
      route.fulfill({
        json: {
          permissoes: [
            "comanda:ver",
            "comanda:abrir",
            "comanda:lancar-item",
            "comanda:desfazer-rodada",
            "comanda:fechar",
            "comanda:receber-pagamento",
            "produto:ver",
            "pagamento:ver",
            "pagamento:estornar",
          ],
        },
      }),
  );
}

type Caixa = { x: number; y: number; width: number; height: number } | null;
const seCruzam = (a: Caixa, b: Caixa) =>
  Boolean(a && b && a.x < b.x + b.width && b.x < a.x + a.width && a.y < b.y + b.height && b.y < a.y + a.height);

test.describe("the comandas screens give way instead of cutting or covering (Lote 1 review)", () => {
  test("the table never scrolls sideways and keeps the total and the menu on the screen", async ({ page }) => {
    const largura = page.viewportSize()?.width ?? 0;
    test.skip(largura < 500, "the phone keeps its list");
    await simularApi(page);
    await simularNomesLongos(page);
    for (const w of largura === 820 ? [500, 820, 999] : [1000, 1100, 1280, 1440]) {
      await page.setViewportSize({ width: w, height: 800 });
      await page.goto("/salao?vista=tabela");
      const tabela = page.getByRole("table", { name: "Comandas abertas" });
      await expect(tabela.getByRole("row")).toHaveCount(3);
      const sobra = await page.locator(".cw-tabela .f4-table-scroll").evaluate((el) => el.scrollWidth - el.clientWidth);
      expect(sobra, `sideways scroll at ${w}`).toBe(0);
      await expect(tabela.getByRole("columnheader", { name: /Total/ })).toBeVisible();
      const menu = await page.getByRole("button", { name: "Ações da comanda #12" }).boundingBox();
      expect(menu && menu.x + menu.width <= w).toBe(true);
    }
  });

  test("the header keeps the name apart from the total", async ({ page }) => {
    const largura = page.viewportSize()?.width ?? 0;
    test.skip(largura >= 1000, "phone and tablet header");
    await simularApi(page);
    await simularNomesLongos(page);
    await page.goto("/salao/comanda/c7");
    const nome = page.getByRole("heading", { level: 2, name: "Aniversário do Beto" });
    await expect(nome).toBeVisible();
    const [a, b] = await Promise.all([nome.boundingBox(), page.locator(".cab-total strong").boundingBox()]);
    expect(a && b && b.x - (a.x + a.width) >= 12).toBe(true);
    // The word of the trail leaves its room to the name; the link keeps it as its name.
    await expect(page.getByRole("link", { name: "Comandas" }).last()).toBeVisible();
    expect(a?.width ?? 0).toBeGreaterThan(120);
  });

  for (const tema of ["light", "dark"] as const) {
    test(`a card closes the bill: the window or panel opens with the closing sheet, ${tema}`, async ({ page }) => {
      test.skip((page.viewportSize()?.width ?? 0) < 500, "cards of the tablet and the computer");
      await page.emulateMedia({ colorScheme: tema });
      await simularApi(page);
      await simularQuemFecha(page);
      await simularNomesLongos(page);
      await page.goto("/salao");
      const cartoes = page.getByRole("list", { name: "Comandas abertas" }).getByRole("listitem");
      await expect(cartoes).toHaveCount(2);
      for (const cartao of await cartoes.all()) {
        const fechar = await cartao.getByRole("link", { name: "Fechar conta" }).boundingBox();
        const menu = await cartao.getByRole("button", { name: /^Ações da comanda/ }).boundingBox();
        const bloco = await cartao.boundingBox();
        expect(fechar && bloco && fechar.x >= bloco.x && fechar.y + fechar.height <= bloco.y + bloco.height).toBe(true);
        expect(seCruzam(fechar, menu)).toBe(false);
        for (const texto of await cartao.locator(".cw-valor, .cw-meta, .f4-badge").all()) {
          expect(seCruzam(fechar, await texto.boundingBox())).toBe(false);
        }
      }
      await semAnimacao(page);
      await page.screenshot({
        path: join(provas, `lote1-cartoes-${tema}-${page.viewportSize()?.width ?? 0}.png`),
      });
      const resultado = await new AxeBuilder({ page }).withTags(wcag).analyze();
      expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual(
        [],
      );

      await cartoes.filter({ hasText: "Aniversário" }).getByRole("link", { name: "Fechar conta" }).click();
      const folha = page.getByRole("dialog", { name: /^Fechar/ });
      await expect(folha).toBeVisible();
      await expect(page).toHaveURL(/\/salao\/comanda\/c7$/);
      await semAnimacao(page);
      await page.screenshot({
        path: join(provas, `lote1-fechamento-${tema}-${page.viewportSize()?.width ?? 0}.png`),
      });
      await page.keyboard.press("Escape");
      await expect(folha).toHaveCount(0);
      await expect(page.getByRole("heading", { level: 2, name: "Aniversário do Beto" })).toBeVisible();
      // Asked once: a reload shows the comanda alone.
      await page.reload();
      await expect(page.getByRole("heading", { level: 2, name: "Aniversário do Beto" })).toBeVisible();
      await expect(page.getByRole("dialog", { name: /^Fechar/ })).toHaveCount(0);
    });
  }

  test("on the tablet the undo sits above the foot of the panel, and Filtros opens inside the screen", async ({
    page,
  }) => {
    test.skip(page.viewportSize()?.width !== 820, "tablet project only");
    await simularApi(page);
    await simularQuemFecha(page);
    await page.route(
      (url) => url.pathname === "/comandas/c7/rodadas",
      (route) =>
        route.fulfill({
          status: 201,
          json: { id: "x", comandaId: "c7", enviadaEm: new Date().toISOString(), comandaVersao: 3, itens: [] },
        }),
    );
    for (const w of [500, 820]) {
      await page.setViewportSize({ width: w, height: 1180 });
      await page.goto("/salao/comanda/c7");
      await page.getByRole("button", { name: "Adicionar Chopp 300ml" }).click();
      await page.getByRole("button", { name: "Enviar", exact: true }).click();
      await page.getByRole("button", { name: "Enviar agora" }).click();
      const desfazer = page.getByRole("status").filter({ hasText: "Rodada enviada" });
      await expect(desfazer).toBeVisible();
      await semAnimacao(page);
      await page.screenshot({ path: join(provas, `lote1-desfazer-${w}.png`) });
      const aviso = await desfazer.boundingBox();
      for (const nome of ["Repetir última rodada", "Fechar conta"]) {
        const botao = await page.locator(".comanda-barra").getByRole("button", { name: nome }).boundingBox();
        expect(botao).not.toBeNull();
        expect(seCruzam(aviso, botao), `${nome} at ${w}`).toBe(false);
        expect(aviso && botao && aviso.y + aviso.height <= botao.y).toBe(true);
      }
    }

    await page.getByRole("button", { name: /^Filtros/ }).click();
    const filtros = page.getByRole("dialog", { name: "Filtros" });
    await expect(filtros).toBeVisible();
    const caixa = await filtros.boundingBox();
    expect(caixa && caixa.x >= 0 && caixa.x + caixa.width <= 820).toBe(true);
    // Nothing of the window is under the panel.
    expect(
      await filtros.evaluate((el) => {
        const r = el.getBoundingClientRect();
        return [r.left + 8, r.right - 8].every((x) => el.contains(document.elementFromPoint(x, r.top + 8)));
      }),
    ).toBe(true);
    await page.screenshot({ path: join(provas, "lote1-filtros-820.png") });
  });
});
