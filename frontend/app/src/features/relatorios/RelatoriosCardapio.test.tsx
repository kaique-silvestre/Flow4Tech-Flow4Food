import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Matriz = components["schemas"]["EngenhariaDeCardapioDto"];

const matriz: Matriz = {
  de: "2026-12-09",
  ate: "2026-12-09",
  unidadeId: "0197e2e0-0000-7000-8000-0000000000a1",
  margemMediaUnitariaCentavos: 1200,
  origem: {
    origem: "novo",
    diasImportados: 0,
    incluiLegado: false,
    completo: true,
    motivo: null,
    motivos: [],
    diasEmConflito: [],
  },
  produtos: [
    {
      produtoId: "p1",
      produtoNome: "Caipirinha",
      quantidade: 30,
      receitaCentavos: 60_000,
      custoCentavos: 18_000,
      margemCentavos: 42_000,
      margemUnitariaCentavos: 1400,
      participacaoPontosBase: 7500,
      quadrante: "estrela",
      acao: "Manter a qualidade e dar destaque no cardápio",
    },
    {
      produtoId: "p2",
      produtoNome: "Filé",
      quantidade: 10,
      receitaCentavos: 40_000,
      custoCentavos: 20_000,
      margemCentavos: 20_000,
      margemUnitariaCentavos: 2000,
      participacaoPontosBase: 2500,
      quadrante: "abacaxi",
      acao: "Dar visibilidade: sugerir ao garçom e destacar no cardápio",
    },
  ],
  semFicha: [{ produtoId: "p3", produtoNome: "Água", quantidade: 5, receitaCentavos: 2500 }],
};

const rede = (permissoes: string[], extra: Record<string, Response> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([]),
  "GET /relatorios/vendas-do-dia": json({}, { status: 500 }),
  "GET /relatorios/historico-de-comandas": json({}, { status: 500 }),
  ...extra,
});

describe("menu engineering tab", () => {
  it("shows quadrants, suggested action and the products without complete cost apart", async () => {
    stubRede(
      rede(["relatorio:ver-vendas", "relatorio:ver-custos"], {
        "GET /relatorios/engenharia-de-cardapio": jsonDoContrato(
          "get",
          "/relatorios/engenharia-de-cardapio",
          200,
          matriz,
        ),
      }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.setup().click(await screen.findByRole("tab", { name: "Engenharia de cardápio" }));

    const resumo = await screen.findByRole("region", { name: "Resumo da engenharia de cardápio" });
    expect(within(resumo).getByText(/R\$\s*12,00/)).toBeVisible();
    expect(await screen.findByText("Caipirinha")).toBeVisible();
    expect(screen.getAllByText("Estrela").length).toBeGreaterThan(0);
    expect(screen.getByText("Dar visibilidade: sugerir ao garçom e destacar no cardápio")).toBeVisible();
    expect(screen.getAllByText(/Sem custo completo/).length).toBeGreaterThan(0);
    expect(screen.getByText("Água")).toBeVisible();
  });

  it("has no tab without the right to see costs", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    await renderEm("/gestao/relatorios");
    await screen.findByRole("tab", { name: "Vendas" });
    expect(screen.queryByRole("tab", { name: "Engenharia de cardápio" })).toBeNull();
  });

  it("says so when the server refuses", async () => {
    stubRede(
      rede(["relatorio:ver-vendas", "relatorio:ver-custos"], {
        "GET /relatorios/engenharia-de-cardapio": new Response(null, { status: 403 }),
      }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.setup().click(await screen.findByRole("tab", { name: "Engenharia de cardápio" }));
    expect(await screen.findByText("Você não tem permissão para ver este relatório.")).toBeVisible();
  });
});
