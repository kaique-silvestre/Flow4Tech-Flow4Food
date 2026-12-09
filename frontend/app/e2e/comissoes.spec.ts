import { mkdirSync } from "node:fs";
import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { cabecalhoDoCelularEmOrdem, semAnimacao, simularApi } from "./api-simulada";
import { alvosMenoresQue44, axe, permitir, type Resposta, responder, semRolagemLateral } from "./capturas";

/**
 * F4-0226: the commission ledger (tab "Comissões") at /gestao/equipe, computer, tablet and phones, light and dark, the API answered inside the browser (axe strict in every state).
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=equipe (tab Comissões). The pictures go to .scratch/S-07-paridade-minima/shots/F4-0226/.
 * It sets its own viewports, so it runs in one project only; in CI it runs only on demand (`CAPTURAS=1`).
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Lancamento = components["schemas"]["LancamentoDeComissaoDto"];

const AGORA = new Date("2026-11-27T18:30:00-03:00");
const CENTRO = "0197e2e0-0000-7000-8000-0000000000a1";
const RAFAEL = "0197e2e0-0000-7000-8000-0000000000b1";
const LIVIA = "0197e2e0-0000-7000-8000-0000000000b2";
const CARLOS = "0197e2e0-0000-7000-8000-0000000000b3";

const GERENCIA = ["comanda:ver", "equipe:ver", "comissao:ver", "comissao:ajustar", "comissao:pagar"];
const SO_COMISSOES = ["comanda:ver", "comissao:ver", "comissao:ajustar", "comissao:pagar"];
const CONSULTA = ["comanda:ver", "comissao:ver"];
const PROPRIAS = ["comanda:ver", "comissao:ver-proprias"];

const lan = (id: string, n: number, dia: number, extra: Partial<Lancamento> = {}): Lancamento => ({
  id,
  unidadeId: CENTRO,
  comandaId: `comanda-${id}`,
  comandaNumero: n,
  garcomId: RAFAEL,
  garcomNome: "Rafael Souza",
  tipo: "venda",
  totalCentavos: 18500,
  baseCentavos: 18500,
  percentual: 5,
  incluiTaxaDeServico: false,
  abateDescontos: false,
  valorOriginalCentavos: 925,
  valorCentavos: 925,
  revertidoCentavos: 0,
  situacao: "aberta",
  motivo: null,
  contaPagarId: null,
  fechadaEm: `2026-11-${String(dia).padStart(2, "0")}T21:00:00Z`,
  pagaEm: null,
  versao: 2,
  ...extra,
});

const LANCAMENTOS: Lancamento[] = [
  lan("l1", 41, 26),
  lan("l2", 39, 25, { valorCentavos: 700, motivo: "Dividiu a mesa com outro garçom" }),
  lan("l3", 37, 24, {
    garcomId: CARLOS,
    garcomNome: "Carlos Mendes",
    percentual: 6,
    valorCentavos: 1110,
    valorOriginalCentavos: 1110,
  }),
  lan("l4", 35, 23, {
    garcomId: LIVIA,
    garcomNome: "Lívia Teles com um nome bem comprido para quebrar a linha",
    tipo: "estorno",
    valorCentavos: -150,
    valorOriginalCentavos: -150,
    baseCentavos: -3000,
  }),
  lan("l5", 30, 15, { situacao: "paga", pagaEm: "2026-11-20T12:00:00Z", contaPagarId: "cp1" }),
  lan("l6", 28, 14, { situacao: "revertida", motivo: "Comanda estornada", valorCentavos: 0 }),
  lan("l7", 27, 13, { situacao: "excluida", motivo: "Lançada no garçom errado", valorCentavos: 0 }),
];

const livro = (lancamentos: Lancamento[]) => ({
  lancamentos,
  resumo: [
    {
      garcomId: RAFAEL,
      nome: "Rafael Souza",
      vendas: 3,
      vendidoCentavos: 55500,
      ticketMedioCentavos: 18500,
      abertaCentavos: 1625,
      pagaCentavos: 925,
    },
    {
      garcomId: CARLOS,
      nome: "Carlos Mendes",
      vendas: 1,
      vendidoCentavos: 18500,
      ticketMedioCentavos: 18500,
      abertaCentavos: 1110,
      pagaCentavos: 0,
    },
    {
      garcomId: LIVIA,
      nome: "Lívia Teles com um nome bem comprido para quebrar a linha",
      vendas: 0,
      vendidoCentavos: 0,
      ticketMedioCentavos: 0,
      abertaCentavos: -150,
      pagaCentavos: 0,
    },
  ],
});

interface Opcoes {
  permissoes?: readonly string[];
  comissoes?: Resposta;
  proprias?: Resposta;
  pagar?: Resposta;
}

async function simular(page: Page, { comissoes = { json: livro(LANCAMENTOS) }, proprias, pagar }: Opcoes = {}) {
  await page.route(
    (url) => url.pathname === "/equipe/colaboradores",
    (route) => responder(route, { json: [] }),
  );
  await page.route(
    (url) => url.pathname === "/equipe/comissao",
    (route) =>
      responder(route, {
        json: {
          vigente: {
            percentual: 5,
            incluirTaxaDeServico: false,
            abaterDescontos: false,
            travadaPelaOrganizacao: false,
          },
          daOrganizacao: {
            percentual: 5,
            incluirTaxaDeServico: false,
            abaterDescontos: false,
            travadaPelaOrganizacao: false,
          },
          excecoes: [],
        },
      }),
  );
  await page.route(
    (url) => url.pathname === "/equipe/comissoes",
    (route) => responder(route, comissoes),
  );
  await page.route(
    (url) => url.pathname === "/equipe/comissoes/proprias",
    (route) =>
      responder(route, proprias ?? { json: livro([LANCAMENTOS[0] as Lancamento, LANCAMENTOS[4] as Lancamento]) }),
  );
  await page.route(
    (url) => url.pathname === "/equipe/comissoes/pagar",
    (route) =>
      responder(route, pagar ?? { status: 201, json: { contaPagarId: "cp9", valorCentavos: 1625, lancamentos: 2 } }),
  );
  await page.route(
    (url) => url.pathname === "/unidades",
    (route) => route.fulfill({ json: [{ id: CENTRO, nome: "Unidade Centro" }] }),
  );
}

const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;
const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-07-paridade-minima", "shots", "F4-0226");

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`comissoes ${tamanho.width}, ${tema}`, () => {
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

      const abrir = async (page: Page, permissoes: readonly string[], opcoes: Opcoes = {}) => {
        await permitir(page, permissoes);
        await simular(page, opcoes);
        await page.goto("/gestao/equipe");
        const aba = page.getByRole("tab", { name: "Comissões" });
        await expect(aba).toBeVisible();
        if ((await aba.getAttribute("aria-selected")) !== "true") {
          await aba.click();
        }
      };

      test("ledger, filters, actions, payment, adjustment and deletion", async ({ page }) => {
        await abrir(page, GERENCIA);
        await expect(page.getByText("Comanda 41").first()).toBeVisible();
        if (tamanho.width < 500) {
          await cabecalhoDoCelularEmOrdem(page, "Equipe e comissões", ".f4-page-header-text p");
        }
        if (tamanho.width >= 500) {
          // The row actions stay reachable: the table never scrolls sideways inside its card.
          const sobra = await page.locator(".f4-table-scroll").evaluate((e) => e.scrollWidth - e.clientWidth);
          expect(sobra).toBeLessThanOrEqual(1);
        }
        await expect(page.getByText("-R$ 1,50").first()).toBeVisible();
        await foto(page, "livro");

        // A keyboard reaches the action of a row and a clearly drawn ring says where it is.
        const ajustar = page.getByRole("button", { name: "Ajustar comanda 41 de Rafael Souza" });
        await page.getByRole("button", { name: /^Revertidas ou excluídas/ }).focus();
        for (let i = 0; i < 40 && !(await ajustar.evaluate((e) => e === document.activeElement)); i += 1) {
          await page.keyboard.press("Tab");
        }
        await expect(ajustar).toBeFocused();
        const anel = await ajustar.evaluate(
          (e) => getComputedStyle(e).outlineStyle !== "none" || getComputedStyle(e).boxShadow !== "none",
        );
        expect(anel).toBe(true);
        await foto(page, "livro-foco");
        if (tamanho.width >= 1000) {
          await ajustar.hover();
          await foto(page, "livro-hover");
        }

        await page.getByRole("button", { name: /^Pagas/ }).click();
        await expect(page.getByText(/Paga em 20\/11\/2026/).first()).toBeVisible();
        await foto(page, "pagas");
        await page.getByRole("button", { name: /^Revertidas ou excluídas/ }).click();
        await expect(page.getByText("Lançada no garçom errado").first()).toBeVisible();
        await foto(page, "encerradas");
        await page
          .getByRole("button", { name: /^A pagar/ })
          .first()
          .click();

        await page.getByRole("button", { name: "Pagar comissão de Rafael Souza" }).click();
        const pagar = page.getByRole("dialog", { name: "Pagar comissão de Rafael Souza" });
        await expect(pagar).toContainText("R$ 16,25");
        await foto(page, "pagar");
        await pagar.getByLabel("Vencimento").fill("");
        await pagar.getByRole("button", { name: /Gerar conta/ }).click();
        await expect(pagar.getByText("Informe o vencimento.")).toBeVisible();
        await expect(pagar.getByLabel("Vencimento")).toBeFocused();
        await foto(page, "pagar-erro");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(pagar)).toEqual([]);
        }
        await pagar.getByLabel("Vencimento").fill("2026-12-10");
        await pagar.getByRole("button", { name: /Gerar conta/ }).click();
        await expect(page.getByText(/Conta a pagar de R\$\s16,25 criada para Rafael Souza/)).toBeVisible();
        await foto(page, "pago");

        await page.getByRole("button", { name: "Ajustar comanda 41 de Rafael Souza" }).click();
        const ajuste = page.getByRole("dialog", { name: "Ajustar comissão" });
        await ajuste.getByRole("button", { name: "Ajustar" }).click();
        await expect(ajuste.getByText("O valor não mudou.")).toBeVisible();
        await foto(page, "ajustar-erro");
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Excluir comanda 41 de Rafael Souza" }).click();
        const exclusao = page.getByRole("dialog", { name: "Excluir lançamento" });
        await exclusao.getByRole("button", { name: "Excluir lançamento" }).click();
        await expect(exclusao.getByText("Informe o motivo, com 3 a 200 letras.")).toBeVisible();
        await foto(page, "excluir-erro");
      });

      test("loading, empty, error, no permission, read-only and own-only", async ({ page }) => {
        await abrir(page, SO_COMISSOES, { comissoes: "pendente" });
        await expect(
          page.getByLabel("Carregando as comissões").or(page.getByText("Carregando as comissões")),
        ).toBeVisible();
        await foto(page, "carregando");

        await page.unroute((url) => url.pathname === "/equipe/comissoes");
        await page.route(
          (url) => url.pathname === "/equipe/comissoes",
          (route) => responder(route, { json: { lancamentos: [], resumo: [] } }),
        );
        await page.reload();
        await expect(page.getByText("Nenhuma comissão ainda.")).toBeVisible();
        await foto(page, "vazio");

        await page.unroute((url) => url.pathname === "/equipe/comissoes");
        await page.route(
          (url) => url.pathname === "/equipe/comissoes",
          (route) => responder(route, { status: 500, json: {} }),
        );
        await page.reload();
        await expect(page.getByText("Não foi possível carregar as comissões.")).toBeVisible();
        await foto(page, "erro");

        await page.unroute((url) => url.pathname === "/equipe/comissoes");
        await page.route(
          (url) => url.pathname === "/equipe/comissoes",
          (route) => responder(route, { json: livro(LANCAMENTOS) }),
        );
        await permitir(page, CONSULTA);
        await page.reload();
        await expect(page.getByText(/Você só consulta as comissões/)).toBeVisible();
        await foto(page, "consulta");

        await permitir(page, PROPRIAS);
        await page.reload();
        await expect(page.getByText(/Você vê só as suas comissões/)).toBeVisible();
        await foto(page, "proprias");

        await permitir(page, ["comanda:ver"]);
        await page.reload();
        await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
        await foto(page, "sem-permissao");
      });
    });
  }
}
