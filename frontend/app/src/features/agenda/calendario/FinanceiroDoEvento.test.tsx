import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../../test-utils";
import { corpoDoFinanceiro, custoNovo, errosDosCustos, formularioDoFinanceiro, totais } from "./financeiro";

type Ocorrencia = components["schemas"]["OcorrenciaDto"];
type Financeiro = components["schemas"]["FinanceiroDoEventoDto"];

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
  custos: [{ id: "c1", descricao: "Cachê", previstoCentavos: 80000, realCentavos: null }],
  couvertCentavos: 1500,
  previstoCentavos: 80000,
};

const ROTA = "/calendario/itens/{id}/financeiro" as const;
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
