import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Locator, type Page, type Route, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0150: store credit and vouchers inside /gestao/clientes on the computer (1440x900), the tablet (820x1180) and the phones (390x844 and 360x740), light and dark. The API is answered inside the browser (no
 * backend); the answers below stand in for the server only to the extent the screen needs. It sets its own viewports, so it runs in one project only.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=clientes&ltab=fiado.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

const shots = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-05-gestao-web-e-telas", "shots", "F4-0150");
const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

const GERENTE = [
  "comanda:ver",
  "pagamento:ver",
  "cliente:ver",
  "cliente:cadastrar",
  "cliente:editar",
  "cliente:ver-dados-pessoais",
  "cliente:anonimizar",
  "cliente:vincular",
  "fiado:ver",
  "fiado:definir-limite",
  "fiado:receber",
  "voucher:ver",
  "voucher:emitir",
];
const CAIXA = ["pagamento:ver", "cliente:ver", "fiado:ver", "fiado:receber", "voucher:ver"];

const maria = {
  id: "k1",
  nome: "Dona Maria",
  telefone: "31998712204",
  email: "maria.souza@email.com",
  documento: "41287069015",
  dadosMascarados: false,
  consentimento: {
    concedido: true,
    quando: "2026-11-20T12:00:00Z",
    finalidade: "atendimento",
    versaoDoTexto: "1",
    registradoPor: "conta-1",
    revogadoEm: null as string | null,
  },
  estado: "ativo",
  criadoEm: "2026-11-20T12:00:00Z",
};
const retirado = { ...maria, consentimento: { ...maria.consentimento, revogadoEm: "2026-11-25T12:00:00Z" } };

const devedor = (clienteId: string, nome: string, limiteCentavos: number, dividaCentavos: number) => ({
  clienteId,
  nome,
  limiteCentavos,
  dividaCentavos,
  disponivelCentavos: Math.max(0, limiteCentavos - dividaCentavos),
});
// A long name and large amounts: the widths that break first.
const DEVEDORES = [
  devedor("k7", "Tec Vale Comércio de Alimentos Ltda.", 100_000_000, 12_548_000),
  devedor("k3", "Bruno (balcão)", 15_000, 18_000),
  devedor("k1", "Dona Maria", 30_000, 12_000),
  devedor("k5", "Carlos Eduardo Lima", 30_000, 0),
];

const lancamento = (id: string, tipo: string, valor: number, apos: number, metodoNome: string | null = null) => ({
  id,
  unidadeId: "u1",
  tipo,
  valorCentavos: valor,
  dividaAposCentavos: apos,
  comandaId: null,
  pagamentoId: null,
  turnoId: null,
  metodoNome,
  operadorId: "conta-1",
  registradoEm: `2026-11-2${id.slice(1)}T21:30:00Z`,
});
const conta = (
  limiteCentavos = 30_000,
  dividaCentavos = 12_000,
  lancamentos = [
    lancamento("l7", "estorno", -2000, 12_000),
    lancamento("l5", "recebimento", -3000, 14_000, "Pix"),
    lancamento("l3", "venda", 17_000, 17_000),
  ],
) => ({
  clienteId: "k1",
  limiteCentavos,
  dividaCentavos,
  disponivelCentavos: Math.max(0, limiteCentavos - dividaCentavos),
  lancamentos,
});

const metodo = (id: string, chave: string, nome: string, ordem: number) => ({
  id,
  chave,
  nome,
  dinheiro: chave === "dinheiro",
  ativo: true,
  ordem,
});
const METODOS = [
  metodo("m1", "dinheiro", "Dinheiro", 1),
  metodo("m2", "credito", "Crédito", 2),
  metodo("m3", "debito", "Débito", 3),
  metodo("m4", "pix", "Pix", 4),
  metodo("m5", "vale-refeicao", "Vale-refeição", 5),
  metodo("m6", "conta-credito", "Fiado", 6),
];

const voucher = (id: string, saldoCentavos: number, extra: Record<string, unknown> = {}) => ({
  id,
  clienteId: "k1",
  unidadeId: "u1",
  emitidoCentavos: 5000,
  saldoCentavos,
  validade: null as string | null,
  vencido: false,
  motivo: "Aniversário da cliente",
  emitidoPor: "conta-1",
  emitidoEm: "2026-11-20T12:00:00Z",
  ...extra,
});
const VOUCHERS = [
  voucher("v1", 0, { motivo: "Troca de prato" }),
  voucher("v2", 900, { validade: "2026-11-01", vencido: true }),
  voucher("v3", 1500, { validade: "2026-12-31", motivo: "Cortesia pela espera no sábado à noite" }),
  voucher("v4", 5000),
];

type Resposta = { status?: number; json?: unknown } | "pendente" | "sem-rede";

/** `respostas` is keyed by "METHOD /path" and wins over the defaults below; a test may change it while the page is open. */
async function simular(page: Page, respostas: Record<string, Resposta> = {}, permissoes = GERENTE) {
  const padrao: Record<string, Resposta> = {
    "GET /sessao/permissoes": { json: { permissoes } },
    "GET /clientes": { json: [maria] },
    "GET /clientes/k1": { json: maria },
    "GET /clientes/fiado": { json: DEVEDORES },
    "GET /clientes/k1/fiado": { json: conta() },
    "GET /clientes/k1/vouchers": { json: VOUCHERS },
    "GET /pagamentos/metodos": { json: METODOS },
  };
  await page.route(
    (url) => /^\/(clientes|pagamentos)(\/|$)/.test(url.pathname) || url.pathname === "/sessao/permissoes",
    (route: Route) => {
      const chave = `${route.request().method()} ${new URL(route.request().url()).pathname}`;
      const resposta = respostas[chave] ?? padrao[chave] ?? { status: 404, json: { codigo: "nao-encontrado" } };
      if (resposta === "pendente") {
        return new Promise<void>(() => undefined);
      }

      return resposta === "sem-rede" ? route.abort() : route.fulfill(resposta);
    },
  );
  return respostas;
}

async function axe(page: Page) {
  const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
  expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

/** No window runs past the screen: the buttons at its foot are there without scrolling anything. */
async function rodapesNaTela(page: Page) {
  for (const rodape of await page.locator(".f4-sheet-footer").all()) {
    await expect(rodape).toBeInViewport({ ratio: 0.99 });
  }
}

/** Scrolls the record to its end: the last row is reached and ends inside the window, above the pinned footer where there is one (the phone). */
async function ateOFim(janela: Locator) {
  // The phone scrolls the sheet; from 500px only the body of the record scrolls.
  for (const rolagem of [janela, janela.locator(".f4-sheet-body")]) {
    await rolagem.evaluate((e) => e.scrollTo(0, e.scrollHeight));
  }

  const ultima = janela.getByRole("listitem").last();
  await expect(ultima).toBeInViewport({ ratio: 0.99 });
  const rodape = janela.locator(".f4-sheet-footer");
  const temRodape = (await rodape.count()) > 0;
  const [linha, limite] = await Promise.all([ultima.boundingBox(), (temRodape ? rodape : janela).boundingBox()]);
  const fim = (limite?.y ?? 0) + (temRodape ? 0 : (limite?.height ?? 0));
  expect((linha?.y ?? 0) + (linha?.height ?? 0)).toBeLessThanOrEqual(fim + 1);
}

/** Nothing is cut or scrolls sideways: not the page, not a table, not a tab list, not the window on top. */
async function semCorteLateral(page: Page) {
  const sobras = await page.evaluate(() =>
    [
      document.documentElement,
      ...document.querySelectorAll('[role="dialog"], [role="tablist"], .f4-sheet-body, .f4-table-scroll'),
    ]
      .map((e) => e.scrollWidth - e.clientWidth)
      .filter((sobra) => sobra > 0),
  );
  expect(sobras).toEqual([]);
}

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`fiado ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho });
      const celular = tamanho.width < 500;
      const erros: string[] = [];

      test.afterEach(() => {
        expect(erros.splice(0)).toEqual([]);
      });

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        // The browser job has a 20 minute limit: CI runs the computer in light; every size and theme runs locally or with `CAPTURAS=1`.
        const amostra = tamanho.width === 1440 && tema === "light";
        test.skip(!!process.env["CI"] && !process.env["CAPTURAS"] && !amostra, "full matrix: set CAPTURAS=1");
        // The console stays clean; the browser's own line about a refused or lost request is what these states are made of.
        page.on("pageerror", (e) => erros.push(e.message));
        page.on("console", (m) => {
          if (m.type() === "error" && !m.text().startsWith("Failed to load resource")) {
            erros.push(m.text());
          }
        });
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
      });

      const fotografar = async (page: Page, nome: string) => {
        mkdirSync(shots, { recursive: true });
        await semAnimacao(page);
        await page.screenshot({ path: join(shots, `${nome}-${tema}-${tamanho.width}x${tamanho.height}.png`) });
        await semCorteLateral(page);
        await rodapesNaTela(page);
        await axe(page);
      };
      const naLista = async (page: Page, respostas: Record<string, Resposta> = {}, permissoes = GERENTE) => {
        await simular(page, respostas, permissoes);
        await page.goto("/gestao/clientes?ltab=fiado");
      };
      const naFicha = async (page: Page, respostas: Record<string, Resposta> = {}, permissoes = GERENTE) => {
        await simular(page, respostas, permissoes);
        await page.goto("/gestao/clientes?cliente=k1&ktab=fiado");
        return page.getByRole("dialog", { name: "Dona Maria" });
      };

      test("lists who owes, searches and opens the record", async ({ page }) => {
        await naLista(page);
        await expect(page.getByLabel("Resumo do fiado")).toBeVisible();
        await fotografar(page, "lista");
        if (!celular) {
          // The name keeps room beside the money: a short one stays on one line.
          const linha = page.getByRole("row", { name: /Dona Maria/ });
          expect((await linha.getByRole("cell").first().boundingBox())?.width).toBeGreaterThanOrEqual(200);
          expect((await linha.getByRole("link").boundingBox())?.height).toBeLessThanOrEqual(45);
        }

        const busca = page.getByRole("searchbox", { name: "Buscar cliente com fiado" });
        await busca.fill("xyz");
        await expect(page.getByText("Nada com “xyz” no fiado.")).toBeVisible();
        await fotografar(page, "lista-busca-vazia");
        await page.getByRole("button", { name: "Limpar busca" }).click();

        const abrir = page.getByRole("link", { name: /Dona Maria/ });
        await abrir.hover();
        await fotografar(page, "lista-hover");
        await busca.focus();
        await page.keyboard.press("Tab");
        await fotografar(page, "lista-foco");
        await abrir.click();
        await expect(page.getByRole("dialog", { name: "Dona Maria" }).getByLabel("Saldo do fiado")).toBeVisible();
        await fotografar(page, "ficha");
      });

      test("keeps the tabs of the record in one row, with the focus ring whole", async ({ page }) => {
        const ficha = await naFicha(page);
        await expect(ficha.getByLabel("Saldo do fiado")).toBeVisible();
        const abas = ficha.getByRole("tab");
        await expect(abas).toHaveText(["Comandas", "Fiado", "Vouchers", "Cadastro", "Privacidade"]);
        const alturas = await abas.evaluateAll((els) => els.map((e) => Math.round(e.getBoundingClientRect().top)));
        expect(new Set(alturas).size).toBe(1);
        await ficha.getByRole("tab", { name: "Fiado" }).focus();
        for (const [tecla, aba] of [
          ["End", "Privacidade"],
          ["Home", "Comandas"],
        ] as const) {
          await page.keyboard.press(tecla);
          const focada = ficha.getByRole("tab", { name: aba });
          await expect(focada).toBeFocused();
          await expect(focada).toBeInViewport({ ratio: 1 });
          // Drawn inside the tab, so the list that scrolls cannot cut it.
          await expect(focada).toHaveCSS("outline-offset", "-3px");
          await fotografar(page, `ficha-foco-aba-${aba.toLowerCase()}`);
        }
      });

      test("marks who owes on the registrations, with the total and the filter from 500px", async ({ page }) => {
        await simular(page);
        await page.goto("/gestao/clientes");
        await expect(page.getByRole("link", { name: /Dona Maria/ })).toBeVisible();
        await expect(page.getByText("Fiado R$ 120,00")).toBeVisible();
        if (!celular) {
          await expect(page.getByRole("region", { name: "Resumo" })).toContainText("R$ 125.780,00");
          await page.getByRole("button", { name: "Com fiado em aberto 1" }).click();
        }

        await fotografar(page, "cadastros-devendo");
      });

      test("receives a debt from the list", async ({ page }) => {
        test.skip(celular, "on the phone the card opens the record, where the receipt is");
        const respostas = await simular(page, {}, CAIXA);
        await page.goto("/gestao/clientes?ltab=fiado");
        await page.getByRole("button", { name: "Receber de Dona Maria" }).click();
        const janela = page.getByRole("dialog", { name: "Receber fiado · Dona Maria" });
        await janela.getByLabel("Forma de pagamento").selectOption({ label: "Pix" });
        await fotografar(page, "lista-receber");
        respostas["GET /clientes/fiado"] = { json: [devedor("k1", "Dona Maria", 30_000, 0)] };
        respostas["POST /clientes/k1/fiado/recebimentos"] = {
          status: 201,
          json: { lancamento: lancamento("l8", "recebimento", -12_000, 0, "Pix"), conta: conta(30_000, 0) },
        };
        await janela.getByRole("button", { name: "Registrar recebimento" }).click();
        await expect(page.getByText("Recebido R$ 120,00 de Dona Maria. Fiado quitado.")).toBeVisible();
        await fotografar(page, "lista-recebido");
      });

      for (const [nome, resposta, texto] of [
        ["lista-vazia", { json: [] }, /Nenhum cliente com fiado/],
        ["lista-erro", { status: 500 }, "Não foi possível carregar o fiado."],
        ["lista-sem-permissao", { status: 403 }, "Você não tem permissão para isso."],
      ] as const) {
        test(`list state: ${nome}`, async ({ page }) => {
          await naLista(page, { "GET /clientes/fiado": resposta });
          await expect(page.getByText(texto)).toBeVisible({ timeout: 20_000 });
          await fotografar(page, nome);
        });
      }

      test("list state: loading", async ({ page }) => {
        await naLista(page, { "GET /clientes/fiado": "pendente" });
        await expect(page.getByRole("status", { name: "Carregando o fiado" })).toBeVisible();
        await fotografar(page, "lista-carregando");
      });

      test("receives on the record: choice, refusals, waiting and success", async ({ page }) => {
        const respostas: Record<string, Resposta> = {};
        const ficha = await naFicha(page, respostas);
        await ficha.getByRole("button", { name: "Receber pagamento" }).click();
        const janela = page.getByRole("dialog", { name: "Receber fiado · Dona Maria" });
        await expect(janela.getByLabel("Forma de pagamento")).toBeVisible();
        await fotografar(page, "receber");
        await janela.getByLabel("Valor recebido").fill("99999");
        await expect(janela.getByText(/O valor passa do que está em aberto/)).toBeVisible();
        await fotografar(page, "receber-excede");
        await janela.getByLabel("Valor recebido").fill("5000");
        await janela.getByLabel("Forma de pagamento").selectOption({ label: "Dinheiro" });
        const registrar = janela.getByRole("button", { name: "Registrar recebimento" });

        respostas["POST /clientes/k1/fiado/recebimentos"] = { status: 409, json: { codigo: "caixa-fechado" } };
        await registrar.click();
        const alerta = janela.getByRole("alert");
        await expect(alerta).toContainText("Abra o caixa para receber.");
        await expect(alerta).toBeInViewport({ ratio: 1 });
        await fotografar(page, "receber-caixa-fechado");

        respostas["POST /clientes/k1/fiado/recebimentos"] = "sem-rede";
        await registrar.click();
        await expect(alerta).toContainText("não é gravado duas vezes");
        await expect(alerta).toBeInViewport({ ratio: 1 });
        await fotografar(page, "receber-sem-resposta");

        respostas["POST /clientes/k1/fiado/recebimentos"] = {
          status: 201,
          json: { lancamento: lancamento("l8", "recebimento", -5000, 7000, "Dinheiro"), conta: conta(30_000, 7000) },
        };
        respostas["GET /clientes/k1/fiado"] = { json: conta(30_000, 7000) };
        await registrar.click();
        await expect(ficha.getByText("Recebido R$ 50,00 de Dona Maria. Restam R$ 70,00.")).toBeVisible();
        await fotografar(page, "recebido");
      });

      test("receipt state: waiting for the answer", async ({ page }) => {
        const ficha = await naFicha(page, { "POST /clientes/k1/fiado/recebimentos": "pendente" });
        await ficha.getByRole("button", { name: "Receber pagamento" }).click();
        const janela = page.getByRole("dialog", { name: "Receber fiado · Dona Maria" });
        await janela.getByLabel("Forma de pagamento").selectOption({ label: "Pix" });
        await janela.getByRole("button", { name: "Registrar recebimento" }).click();
        await expect(janela).toHaveAttribute("aria-busy", "true");
        await fotografar(page, "receber-enviando");
      });

      for (const [nome, resposta, texto] of [
        ["receber-metodos-carregando", "pendente", null],
        ["receber-metodos-erro", { status: 500 }, "Não foi possível carregar as formas de pagamento."],
        ["receber-sem-metodo", { json: [] }, "Nenhuma forma de pagamento ativa."],
      ] as const) {
        test(`receipt state: ${nome}`, async ({ page }) => {
          const ficha = await naFicha(page, { "GET /pagamentos/metodos": resposta });
          await ficha.getByRole("button", { name: "Receber pagamento" }).click();
          const janela = page.getByRole("dialog", { name: "Receber fiado · Dona Maria" });
          await expect(
            texto ? janela.getByText(texto) : janela.getByRole("status", { name: /formas de pagamento/ }),
          ).toBeVisible({ timeout: 20_000 });
          await fotografar(page, nome);
        });
      }

      test("changes the limit: window, refusal and the warning of a debt over it", async ({ page }) => {
        const respostas: Record<string, Resposta> = {};
        const ficha = await naFicha(page, respostas);
        await ficha.getByRole("button", { name: "Alterar limite" }).click();
        const janela = page.getByRole("dialog", { name: "Alterar limite · Dona Maria" });
        await janela.getByLabel("Novo limite").fill("5000");
        await fotografar(page, "limite");
        respostas["PUT /clientes/k1/fiado/limite"] = { status: 403 };
        await janela.getByRole("button", { name: "Salvar limite" }).click();
        await expect(janela.getByRole("alert")).toContainText("Você não tem permissão para isso.");
        await fotografar(page, "limite-recusado");
        respostas["PUT /clientes/k1/fiado/limite"] = { json: conta(5000, 12_000) };
        respostas["GET /clientes/k1/fiado"] = { json: conta(5000, 12_000) };
        await janela.getByRole("button", { name: "Salvar limite" }).click();
        await expect(ficha.getByText("Limite do fiado: R$ 50,00.")).toBeVisible();
        await fotografar(page, "acima-do-limite");
        await ateOFim(ficha);
        await fotografar(page, "extrato");
      });

      test("releases the first limit", async ({ page }) => {
        const ficha = await naFicha(page, { "GET /clientes/k1/fiado": { json: conta(0, 0, []) } });
        await expect(ficha.getByText("Fiado não liberado")).toBeVisible();
        await fotografar(page, "nao-liberado");
        await ficha.getByRole("button", { name: "Liberar fiado" }).click();
        const janela = page.getByRole("dialog", { name: "Liberar fiado · Dona Maria" });
        await janela.getByRole("button", { name: "Liberar fiado" }).click();
        await expect(janela.getByText("Informe o limite.")).toBeVisible();
        await fotografar(page, "liberar");
      });

      test("record state: the cashier, who does not set the limit", async ({ page }) => {
        const ficha = await naFicha(page, {}, CAIXA);
        await expect(ficha.getByRole("button", { name: "Receber pagamento" })).toBeVisible();
        await expect(ficha.getByRole("button", { name: "Alterar limite" })).toHaveCount(0);
        await fotografar(page, "ficha-caixa");
      });

      test("record state: consent withdrawn", async ({ page }) => {
        const ficha = await naFicha(page, { "GET /clientes/k1": { json: retirado } });
        await expect(ficha.getByText(/A dívida ainda pode ser recebida/)).toBeVisible();
        await fotografar(page, "ficha-sem-consentimento");
        await ficha.getByRole("tab", { name: "Vouchers" }).click();
        await expect(ficha.getByText("Sem consentimento vigente, o cliente não recebe voucher.")).toBeVisible();
        await fotografar(page, "vouchers-sem-consentimento");
      });

      for (const [nome, resposta, texto] of [
        ["ficha-erro", { status: 500 }, "Não foi possível carregar o fiado."],
        ["ficha-sem-permissao", { status: 403 }, "Você não tem permissão para isso."],
        ["ficha-carregando", "pendente", null],
      ] as const) {
        test(`record state: ${nome}`, async ({ page }) => {
          const ficha = await naFicha(page, { "GET /clientes/k1/fiado": resposta });
          await expect(
            texto ? ficha.getByText(texto) : ficha.getByRole("status", { name: "Carregando o fiado" }),
          ).toBeVisible({ timeout: 20_000 });
          await fotografar(page, nome);
        });
      }

      test("refuses to anonymize who owes", async ({ page }) => {
        await simular(page, {
          "POST /clientes/k1/anonimizar": { status: 409, json: { codigo: "fiado-em-aberto" } },
        });
        await page.goto("/gestao/clientes?cliente=k1");
        const ficha = page.getByRole("dialog", { name: "Dona Maria" });
        await ficha.getByRole("tab", { name: "Privacidade" }).click();
        await ficha.getByRole("button", { name: "Anonimizar cliente" }).click();
        await page.getByRole("button", { name: "Confirmar anonimização" }).click();
        const aviso = ficha.getByText("Quite o fiado antes de anonimizar.");
        await aviso.scrollIntoViewIfNeeded();
        await fotografar(page, "anonimizar-com-divida");
      });

      test("lists and issues vouchers", async ({ page }) => {
        const respostas = await simular(page);
        await page.goto("/gestao/clientes?cliente=k1");
        const ficha = page.getByRole("dialog", { name: "Dona Maria" });
        await ficha.getByRole("tab", { name: "Vouchers" }).click();
        await expect(ficha.getByRole("list", { name: "Vouchers" })).toBeVisible();
        await fotografar(page, "vouchers");
        await ateOFim(ficha);
        await fotografar(page, "vouchers-fim");

        await ficha.getByRole("button", { name: "Emitir voucher" }).click();
        const janela = page.getByRole("dialog", { name: "Emitir voucher · Dona Maria" });
        await fotografar(page, "emitir");
        const emitir = janela.getByRole("button", { name: "Emitir voucher" });
        await emitir.click();
        await expect(janela.getByText("Diga o motivo.")).toBeVisible();
        await fotografar(page, "emitir-incompleto");
        await janela.getByLabel("Valor").fill("5000");
        await janela.getByLabel("Validade (opcional)").fill("2026-01-01");
        await janela.getByLabel("Motivo").fill("Cortesia da casa");
        respostas["POST /clientes/k1/vouchers"] = { status: 400, json: { codigo: "validade-passada" } };
        await emitir.click();
        const alerta = janela.getByRole("alert");
        await expect(alerta).toContainText("A validade não pode ser anterior a hoje.");
        await expect(alerta).toBeInViewport({ ratio: 1 });
        await fotografar(page, "emitir-validade-passada");
        const novo = voucher("v5", 5000, { motivo: "Cortesia da casa", validade: "2026-12-31" });
        respostas["POST /clientes/k1/vouchers"] = { status: 201, json: novo };
        respostas["GET /clientes/k1/vouchers"] = { json: [...VOUCHERS, novo] };
        await janela.getByLabel("Validade (opcional)").fill("2026-12-31");
        await emitir.click();
        await expect(ficha.getByText("Voucher de R$ 50,00 emitido.")).toBeVisible();
        await ficha.getByText("Voucher de R$ 50,00 emitido.").scrollIntoViewIfNeeded();
        await fotografar(page, "emitido");
      });

      for (const [nome, resposta, texto] of [
        ["vouchers-vazio", { json: [] }, "Nenhum voucher para este cliente."],
        ["vouchers-erro", { status: 500 }, "Não foi possível carregar os vouchers."],
        ["vouchers-sem-permissao", { status: 403 }, "Você não tem permissão para isso."],
        ["vouchers-carregando", "pendente", null],
      ] as const) {
        test(`voucher state: ${nome}`, async ({ page }) => {
          await simular(page, { "GET /clientes/k1/vouchers": resposta });
          await page.goto("/gestao/clientes?cliente=k1");
          const ficha = page.getByRole("dialog", { name: "Dona Maria" });
          await ficha.getByRole("tab", { name: "Vouchers" }).click();
          await expect(
            texto ? ficha.getByText(texto) : ficha.getByRole("status", { name: "Carregando os vouchers" }),
          ).toBeVisible({ timeout: 20_000 });
          if (nome === "vouchers-sem-permissao") {
            await expect(ficha.getByRole("button", { name: "Emitir voucher" })).toHaveCount(0);
          }

          await fotografar(page, nome);
        });
      }
    });
  }
}
