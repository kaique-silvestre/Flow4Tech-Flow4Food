import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Fechamento = components["schemas"]["FechamentoDeCaixaDto"];
type Perdas = components["schemas"]["PerdasECortesiasDto"];
type Cmv = components["schemas"]["CmvPorProdutoDto"];

const MARINA = "0197e2e0-0000-7000-8000-0000000000b1";
const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const periodo = { de: "2026-12-09", ate: "2026-12-09", unidadeId: UNIDADE };

const ORIGEM_NOVA = {
  origem: "novo",
  diasImportados: 0,
  incluiLegado: false,
  completo: true,
  motivo: null,
  motivos: [],
  diasEmConflito: [],
};
const fechamento: Fechamento = {
  ...periodo,
  esperadoCentavos: 30_000,
  contadoCentavos: 29_900,
  diferencaCentavos: -100,
  origem: ORIGEM_NOVA,
  porOperador: [
    {
      operadorId: MARINA,
      turnos: 1,
      esperadoCentavos: 30_000,
      contadoCentavos: 29_900,
      diferencaCentavos: -100,
    },
  ],
  turnos: [
    {
      turnoId: "t1",
      operadorId: MARINA,
      dia: "2026-12-09",
      abertoEm: "2026-12-09T18:00:00Z",
      fechadoEm: "2026-12-09T23:00:00Z",
      fundoCentavos: 10_000,
      esperadoCentavos: 30_000,
      contadoCentavos: 29_900,
      diferencaCentavos: -100,
      situacao: "pendente",
      aprovadoPor: null,
      motivoDaAprovacao: null,
    },
  ],
};

/** The server leaves cost fields OUT of the JSON (the contract still types them as nullable), so the stub does too. */
const ausente = <T,>(corpo: object) => corpo as unknown as T;

const perdas = (comCusto: boolean): Perdas =>
  ausente<Perdas>({
    ...periodo,
    origem: ORIGEM_NOVA,
    totalDeCortesias: 1,
    valorDeTabelaDasCortesiasCentavos: 2500,
    totalDePerdas: 1,
    ...(comCusto ? { valorDasPerdasCentavos: 900 } : {}),
    cortesias: [
      {
        itemId: "i1",
        comandaId: "c1",
        dia: "2026-12-09",
        tipo: "cortesia",
        produtoNome: "Chope",
        quantidade: 1,
        valorDeTabelaCentavos: 2500,
        motivo: "Aniversário",
        responsavelId: MARINA,
      },
    ],
    perdas: [
      {
        movimentoId: "m1",
        dia: "2026-12-09",
        insumoId: "n1",
        insumoNome: "Limão",
        unidadeBase: "kg",
        quantidade: 2.5,
        ...(comCusto ? { valorCentavos: 900 } : {}),
        motivo: "Estragou",
        responsavelId: MARINA,
      },
    ],
  });

const cmv = (comCusto: boolean): Cmv =>
  ausente<Cmv>({
    ...periodo,
    receitaCentavos: 10_000,
    origem: ORIGEM_NOVA,
    ...(comCusto ? { custoCentavos: 3000, margemCentavos: 7000, cmvPontosBase: 3000 } : {}),
    produtos: [
      {
        produtoId: "p1",
        produtoNome: "Caipirinha",
        quantidade: 10,
        receitaCentavos: 10_000,
        ...(comCusto ? { custoCentavos: 3000, margemCentavos: 7000, cmvPontosBase: 3000, custoCompleto: true } : {}),
      },
    ],
  });

const rede = (permissoes: string[], extra: Record<string, Response> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([
    { id: MARINA, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
  ]),
  "GET /relatorios/fechamento-de-caixa": jsonDoContrato("get", "/relatorios/fechamento-de-caixa", 200, fechamento),
  ...extra,
});

describe("cash, loss and CMV tabs", () => {
  it("shows expected, informed and the difference of the shift, in words", async () => {
    stubRede(rede(["relatorio:ver-caixa"]));
    await renderEm("/gestao/relatorios");

    const resumo = await screen.findByRole("region", { name: "Resumo do caixa" });
    expect(within(resumo).getByText(/R\$\s*300,00/)).toBeVisible();
    expect(within(resumo).getByText("Falta")).toBeVisible();
    expect(await screen.findByText("Aguardando aprovação")).toBeVisible();
    expect(screen.queryByRole("tab", { name: "CMV por produto" })).toBeNull();
  });

  it("draws a designed empty state, with no summary, when no shift closed", async () => {
    stubRede(
      rede(["relatorio:ver-caixa"], {
        "GET /relatorios/fechamento-de-caixa": jsonDoContrato("get", "/relatorios/fechamento-de-caixa", 200, {
          ...fechamento,
          esperadoCentavos: 0,
          contadoCentavos: 0,
          diferencaCentavos: 0,
          porOperador: [],
          turnos: [],
        }),
      }),
    );
    await renderEm("/gestao/relatorios");

    expect(await screen.findByText("Nenhum turno fechado neste período.")).toBeVisible();
    expect(screen.queryByRole("region", { name: "Resumo do caixa" })).toBeNull();
  });

  it("offers a retry when the cash report fails", async () => {
    stubRede(rede(["relatorio:ver-caixa"], { "GET /relatorios/fechamento-de-caixa": json({}, { status: 500 }) }));
    await renderEm("/gestao/relatorios");

    expect(await screen.findByText("Não foi possível carregar o fechamento de caixa.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("says nothing of cost without the right to see costs", async () => {
    stubRede(
      rede(["relatorio:ver-vendas", "relatorio:ver-perdas"], {
        "GET /relatorios/perdas-e-cortesias": jsonDoContrato(
          "get",
          "/relatorios/perdas-e-cortesias",
          200,
          perdas(false),
        ),
        "GET /relatorios/vendas-do-dia": json({}, { status: 500 }),
        "GET /relatorios/historico-de-comandas": json({}, { status: 500 }),
        "GET /relatorios/cmv-por-produto": jsonDoContrato("get", "/relatorios/cmv-por-produto", 200, cmv(false)),
      }),
    );
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Perdas e cortesias" }));
    expect(await screen.findByText("Aniversário")).toBeVisible();
    expect(screen.getByText("Estragou")).toBeVisible();
    expect(screen.queryByText("Custo das perdas")).toBeNull();
    expect(screen.queryByRole("columnheader", { name: "Custo" })).toBeNull();

    await user.click(screen.getByRole("tab", { name: "CMV por produto" }));
    expect(await screen.findByText("Caipirinha")).toBeVisible();
    expect(screen.queryByRole("columnheader", { name: "CMV" })).toBeNull();
    expect(screen.getByText(/permissão de ver custos/)).toBeVisible();
  });

  it("shows cost, margin and CMV with the right to see costs", async () => {
    stubRede(
      rede(["relatorio:ver-vendas", "relatorio:ver-perdas", "relatorio:ver-custos"], {
        "GET /relatorios/perdas-e-cortesias": jsonDoContrato(
          "get",
          "/relatorios/perdas-e-cortesias",
          200,
          perdas(true),
        ),
        "GET /relatorios/vendas-do-dia": json({}, { status: 500 }),
        "GET /relatorios/historico-de-comandas": json({}, { status: 500 }),
        "GET /relatorios/cmv-por-produto": jsonDoContrato("get", "/relatorios/cmv-por-produto", 200, cmv(true)),
      }),
    );
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Perdas e cortesias" }));
    expect(await screen.findByText("Custo das perdas")).toBeVisible();

    await user.click(screen.getByRole("tab", { name: "CMV por produto" }));
    const resumo = await screen.findByRole("region", { name: "Resumo do CMV" });
    expect(within(resumo).getByText("30,0%")).toBeVisible();
    expect(screen.getByRole("columnheader", { name: "Margem" })).toBeVisible();
  });

  it("refuses a report the server refused", async () => {
    stubRede(
      rede(["relatorio:ver-caixa"], { "GET /relatorios/fechamento-de-caixa": new Response(null, { status: 403 }) }),
    );
    await renderEm("/gestao/relatorios");

    expect(await screen.findByText("Você não tem permissão para ver este relatório.")).toBeVisible();
  });
});
