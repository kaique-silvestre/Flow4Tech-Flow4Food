import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Cmv = components["schemas"]["CmvTeoricoXReal"];
const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const C1 = "0197e2e0-0000-7000-8000-0000000000c1";
const C2 = "0197e2e0-0000-7000-8000-0000000000c2";

const contagem = (id: string, situacao: string) => ({
  id,
  situacao,
  abertaEm: "2026-12-01T10:00:00Z",
  abertaPor: "x",
  decididaPor: null,
  motivo: null,
  itens: 2,
  divergencias: 0,
  valorCentavos: 0,
});

const insumo = (n: Partial<components["schemas"]["InsumoNoCmvReal"]>): components["schemas"]["InsumoNoCmvReal"] => ({
  insumoId: "i1",
  nome: "Limão",
  categoria: "Hortifruti",
  unidadeBase: "kg",
  semContagem: false,
  saldoInicialQuantidade: 10,
  saldoInicialCentavos: 5000,
  entradasQuantidade: 10,
  entradasCentavos: 5000,
  saldoFinalQuantidade: 5,
  saldoFinalCentavos: 2500,
  teoricoQuantidade: 12,
  teoricoCentavos: 6000,
  realQuantidade: 15,
  realCentavos: 7500,
  perdasQuantidade: 2,
  perdasCentavos: 1000,
  naoExplicadaQuantidade: 1,
  naoExplicadaCentavos: 500,
  ...n,
});

const relatorio: Cmv = {
  unidadeId: UNIDADE,
  contagemInicialId: C1,
  contagemFinalId: null,
  inicio: "2026-12-01T10:00:00Z",
  fim: null,
  teoricoCentavos: 6000,
  realCentavos: 7500,
  perdasCentavos: 1000,
  naoExplicadaCentavos: 500,
  categorias: [
    {
      categoria: "Hortifruti",
      insumos: 1,
      teoricoCentavos: 6000,
      realCentavos: 7500,
      perdasCentavos: 1000,
      naoExplicadaCentavos: 500,
    },
  ],
  insumos: [insumo({}), insumo({ insumoId: "i2", nome: "Gelo", semContagem: true })],
};

const rede = (permissoes: string[], extra: Record<string, Response> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([]),
  "GET /estoque/contagens": json([contagem(C1, "aprovada"), contagem(C2, "aberta")]),
  "GET /relatorios/cmv-teorico-x-real": json(relatorio),
  ...extra,
});

describe("theoretical x real CMV tab", () => {
  it("shows the exact difference in cents and flags a supply with no count", async () => {
    stubRede(rede(["relatorio:ver-vendas", "relatorio:ver-custos"]));
    const user = userEvent.setup();
    await renderEm("/gestao/relatorios");
    await user.click(await screen.findByRole("tab", { name: "CMV teórico × real" }));

    const resumo = await screen.findByRole("region", { name: "Resumo do CMV teórico e real" });
    expect(within(resumo).getByText(/R\$\s*5,00/)).toBeVisible();
    expect(within(resumo).getByText(/R\$\s*10,00/)).toBeVisible();
    expect(await screen.findAllByText("Sem contagem")).not.toHaveLength(0);
    expect(screen.getAllByRole("columnheader", { name: "Perdas" }).length).toBeGreaterThan(0);
  });

  it("has no tab without the right to see costs", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    await renderEm("/gestao/relatorios");
    await screen.findByRole("tab", { name: "Vendas" });
    expect(screen.queryByRole("tab", { name: "CMV teórico × real" })).toBeNull();
  });

  it("explains when no count is approved", async () => {
    stubRede(rede(["relatorio:ver-vendas", "relatorio:ver-custos"], { "GET /estoque/contagens": json([]) }));
    const user = userEvent.setup();
    await renderEm("/gestao/relatorios");
    await user.click(await screen.findByRole("tab", { name: "CMV teórico × real" }));
    expect(await screen.findByText("Nenhuma contagem aprovada.")).toBeVisible();
  });
});
