import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0236: the day summary and who receives it at the four resolutions, both themes, with axe (strict), no horizontal overflow, no word cut in the middle,
 * and the last card clear of the tab bar. The API is answered inside the browser. `SHOTS_DIR` also writes the screenshots (full page).
 */
test.use({ serviceWorkers: "block" });

const wcag = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const MARINA = "0197e2e0-0000-7000-8000-0000000000b1";
const RAFAEL = "0197e2e0-0000-7000-8000-0000000000b2";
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

const comp = (liquido: number, comandas: number, variacao: number | null) => ({
  liquidoCentavos: liquido,
  comandas,
  ticketMedioCentavos: Math.round(liquido / comandas),
  ...(variacao === null ? {} : { variacaoDoLiquidoPontosBase: variacao }),
});

const completo = (custos: boolean) => ({
  dia: "2026-12-08",
  unidadeId: "u1",
  geradoEm: "2026-12-09T05:00:00Z",
  vendas: {
    liquidoCentavos: 2_500_000,
    comandas: 54,
    ticketMedioCentavos: 46_296,
    semanaAnterior: comp(2_000_000, 40, 2500),
    mediaDeQuatroSemanas: comp(2_700_000, 52, -740),
  },
  formasDePagamento: [
    { metodo: "pix", liquidoCentavos: 1_200_000, pagamentos: 30 },
    { metodo: "credito", liquidoCentavos: 900_000, pagamentos: 18 },
    { metodo: "vale-refeicao", liquidoCentavos: 400_000, pagamentos: 6 },
  ],
  ...(custos
    ? { cmv: { custoCentavos: 780_000, custoCompleto: true, cmvPontosBase: 3120, cmvDaSemanaAnteriorPontosBase: 2980 } }
    : {}),
  caixa: {
    turnos: 2,
    esperadoCentavos: 500_000,
    contadoCentavos: 497_550,
    diferencaCentavos: -2_450,
    diferencasAAprovar: 1,
  },
  estoque: {
    total: 3,
    itens: [
      { nome: "Barril de chopp 50L", unidadeBase: "L", disponivel: 0, limite: 50 },
      { nome: "Limão taiti para caipirinhas e sucos", unidadeBase: "kg", disponivel: 3, limite: 8 },
    ],
  },
});

const DIAS = ["2026-12-08", "2026-12-07", "2026-12-06"];
const VER = ["relatorio:ver-resumo-do-dia", "relatorio:ver-vendas"];
const DONO = [...VER, "relatorio:configurar-resumo-do-dia", "relatorio:ver-custos"];

interface Cenario {
  permissoes: string[];
  resumo?: unknown;
  vazio?: boolean;
  semDia?: boolean;
  lento?: boolean;
  erro?: boolean;
  destinatarios?: unknown[];
}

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
    (u) => u.pathname === "/relatorios/resumo-do-dia",
    async (r) => {
      if (c.lento) {
        await new Promise((res) => setTimeout(res, 5000));
      }

      if (c.erro) {
        return r.fulfill({ status: 500, json: {} });
      }

      if (c.semDia) {
        return r.fulfill({ status: 404, json: { codigo: "nao-encontrado" } });
      }

      return r.fulfill({ json: c.vazio ? { dias: [] } : { dias: DIAS, resumo: c.resumo } });
    },
  );
  await page.route(
    (u) => u.pathname === "/relatorios/resumo-do-dia/destinatarios",
    (r) =>
      c.erro
        ? r.fulfill({ status: 500, json: {} })
        : r.fulfill({
            json: {
              secoes: ["vendas", "formas-de-pagamento", "cmv", "caixa", "estoque-critico"],
              destinatarios: c.destinatarios ?? [],
            },
          }),
  );
  await page.route(
    (u) => u.pathname.startsWith("/relatorios/resumo-do-dia/destinatarios/"),
    (r) =>
      r.request().method() === "DELETE"
        ? r.fulfill({ status: 204, body: "" })
        : r.fulfill({
            json: { contaId: RAFAEL, secoes: ["vendas"], porEmail: false, atualizadoEm: "2026-12-09T12:00:00Z" },
          }),
  );
}

async function conferir(page: Page) {
  expect(
    await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth),
  ).toBeLessThanOrEqual(0);
  // Nothing is clipped inside a card, unless it scrolls on purpose or ends in an ellipsis.
  const cortados = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".res *")]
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
      .map((e) => `${e.tagName}.${e.className}: ${(e.textContent ?? "").slice(0, 30)}`),
  );
  expect(cortados).toEqual([]);
  await semAnimacao(page);
  const r = await new AxeBuilder({ page }).withTags(wcag).analyze();
  expect(r.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

/** No word is cut in the middle: every word of the text on screen is laid out whole (its line count is the same at its natural width). Amounts and badges stay on one line. */
async function semPalavraPartida(page: Page) {
  const partidos = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".res .f4-num, .res .f4-stat-value, .res .f4-badge, .res b, .res dt")]
      .filter((e) => e.getClientRects().length > 1 && !/\s/.test((e.textContent ?? "").trim()))
      .map((e) => e.textContent),
  );
  expect(partidos).toEqual([]);
  const amountsQuebrados = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".res .f4-num, .res .f4-stat-value")]
      .filter((e) => e.getClientRects().length > 1)
      .map((e) => e.textContent),
  );
  expect(amountsQuebrados).toEqual([]);
  // overflow-wrap: anywhere may only break a word that does not fit its own line: no text node is split with room to spare.
  const palavrasCortadas = await page.evaluate(() => {
    const ruins: string[] = [];
    const raiz = document.querySelector(".res");
    if (!raiz) {
      return ruins;
    }

    const andador = document.createTreeWalker(raiz, NodeFilter.SHOW_TEXT);
    for (let no = andador.nextNode(); no; no = andador.nextNode()) {
      const texto = no.textContent ?? "";
      for (const m of texto.matchAll(/\S{4,}/g)) {
        const faixa = document.createRange();
        faixa.setStart(no, m.index ?? 0);
        faixa.setEnd(no, (m.index ?? 0) + m[0].length);
        const linhas = new Set([...faixa.getClientRects()].map((r) => Math.round(r.top)));
        if (linhas.size > 1) {
          ruins.push(m[0]);
        }
      }
    }
    return ruins;
  });
  expect(palavrasCortadas).toEqual([]);
}

/** Scrolled to the end, the last card ends above the tab bar and the bottom of the window. */
async function nadaEscondidoNoFim(page: Page) {
  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
  await page.evaluate(() => document.querySelector("main")?.scrollTo(0, 1e6));
  const sobra = await page.evaluate(() => {
    const ultimo = [...document.querySelectorAll<HTMLElement>(".res > *")].at(-1);
    if (!ultimo) {
      return 0;
    }

    const fundo = ultimo.getBoundingClientRect().bottom;
    const barra = document.querySelector<HTMLElement>(".app-tabbar");
    const limite =
      barra && getComputedStyle(barra).display !== "none" ? barra.getBoundingClientRect().top : window.innerHeight;
    return Math.round(fundo - Math.min(limite, window.innerHeight));
  });
  expect(sobra).toBeLessThanOrEqual(0);
}

async function pequenosAlvos(page: Page) {
  const pequenos = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".res a.f4-btn, .res button, .res select, .res input[type=checkbox]")]
      .filter((e) => {
        const r = e.getBoundingClientRect();
        const alvo = e.closest("label") ?? e;
        const a = alvo.getBoundingClientRect();
        return r.width > 0 && Math.max(r.height, a.height) < 44 && matchMedia("(pointer: coarse)").matches;
      })
      .map((e) => `${e.tagName} ${(e.textContent ?? "").slice(0, 20)}`),
  );
  expect(pequenos).toEqual([]);
}

async function foto(page: Page, nome: string) {
  if (pasta) {
    await semAnimacao(page);
    await page.screenshot({ path: join(pasta, `${nome}.png`), fullPage: true });
  }
}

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

      test("full summary with cost", async ({ page }) => {
        await preparar(page, { permissoes: DONO, resumo: completo(true) });
        await page.goto("/gestao/resumo-do-dia");
        await expect(page.getByRole("region", { name: "Vendas", exact: true })).toBeVisible();
        await expect(page.getByText("7,4% a menos que a média das quatro semanas anteriores.")).toBeVisible();
        await expect(page.getByRole("region", { name: "Custo e CMV" })).toBeVisible();
        await expect(page.getByLabel("Dia do resumo")).toBeVisible();
        await expect(page.getByLabel("Dia do resumo").locator("option:checked")).toHaveText(
          "ter., 8 de dez. (mais recente)",
        );
        await conferir(page);
        await semPalavraPartida(page);
        await pequenosAlvos(page);
        await nadaEscondidoNoFim(page);
        await foto(page, `completo-${tema}-${w}`);
      });

      test("without cost: the section is not drawn, and no zero stands in for it", async ({ page }) => {
        await preparar(page, { permissoes: VER, resumo: completo(false) });
        await page.goto("/gestao/resumo-do-dia");
        await expect(page.getByRole("region", { name: "Vendas", exact: true })).toBeVisible();
        await expect(page.getByText("Custo e CMV")).toHaveCount(0);
        await expect(page.getByRole("link", { name: "Quem recebe" })).toHaveCount(0);
        await conferir(page);
        await foto(page, `sem-custo-${tema}-${w}`);
      });

      test("keyboard focus is visible on the link to who receives it", async ({ page }) => {
        await preparar(page, { permissoes: DONO, resumo: completo(true) });
        await page.goto("/gestao/resumo-do-dia");
        const ver = page.getByRole("link", { name: "Quem recebe" });
        await expect(ver).toBeVisible();
        await ver.focus();
        await page.keyboard.press("Shift+Tab");
        await page.keyboard.press("Tab");
        await expect(ver).toBeFocused();
        expect(
          await ver.evaluate(
            (e) => getComputedStyle(e).outlineStyle !== "none" || getComputedStyle(e).boxShadow !== "none",
          ),
        ).toBe(true);
        await foto(page, `foco-${tema}-${w}`);
      });

      test("empty, no summary for the day, loading, error, no permission and offline", async ({ page }) => {
        await preparar(page, { permissoes: DONO, vazio: true });
        await page.goto("/gestao/resumo-do-dia");
        await expect(page.getByText("Ainda não há resumo do dia.")).toBeVisible();
        await conferir(page);
        await foto(page, `vazio-${tema}-${w}`);

        const semDia = await page.context().newPage();
        await semDia.setViewportSize({ width: w, height: h });
        await semDia.emulateMedia({ colorScheme: tema });
        await preparar(semDia, { permissoes: DONO, semDia: true });
        await semDia.goto("/gestao/resumo-do-dia");
        await expect(semDia.getByText("Este dia não tem resumo.")).toBeVisible();
        await expect(semDia.getByRole("button", { name: "Ver o resumo mais recente" })).toBeVisible();
        await conferir(semDia);
        await foto(semDia, `sem-resumo-do-dia-${tema}-${w}`);
        await semDia.close();

        const lento = await page.context().newPage();
        await lento.setViewportSize({ width: w, height: h });
        await lento.emulateMedia({ colorScheme: tema });
        await preparar(lento, { permissoes: DONO, resumo: completo(true), lento: true });
        await lento.goto("/gestao/resumo-do-dia");
        await expect(lento.getByRole("status", { name: "Carregando o resumo do dia" })).toBeVisible();
        await foto(lento, `carregando-${tema}-${w}`);
        await lento.close();

        const falha = await page.context().newPage();
        await falha.setViewportSize({ width: w, height: h });
        await falha.emulateMedia({ colorScheme: tema });
        await preparar(falha, { permissoes: DONO, erro: true });
        await falha.goto("/gestao/resumo-do-dia");
        await expect(falha.getByText("Não foi possível carregar o resumo do dia.")).toBeVisible();
        await expect(falha.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
        await conferir(falha);
        await foto(falha, `erro-${tema}-${w}`);
        await falha.close();

        const negado = await page.context().newPage();
        await negado.setViewportSize({ width: w, height: h });
        await negado.emulateMedia({ colorScheme: tema });
        await preparar(negado, { permissoes: ["comanda:ver"] });
        await negado.goto("/gestao/resumo-do-dia");
        await expect(negado.getByText("Você não tem permissão para ver o resumo do dia.")).toBeVisible();
        await expect(negado.getByRole("link", { name: "Voltar ao salão" })).toBeVisible();
        await conferir(negado);
        await foto(negado, `sem-permissao-${tema}-${w}`);
        await negado.close();

        const sem = await page.context().newPage();
        await sem.setViewportSize({ width: w, height: h });
        await sem.emulateMedia({ colorScheme: tema });
        await sem.addInitScript(() => Object.defineProperty(navigator, "onLine", { get: () => false }));
        await preparar(sem, { permissoes: DONO, erro: true });
        await sem.goto("/gestao/resumo-do-dia");
        await expect(sem.getByText("Sem conexão. O resumo do dia aparece quando a conexão voltar.")).toBeVisible();
        await conferir(sem);
        await foto(sem, `offline-${tema}-${w}`);
        await sem.close();
      });

      test("recipients: list, add, confirm before removing, empty, error and no permission", async ({ page }) => {
        await preparar(page, {
          permissoes: DONO,
          destinatarios: [
            {
              contaId: MARINA,
              nome: "Marina Lopes",
              secoes: ["vendas", "caixa"],
              porEmail: true,
              atualizadoEm: "2026-12-01T12:00:00Z",
            },
          ],
        });
        await page.goto("/gestao/resumo-do-dia/destinatarios");
        await expect(page.locator(".f4-badge", { hasText: "Também por e-mail" })).toBeVisible();
        await expect(page.getByRole("button", { name: "Adicionar a quem recebe" })).toBeDisabled();
        await conferir(page);
        await semPalavraPartida(page);
        await pequenosAlvos(page);
        await foto(page, `destinatarios-${tema}-${w}`);

        await page.getByRole("button", { name: "Alterar Marina Lopes" }).click();
        await expect(page.getByRole("button", { name: "Salvar alterações" })).toBeEnabled();
        await conferir(page);
        await foto(page, `destinatarios-alterar-${tema}-${w}`);
        await page.getByRole("button", { name: "Cancelar" }).click();

        await page.getByLabel("Pessoa", { exact: true }).selectOption(RAFAEL);
        await page.getByRole("checkbox", { name: "Estoque crítico" }).uncheck();
        await expect(page.getByRole("button", { name: "Adicionar a quem recebe" })).toBeEnabled();
        await conferir(page);
        await foto(page, `destinatarios-editando-${tema}-${w}`);
        await page.getByRole("button", { name: "Adicionar a quem recebe" }).click();
        await expect(page.getByText("Rafael Souza recebe o resumo do dia.")).toBeVisible();

        await page.getByRole("button", { name: "Remover Marina Lopes" }).click();
        await expect(page.getByText("Quem não está na lista recebe tudo o que as permissões permitem.")).toBeVisible();
        await conferir(page);
        await foto(page, `destinatarios-confirmar-${tema}-${w}`);
        await page.getByRole("button", { name: "Confirmar remoção" }).click();
        await expect(page.getByText("Marina Lopes não recebe mais o resumo do dia.")).toBeVisible();
        await nadaEscondidoNoFim(page);

        const vazio = await page.context().newPage();
        await vazio.setViewportSize({ width: w, height: h });
        await vazio.emulateMedia({ colorScheme: tema });
        await preparar(vazio, { permissoes: DONO });
        await vazio.goto("/gestao/resumo-do-dia/destinatarios");
        await expect(vazio.getByText("Ninguém foi escolhido ainda.")).toBeVisible();
        await conferir(vazio);
        await foto(vazio, `destinatarios-vazio-${tema}-${w}`);
        await vazio.close();

        const falha = await page.context().newPage();
        await falha.setViewportSize({ width: w, height: h });
        await falha.emulateMedia({ colorScheme: tema });
        await preparar(falha, { permissoes: DONO, erro: true });
        await falha.goto("/gestao/resumo-do-dia/destinatarios");
        await expect(falha.getByText("Não foi possível carregar quem recebe o resumo.")).toBeVisible();
        await conferir(falha);
        await foto(falha, `destinatarios-erro-${tema}-${w}`);
        await falha.close();

        const negado = await page.context().newPage();
        await negado.setViewportSize({ width: w, height: h });
        await negado.emulateMedia({ colorScheme: tema });
        await preparar(negado, { permissoes: VER });
        await negado.goto("/gestao/resumo-do-dia/destinatarios");
        await expect(
          negado.getByText("Você não tem permissão para escolher quem recebe o resumo do dia."),
        ).toBeVisible();
        await expect(negado.getByRole("link", { name: "Ver o resumo" })).toHaveCount(1);
        await conferir(negado);
        await foto(negado, `destinatarios-sem-permissao-${tema}-${w}`);
        await negado.close();
      });
    });
  }
}
