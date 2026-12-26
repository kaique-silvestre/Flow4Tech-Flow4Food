import { mkdirSync } from "node:fs";
import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { cabecalhoDoCelularEmOrdem, semAnimacao, simularApi } from "./api-simulada";
import { alvosMenoresQue44, axe, permitir, type Resposta, responder, semRolagemLateral } from "./capturas";

/**
 * F4-0223: bills to pay at /gestao/financeiro, computer, tablet and phones, light and dark, the API answered inside the browser (axe strict in every state).
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=financeiro&ntab=pagar. The pictures go to .scratch/S-07-paridade-minima/shots/F4-0223/.
 * It sets its own viewports, so it runs in one project only; in CI it runs only on demand (`CAPTURAS=1`).
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Conta = components["schemas"]["ContaAPagarDto"];

/** Friday, 27 November 2026, 18:30 in São Paulo: the dates below are relative to it. */
const AGORA = new Date("2026-11-27T18:30:00-03:00");

const conta = (extra: Partial<Conta>): Conta => ({
  id: "c1",
  grupoId: "g1",
  parcela: 1,
  parcelas: 1,
  tipo: "avulsa",
  descricao: "Conta de energia · Cemig",
  categoriaId: "k1",
  categoria: "Energia",
  valorCentavos: 124000,
  pagoCentavos: 0,
  saldoCentavos: 124000,
  venceEm: "2026-11-27",
  situacao: "aberta",
  versao: 1,
  motivoDoCancelamento: null,
  ...extra,
});

const CONTAS: Conta[] = [
  conta({
    id: "c2",
    descricao: "Boleto Ambev com um nome de fornecedor bem comprido para quebrar a linha",
    categoriaId: "k2",
    categoria: "Insumos",
    valorCentavos: 421000,
    saldoCentavos: 421000,
    venceEm: "2026-11-25",
    situacao: "atrasada",
  }),
  conta({}),
  conta({
    id: "c4",
    descricao: "Aluguel do ponto",
    categoriaId: "k3",
    categoria: "Aluguel",
    valorCentavos: 650000,
    saldoCentavos: 650000,
    venceEm: "2026-12-10",
    grupoId: "g4",
    tipo: "mensal",
  }),
  conta({
    id: "c5",
    descricao: "Freezer da cozinha",
    categoriaId: "k4",
    categoria: "Manutenção",
    valorCentavos: 100000,
    pagoCentavos: 33334,
    saldoCentavos: 66666,
    venceEm: "2026-12-05",
    parcela: 2,
    parcelas: 3,
    grupoId: "g5",
    tipo: "parcelada",
  }),
  conta({
    id: "c6",
    descricao: "Internet e telefone",
    categoriaId: "k5",
    categoria: "Outros",
    valorCentavos: 28990,
    pagoCentavos: 28990,
    saldoCentavos: 0,
    venceEm: "2026-11-22",
    situacao: "paga",
  }),
  conta({
    id: "c7",
    descricao: "Imposto lançado em duplicidade",
    categoriaId: "k6",
    categoria: "Impostos",
    valorCentavos: 87000,
    saldoCentavos: 0,
    venceEm: "2026-11-20",
    situacao: "cancelada",
    motivoDoCancelamento: "lançada em duplicidade",
  }),
];
const totais = (contas: Conta[]) => ({
  quantidade: contas.length,
  valorCentavos: contas.reduce((s, c) => s + Number(c.valorCentavos), 0),
  pagoCentavos: contas.reduce((s, c) => s + Number(c.pagoCentavos), 0),
  saldoCentavos: contas.reduce((s, c) => s + Number(c.saldoCentavos), 0),
  atrasadoCentavos: contas.filter((c) => c.situacao === "atrasada").reduce((s, c) => s + Number(c.saldoCentavos), 0),
});
const CATEGORIAS: components["schemas"]["CategoriaDeDespesaDto"][] = [
  { id: "k1", nome: "Energia", ativo: true, tipo: "despesa", grupo: "outras" },
  { id: "k2", nome: "Insumos", ativo: true, tipo: "despesa", grupo: "outras" },
  { id: "k3", nome: "Aluguel", ativo: true, tipo: "despesa", grupo: "outras" },
  { id: "k4", nome: "Manutenção", ativo: true, tipo: "despesa", grupo: "outras" },
  { id: "k5", nome: "Outros", ativo: true, tipo: "despesa", grupo: "outras" },
  { id: "k6", nome: "Impostos", ativo: true, tipo: "despesa", grupo: "outras" },
  { id: "k7", nome: "Pessoal (antiga)", ativo: false, tipo: "despesa", grupo: "outras" },
];
const DETALHE = {
  conta: CONTAS[3] as Conta,
  pagamentos: [
    {
      id: "p2",
      valorCentavos: 33334,
      metodo: "pix",
      pagoEm: "2026-11-26",
      quem: "Helena Prado",
      quando: "2026-11-26T15:00:00Z",
      estorno: null,
    },
    {
      id: "p1",
      valorCentavos: 10000,
      metodo: "dinheiro",
      pagoEm: "2026-11-24",
      quem: "Helena Prado",
      quando: "2026-11-24T15:00:00Z",
      estorno: { quem: "Rui Alves", quando: "2026-11-25T12:00:00Z", motivo: "valor digitado errado" },
    },
  ],
  anexos: [
    {
      id: "a1",
      nome: "boleto-freezer-parcela-2.pdf",
      tipo: "application/pdf",
      tamanho: 84000,
      quando: "2026-11-20T12:00:00Z",
    },
  ],
};

const LEITURA = ["comanda:ver", "conta-pagar:ver"];
const FINANCEIRO = [
  ...LEITURA,
  "conta-pagar:criar",
  "conta-pagar:editar",
  "conta-pagar:pagar",
  "conta-pagar:estornar",
  "conta-pagar:cancelar",
  "financeiro:categoria-gerenciar",
];

interface Cenario {
  contas?: Resposta;
  categorias?: Resposta;
  /** What the write routes answer (the refusal shown inside the window). */
  escrita?: Resposta;
}

async function simular(page: Page, c: Cenario = {}) {
  await page.route(
    (url) => url.pathname.startsWith("/financeiro/"),
    (route) => {
      const { pathname } = new URL(route.request().url());
      if (route.request().method() !== "GET") {
        return responder(route, c.escrita ?? { status: 409, json: { codigo: "acima-do-saldo" } });
      }

      if (pathname === "/financeiro/categorias") {
        return responder(route, c.categorias ?? { json: CATEGORIAS });
      }

      if (pathname === "/financeiro/contas-financeiras") {
        return responder(route, {
          json: [
            {
              id: "f1",
              nome: "Caixa da loja",
              tipo: "caixa",
              ativa: true,
              daOrganizacao: false,
              saldoInicialCentavos: 0,
              saldoInicialEm: "2026-01-01",
              saldoCentavos: 100000,
            },
          ],
        });
      }

      if (pathname === "/financeiro/contas-a-pagar") {
        return responder(route, c.contas ?? { json: { contas: CONTAS, totais: totais(CONTAS) } });
      }

      // The bill asked for, with the payments only the installment has.
      const id = pathname.split("/")[3];
      const achada = CONTAS.find((x) => x.id === id) ?? CONTAS[0];
      return responder(route, { json: id === "c5" ? DETALHE : { conta: achada, pagamentos: [], anexos: [] } });
    },
  );
}

const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;
const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-07-paridade-minima", "shots", "F4-0223");

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`financeiro ${tamanho.width}, ${tema}`, () => {
      test.use({
        viewport: tamanho,
        locale: "pt-BR",
        timezoneId: "America/Sao_Paulo",
        ...(tamanho.width < 1000 ? { hasTouch: true } : {}),
      });

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        test.skip(!!process.env["CI"] && !process.env["CAPTURAS"], "capture run: set CAPTURAS=1");
        await page.clock.setFixedTime(AGORA);
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
      });

      const foto = async (page: Page, nome: string) => {
        await semAnimacao(page);
        mkdirSync(pasta, { recursive: true });
        await page.screenshot({ path: join(pasta, `${nome}-${tema}-${tamanho.width}x${tamanho.height}.png`) });
        await semRolagemLateral(page);
        await axe(page);
      };

      test("list, bill, pay, new bill, cancel and categories", async ({ page }) => {
        await permitir(page, FINANCEIRO);
        await simular(page);
        await page.goto("/gestao/financeiro");
        await expect(page.getByText("Aluguel do ponto").first()).toBeVisible();
        if (tamanho.width < 500) {
          await cabecalhoDoCelularEmOrdem(page, "Financeiro", ".f4-page-header-actions");
        }
        if (tamanho.width >= 500) {
          // The actions stay reachable: the table never scrolls sideways inside its card.
          const sobra = await page.locator(".f4-table-scroll").evaluate((e) => e.scrollWidth - e.clientWidth);
          expect(sobra).toBeLessThanOrEqual(1);
        }
        await foto(page, "lista");

        // Hover and focus on the first row action.
        const pagar = page.getByRole("button", { name: /^Pagar Boleto Ambev/ });
        if (tamanho.width >= 1000) {
          await pagar.hover();
          await foto(page, "lista-hover");
        }
        await pagar.focus();
        await foto(page, "lista-foco");

        await page.getByRole("button", { name: "Abrir Freezer da cozinha" }).click();
        const detalhe = page.getByRole("dialog", { name: "Freezer da cozinha" });
        await expect(detalhe).toContainText("valor digitado errado");
        await foto(page, "conta");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(detalhe)).toEqual([]);
        }
        await detalhe.getByRole("button", { name: "Pagar o restante" }).click();
        const janela = page.getByRole("dialog", { name: /Pagar: Freezer da cozinha/ });
        await janela.getByRole("button", { name: "Registrar pagamento" }).click();
        await expect(janela.getByRole("alert")).toHaveText("O valor passa do que falta pagar.");
        await foto(page, "pagar-erro");
        await page.keyboard.press("Escape");
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Nova conta a pagar" }).first().click();
        const nova = page.getByRole("dialog", { name: "Nova conta a pagar" });
        await nova.getByLabel("Descrição").fill("Manutenção do freezer");
        await nova.getByLabel("Como lançar").selectOption("parcelas");
        await nova.getByLabel("Valor total").fill("10000");
        await nova.getByLabel("Número de parcelas").fill("3");
        await foto(page, "nova");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(nova)).toEqual([]);
        }
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Abrir Imposto lançado em duplicidade" }).click();
        await expect(page.getByRole("dialog", { name: "Imposto lançado em duplicidade" })).toContainText(
          "lançada em duplicidade",
        );
        await foto(page, "conta-cancelada");
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Abrir Aluguel do ponto" }).click();
        await page.getByRole("button", { name: "Cancelar conta" }).click();
        await page.getByRole("button", { name: "Cancelar conta" }).last().click();
        await expect(page.getByRole("dialog", { name: /Cancelar: Aluguel/ }).getByRole("alert")).toHaveText(
          "Diga o motivo.",
        );
        await foto(page, "cancelar");
        await page.keyboard.press("Escape");
        await page.keyboard.press("Escape");

        await page.getByRole("tab", { name: "Categorias" }).click();
        await expect(page.getByText("Pessoal (antiga)")).toBeVisible();
        await foto(page, "categorias");
      });

      test("accountant package: ask, follow and download (F4-0316)", async ({ page }) => {
        await permitir(page, [...LEITURA, "financeiro:exportar", "relatorio:ver-todas-unidades"]);
        await simular(page);
        const pacote = (id: string, mes: string, estado: string) => ({
          id,
          mes,
          unidades: ["u1", "u2"],
          estado,
          criadoEm: "2026-11-02T12:00:00Z",
          prontoEm: null,
          expiraEm: estado === "pronto" ? "2026-12-03T12:00:00Z" : null,
          tamanhoBytes: null,
          sha256: null,
          arquivos: null,
        });
        await page.route(
          (url) => url.pathname === "/unidades",
          (route) =>
            route.fulfill({
              json: [
                { id: "u1", nome: "Centro" },
                { id: "u2", nome: "Filial com um nome bem comprido da praça central" },
              ],
            }),
        );
        await page.route(
          (url) => url.pathname === "/financeiro/pacotes-contador",
          (route) =>
            route.fulfill({
              json: {
                pacotes: [
                  pacote("p1", "2026-10-01", "pronto"),
                  pacote("p2", "2026-09-01", "expirado"),
                  pacote("p3", "2026-08-01", "falhou"),
                ],
              },
            }),
        );
        await page.goto("/gestao/financeiro?pacote=p1");
        await expect(page.getByRole("button", { name: "Baixar o pacote de outubro de 2026" })).toBeVisible();
        await page.getByRole("button", { name: "Centro", exact: true }).click();
        await semAnimacao(page);
        await semRolagemLateral(page);
        await axe(page);
      });

      test("filters answer with a situation chip and the period", async ({ page }) => {
        await permitir(page, LEITURA);
        await simular(page);
        await page.goto("/gestao/financeiro");
        await page.getByRole("button", { name: "Atrasadas" }).click();
        await expect(page.getByRole("button", { name: "Atrasadas" })).toHaveAttribute("aria-pressed", "true");
        await foto(page, "somente-leitura");
      });

      test("loading, empty, error and no permission", async ({ page }) => {
        await permitir(page, FINANCEIRO);
        await simular(page, { contas: "pendente" });
        await page.goto("/gestao/financeiro");
        await expect(page.getByRole("status", { name: "Carregando as contas a pagar" })).toBeVisible();
        await foto(page, "carregando");

        await page.unrouteAll({ behavior: "ignoreErrors" });
        await simularApi(page);
        await permitir(page, FINANCEIRO);
        await simular(page, { contas: { json: { contas: [], totais: totais([]) } } });
        await page.goto("/gestao/financeiro");
        await expect(page.getByText("Nenhuma conta a pagar")).toBeVisible();
        await foto(page, "vazio");

        await page.unrouteAll({ behavior: "ignoreErrors" });
        await simularApi(page);
        await permitir(page, FINANCEIRO);
        await simular(page, { contas: { status: 500, json: {} } });
        await page.goto("/gestao/financeiro");
        await expect(page.getByRole("alert")).toContainText("Não foi possível carregar as contas a pagar.");
        await foto(page, "erro");

        await page.unrouteAll({ behavior: "ignoreErrors" });
        await simularApi(page);
        await permitir(page, ["comanda:ver"]);
        await simular(page);
        await page.goto("/gestao/financeiro");
        await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
        await foto(page, "sem-permissao");
      });
    });
  }
}
