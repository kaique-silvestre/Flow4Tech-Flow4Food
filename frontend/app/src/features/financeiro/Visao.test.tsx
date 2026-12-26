import type { components } from "@flow4tech/api-client";
import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";
import { destinoDoItem } from "./Visao";

afterEach(() => vi.unstubAllGlobals());

type Fluxo = components["schemas"]["FluxoDeCaixaDto"];
const fluxo: Fluxo = {
  de: "2026-12-01",
  ate: "2026-12-31",
  agrupar: "semana",
  saldoInicialCentavos: 100000,
  saldoFinalCentavos: -5000,
  comProjecao: false,
  periodos: [
    {
      inicio: "2026-12-07",
      fim: "2026-12-13",
      saldoInicialCentavos: 100000,
      realizadoEntradasCentavos: 0,
      realizadoSaidasCentavos: 0,
      projetadoEntradasCentavos: 0,
      projetadoSaidasCentavos: 105000,
      saldoFinalCentavos: -5000,
      diaNegativo: true,
    },
  ],
  diasNegativos: [{ data: "2026-12-10", saldoCentavos: -5000 }],
  itens: [
    {
      data: "2026-12-10",
      valorCentavos: -105000,
      origem: "conta-pagar",
      origemId: "c1",
      descricao: "Aluguel",
      projetado: true,
    },
  ],
  itensCortados: true,
};

const rede = (resposta: Response) =>
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "conta-pagar:ver", "financeiro:ver"] }),
    "GET /financeiro/categorias": json([]),
    "GET /financeiro/contas-a-pagar": json({
      contas: [],
      totais: { quantidade: 0, valorCentavos: 0, pagoCentavos: 0, saldoCentavos: 0, atrasadoCentavos: 0 },
    }),
    "GET /financeiro/contas-financeiras": json([]),
    "GET /financeiro/fluxo-de-caixa": resposta,
  });

describe("Visao geral", () => {
  it("maps origins to destinations", () => {
    expect(destinoDoItem({ origem: "conta-pagar", origemId: "x" })).toBe("contas");
    expect(destinoDoItem({ origem: "fiado", origemId: "x" })).toBe("receber");
    expect(destinoDoItem({ origem: "repasse", origemId: null })).toBeUndefined();
  });

  it("flags negative days in words and shows both notices", async () => {
    rede(json(fluxo));
    await renderEm("/gestao/financeiro");
    await userEvent.click(await screen.findByRole("tab", { name: "Visão geral" }));
    expect(await screen.findByText("Atenção: saldo negativo")).toBeTruthy();
    expect(screen.getAllByText(/Saldo negativo/).length).toBeGreaterThan(0);
    expect(screen.getByText(/sem projeção/)).toBeTruthy();
    expect(screen.getByText(/Mostrando só os primeiros/)).toBeTruthy();
    await userEvent.click(screen.getByRole("button", { name: /Ver Conta a pagar/ }));
    expect(screen.getByRole("tab", { name: "Contas a pagar", selected: true })).toBeTruthy();
  });

  it("shows 403 and error states", async () => {
    rede(new Response(null, { status: 403 }));
    await renderEm("/gestao/financeiro");
    await userEvent.click(await screen.findByRole("tab", { name: "Visão geral" }));
    expect(await screen.findByText(/não tem permissão para ver o fluxo/)).toBeTruthy();
  });

  it("shows error with retry on failure", async () => {
    rede(new Response(null, { status: 500 }));
    await renderEm("/gestao/financeiro");
    await userEvent.click(await screen.findByRole("tab", { name: "Visão geral" }));
    expect(await screen.findByRole("button", { name: "Tentar novamente" })).toBeTruthy();
  });
});
