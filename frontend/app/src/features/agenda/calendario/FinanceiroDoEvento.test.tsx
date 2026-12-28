import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../../test-utils";
import {
  corpoDoFinanceiro,
  custoNovo,
  errosDosCustos,
  formularioDoFinanceiro,
  fraseDaComparacao,
  totais,
} from "./financeiro";

type Ocorrencia = components["schemas"]["OcorrenciaDto"];
type Financeiro = components["schemas"]["FinanceiroDoEventoDto"];
type Resultado = components["schemas"]["ResultadoDoEventoDto"];

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-11-27T15:00:00"));
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

const CENTRO = "0197e2e0-0000-7000-8000-0000000000a1";
const VER = [...TODAS_AS_PERMISSOES, "calendario:ver", "evento:ver-resultado"];
const EDITAR = [...VER, "evento:editar-financeiro", "produto:ver"];

const show: Ocorrencia = {
  itemId: "e1",
  tipo: "evento",
  titulo: "Pagode do Zé",
  descricao: null,
  data: "2026-11-27",
  diaInteiro: false,
  horaInicio: "20:00",
  horaFim: "23:00",
  cor: "#2563eb",
  unidadeId: CENTRO,
  responsaveis: [],
  recorrente: false,
  dataOriginal: "2026-11-27",
  editada: false,
  concluida: false,
  atrasada: false,
  lembreteMinutos: null,
  visibilidade: "unidade",
  criadoPor: "u-1",
  pedeConfirmacao: false,
  confirmacoes: [],
};
const semanal: Ocorrencia = { ...show, recorrente: true };

const vazio: Financeiro = {
  itemId: "e1",
  data: null,
  recorrente: false,
  motivo: null,
  origem: "nenhuma",
  tipo: null,
  atracao: null,
  custos: [],
  couvertCentavos: null,
  produtoId: null,
  produtoNome: null,
  consumacaoMinimaCentavos: null,
  previstoCentavos: 0,
  realCentavos: null,
  versao: 0,
  tiposUsados: ["Samba"],
  atracoesUsadas: ["Banda Sol"],
};
const daSerie: Financeiro = {
  ...vazio,
  data: "2026-11-27",
  recorrente: true,
  origem: "serie",
  atracao: "Banda Sol",
  custos: [
    { id: "c1", descricao: "Cachê", previstoCentavos: 80000, realCentavos: null, contaGerada: false, conta: null },
  ],
  couvertCentavos: 1500,
  previstoCentavos: 80000,
};

const ROTA = "/calendario/itens/{id}/financeiro" as const;
const ROTA_DO_RESULTADO = "/calendario/itens/{id}/financeiro/resultado" as const;
const semResultado: Resultado = {
  itemId: "e1",
  data: null,
  motivo: null,
  estado: "nao-comecou",
  resultadoCentavos: null,
  vendas: null,
  custos: { previstoCentavos: 0, realCentavos: null, usadoCentavos: 0, semReal: 0 },
  comandas: 0,
  comandasAbertas: 0,
  naMesmaHora: [],
  podeRecalcular: false,
  comparacao: null,
  empateCentavos: null,
  empateFaltaCusto: false,
};
const sobrou: Resultado = {
  ...semResultado,
  estado: "fechado",
  resultadoCentavos: 324000,
  vendas: {
    consumoCentavos: 600000,
    couvertCentavos: 90000,
    couvertQuantidade: 60,
    custoDoVendidoCentavos: 250000,
    produtosSemCusto: 1,
  },
  custos: { previstoCentavos: 105000, realCentavos: 91000, usadoCentavos: 116000, semReal: 1 },
  comandas: 40,
  podeRecalcular: true,
};
const resultado = (r: Resultado) => () => jsonDoContrato("get", ROTA_DO_RESULTADO, 200, r);
const responde = (f: Financeiro) => () => jsonDoContrato("get", ROTA, 200, f);

type Stubs = Parameters<typeof stubRede>[0];
const base = (extra: Stubs = {}, permissoes = EDITAR, evento = show, ligadas = ["resultado-de-evento"]): Stubs => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /funcionalidades": json({ ligadas }),
  "GET /unidades": jsonDoContrato("get", "/unidades", 200, [{ id: CENTRO, nome: "Unidade Centro" }]),
  "GET /calendario": jsonDoContrato("get", "/calendario", 200, [evento]),
  "GET /calendario/sistema": jsonDoContrato("get", "/calendario/sistema", 200, []),
  "POST /calendario/lembretes/receber": jsonDoContrato("post", "/calendario/lembretes/receber", 200, []),
  "GET /calendario/itens/:id": json({ id: "e1", versao: 1, recorrencia: null }),
  "GET /calendario/itens/:id/financeiro": responde(vazio),
  "GET /calendario/itens/:id/financeiro/resultado": resultado(semResultado),
  "GET /cardapio/produtos": json([
    { id: "p1", categoriaId: "k1", codigo: "90", nome: "Couvert artístico", precoCentavos: 2000 },
  ]),
  ...extra,
});

async function abrirDetalhe() {
  await renderEm("/gestao/calendario");
  await userEvent.click(await screen.findByRole("button", { name: /Pagode do Zé/ }));
  return within(await screen.findByRole("dialog", { name: "Pagode do Zé" }));
}

async function abrirAba() {
  const janela = await abrirDetalhe();
  await userEvent.click(await janela.findByRole("tab", { name: "Financeiro" }));
  return janela;
}

describe("aba Financeiro do evento", () => {
  it("is not offered while the platform has the area off, nor to who may not see values", async () => {
    const chamadas = stubRede(base({}, EDITAR, show, []));
    const desligada = await abrirDetalhe();
    expect(desligada.getByText("Unidade Centro")).toBeVisible();
    expect(desligada.queryByRole("tab", { name: "Financeiro" })).toBeNull();
    expect(chamadas.some((c) => c.path.endsWith("/financeiro"))).toBe(false);
  });

  it("shows the common sheet, without a hint of values, to who only sees the calendar", async () => {
    stubRede(base({}, [...TODAS_AS_PERMISSOES, "calendario:ver"]));
    const janela = await abrirDetalhe();
    expect(janela.getByText("Unidade Centro")).toBeVisible();
    expect(janela.queryByRole("tab")).toBeNull();
  });

  it("saves the act, its cost and the cover charge", async () => {
    const chamadas = stubRede(
      base({ "PUT /calendario/itens/:id/financeiro": jsonDoContrato("put", ROTA, 200, { ...vazio, versao: 1 }) }),
    );
    const janela = await abrirAba();
    await userEvent.type(await janela.findByRole("combobox", { name: "Atração" }), "Banda Sol");
    const cache = within(janela.getByRole("group", { name: "Cachê" }));
    await userEvent.type(cache.getByRole("textbox", { name: "Previsto" }), "80000");
    await userEvent.type(janela.getByRole("textbox", { name: "Couvert por pessoa" }), "1500");
    expect(janela.getByText("Previsto", { selector: "span" })).toHaveTextContent("Previsto R$ 800,00");
    await userEvent.click(janela.getByRole("button", { name: "Salvar valores" }));
    expect(await janela.findByText("Valores salvos.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      data: null,
      tipo: null,
      atracao: "Banda Sol",
      custos: [{ custoId: null, descricao: "Cachê", previstoCentavos: 80000, realCentavos: null }],
      couvertCentavos: 1500,
      produtoId: null,
      consumacaoMinimaCentavos: null,
      versao: 0,
    });
  });

  it("fills the cover charge with the price of the chosen product", async () => {
    stubRede(base());
    const janela = await abrirAba();
    await userEvent.click(await janela.findByText("Mais opções"));
    await janela.findByRole("option", { name: "Couvert artístico" });
    await userEvent.selectOptions(janela.getByRole("combobox", { name: "Couvert no cardápio" }), "p1");
    expect(janela.getByRole("textbox", { name: "Couvert por pessoa" })).toHaveValue(formatBRL(2000));
  });

  it("asks for what a cost still needs before sending", async () => {
    const chamadas = stubRede(base());
    const janela = await abrirAba();
    await userEvent.click(await janela.findByRole("button", { name: "Adicionar custo" }));
    const novo = within(janela.getByRole("group", { name: "Custo 2" }));
    await userEvent.type(novo.getByRole("textbox", { name: "Previsto" }), "5000");
    await userEvent.click(janela.getByRole("button", { name: "Salvar valores" }));
    expect(await janela.findByText("Diga o que é este custo.")).toBeVisible();
    expect(novo.getByRole("textbox", { name: "Descrição" })).toHaveFocus();
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);
  });

  it("gives one date its own values without touching the series, and takes them back", async () => {
    const propria: Financeiro = { ...daSerie, origem: "data", versao: 1 };
    let atual = daSerie;
    const chamadas = stubRede(
      base(
        {
          "GET /calendario/itens/:id/financeiro": () => responde(atual)(),
          "PUT /calendario/itens/:id/financeiro": () => {
            atual = propria;
            return responde(propria)();
          },
          "DELETE /calendario/itens/:id/financeiro": () => {
            atual = daSerie;
            return responde(daSerie)();
          },
        },
        EDITAR,
        semanal,
      ),
    );
    const janela = await abrirAba();
    expect(await janela.findByText(/Esta data usa os valores de todas as datas/)).toBeVisible();
    await userEvent.type(
      within(janela.getByRole("group", { name: "Cachê" })).getByRole("textbox", { name: "Real" }),
      "90000",
    );
    await userEvent.click(janela.getByRole("button", { name: "Salvar valores" }));
    expect(await janela.findByText("Valores salvos só para esta data.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({
      data: "2026-11-27",
      custos: [{ custoId: "c1", descricao: "Cachê", previstoCentavos: 80000, realCentavos: 90000 }],
    });
    await userEvent.click(await janela.findByRole("button", { name: "Usar os de todas as datas" }));
    expect(await janela.findByText("Esta data voltou a usar os valores de todas.")).toBeVisible();
    expect(chamadas.some((c) => c.method === "DELETE")).toBe(true);
  });

  it("does not ask for what was really spent in the values of every date", async () => {
    stubRede(
      base(
        { "GET /calendario/itens/:id/financeiro": responde({ ...daSerie, data: null, versao: 2 }) },
        EDITAR,
        semanal,
      ),
    );
    const janela = await abrirAba();
    await userEvent.click(await janela.findByRole("button", { name: "Todas as datas" }));
    expect(await janela.findByText(/inclusive as que já passaram/)).toBeVisible();
    expect(janela.getByRole("textbox", { name: "Valor" })).toHaveValue(formatBRL(80000));
    expect(janela.queryByRole("textbox", { name: "Real" })).toBeNull();
  });

  it("explains what the event still needs, and offers nothing to save", async () => {
    stubRede(base({ "GET /calendario/itens/:id/financeiro": responde({ ...vazio, motivo: "sem-horario" }) }));
    const janela = await abrirAba();
    expect(await janela.findByText(/Falta a hora de início e de fim/)).toBeVisible();
    expect(janela.queryByRole("button", { name: "Salvar valores" })).toBeNull();
  });

  it("is read only without the right to edit", async () => {
    stubRede(base({ "GET /calendario/itens/:id/financeiro": responde({ ...daSerie, produtoNome: "Couvert" }) }, VER));
    const janela = await abrirAba();
    expect(await janela.findByText("Banda Sol")).toBeVisible();
    expect(janela.getByText("Previsto R$ 800,00", { selector: "dd" })).toBeVisible();
    expect(janela.queryByRole("textbox")).toBeNull();
    expect(janela.queryByRole("button", { name: "Salvar valores" })).toBeNull();
  });

  it("offers the current values when somebody saved in between", async () => {
    const ler = vi.fn(responde(vazio));
    stubRede(
      base({
        "GET /calendario/itens/:id/financeiro": ler,
        "PUT /calendario/itens/:id/financeiro": json({ codigo: "versao-desatualizada" }, { status: 409 }),
      }),
    );
    const janela = await abrirAba();
    await userEvent.type(await janela.findByRole("textbox", { name: "Couvert por pessoa" }), "10");
    await userEvent.click(janela.getByRole("button", { name: "Salvar valores" }));
    expect(await janela.findByText(/Outra pessoa mudou estes valores/)).toBeVisible();
    await userEvent.click(janela.getByRole("button", { name: "Ver os valores atuais" }));
    await waitFor(() => expect(ler).toHaveBeenCalledTimes(2));
  });
});

describe("resultado do evento", () => {
  const RESULTADO = "GET /calendario/itens/:id/financeiro/resultado";
  const comum = {
    datas: ["2026-11-20", "2026-11-13"],
    vendasMediaCentavos: 200000,
    vendasAMaisCentavos: null,
    resultadoAMaisCentavos: null,
  };

  it("says before the event how much to sell and how much an ordinary Friday sells", async () => {
    stubRede(base({ [RESULTADO]: resultado({ ...semResultado, empateCentavos: 100000, comparacao: comum }) }));
    const janela = await abrirAba();
    expect(await janela.findByText("Para empatar, é preciso vender R$ 1.000,00")).toBeVisible();
    expect(janela.getByText("Em uma sexta comum, a casa vende R$ 2.000,00 nesse horário.")).toBeVisible();
  });

  it("says there is no base to compare, and never a break-even without a known margin", async () => {
    stubRede(base({ [RESULTADO]: resultado({ ...semResultado, empateFaltaCusto: true }) }));
    const janela = await abrirAba();
    expect(await janela.findByText(/são necessárias duas sextas sem evento, com a casa aberta/)).toBeVisible();
    expect(janela.getByText(/complete o custo dos produtos no cardápio/)).toBeVisible();
    expect(janela.queryByText(/Para empatar/)).toBeNull();
  });

  it("says after the event how much more it brought, and with what it was compared", async () => {
    const comparacao = { ...comum, vendasAMaisCentavos: 490000, resultadoAMaisCentavos: -12000 };
    stubRede(base({ [RESULTADO]: resultado({ ...sobrou, comparacao, empateCentavos: 180000 }) }, VER));
    const janela = await abrirAba();
    expect(
      await janela.findByText(
        "Vendeu R$ 4.900,00 a mais que em uma sexta comum. Já pagos os custos do evento, sobrou R$ 120,00 a menos.",
      ),
    ).toBeVisible();
    await userEvent.click(janela.getByText("Ver a conta"));
    expect(janela.getByText("Média de 20/11, 13/11, sem evento, no mesmo horário")).toBeVisible();
    expect(janela.getByText("Vendas para empatar")).toBeVisible();
  });

  it("names the weekday of the event and does not compare what is not over", () => {
    const final = { estado: "fechado", comparacao: { ...comum, vendasAMaisCentavos: 0 } };
    expect(fraseDaComparacao(final, "2026-11-28")).toBe("Vendeu o mesmo que em um sábado comum.");
    expect(fraseDaComparacao({ ...final, estado: "provisorio" }, "2026-11-28")).toBeNull();
    expect(fraseDaComparacao({ estado: "mes-arquivado", comparacao: null }, "2026-11-28")).toBeNull();
    expect(fraseDaComparacao({ estado: "fechado", comparacao: null }, "2026-11-28")).toMatch(
      /necessários dois sábados/,
    );
  });

  it("answers in one sentence and opens the sum behind it", async () => {
    stubRede(base({ [RESULTADO]: resultado(sobrou) }, VER));
    const janela = await abrirAba();
    const parte = within(await janela.findByRole("region", { name: "Resultado do evento" }));
    expect(parte.getByText("Sobrou R$ 3.240,00")).toBeVisible();
    expect(parte.queryByText(/Provisório/)).toBeNull();
    await userEvent.click(parte.getByText("Ver a conta"));
    for (const texto of ["R$ 6.000,00", "Couvert (60)", "R$ 900,00", "-R$ 2.500,00", "-R$ 1.160,00"]) {
      expect(parte.getByText(texto)).toBeVisible();
    }
    expect(parte.getByText("Previsto R$ 1.050,00 · Real R$ 910,00")).toBeVisible();
    expect(parte.getByText("1 custo sem valor real entrou pelo previsto.")).toBeVisible();
    expect(parte.getByText(/1 produto vendido não tem o custo completo/)).toBeVisible();
    expect(parte.queryByRole("button", { name: "Calcular de novo" })).toBeNull();
  });

  it("says that it may still change, and that another event shares the hour", async () => {
    stubRede(
      base({
        [RESULTADO]: resultado({
          ...sobrou,
          estado: "provisorio",
          resultadoCentavos: -5000,
          comandasAbertas: 2,
          naMesmaHora: ["Jogo"],
          podeRecalcular: false,
        }),
      }),
    );
    const janela = await abrirAba();
    expect(await janela.findByText("Por enquanto, faltou R$ 50,00")).toBeVisible();
    expect(
      janela.getByText("Provisório: 2 comandas do evento ainda estão abertas e não entraram na conta."),
    ).toBeVisible();
    expect(janela.getByText(/Na mesma hora: Jogo\./)).toBeVisible();
  });

  it("calculates again on request, and says when the month is gone", async () => {
    const respostas = [
      jsonDoContrato("post", `${ROTA_DO_RESULTADO}/recalcular`, 200, { ...sobrou, resultadoCentavos: 0 }),
      json({ codigo: "mes-arquivado" }, { status: 409 }),
    ];
    stubRede(
      base({
        [RESULTADO]: resultado(sobrou),
        "POST /calendario/itens/:id/financeiro/resultado/recalcular": () => respostas.shift() as Response,
      }),
    );
    const janela = await abrirAba();
    await userEvent.click(await janela.findByText("Ver a conta"));
    await userEvent.click(janela.getByRole("button", { name: "Calcular de novo" }));
    expect(await janela.findByText("Empatou")).toBeVisible();
    await userEvent.click(janela.getByRole("button", { name: "Calcular de novo" }));
    expect(await janela.findByText(/já foram arquivadas/)).toBeVisible();
  });

  it("reads the result of the date, never of the whole series", async () => {
    const chamadas = stubRede(base({ [RESULTADO]: resultado(sobrou) }, EDITAR, semanal));
    const janela = await abrirAba();
    expect(await janela.findByText("Sobrou R$ 3.240,00")).toBeVisible();
    await userEvent.click(janela.getByRole("button", { name: "Todas as datas" }));
    expect(await janela.findByText(/inclusive as que já passaram/)).toBeVisible();
    expect(janela.queryByText("Sobrou R$ 3.240,00")).toBeNull();
    expect(chamadas.filter((c) => c.path.endsWith("/resultado"))).toHaveLength(1);
  });

  it("explains why there is none, and keeps the form when it cannot be read", async () => {
    const respostas = [json({}, { status: 500 }), resultado({ ...semResultado, estado: "mes-arquivado" })()];
    stubRede(base({ [RESULTADO]: () => respostas.shift() as Response }));
    const janela = await abrirAba();
    expect(await janela.findByText("Não foi possível calcular o resultado do evento.")).toBeVisible();
    expect(await janela.findByRole("button", { name: "Salvar valores" })).toBeVisible();
    await userEvent.click(janela.getByRole("button", { name: "Tentar novamente" }));
    expect(await janela.findByText(/arquivadas, então não dá mais/)).toBeVisible();
  });
});

describe("conta a pagar do custo", () => {
  const CATEGORIAS = [
    { id: "k-1", nome: "Marketing", ativo: true, tipo: "despesa", grupo: "marketing" },
    { id: "k-2", nome: "Terceiros", ativo: true, tipo: "despesa", grupo: "servicos" },
  ];
  const GERAR = [...EDITAR, "conta-pagar:ver", "conta-pagar:criar"];
  const LIGADAS = ["resultado-de-evento", "financeiro"];
  const comConta = (conta: Partial<NonNullable<Financeiro["custos"][number]["conta"]>>, contaGerada = true) => ({
    ...daSerie,
    custos: [
      {
        ...(daSerie.custos[0] as Financeiro["custos"][number]),
        contaGerada,
        conta: { id: "b1", situacao: "aberta", valorCentavos: 80000, pagoCentavos: 0, venceEm: "2026-11-27", ...conta },
      },
    ],
  });
  const rede = (lido: Financeiro, extra: Stubs = {}, permissoes = GERAR, ligadas = LIGADAS) =>
    stubRede(
      base(
        {
          "GET /calendario/itens/:id/financeiro": responde(lido),
          "GET /financeiro/categorias": jsonDoContrato("get", "/financeiro/categorias", 200, CATEGORIAS),
          ...extra,
        },
        permissoes,
        semanal,
        ligadas,
      ),
    );
  const ROTA_DA_CONTA = "/calendario/itens/{id}/financeiro/contas" as const;

  it("generates it with the day of the event and the usual category, and keeps what was being typed", async () => {
    const chamadas = rede(daSerie, {
      "POST /calendario/itens/:id/financeiro/contas": jsonDoContrato("post", ROTA_DA_CONTA, 200, comConta({})),
    });
    const janela = await abrirAba();
    await userEvent.type(await janela.findByRole("combobox", { name: "Tipo" }), "Samba");
    await userEvent.click(janela.getByRole("button", { name: "Gerar conta a pagar" }));
    expect(await janela.findByRole("group", { name: /^Conta a pagar de R\$\s800,00$/ })).toBeVisible();
    expect(await janela.findByLabelText("Vencimento")).toHaveValue("2026-11-27");
    expect(janela.getByRole("combobox", { name: "Categoria" })).toHaveValue("k-2");
    await userEvent.click(janela.getByRole("button", { name: "Gerar conta" }));
    expect(await janela.findByText("Vence hoje")).toBeVisible();
    expect(chamadas.find((c) => c.method === "POST" && c.path.endsWith("/contas"))?.body).toEqual({
      data: "2026-11-27",
      custoId: "c1",
      valorCentavos: 80000,
      venceEm: "2026-11-27",
      categoriaId: "k-2",
    });
    expect(janela.getByRole("combobox", { name: "Tipo" })).toHaveValue("Samba");
    expect(janela.queryByRole("button", { name: /Gerar/ })).toBeNull();
    expect(janela.queryByRole("button", { name: "Remover Cachê" })).toBeNull();
  });

  it("asks to save first when the value on the screen is not the stored one", async () => {
    rede(daSerie);
    const janela = await abrirAba();
    const cache = within(await janela.findByRole("group", { name: "Cachê" }));
    await userEvent.type(cache.getByRole("textbox", { name: "Real" }), "90000");
    expect(cache.getByText("Salve os valores para gerar a conta a pagar.")).toBeVisible();
    expect(cache.queryByRole("button", { name: "Gerar conta a pagar" })).toBeNull();
  });

  it("says a cancelled bill is cancelled and offers another one", async () => {
    rede(comConta({ situacao: "cancelada" }, false));
    const janela = await abrirAba();
    expect(await janela.findByText("Cancelada")).toBeVisible();
    expect(janela.getByRole("button", { name: "Gerar outra conta a pagar" })).toBeVisible();
  });

  it("offers the current values when the cost changed in between", async () => {
    rede(daSerie, {
      "POST /calendario/itens/:id/financeiro/contas": json({ codigo: "versao-desatualizada" }, { status: 409 }),
    });
    const janela = await abrirAba();
    await userEvent.click(await janela.findByRole("button", { name: "Gerar conta a pagar" }));
    await janela.findByLabelText("Vencimento");
    await userEvent.keyboard("{Enter}");
    expect(await janela.findByRole("button", { name: "Ver os valores atuais" })).toBeVisible();
  });

  it("asks for the due date and the category when they are missing", async () => {
    const chamadas = rede(daSerie, {
      "GET /financeiro/categorias": jsonDoContrato("get", "/financeiro/categorias", 200, CATEGORIAS.slice(0, 1)),
    });
    const janela = await abrirAba();
    await userEvent.click(await janela.findByRole("button", { name: "Gerar conta a pagar" }));
    await userEvent.clear(await janela.findByLabelText("Vencimento"));
    await userEvent.click(janela.getByRole("button", { name: "Gerar conta" }));
    expect(janela.getByText("Escolha o vencimento.")).toBeVisible();
    expect(janela.getByText("Escolha a categoria.")).toBeVisible();
    expect(chamadas.some((c) => c.path.endsWith("/contas"))).toBe(false);
  });

  it.each([
    ["without the right to create bills", [...EDITAR, "conta-pagar:ver"], LIGADAS],
    ["with Financeiro off", GERAR, ["resultado-de-evento"]],
  ])("is not offered %s", async (_, permissoes, ligadas) => {
    rede(daSerie, {}, permissoes, ligadas);
    const janela = await abrirAba();
    expect(await janela.findByRole("group", { name: "Cachê" })).toBeVisible();
    expect(janela.queryByRole("button", { name: /Gerar/ })).toBeNull();
  });

  it("shows only that it exists to who may not see bills", async () => {
    const sem = comConta({});
    rede({ ...sem, custos: sem.custos.map((c) => ({ ...c, conta: null })) }, {}, VER);
    const janela = await abrirAba();
    expect(await janela.findByText("Conta a pagar já gerada.")).toBeVisible();
  });
});

describe("custos na tela", () => {
  it("leaves out the suggested row nobody filled in, but not a cost that lost its value", () => {
    const form = formularioDoFinanceiro(vazio);
    expect(errosDosCustos(form.custos)).toEqual({});
    expect(corpoDoFinanceiro(form, null, 0).custos).toEqual([]);
    const semValor = { ...custoNovo("Som"), chave: "s" };
    expect(errosDosCustos([semValor])).toEqual({ s: { valor: "Informe um valor ou remova o custo." } });
  });

  it("keeps a real zero apart from nothing spent yet", () => {
    expect(totais([{ ...custoNovo("Som"), previsto: "500" }])).toEqual({ previsto: 500, real: null });
    expect(totais([{ ...custoNovo("Som"), previsto: "500", real: "0" }])).toEqual({ previsto: 500, real: 0 });
  });
});
