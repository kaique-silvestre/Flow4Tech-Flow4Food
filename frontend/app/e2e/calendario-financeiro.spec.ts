import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { alvosMenoresQue44, emCadaTela, permitir } from "./capturas";

/** F4-0361: the "Financeiro" tab of an event in /gestao/calendario. The answers follow openapi.json. */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Financeiro = components["schemas"]["FinanceiroDoEventoDto"];
type Resultado = components["schemas"]["ResultadoDoEventoDto"];

const CENTRO = "0197e2e0-0000-7000-8000-0000000000a1";
const VER = ["comanda:ver", "calendario:ver", "evento:ver-resultado"];
const EDITAR = [
  ...VER,
  "calendario:gerenciar",
  "evento:editar-financeiro",
  "produto:ver",
  "conta-pagar:ver",
  "conta-pagar:criar",
];

const EVENTO = {
  itemId: "e1",
  tipo: "evento",
  titulo: "Pagode de sexta",
  descricao: null,
  data: "2026-11-27",
  diaInteiro: false,
  horaInicio: "19:00",
  horaFim: "23:00",
  cor: "#d97706",
  unidadeId: CENTRO,
  responsaveis: [],
  recorrente: true,
  dataOriginal: "2026-11-27",
  editada: false,
  concluida: false,
  atrasada: false,
  lembreteMinutos: null,
  visibilidade: "unidade",
  criadoPor: "u-1",
  pedeConfirmacao: false,
  confirmacoes: [],
} satisfies components["schemas"]["OcorrenciaDto"];

const VALORES: Financeiro = {
  itemId: "e1",
  data: "2026-11-27",
  recorrente: true,
  motivo: null,
  origem: "data",
  tipo: "Música ao vivo",
  atracao: "Grupo Raiz do Samba",
  custos: [
    { id: "c1", descricao: "Cachê", previstoCentavos: 80000, realCentavos: 90000, contaGerada: false, conta: null },
    {
      id: "c2",
      descricao: "Som e luz",
      previstoCentavos: 25000,
      realCentavos: 25000,
      contaGerada: true,
      conta: { id: "b1", situacao: "aberta", valorCentavos: 25000, pagoCentavos: 0, venceEm: "2026-11-30" },
    },
  ],
  couvertCentavos: 1500,
  produtoId: null,
  produtoNome: null,
  consumacaoMinimaCentavos: null,
  previstoCentavos: 105000,
  realCentavos: 115000,
  versao: 1,
  tiposUsados: [],
  atracoesUsadas: [],
};

const NAO_COMECOU: Resultado = {
  itemId: "e1",
  data: "2026-11-27",
  motivo: null,
  estado: "nao-comecou",
  resultadoCentavos: null,
  vendas: null,
  custos: { previstoCentavos: 105000, realCentavos: 115000, usadoCentavos: 115000, semReal: 0 },
  comandas: 0,
  comandasAbertas: 0,
  naMesmaHora: [],
  podeRecalcular: false,
  comparacao: null,
  empateCentavos: null,
  empateFaltaCusto: false,
};
const FECHADO: Resultado = {
  ...NAO_COMECOU,
  estado: "fechado",
  resultadoCentavos: 324000,
  vendas: {
    consumoCentavos: 612000,
    couvertCentavos: 90000,
    couvertQuantidade: 60,
    custoDoVendidoCentavos: 263000,
    produtosSemCusto: 0,
  },
  comandas: 41,
  podeRecalcular: true,
};

async function abrir(
  page: Page,
  financeiro: Partial<Financeiro> = {},
  permissoes = EDITAR,
  resultado: Resultado = NAO_COMECOU,
) {
  await permitir(page, permissoes);
  const rotas: [string, unknown][] = [
    ["/funcionalidades", { ligadas: ["calendario", "resultado-de-evento", "financeiro"] }],
    ["/calendario", [EVENTO]],
    ["/calendario/itens/e1", { id: "e1", versao: 1, recorrencia: { frequencia: "semanal", intervalo: 1 } }],
    ["/calendario/itens/e1/financeiro", { ...VALORES, ...financeiro }],
    ["/calendario/itens/e1/financeiro/resultado", resultado],
    ["/unidades", [{ id: CENTRO, nome: "Unidade Centro" }]],
    ["/cardapio/produtos", []],
    ["/financeiro/categorias", [{ id: "k1", nome: "Terceiros", ativo: true, tipo: "despesa", grupo: "servicos" }]],
  ];
  for (const [caminho, corpo] of rotas) {
    await page.route(
      (url) => url.pathname === caminho,
      (route) => route.fulfill({ json: corpo }),
    );
  }

  await page.goto("/gestao/calendario");
  await page.getByRole("tablist", { name: "Visualização" }).getByRole("tab", { name: "Lista" }).click();
  await page.getByRole("button", { name: /Pagode de sexta/ }).click();
  const janela = page.getByRole("dialog", { name: "Pagode de sexta" });
  await janela.getByRole("tab", { name: "Financeiro" }).click();
  return janela;
}

emCadaTela("calendario financeiro", "F4-0361", ({ fotografar }) => {
  test("shows the values of one date", async ({ page }) => {
    const janela = await abrir(page);
    await expect(janela.getByText("Esta data tem valores próprios.")).toBeVisible();
    await fotografar(page, "uma-data");
  });

  test("shows the values of every date", async ({ page }) => {
    const janela = await abrir(page, { origem: "serie", versao: 0 });
    await janela.getByRole("button", { name: "Todas as datas" }).click();
    await expect(janela.getByRole("textbox", { name: "Valor" }).first()).toBeVisible();
    await fotografar(page, "todas-as-datas");
  });

  test("starts with the act fee suggested and shows the error of a cost", async ({ page }) => {
    const janela = await abrir(page, { origem: "nenhuma", custos: [], atracao: null, tipo: null, versao: 0 });
    await expect(janela.getByRole("group", { name: "Cachê" })).toBeVisible();
    await fotografar(page, "vazio");
    await janela.getByRole("button", { name: "Adicionar custo" }).click();
    await janela.getByRole("group", { name: "Custo 2" }).getByRole("textbox", { name: "Previsto" }).fill("5000");
    await janela.getByRole("button", { name: "Salvar valores" }).click();
    await expect(janela.getByText("Diga o que é este custo.")).toBeVisible();
    await fotografar(page, "erro-no-custo");
  });

  test("turns a cost into a bill to pay", async ({ page }) => {
    const janela = await abrir(page);
    await janela.getByRole("button", { name: "Gerar conta a pagar" }).click();
    await expect(janela.getByLabel("Vencimento")).toHaveValue("2026-11-27");
    await expect(janela.getByRole("combobox", { name: "Categoria" })).toHaveValue("k1");
    await fotografar(page, "gerar-conta");
  });

  test("explains what is missing", async ({ page }) => {
    const janela = await abrir(page, { motivo: "sem-horario", origem: "nenhuma", custos: [] });
    await expect(janela.getByText(/Falta a hora/)).toBeVisible();
    await fotografar(page, "falta-horario");
  });

  test("is read only without the right to edit", async ({ page }) => {
    const janela = await abrir(page, {}, VER);
    await expect(janela.getByText("Grupo Raiz do Samba")).toBeVisible();
    await fotografar(page, "consulta");
  });

  test("keeps touch targets of 44 px", async ({ page }) => {
    const janela = await abrir(page);
    await expect(janela.getByRole("textbox", { name: "Couvert por pessoa" })).toBeVisible();
    await janela.getByRole("button", { name: "Gerar conta a pagar" }).click();
    await expect(janela.getByLabel("Vencimento")).toBeVisible();
    expect(await alvosMenoresQue44(janela)).toEqual([]);
  });
});

emCadaTela("resultado do evento", "F4-0363", ({ fotografar }) => {
  test("answers in one sentence", async ({ page }) => {
    const janela = await abrir(page, {}, EDITAR, FECHADO);
    await expect(janela.getByText("Sobrou R$ 3.240,00")).toBeVisible();
    await fotografar(page, "sobrou");
    await janela.getByText("Ver a conta").click();
    await expect(janela.getByText("Couvert (60)")).toBeVisible();
    await fotografar(page, "conta");
    expect(await alvosMenoresQue44(janela)).toEqual([]);
  });

  test("says that it may still change", async ({ page }) => {
    const janela = await abrir(page, {}, VER, {
      ...FECHADO,
      estado: "provisorio",
      resultadoCentavos: -18000,
      comandasAbertas: 3,
      naMesmaHora: ["Jogo do Brasil"],
      podeRecalcular: false,
    });
    await expect(janela.getByText("Por enquanto, faltou R$ 180,00")).toBeVisible();
    await fotografar(page, "provisorio");
  });
});

const COMUM = {
  datas: ["2026-11-20", "2026-11-13", "2026-11-06", "2026-10-30"],
  vendasMediaCentavos: 318000,
  vendasAMaisCentavos: null,
  resultadoAMaisCentavos: null,
};

emCadaTela("comparar o evento", "F4-0364", ({ fotografar }) => {
  test("says how much to sell before the event", async ({ page }) => {
    const janela = await abrir(page, {}, EDITAR, { ...NAO_COMECOU, comparacao: COMUM, empateCentavos: 178300 });
    await expect(janela.getByText("Para empatar, é preciso vender R$ 1.783,00")).toBeVisible();
    await fotografar(page, "antes");
  });

  test("says how much more it brought", async ({ page }) => {
    const janela = await abrir(page, {}, EDITAR, {
      ...FECHADO,
      comparacao: { ...COMUM, vendasAMaisCentavos: 384000, resultadoAMaisCentavos: 112000 },
      empateCentavos: 184500,
    });
    await expect(janela.getByText("Vendeu R$ 3.840,00 a mais que em uma sexta comum.")).toBeVisible();
    await janela.getByText("Ver a conta").click();
    await expect(janela.getByText("Vendas em um dia comum")).toBeVisible();
    await fotografar(page, "depois");
  });

  test("says that there is no base", async ({ page }) => {
    const janela = await abrir(page, {}, VER, { ...NAO_COMECOU, empateFaltaCusto: true });
    await expect(janela.getByText(/Ainda não dá para comparar/)).toBeVisible();
    await fotografar(page, "sem-base");
  });
});
