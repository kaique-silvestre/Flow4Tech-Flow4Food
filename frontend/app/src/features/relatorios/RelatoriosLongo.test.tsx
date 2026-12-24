import type { components } from "@flow4tech/api-client";
import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { destinoDoAviso, rotuloDoTipo } from "../avisos/rotulos";
import { buscaDeRelatorios } from "./logica";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Pedido = components["schemas"]["PedidoDeRelatorio"];
const ID = "0197e2e0-0000-7000-8000-0000000000c1";
const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const periodo = {
  de: "2026-01-01",
  ate: "2026-12-01",
  unidadeId: UNIDADE,
  fonte: { mesesDosAgregados: 11, diasLidos: 1 },
  comandasFechadas: 120,
  receitaBrutaCentavos: 1_300_000,
  estornosCentavos: 0,
  receitaLiquidaCentavos: 1_300_000,
  ticketMedioCentavos: 10_833,
  porMetodo: [],
  produtos: [
    {
      produtoId: ID,
      produtoNome: "Chopp",
      quantidade: 40,
      receitaCentavos: 40_000,
      custoCentavos: null,
      custoCompleto: null,
    },
  ],
  cmvCentavos: null,
  custoCompleto: null,
  despesas: null,
  despesasCentavos: null,
  estoque: null,
  origem: {
    origem: "novo",
    diasImportados: 0,
    incluiLegado: false,
    completo: true,
    motivo: null,
    motivos: [],
    diasEmConflito: [],
  },
};
const pedido = (extra: Partial<Pedido>): Pedido => ({
  id: ID,
  unidadeId: UNIDADE,
  usuarioId: ID,
  de: "2026-01-01",
  ate: "2026-12-01",
  comCustos: false,
  comDespesas: false,
  estado: "pronto",
  progresso: 100,
  criadoEm: "2026-12-02T10:00:00Z",
  prontoEm: "2026-12-02T10:01:00Z",
  expiraEm: "2026-12-03T10:01:00Z",
  resultado: null,
  ...extra,
});
const base = (permissoes: string[], extra: Record<string, ReturnType<typeof json>> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([]),
  "GET /relatorios/vendas-do-dia": json({}, { status: 500 }),
  "GET /relatorios/historico-de-comandas": json({}, { status: 500 }),
  ...extra,
});

describe("long report", () => {
  it("opens from the notice link and shows the ready result", async () => {
    stubRede(
      base(["relatorio:ver-vendas"], {
        [`GET /relatorios/periodo/pedidos/${ID}`]: json(pedido({ resultado: periodo as Pedido["resultado"] })),
      }),
    );
    await renderEm(`/gestao/relatorios?pedido=${ID}`);
    expect(await screen.findByText("Chopp")).toBeVisible();
    expect(screen.getByText("Comandas fechadas")).toBeVisible();
  });

  it("shows progress while preparing and the expired state", async () => {
    stubRede(
      base(["relatorio:ver-vendas"], {
        [`GET /relatorios/periodo/pedidos/${ID}`]: json(pedido({ estado: "pendente", progresso: 40 })),
      }),
    );
    const { unmount } = await renderEm(`/gestao/relatorios?pedido=${ID}`);
    expect(await screen.findByRole("progressbar", { name: "Progresso do relatório" })).toHaveAttribute(
      "aria-valuenow",
      "40",
    );
    unmount();

    stubRede(
      base(["relatorio:ver-vendas"], {
        [`GET /relatorios/periodo/pedidos/${ID}`]: json(pedido({ estado: "expirado" })),
      }),
    );
    await renderEm(`/gestao/relatorios?pedido=${ID}`);
    expect(await screen.findByText("Este relatório expirou.")).toBeVisible();
  });

  it("asks for a long period and follows the request", async () => {
    const chamadas = stubRede(
      base(["relatorio:ver-vendas"], {
        "POST /relatorios/periodo": json(pedido({ estado: "pendente", progresso: 0 }), { status: 202 }),
        [`GET /relatorios/periodo/pedidos/${ID}`]: json(pedido({ estado: "pendente", progresso: 10 })),
      }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("tab", { name: "Período longo" }));
    await userEvent.type(screen.getByLabelText("De"), "2026-01-01");
    await userEvent.type(screen.getByLabelText("Até"), "2026-12-01");
    await userEvent.click(screen.getByRole("button", { name: "Gerar relatório" }));
    expect(await screen.findByRole("progressbar")).toBeVisible();
    expect(chamadas.find((c) => c.path === "/relatorios/periodo")?.body).toEqual({
      de: "2026-01-01",
      ate: "2026-12-01",
    });
  });
});

describe("unit comparison", () => {
  it("is offered only with the permission and lists the units", async () => {
    stubRede(base(["relatorio:ver-vendas"]));
    const { unmount } = await renderEm("/gestao/relatorios");
    await screen.findByRole("tab", { name: "Período longo" });
    expect(screen.queryByRole("tab", { name: "Comparativo de unidades" })).toBeNull();
    unmount();

    stubRede(
      base(["relatorio:ver-vendas", "relatorio:ver-todas-unidades"], {
        "GET /relatorios/comparativo-unidades": json({
          de: "2026-12-01",
          ate: "2026-12-07",
          unidades: [
            {
              unidadeId: UNIDADE,
              nome: "Centro",
              comandasFechadas: 10,
              receitaBrutaCentavos: 50_000,
              estornosCentavos: 0,
              receitaLiquidaCentavos: 50_000,
              ticketMedioCentavos: 5000,
            },
          ],
        }),
      }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("tab", { name: "Comparativo de unidades" }));
    await userEvent.type(screen.getByLabelText("De"), "2026-12-01");
    await userEvent.type(screen.getByLabelText("Até"), "2026-12-07");
    await userEvent.click(screen.getByRole("button", { name: "Comparar" }));
    expect(await screen.findByText("Centro")).toBeVisible();
  });
});

describe("notice pieces", () => {
  it("labels the notice kind and maps its link to the screen", () => {
    expect(rotuloDoTipo("relatorio-longo-pronto")).toBe("Relatório longo pronto");
    expect(destinoDoAviso(`/relatorios?pedido=${ID}`)).toBe(`/gestao/relatorios?pedido=${ID}`);
    expect(destinoDoAviso("/gestao/financeiro")).toBe("/gestao/financeiro");
    expect(buscaDeRelatorios({ pedido: ID })).toEqual({ pedido: ID });
    expect(buscaDeRelatorios({ pedido: "x" })).toEqual({});
  });
});
