import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0376 and F4-0377 (discount and cancellation): opening a comanda and launching items by the assistant: the request, the cards, the tap, the item in the comanda. Beside the screen on the computer and on the whole screen of the phone, light and dark, with axe. The API is
 * answered inside the browser: no provider is ever called. `CAPTURAS=1` also keeps the pictures in `.scratch/S-12-gestao-avancada/shots/`, by ticket.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

type Proposta = components["schemas"]["PropostaDoAssistenteDto"];
const ID = "0197e2e0-0000-7000-8000-0000000000c1";
const PEDIDO = "abre a mesa 12 e lança 3 chopes e uma caipirinha de limão";
const PEDIDO_NA_CONTA = "dá 10% na mesa 12, é aniversário, e cancela a última caipirinha, o cliente desistiu";
const evento = (nome: string, dados: object) => `event: ${nome}\ndata: ${JSON.stringify(dados)}\n\n`;

const LIGADO: components["schemas"]["ConfiguracaoDoAssistenteDto"] = {
  disponivel: true,
  avisoVersao: 1,
  provedores: [{ id: "anthropic", nome: "Anthropic", aviso: [] }],
  daOrganizacao: null,
  daUnidade: null,
  unidadeSemIa: false,
};
const abrir: Proposta = {
  id: "p1",
  acao: "abrir_comanda",
  titulo: "Abrir comanda",
  comanda: "Mesa 12",
  itens: [],
  totalCentavos: null,
  antesCentavos: null,
  depoisCentavos: null,
  avisos: [],
  motivo: null,
  estado: "pendente",
  venceEm: "2026-11-27T21:35:00Z",
  dependeDe: null,
  comandaId: "c7",
};
const lancar: Proposta = {
  ...abrir,
  id: "p2",
  acao: "lancar_itens",
  titulo: "Lançar itens",
  comanda: "Mesa 12 · comanda nova",
  itens: [
    { quantidade: 3, nome: "Chopp 300ml", detalhe: null, valorCentavos: 3750 },
    { quantidade: 1, nome: "Caipirinha", detalhe: "Limão", valorCentavos: 2200 },
  ],
  totalCentavos: 5950,
  antesCentavos: 0,
  depoisCentavos: 6545,
  dependeDe: "p1",
};

/** F4-0377: what is already on the bill. */
const desconto: Proposta = {
  ...abrir,
  id: "p3",
  acao: "dar_desconto",
  titulo: "Dar desconto",
  comanda: "Mesa 12 · Comanda 7",
  itens: [{ quantidade: null, nome: "Desconto de 10%", detalhe: null, valorCentavos: -595 }],
  totalCentavos: -595,
  antesCentavos: 6545,
  depoisCentavos: 5891,
  motivo: "Aniversário",
};
const cancelar: Proposta = {
  ...desconto,
  id: "p4",
  acao: "cancelar_item",
  titulo: "Cancelar item",
  itens: [{ quantidade: 1, nome: "Caipirinha", detalhe: "Limão", valorCentavos: -2200 }],
  totalCentavos: -2200,
  depoisCentavos: 4125,
  avisos: ["Este item já está em preparo na cozinha ou no bar."],
  motivo: "cliente desistiu",
};

const item = (id: string, produtoNome: string, quantidade: number, precoCentavos: number) => ({
  id,
  rodadaId: "p2",
  posicao: 1,
  produtoId: id,
  produtoNome,
  precoCentavos,
  quantidade,
  observacao: null,
  estado: "lancado",
  motivoCancelamento: null,
  canceladoPor: null,
  canceladoEm: null,
});

async function preparar(
  page: Page,
  tema: "light" | "dark",
  viewport: { width: number; height: number },
  propostas: Proposta[],
  pergunta: string,
) {
  const estados: Record<string, string> = Object.fromEntries(propostas.map((p) => [p.id, "pendente"]));
  const toques: string[] = [];
  let ligada = false;
  await page.setViewportSize(viewport);
  await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
  await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
  await simularApi(page);
  await permitir(page, [
    "comanda:ver",
    "comanda:abrir",
    "comanda:lancar-item",
    "produto:ver",
    "organizacao:configurar",
    "ia:usar",
    "ia:configurar-chave",
    "ia:configurar-dados",
  ]);
  await page.route(
    (url) => url.pathname === "/funcionalidades",
    (route) => route.fulfill({ json: { ligadas: ["assistente", "comandas"] } }),
  );
  await page.route(
    (url) => url.pathname === "/comandas/c7/itens",
    (route) =>
      route.fulfill({
        json: {
          itens:
            estados["p2"] === "confirmada"
              ? [item("i1", "Chopp 300ml", 3, 1250), item("i2", "Caipirinha", 1, 2200)]
              : [],
          consumoCentavos: estados["p2"] === "confirmada" ? 5950 : 0,
        },
      }),
  );
  await page.route(
    (url) => url.pathname.startsWith("/assistente/"),
    (route) => {
      const pedido = route.request();
      const caminho = new URL(pedido.url()).pathname;
      const cartoes = propostas.map((p) => ({ ...p, estado: estados[p.id] ?? "" }));
      const [, , , proposta = "", verbo] = caminho.split("/");
      if (caminho.startsWith("/assistente/propostas/")) {
        toques.push(`${proposta} ${verbo}`);
        const estado = verbo === "confirmar" ? "confirmada" : "descartada";
        estados[proposta] = estado;
        return route.fulfill({ json: { ...cartoes.find((p) => p.id === proposta), estado } });
      }

      if (caminho === "/assistente/situacao") {
        return route.fulfill({ json: { pronto: true } });
      }

      if (caminho === "/assistente/acoes") {
        ligada ||= pedido.method() === "PUT";
        return pedido.method() === "PUT"
          ? route.fulfill({ status: 204, body: "" })
          : route.fulfill({ json: { ligada, daUnidade: false } });
      }

      if (pedido.method() === "POST") {
        return route.fulfill({
          headers: { "Content-Type": "text/event-stream" },
          body:
            evento("inicio", { conversaId: ID, trocaId: "t1" }) +
            propostas.map((p) => evento("proposta", p)).join("") +
            evento("texto", { texto: "É só conferir e confirmar os dois cartões." }) +
            evento("fim", { estado: "completa", falha: null }),
        });
      }

      if (caminho === `/assistente/conversas/${ID}`) {
        const troca = {
          id: "t1",
          pergunta,
          resposta: "É só conferir e confirmar os dois cartões.",
          telas: [],
          propostas: cartoes,
          estado: "completa",
          falha: null,
        };
        return route.fulfill({ json: { id: ID, titulo: pergunta, trocas: [troca] } });
      }

      return route.fulfill({ json: caminho === "/assistente/configuracao" ? LIGADO : [] });
    },
  );
  return toques;
}

async function conferir(page: Page, ticket: string, nome: string) {
  await semAnimacao(page);
  if (process.env["CAPTURAS"]) {
    const raiz = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-12-gestao-avancada", "shots");
    await page.screenshot({ path: join(raiz, ticket, `${nome}.png`) });
  }

  await semRolagemLateral(page);
  await axe(page);
}

async function perguntar(page: Page, celular: boolean, texto: string) {
  if (celular) {
    await page.goto("/salao/mais");
    await page.getByRole("link", { name: "Assistente" }).click();
  } else {
    await page.goto("/salao");
    await page.getByRole("button", { name: "Assistente" }).click();
  }

  const campo = page.getByRole("textbox", { name: "Mensagem para o assistente" });
  await campo.fill(texto);
  await campo.press("Enter");
}

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`acoes do assistente, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      const toques = await preparar(page, tema, viewport, [abrir, lancar], PEDIDO);
      await perguntar(page, aparelho === "celular", PEDIDO);
      const abertura = page.getByRole("region", { name: "Abrir comanda: Mesa 12" });
      const itens = page.getByRole("region", { name: /^Lançar itens/ });
      await expect(itens.getByText("3x Chopp 300ml")).toBeVisible();
      await expect(itens.getByRole("button", { name: "Confirmar" })).toBeDisabled();
      expect(toques).toEqual([]);
      await conferir(page, "F4-0376", `cartoes-${aparelho}-${tema}`);

      await abertura.getByRole("button", { name: "Confirmar" }).click();
      await expect(abertura.getByText("✓ Feito.")).toBeVisible();
      await itens.getByRole("button", { name: "Confirmar" }).click();
      await expect(itens.getByText("✓ Feito.")).toBeVisible();
      expect(toques).toEqual(["p1 confirmar", "p2 confirmar"]);
      await conferir(page, "F4-0376", `feito-${aparelho}-${tema}`);

      await itens.getByRole("button", { name: "Ver comanda" }).click();
      await expect(page).toHaveURL(/\/salao\/comanda\/c7/);
      await expect(page.getByText("Caipirinha").first()).toBeVisible();

      await page.goto("/gestao/agenda/assistente");
      const acoes = page.getByRole("switch", { name: "Abrir comanda, lançar e cancelar itens, dar desconto" });
      await expect(acoes).not.toBeChecked();
      await acoes.click();
      await expect(acoes).toBeChecked();
      await acoes.scrollIntoViewIfNeeded();
      await conferir(page, "F4-0376", `ligar-${aparelho}-${tema}`);
    });

    test(`desconto e cancelamento, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      const toques = await preparar(page, tema, viewport, [desconto, cancelar], PEDIDO_NA_CONTA);
      await perguntar(page, aparelho === "celular", PEDIDO_NA_CONTA);
      const conta = page.getByRole("region", { name: /^Dar desconto/ });
      const caipirinha = page.getByRole("region", { name: /^Cancelar item/ });
      await expect(conta.getByText("Motivo: Aniversário")).toBeVisible();
      await expect(caipirinha.getByText("Este item já está em preparo na cozinha ou no bar.")).toBeVisible();
      expect(toques).toEqual([]);
      await conferir(page, "F4-0377", `cartoes-${aparelho}-${tema}`);

      await conta.getByRole("button", { name: "Confirmar" }).click();
      await expect(conta.getByText("✓ Feito.")).toBeVisible();
      await caipirinha.getByRole("button", { name: "Não cancelar" }).click();
      await expect(caipirinha.getByText("O item continua na comanda.")).toBeVisible();
      expect(toques).toEqual(["p3 confirmar", "p4 descartar"]);
      await conferir(page, "F4-0377", `feito-${aparelho}-${tema}`);
    });
  }
}
