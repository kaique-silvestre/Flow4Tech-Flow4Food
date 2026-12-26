import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { type Browser, expect, type Page, test } from "@playwright/test";
import { comanda, semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";
import { lerSeed, SENHA } from "./seed";

/**
 * F4-0330: the step of the kitchen on the floor and its counters. First the screens at the computer, the tablet and the phone, light and dark, with axe and the API answered inside the browser
 * (`CAPTURAS=1` also keeps the pictures in `.scratch/S-11-cozinha/shots/F4-0330/`); then a round against the real API, whose badge follows the kitchen with nobody reloading.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

type Resumo = components["schemas"]["ResumoDaCozinhaDto"];
const AGORA = new Date("2026-11-27T20:30:00-03:00");
const haMinutos = (n: number) => new Date(AGORA.getTime() - n * 60_000).toISOString();
const aberta = (n: number, nome: string, centavos: number, minutos: number, extra = {}) => ({
  ...comanda(n, nome, centavos),
  abertaEm: haMinutos(minutos),
  ultimaAtividadeEm: haMinutos(Math.min(minutos, 9)),
  quantidadeDeItens: 4,
  ultimoItem: { nome: "Porção de batata", quantidade: 1, lancadoEm: haMinutos(9) },
  ...extra,
});
const COMANDAS = [
  aberta(7, "Ana", 12500, 48),
  aberta(8, "7", 8900, 35, { mesaId: "m7" }),
  aberta(9, "Balcão 1", 4200, 22, { garcomNome: "Rafael", contaPedidaEm: haMinutos(2) }),
  aberta(10, "Beto e Carla", 15800, 12),
];
const RESUMO: Resumo = {
  usaFila: true,
  versao: 40,
  tempoAlvoMinutos: 15,
  agora: AGORA.toISOString(),
  naoProntos: [haMinutos(26), haMinutos(18), haMinutos(4)],
  prontos: 2,
  comandas: [
    {
      comandaId: "c7",
      etapa: "em-preparo",
      itens: [
        { itemId: "i1", etapa: "entregue" },
        { itemId: "i2", etapa: "em-preparo" },
        { itemId: "i3", etapa: "pronto" },
      ],
    },
    { comandaId: "c8", etapa: "pronto", itens: [] },
    { comandaId: "c9", etapa: "entregue", itens: [] },
  ],
};
const item = (id: string, posicao: number, produtoNome: string, precoCentavos: number, quantidade: number) => ({
  id,
  rodadaId: "r1",
  posicao,
  produtoId: `p${posicao}`,
  produtoNome,
  precoCentavos,
  quantidade,
  observacao: null,
  estado: "lancado",
  motivoCancelamento: null,
  canceladoPor: null,
  canceladoEm: null,
});
const ITENS = [
  item("i1", 1, "Chopp 300ml", 1250, 2),
  item("i2", 2, "Picanha na chapa", 7500, 1),
  item("i3", 3, "Porção de batata", 1900, 1),
  item("i4", 4, "Água sem gás", 600, 1),
];
const MAPA = {
  areas: [
    {
      id: "a1",
      nome: "Salão",
      mesas: [6, 7, 8].map((n) => ({
        id: `m${n}`,
        identificacao: String(n),
        capacidade: 4,
        areaId: "a1",
        status: n === 7 ? "ocupada" : "livre",
        comandasAbertas: n === 7 ? 1 : 0,
        abertaDesde: n === 7 ? haMinutos(35) : null,
      })),
    },
  ],
  semArea: [],
};
const PAINEL = {
  hoje: "2026-11-27",
  unidadeId: "u1",
  widgets: [],
  origem: { origem: "novo", diasImportados: 0, incluiLegado: false, completo: true, motivo: null, motivos: [] },
  pendencias: [{ tipo: "estoque-baixo", quantidade: 3, valorCentavos: null, rota: "/gestao/estoque", desde: null }],
};

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["tablet", { width: 820, height: 1180 }],
  ["celular", { width: 390, height: 844 }],
  ["celular-pequeno", { width: 360, height: 740 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`preparo no salão, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      await page.setViewportSize(viewport);
      await page.clock.setFixedTime(AGORA);
      await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
      await simularApi(page);
      await permitir(page, [
        "comanda:ver",
        "comanda:ver-comandas-de-outros",
        "comanda:abrir",
        "comanda:lancar-item",
        "comanda:cancelar-item",
        "comanda:fechar",
        "comanda:receber-pagamento",
        "mesa:ver",
        "produto:ver",
        "dashboard:ver",
        "cozinha:ver-fila",
      ]);
      await page.route(
        (url) => url.pathname === "/cozinha/fluxo",
        () => new Promise<void>(() => undefined),
      );
      for (const [rota, json] of Object.entries({
        "/cozinha/resumo": RESUMO,
        "/comandas": COMANDAS,
        "/comandas/c7/itens": { itens: ITENS, consumoCentavos: 12500 },
        "/mesas/mapa": MAPA,
        "/relatorios/dashboard": PAINEL,
      })) {
        await page.route(
          (url) => url.pathname === rota,
          (route) => route.fulfill({ json }),
        );
      }

      const conferir = async (nome: string) => {
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-11-cozinha", "shots", "F4-0330");
          await page.screenshot({ path: join(pasta, `${nome}-${aparelho}-${tema}.png`) });
        }

        await semRolagemLateral(page);
        await axe(page);
      };

      await page.goto("/salao");
      const lista = page.getByRole("list", { name: "Comandas abertas" });
      await expect(lista.getByText("Em preparo")).toHaveCount(1);
      await expect(lista.getByText("Pronto")).toBeVisible();
      await expect(lista.getByText("Entregue")).toBeVisible();
      await conferir("comandas");

      await page.goto("/salao/comanda/c7");
      await expect(page.getByRole("list", { name: "Itens da conta" }).getByText("Em preparo")).toBeVisible();
      await conferir("comanda");

      await page.goto("/salao/mesas");
      await page.getByRole("button", { name: /Mesa 7/ }).click();
      await expect(page.getByRole("list", { name: "Comandas desta mesa" }).getByText("Pronto")).toBeVisible();
      await conferir("mesa");

      await page.goto("/gestao/dashboard");
      await expect(page.getByText("pedidos na cozinha ou no bar passaram do tempo-alvo")).toBeVisible();
      await conferir("dashboard");

      if (aparelho.startsWith("celular")) {
        await page.goto("/salao/mais");
        await expect(page.getByRole("link", { name: /Pedidos na cozinha e bar/ })).toContainText("2 atrasados");
        await conferir("mais");
      }
    });
  }
}

const seed = lerSeed();

async function entrar(browser: Browser, usuario: string, organizacao?: string): Promise<Page> {
  const page = await (await browser.newContext()).newPage();
  await page.goto("/salao/entrar");
  await page.getByLabel("Usuário ou e-mail").fill(usuario);
  if (organizacao) {
    await page.getByLabel("Código da organização").fill(organizacao);
  }

  await page.getByLabel("Senha").fill(SENHA);
  await page.getByRole("button", { name: "Entrar" }).click();
  await expect(page.getByRole("button", { name: "Entrar" })).toHaveCount(0);
  return page;
}

test("the waiter sees the badge of the comanda follow the kitchen without reloading", async ({ browser }) => {
  test.skip(!process.env["E2E_API"] || seed === null, "needs the API running, the seed and E2E_API=1");
  const nome = `Selo ${test.info().project.name.slice(-3)} ${Date.now() % 100000}`;
  const garcom = await entrar(browser, "garcom2", seed!.organizacaoA);
  await garcom.getByRole("button", { name: "Nova comanda" }).click();
  await garcom.getByRole("dialog", { name: "Nova comanda" }).getByRole("button", { name: "Dar um nome" }).click();
  await garcom.getByLabel("Nome da comanda").fill(nome);
  await garcom.getByRole("dialog", { name: "Dar um nome" }).getByRole("button", { name: "OK" }).click();
  await garcom.getByRole("tab", { name: "Porções" }).click();
  await garcom.getByRole("button", { name: "Adicionar Porção de batata" }).click();
  await garcom.getByRole("button", { name: "Enviar", exact: true }).click();
  await garcom.getByRole("dialog", { name: "Enviar rodada" }).getByRole("button", { name: "Enviar agora" }).click();

  // The item of the open comanda first, then the list: nobody reloads either of them.
  await expect(garcom.getByRole("list", { name: "Itens da conta" }).getByText("Em preparo")).toBeVisible();
  await garcom.goto("/salao");
  const linha = garcom.getByRole("list", { name: "Comandas abertas" }).getByRole("listitem").filter({ hasText: nome });
  await expect(linha.getByText("Em preparo")).toBeVisible();

  const cozinha = await entrar(browser, "dono@bar-a.test");
  await cozinha.goto("/gestao/cozinha");
  // The phone shows one step at a time.
  const abrir = async (aba: string) => {
    if (test.info().project.name.startsWith("phone")) {
      await cozinha.getByRole("tab", { name: aba }).click();
    }
  };
  await cozinha.getByRole("button", { name: new RegExp(`^Começar: .*${nome}`) }).click();
  await abrir("Em preparo");
  await cozinha.getByRole("button", { name: new RegExp(`^Marcar pronto: .*${nome}`) }).click();
  await expect(linha.getByText("Pronto")).toBeVisible();
  await abrir("Prontos");
  await cozinha.getByRole("button", { name: new RegExp(`^Entregue: .*${nome}`) }).click();
  await expect(linha.getByText("Entregue")).toBeVisible();
});
