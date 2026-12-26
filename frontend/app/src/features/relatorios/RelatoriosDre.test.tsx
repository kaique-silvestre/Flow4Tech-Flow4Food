import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Dre = components["schemas"]["DreDto"];

const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const OUTRA = "0197e2e0-0000-7000-8000-0000000000a2";
const ORIGEM_NOVA = {
  origem: "novo",
  diasImportados: 0,
  incluiLegado: false,
  completo: true,
  motivo: null,
  motivos: [],
  diasEmConflito: [],
};
const periodo = (de: string, ate: string, extra: Record<string, unknown> = {}) => ({
  de,
  ate,
  receitaBrutaCentavos: 7600,
  estornosCentavos: 1000,
  receitaLiquidaCentavos: 6600,
  comandasFechadas: 4,
  cmvCentavos: 1000,
  custoCompleto: true,
  lucroBrutoCentavos: 5600,
  despesasCentavos: 2700,
  despesas: [
    { categoriaId: "c1", categoria: "Aluguel", totalCentavos: 2000, pagamentos: 1 },
    { categoriaId: "c2", categoria: "Energia", totalCentavos: 700, pagamentos: 1 },
  ],
  resultadoCentavos: 2900,
  origem: ORIGEM_NOVA,
  plano: {
    receitaBrutaCentavos: 7600,
    descontosCentavos: 0,
    cortesiasCentavos: 0,
    estornosCentavos: 1000,
    taxasDeOperadoraCentavos: 300,
    outrasDeducoesCentavos: 0,
    deducoesCentavos: 1300,
    receitaLiquidaCentavos: 6300,
    cmvCentavos: 1000,
    margemDeContribuicaoCentavos: 5300,
    despesasCentavos: 2700,
    grupos: [{ grupo: "Ocupação", totalCentavos: 2700, categorias: [] }],
    resultadoCentavos: 2600,
  },
  ...extra,
});

/** The server leaves cost fields OUT of the JSON, so the stub does too. */
const dre = (atual: Record<string, unknown> = {}, anterior: Record<string, unknown> = {}): Dre =>
  ({
    unidadeId: UNIDADE,
    regimeDaReceita: "competencia",
    regimeDasDespesas: "caixa",
    atual: periodo("2026-12-09", "2026-12-09", atual),
    anterior: periodo("2026-12-08", "2026-12-08", { receitaLiquidaCentavos: 3000, ...anterior }),
    anoAnterior: periodo("2025-12-09", "2025-12-09", { receitaLiquidaCentavos: 2000, ...anterior }),
    unidades: [UNIDADE],
    porUnidade: [],
  }) as unknown as Dre;

const SEM_CUSTOS = {
  cmvCentavos: undefined,
  custoCompleto: undefined,
  lucroBrutoCentavos: undefined,
  resultadoCentavos: undefined,
};
const INCOMPLETO = { custoCompleto: false, lucroBrutoCentavos: undefined, resultadoCentavos: undefined };
const VAZIO = {
  receitaBrutaCentavos: 0,
  estornosCentavos: 0,
  receitaLiquidaCentavos: 0,
  comandasFechadas: 0,
  despesasCentavos: 0,
  despesas: [],
  ...SEM_CUSTOS,
};

const rede = (permissoes: string[], corpo: Dre | Response) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([]),
  "GET /unidades": json([
    { id: UNIDADE, nome: "Centro" },
    { id: OUTRA, nome: "Praia" },
  ]),
  "GET /relatorios/dre/composicao": jsonDoContrato("get", "/relatorios/dre/composicao", 200, {
    linha: "despesas:Ocupação",
    totalCentavos: 2700,
    itens: [
      { unidadeId: UNIDADE, descricao: "Aluguel dezembro", detalhe: null, dia: "2026-12-09", valorCentavos: 2700 },
    ],
  }),
  "GET /relatorios/dre": corpo instanceof Response ? corpo : jsonDoContrato("get", "/relatorios/dre", 200, corpo),
});

const DRE = ["financeiro:ver-dre"];

describe("DRE tab", () => {
  it("hides the tab without the right to see the DRE", async () => {
    stubRede({
      ...rede(["relatorio:ver-vendas"], dre()),
      "GET /relatorios/vendas-do-dia": json({}, { status: 500 }),
      "GET /relatorios/historico-de-comandas": json({}, { status: 500 }),
    });
    await renderEm("/gestao/relatorios");
    await screen.findByRole("tab", { name: "CMV por produto" });
    expect(screen.queryByRole("tab", { name: "DRE" })).toBeNull();
  });

  it("draws the known day with the regime, the result and the previous period beside it", async () => {
    stubRede(rede([...DRE, "relatorio:ver-custos"], dre()));
    await renderEm("/gestao/relatorios");

    const resumo = await screen.findByRole("region", { name: "Resumo do DRE" });
    expect(within(resumo).getByText("Resultado")).toBeVisible();
    expect(within(resumo).getByText(/29,00/)).toBeVisible();
    expect(screen.getByText(/Receita por competência/)).toBeVisible();
    expect(screen.getByText(/Despesas por caixa/)).toBeVisible();
    expect(screen.getByRole("columnheader", { name: "Período anterior" })).toBeVisible();
    expect(screen.getByRole("columnheader", { name: "Variação" })).toBeVisible();
    expect(screen.getByText("Aluguel")).toBeVisible();
  });

  it("explains the missing cost fields in words, never as zero, without the right to see costs", async () => {
    stubRede(rede(DRE, dre(SEM_CUSTOS, SEM_CUSTOS)));
    await renderEm("/gestao/relatorios");

    expect(await screen.findByText(/permissão de ver custos/)).toBeVisible();
    const resumo = screen.getByRole("region", { name: "Resumo do DRE" });
    expect(within(resumo).queryByText("Resultado")).toBeNull();
    expect(within(resumo).queryByText("Lucro bruto")).toBeNull();
    expect(screen.queryByText("Resultado do período")).toBeNull();
    expect(within(resumo).getAllByRole("paragraph").length).toBeGreaterThan(0);
  });

  it("says the cost is incomplete and shows no result instead of a zero or an inflated one", async () => {
    stubRede(rede([...DRE, "relatorio:ver-custos"], dre(INCOMPLETO)));
    await renderEm("/gestao/relatorios");

    expect(await screen.findByText(/produtos vendidos sem custo cadastrado/)).toBeVisible();
    const resumo = screen.getByRole("region", { name: "Resumo do DRE" });
    expect(within(resumo).getAllByText("Custo incompleto: sem cálculo.")).toHaveLength(2);
    expect(screen.getAllByText("Custo incompleto").length).toBeGreaterThan(0);
    expect(screen.getByText(/\(parcial\)/)).toBeVisible();
  });

  it("draws a designed empty state with no summary when nothing happened", async () => {
    stubRede(rede(DRE, dre(VAZIO)));
    await renderEm("/gestao/relatorios");

    expect(await screen.findByText("Nenhuma venda nem despesa paga neste período.")).toBeVisible();
    expect(screen.queryByRole("region", { name: "Resumo do DRE" })).toBeNull();
  });

  it("offers a retry when the DRE fails and refuses what the server refused", async () => {
    stubRede(rede(DRE, json({}, { status: 500 })));
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Não foi possível carregar o DRE.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("refuses a DRE the server refused", async () => {
    stubRede(rede(DRE, new Response(null, { status: 403 })));
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Você não tem permissão para ver este relatório.")).toBeVisible();
  });

  it("asks the server for the chosen period", async () => {
    stubRede(rede(DRE, dre()));
    await renderEm("/gestao/relatorios");
    await screen.findByRole("region", { name: "Resumo do DRE" });
    await userEvent.setup().click(screen.getByRole("button", { name: "7 dias" }));
    await waitFor(() => {
      const pedidos = vi.mocked(fetch).mock.calls.map(([r]) => new URL((r as Request).url));
      expect(pedidos.some((u) => u.pathname === "/relatorios/dre" && u.searchParams.has("de"))).toBe(true);
    });
  });

  it("writes the regime, shows the year before and the plan, and drills a line down", async () => {
    stubRede(rede([...DRE, "relatorio:ver-custos"], dre()));
    await renderEm("/gestao/relatorios");
    expect(await screen.findByRole("columnheader", { name: "Ano anterior" })).toBeVisible();
    expect(screen.getByText(/Regime de competência\./)).toBeVisible();
    await userEvent.setup().click(screen.getAllByRole("button", { name: "Ver detalhe" })[2] as HTMLElement);
    expect(await screen.findByText("Aluguel dezembro")).toBeVisible();
  });

  it("changes the regime on the request and offers units only with the all-units right", async () => {
    stubRede(rede([...DRE, "relatorio:ver-todas-unidades"], dre()));
    await renderEm("/gestao/relatorios");
    await screen.findByRole("region", { name: "Resumo do DRE" });
    expect(await screen.findByRole("checkbox", { name: "Praia" })).toBeVisible();
    await userEvent.setup().selectOptions(screen.getByLabelText("Regime"), "caixa");
    await waitFor(() => {
      const pedidos = vi.mocked(fetch).mock.calls.map(([r]) => new URL((r as Request).url));
      expect(pedidos.some((u) => u.pathname === "/relatorios/dre" && u.searchParams.get("regime") === "caixa")).toBe(
        true,
      );
    });
  });

  it("puts the chosen units side by side with the consolidated statement", async () => {
    const corpo = dre();
    const unidade = (id: string, nome: string) => ({
      unidadeId: id,
      nome,
      atual: corpo.atual,
      anterior: corpo.anterior,
    });
    stubRede(
      rede([...DRE, "relatorio:ver-todas-unidades", "relatorio:ver-custos"], {
        ...corpo,
        porUnidade: [unidade(UNIDADE, "Centro"), unidade(OUTRA, "Praia")],
      } as unknown as Dre),
    );
    await renderEm("/gestao/relatorios");
    const pessoa = userEvent.setup();
    await pessoa.click(await screen.findByRole("checkbox", { name: "Centro" }));
    await pessoa.click(screen.getByRole("checkbox", { name: "Praia" }));
    await waitFor(() => {
      const pedidos = vi.mocked(fetch).mock.calls.map(([r]) => new URL((r as Request).url));
      const ultimo = pedidos.filter((u) => u.pathname === "/relatorios/dre").at(-1);
      expect(ultimo?.search).toContain(UNIDADE);
      expect(ultimo?.search).toContain(OUTRA);
    });
    const tabela = within(await screen.findByRole("table", { name: /Unidades lado a lado/ }));
    expect(tabela.getByText("Centro")).toBeVisible();
    expect(tabela.getByText("Praia")).toBeVisible();
    expect(tabela.getAllByText(/29,00/)).toHaveLength(2);
  });

  it("does not offer units without the all-units right", async () => {
    stubRede(rede(DRE, dre()));
    await renderEm("/gestao/relatorios");
    await screen.findByRole("region", { name: "Resumo do DRE" });
    expect(screen.queryByRole("checkbox", { name: "Praia" })).toBeNull();
  });
});
