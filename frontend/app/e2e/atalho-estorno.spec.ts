import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0167: the shortcut to the refund window from the comandas screen of the web (cards and table; the central de comandas until F4-0179) and from the caixa, on the computer, the tablet and the phones, light and dark. The API is answered
 * inside the browser (no backend). It sets its own viewports, so it runs in one project only. Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

const shots = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-05-gestao-web-e-telas", "shots", "F4-0167");
const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

const pagamento = {
  id: "p1",
  comandaId: "c7",
  turnoId: "t1",
  metodo: "dinheiro",
  recebidoCentavos: 1000,
  aplicadoCentavos: 1000,
  trocoCentavos: 0,
  saldoRestanteCentavos: 1750,
  comandaVersao: 2,
  registradoEm: "2026-11-23T15:00:00Z",
  operadorId: "conta-1",
  metodoId: "m1",
  metodoNome: "Dinheiro",
  gorjetaCentavos: 0,
  estado: "confirmado",
  divisaoId: null,
  divisaoParte: null,
};
const resumo = {
  turno: {
    id: "t1",
    unidadeId: "u1",
    operadorId: "conta-1",
    abertoEm: "2026-11-23T14:30:00Z",
    fundoCentavos: 10_000,
    fechadoEm: null,
    contadoCentavos: null,
    esperadoCentavos: null,
    esperadoOculto: false,
    diferencaCentavos: null,
    diferencaTexto: null,
    recebidoDinheiroCentavos: 1000,
  },
  cego: false,
  suprimentosCentavos: 0,
  sangriasCentavos: 0,
  esperadoCentavos: 11_000,
  porMetodo: [],
};

async function simularEstorno(page: Page, { negado = false } = {}) {
  const respostas: Record<string, unknown> = {
    "/sessao/permissoes": {
      permissoes: ["comanda:ver", "comanda:abrir", "caixa:ver", "caixa:fechar", "pagamento:ver", "pagamento:estornar"],
    },
    "/caixa/turnos/atual/resumo": resumo,
    "/caixa/turnos/atual/movimentos": [],
    "/comandas/c7/pagamentos": [pagamento],
  };
  await page.route(
    (url) => url.pathname in respostas,
    (route) => route.fulfill({ json: respostas[new URL(route.request().url()).pathname] }),
  );
  await page.route(
    (url) => url.pathname === "/pagamentos/p1/estornos",
    (route) => {
      if (route.request().method() === "POST") {
        return negado
          ? route.fulfill({ status: 403, json: { codigo: "negado" } })
          : route.fulfill({ status: 201, json: { estorno: { id: "e1" }, saldoEstornavelCentavos: 0 } });
      }

      return route.fulfill({
        json: {
          pagamentoId: "p1",
          comandaId: "c7",
          aplicadoCentavos: 1000,
          estornadoCentavos: 0,
          saldoEstornavelCentavos: 1000,
          estornos: [],
        },
      });
    },
  );
}

async function axe(page: Page) {
  const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
  expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

/** The page never scrolls sideways (the table has its own scroller). */
async function semRolagemLateral(page: Page) {
  expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(0);
}

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`atalho do estorno ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho });

      const shoot = async (page: Page, nome: string) => {
        mkdirSync(shots, { recursive: true });
        await semAnimacao(page);
        await page.screenshot({ path: join(shots, `${nome}-${tema}-${tamanho.width}x${tamanho.height}.png`) });
      };

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
      });

      test("from the comandas screen, cards and table, to a refund done, axe strict", async ({ page }) => {
        await simularEstorno(page);
        // The old address of the central de comandas leads to /salao, whatever the width.
        await page.goto("/gestao/comandas");
        await expect(page).toHaveURL(/\/salao$/);
        const lista = page.getByRole("list", { name: "Comandas abertas" });
        await expect(lista).toBeVisible();
        if (tamanho.width < 500) {
          // The phone keeps its list: the refund is in the comanda and in the caixa.
          await expect(page.getByRole("button", { name: /Ações da comanda/ })).toHaveCount(0);
          await shoot(page, "celular-lista");
          await semRolagemLateral(page);
          await axe(page);
          return;
        }

        const atalho = page.getByRole("button", { name: "Ações da comanda #7" });
        await expect(atalho).toBeVisible();
        await shoot(page, "central-cartoes");
        await semRolagemLateral(page);
        await axe(page);

        // The button sits inside the card of its comanda, so it cannot be read as belonging to the card below.
        const cartao = lista.getByRole("listitem").filter({ has: atalho });
        const [bloco, botao] = [await cartao.boundingBox(), await atalho.boundingBox()];
        expect(botao && bloco && botao.y >= bloco.y && botao.y + botao.height <= bloco.y + bloco.height).toBe(true);
        // These sizes are driven by a mouse here (no touch) and take the web density (ADR-022).
        expect(botao?.height).toBeGreaterThanOrEqual(30);
        await atalho.evaluate((b) => b.scrollIntoView({ block: "center" }));
        await shoot(page, "central-cartao-botao");

        // Reached with the keyboard (card, pin, menu), so the ring is the one a person sees.
        await cartao.getByRole("link").focus();
        await page.keyboard.press("Tab");
        await page.keyboard.press("Tab");
        await expect(atalho).toBeFocused();
        expect(await atalho.evaluate((b) => getComputedStyle(b).outlineStyle)).toBe("solid");
        await page.keyboard.press("Enter");
        await expect(page.getByRole("menuitem", { name: "Estornar pagamento" })).toBeVisible();
        await shoot(page, "central-cartoes-menu");
        await axe(page);
        await page.keyboard.press("Escape");
        await expect(atalho).toBeFocused();

        await page.getByRole("button", { name: "Tabela" }).click();
        await expect(page.getByRole("columnheader", { name: "Total" })).toBeVisible();
        await shoot(page, "central-tabela");
        await semRolagemLateral(page);
        await axe(page);

        // The row is the keyboard stop; its menu comes right after it.
        await page.getByRole("table").getByRole("row", { name: /#7/ }).focus();
        await page.keyboard.press("Tab");
        await expect(atalho).toBeFocused();
        expect(await atalho.evaluate((b) => getComputedStyle(b).outlineStyle)).toBe("solid");
        await shoot(page, "central-foco");
        await page.keyboard.press("Enter");
        await page.keyboard.press("ArrowDown");
        await expect(page.getByRole("menuitem", { name: "Estornar pagamento" })).toBeFocused();
        await page.keyboard.press("Enter");
        const janela = page.getByRole("dialog", { name: "Estornar pagamento" });
        await expect(janela).toContainText("Ana, #7.");
        await janela.getByRole("button", { name: "Erro de digitação" }).click();
        await expect(janela.getByRole("button", { name: "Estornar", exact: true })).toBeEnabled();
        await shoot(page, "central-janela");
        await axe(page);

        await janela.getByRole("button", { name: "Estornar", exact: true }).click();
        await expect(page.getByText("Estorno feito na comanda #7.")).toBeVisible();
        await expect(page.getByRole("dialog")).toHaveCount(0);
        await shoot(page, "central-feito");
      });

      test("from the caixa: pick the comanda, a refusal is said without the limit, axe strict", async ({ page }) => {
        await simularEstorno(page, { negado: true });
        await page.goto("/salao/caixa");

        const atalho = page.getByRole("button", { name: "Estornar pagamento" });
        await expect(atalho).toBeVisible();
        // The quiet button in the heading of the movements of the shift, on one line.
        await expect(page.getByRole("region", { name: "Movimentos do turno" }).getByRole("button")).toHaveText(
          "Estornar pagamento",
        );
        expect(await atalho.evaluate((b) => b.clientHeight)).toBeLessThanOrEqual(44);
        await atalho.evaluate((b) => b.scrollIntoView({ block: "center" }));
        await shoot(page, "caixa");
        await semRolagemLateral(page);
        await axe(page);

        await atalho.click();
        const escolha = page.getByRole("dialog", { name: "Estornar de qual comanda?" });
        await expect(escolha.getByRole("button", { name: /Ana/ })).toBeVisible();
        await shoot(page, "caixa-escolha");
        await axe(page);

        await escolha.getByRole("searchbox", { name: "Buscar comanda" }).fill("zeca");
        await expect(escolha.getByText("Nada com “zeca”. Tente o número ou o nome.")).toBeVisible();
        await shoot(page, "caixa-escolha-sem-resultado");
        await escolha.getByRole("searchbox", { name: "Buscar comanda" }).fill("7");
        await escolha.getByRole("button", { name: /Ana/ }).click();

        const janela = page.getByRole("dialog", { name: "Estornar pagamento" });
        await janela.getByRole("button", { name: "Cobrança em dobro" }).click();
        await janela.getByRole("button", { name: "Estornar", exact: true }).click();
        await expect(janela.getByRole("alert")).toHaveText("Você não tem permissão para estornar este valor.");
        await shoot(page, "caixa-negado");
        await axe(page);
      });

      test("the picker says it is loading, empty, failed with a retry, and offline, axe strict", async ({ page }) => {
        await simularEstorno(page);
        let resposta: "pendente" | "vazia" | "erro" = "pendente";
        await page.route(
          (url) => url.pathname === "/comandas",
          (route) => {
            if (resposta === "pendente") {
              // Never answered: the skeleton stays on screen.
              return new Promise<void>(() => undefined);
            }

            return resposta === "vazia" ? route.fulfill({ json: [] }) : route.fulfill({ status: 500, body: "" });
          },
        );
        const atalho = page.getByRole("button", { name: "Estornar pagamento" });
        const escolha = page.getByRole("dialog", { name: "Estornar de qual comanda?" });
        const abrir = async () => {
          await page.goto("/salao/caixa");
          await atalho.click();
          await expect(escolha).toBeVisible();
        };

        await abrir();
        await expect(escolha.getByRole("status", { name: "Carregando comandas" })).toBeVisible();
        await shoot(page, "caixa-escolha-carregando");
        await axe(page);

        resposta = "vazia";
        await abrir();
        await expect(escolha.getByText("Nenhuma comanda aberta.")).toBeVisible();
        await shoot(page, "caixa-escolha-vazia");
        await axe(page);

        resposta = "erro";
        await abrir();
        await expect(escolha.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
        await expect(escolha.getByText("Não foi possível carregar as comandas.")).toBeVisible();
        await shoot(page, "caixa-escolha-erro");
        await axe(page);

        // The shift is on screen and the signal drops before the window opens.
        await page.goto("/salao/caixa");
        await expect(atalho).toBeVisible();
        await page.context().setOffline(true);
        await atalho.click();
        await expect(escolha.getByText("Sem conexão. Estornar precisa do servidor e não fica na fila.")).toBeVisible();
        await shoot(page, "caixa-escolha-sem-conexao");
        await axe(page);
        await page.context().setOffline(false);
      });
    });
  }
}
