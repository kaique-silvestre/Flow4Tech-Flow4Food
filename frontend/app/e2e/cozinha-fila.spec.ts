import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { type Browser, expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";
import { lerSeed, SENHA } from "./seed";

/**
 * F4-0326: the board of the kitchen. First its states at the computer, the tablet and the phone, light and dark, with axe and the API answered inside the browser (`CAPTURAS=1` also keeps the pictures in
 * `.scratch/S-11-cozinha/shots/F4-0326/`); then the whole way of a round against the real API.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

type Pedido = components["schemas"]["PedidoDePreparoDto"];
type Item = components["schemas"]["ItemDePreparoDto"];
const AGORA = new Date("2026-11-27T20:30:00-03:00");
const haMinutos = (n: number) => new Date(AGORA.getTime() - n * 60_000).toISOString();
const item = (produtoNome: string, quantidade: number, etapa: string, extra: Partial<Item> = {}): Item => ({
  id: `${produtoNome}-${quantidade}-${etapa}`,
  produtoNome,
  quantidade,
  opcoes: [],
  observacao: null,
  assento: null,
  etapa,
  etapaEm: haMinutos(1),
  alterado: false,
  ciente: null,
  motivoDaRecusa: null,
  textoDaRecusa: null,
  ...extra,
});
const pedido = (
  n: number,
  nome: string,
  garcomNome: string,
  pracaId: string,
  minutos: number,
  itens: Item[],
): Pedido => ({
  id: `p${n}`,
  versao: n,
  pracaId,
  comandaId: `c${n}`,
  comandaNumero: n,
  comandaIdentificacao: nome,
  mesa: null,
  garcomId: "g1",
  garcomNome,
  enviadoEm: haMinutos(minutos),
  reenviadoEm: null,
  itens,
});
const PEDIDOS = [
  pedido(31, "Mesa 7", "Rafael", "cozinha", 26, [
    item("Picanha na chapa (2 pessoas)", 1, "em-preparo", { opcoes: ["Ao ponto"], observacao: "Sem cebola" }),
    item("Arroz carreteiro", 2, "pronto"),
  ]),
  pedido(28, "Mesa 2", "Marina", "cozinha", 18, [item("Torresmo crocante", 1, "pronto")]),
  pedido(34, "Mesa 12", "Marina", "cozinha", 11, [
    item("Bolinho de bacalhau (6)", 2, "em-preparo"),
    item("Porção de fritas", 1, "cancelado", { ciente: false }),
  ]),
  pedido(35, "Ana Paula", "Rafael", "bar", 4, [
    item("Caipirinha de limão", 2, "novo", { opcoes: ["Vodca"], alterado: true }),
    item("Chopp 300ml", 4, "novo"),
  ]),
  {
    ...pedido(36, "Mesa 5", "Marina", "cozinha", 2, [
      item("Caldinho de feijão", 2, "novo", { observacao: "Sem pimenta" }),
    ]),
    reenviadoEm: haMinutos(1),
  },
];
const fila = (pedidos: Pedido[], extra = {}) => ({
  usaFila: true,
  versao: 40,
  tempoAlvoMinutos: 20,
  etapas: "completa",
  agora: AGORA.toISOString(),
  pracas: [
    { id: "cozinha", nome: "Cozinha", ordem: 1 },
    { id: "bar", nome: "Bar", ordem: 2 },
  ],
  pedidos,
  temMais: false,
  ...extra,
});

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["tablet", { width: 820, height: 1180 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`fila da cozinha, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      let corpo = fila(PEDIDOS);
      await page.setViewportSize(viewport);
      await page.clock.setFixedTime(AGORA);
      await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
      await simularApi(page);
      await permitir(page, [
        "comanda:ver",
        "cozinha:ver-fila",
        "cozinha:marcar-preparo",
        "cozinha:marcar-pronto",
        "cozinha:reenviar-pedido",
        "cozinha:marcar-entregue",
        "cozinha:configurar-pracas",
        "cardapio:marcar-indisponivel",
      ]);
      await page.route(
        (url) => url.pathname === "/cozinha/fluxo",
        () => new Promise<void>(() => undefined),
      );
      await page.route(
        (url) => url.pathname === "/cozinha/fila",
        (route) => route.fulfill({ json: corpo }),
      );
      const conferir = async (nome: string, ticket = "F4-0326") => {
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-11-cozinha", "shots", ticket);
          await page.screenshot({ path: join(pasta, `${nome}-${aparelho}-${tema}.png`) });
        }

        await semRolagemLateral(page);
        await axe(page);
      };

      await page.goto("/gestao/cozinha");
      if (aparelho === "celular") {
        // F4-0328: a tab per step, the touch that waits for the connection, and the way in through Mais.
        await page.getByRole("tab", { name: "Em preparo 2" }).click();
        await expect(page.getByRole("heading", { name: "Nº 34 · Mesa 12" })).toBeVisible();
        await conferir("em-preparo", "F4-0328");
        await page.route(
          (url) => url.pathname.startsWith("/cozinha/pedidos/"),
          (route) => route.abort("failed"),
        );
        await page.getByRole("tab", { name: "Novos 2" }).click();
        await conferir("novos", "F4-0328");
        await page.getByRole("button", { name: "Começar: Nº 36 · Mesa 5" }).click();
        await expect(page.getByRole("tab", { name: "Em preparo 3" })).toBeVisible();
        await expect(page.getByRole("button", { name: "1 ação pendente" })).toBeVisible();
        await conferir("sem-conexao", "F4-0328");
        await page.getByRole("button", { name: "1 ação pendente" }).click();
        await page.getByRole("button", { name: /Remover/ }).click();
        await page.route(
          (url) => url.pathname === "/cozinha/resumo",
          (route) =>
            route.fulfill({
              json: {
                usaFila: true,
                versao: 40,
                tempoAlvoMinutos: 20,
                agora: AGORA.toISOString(),
                naoProntos: [26, 11, 4, 2].map(haMinutos),
                prontos: 1,
                comandas: [],
              },
            }),
        );
        await page.goto("/salao/mais");
        await expect(page.getByRole("link", { name: "Cozinha e bar 4 pedidos na fila" })).toBeVisible();
        await conferir("mais", "F4-0328");
        corpo = fila([], { usaFila: false });
        await page.goto("/gestao/cozinha");
        await expect(page.getByRole("heading", { name: /não usa fila de preparo/ })).toBeVisible();
        await conferir("sem-fila", "F4-0328");
        return;
      }

      await expect(page.getByRole("heading", { name: "Nº 31 · Mesa 7" })).toBeVisible();
      await expect(page.getByText("Atrasado", { exact: true })).toHaveCount(1);
      await conferir("quadro");

      // F4-0327: the queue by comanda with one open, then the screen of the wall.
      await page.getByRole("button", { name: "Por comanda" }).click();
      await conferir("por-comanda", "F4-0327");
      await page.getByRole("button", { name: "Nº 31 · Mesa 7", exact: true }).click();
      await expect(page.getByRole("button", { name: /Arroz carreteiro.*Voltar/ })).toBeVisible();
      await conferir("itens-da-comanda", "F4-0327");
      await page.keyboard.press("Escape");
      await page.getByRole("button", { name: "Quadro", exact: true }).click();
      await page.getByRole("button", { name: "Tela cheia" }).click();
      await conferir("tela-cheia", "F4-0327");
      await page.getByRole("button", { name: "Sair da tela cheia" }).click();

      // F4-0329: refusing an item, and how a refused one looks.
      await page.getByRole("button", { name: "Recusar item: Nº 34 · Mesa 12" }).click();
      const janela = page.getByRole("dialog");
      await janela.getByRole("radio", { name: /Acabou/ }).check();
      await conferir("recusar", "F4-0329");
      await page.keyboard.press("Escape");
      corpo = fila([
        pedido(35, "Ana Paula", "Rafael", "bar", 4, [
          item("Caipirinha de limão", 2, "recusado", { motivoDaRecusa: "acabou", textoDaRecusa: "sem limão" }),
          item("Chopp 300ml", 4, "novo"),
        ]),
      ]);
      await page.reload();
      await expect(page.getByText("Acabou: sem limão. Avisamos o garçom.")).toBeVisible();
      await conferir("recusado", "F4-0329");

      corpo = fila([], { usaFila: false });
      await page.reload();
      await expect(page.getByRole("heading", { name: /não usa fila de preparo/ })).toBeVisible();
      await conferir("sem-fila");
    });
  }
}

const seed = lerSeed();

async function entrar(browser: Browser, caminho: string, usuario: string, organizacao?: string): Promise<Page> {
  const page = await (await browser.newContext()).newPage();
  await page.goto(caminho);
  await page.getByLabel("Usuário ou e-mail").fill(usuario);
  if (organizacao) {
    await page.getByLabel("Código da organização").fill(organizacao);
  }

  await page.getByLabel("Senha").fill(SENHA);
  await page.getByRole("button", { name: "Entrar" }).click();
  return page;
}

test("a round the waiter sends shows up in the kitchen and goes all the way to the table", async ({ browser }) => {
  test.skip(!process.env["E2E_API"] || seed === null, "needs the API running, the seed and E2E_API=1");
  const nome = `Cozinha ${test.info().project.name.slice(-3)} ${Date.now() % 100000}`;
  const cozinha = await entrar(browser, "/salao/entrar", "dono@bar-a.test");
  await expect(cozinha.getByRole("button", { name: "Entrar" })).toHaveCount(0);
  await cozinha.goto("/gestao/cozinha");
  const aberta = cozinha.getByRole("heading", { name: "Novos" }).or(cozinha.getByRole("tab", { name: "Novos" }));
  await expect(aberta).toBeVisible();

  const garcom = await entrar(browser, "/salao/entrar", "garcom2", seed!.organizacaoA);
  await garcom.getByRole("button", { name: "Nova comanda" }).click();
  await garcom.getByRole("dialog", { name: "Nova comanda" }).getByRole("button", { name: "Dar um nome" }).click();
  await garcom.getByLabel("Nome da comanda").fill(nome);
  await garcom.getByRole("dialog", { name: "Dar um nome" }).getByRole("button", { name: "OK" }).click();
  await garcom.getByRole("tab", { name: "Porções" }).click();
  await garcom.getByRole("button", { name: "Adicionar Porção de batata" }).click();
  await garcom.getByRole("button", { name: "Enviar", exact: true }).click();
  await garcom.getByRole("dialog", { name: "Enviar rodada" }).getByRole("button", { name: "Enviar agora" }).click();
  await expect(garcom.getByText("Rodada enviada", { exact: false })).toBeVisible();

  // Nobody reloads the kitchen: the order comes by the stream.
  const celular = test.info().project.name.startsWith("phone");
  const coluna = (titulo: string) =>
    (celular ? cozinha.getByRole("tabpanel") : cozinha.getByRole("region", { name: titulo }))
      .getByRole("listitem")
      .filter({ hasText: nome });
  // The phone shows one step at a time.
  const abrir = async (aba: string) => {
    if (celular) {
      await cozinha.getByRole("tab", { name: aba }).click();
    }
  };
  await expect(coluna("Novos").first()).toContainText("Porção de batata");
  await expect(coluna("Novos").first()).toContainText("Cozinha");
  await cozinha.getByRole("button", { name: new RegExp(`^Começar: .*${nome}`) }).click();
  await abrir("Em preparo");
  await expect(coluna("Em preparo").first()).toBeVisible();
  await cozinha.getByRole("button", { name: new RegExp(`^Marcar pronto: .*${nome}`) }).click();
  await abrir("Prontos");
  await expect(coluna("Prontos para servir").first()).toBeVisible();
  // The waiter hears of it without reloading, and no longer once it is delivered.
  const pronto = garcom.getByRole("region", { name: "Central de avisos" }).getByText(nome);
  await garcom.goto("/salao");
  await garcom.getByRole("button", { name: /^Avisos/ }).click();
  await garcom.getByRole("tab", { name: /^Avisos/ }).click();
  await expect(pronto).toBeVisible();
  await cozinha.getByRole("button", { name: new RegExp(`^Entregue: .*${nome}`) }).click();
  await expect(coluna("Prontos para servir")).toHaveCount(0);
  await expect(pronto).toHaveCount(0);
  await cozinha.reload();
  await expect(aberta).toBeVisible();
  await expect(cozinha.getByRole("listitem").filter({ hasText: nome })).toHaveCount(0);
});
