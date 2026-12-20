import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Vendas = components["schemas"]["VendasDoDiaDto"];
type Comanda = components["schemas"]["ComandaDoHistoricoDto"];

const MARINA = "0197e2e0-0000-7000-8000-0000000000b1";
const BETO = "0197e2e0-0000-7000-8000-0000000000b2";
const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";

const ORIGEM_NOVA = {
  origem: "novo",
  diasImportados: 0,
  incluiLegado: false,
  completo: true,
  motivo: null,
  motivos: [],
  diasEmConflito: [],
};
const vendas = (extra: Partial<Vendas> = {}): Vendas => ({
  dia: "2026-12-09",
  unidadeId: UNIDADE,
  fechado: false,
  totais: {
    aplicadoCentavos: 25_000,
    estornadoCentavos: 5000,
    liquidoCentavos: 20_000,
    gorjetaCentavos: 1500,
    pagamentos: 3,
    estornos: 1,
    comandasFechadas: 4,
    comandasCanceladas: 1,
    ticketMedioCentavos: 5000,
  },
  porMetodo: [
    {
      metodo: "pix",
      pagamentos: 2,
      estornos: 1,
      aplicadoCentavos: 15_000,
      estornadoCentavos: 5000,
      liquidoCentavos: 10_000,
      gorjetaCentavos: 1000,
    },
    {
      metodo: "dinheiro",
      pagamentos: 1,
      estornos: 0,
      aplicadoCentavos: 10_000,
      estornadoCentavos: 0,
      liquidoCentavos: 10_000,
      gorjetaCentavos: 500,
    },
  ],
  porOperador: [
    {
      operadorId: MARINA,
      pagamentos: 2,
      estornos: 0,
      aplicadoCentavos: 15_000,
      estornadoCentavos: 0,
      liquidoCentavos: 15_000,
      gorjetaCentavos: 1000,
    },
    {
      operadorId: BETO,
      pagamentos: 1,
      estornos: 1,
      aplicadoCentavos: 10_000,
      estornadoCentavos: 5000,
      liquidoCentavos: 5000,
      gorjetaCentavos: 500,
    },
  ],
  origem: ORIGEM_NOVA,
  legado: null,
  ...extra,
});
const comanda = (extra: Partial<Comanda> = {}): Comanda => ({
  comandaId: "c1",
  unidadeId: UNIDADE,
  numero: 12,
  estado: "fechada",
  dia: "2026-12-09",
  garcomId: BETO,
  encerradaPor: MARINA,
  totalCentavos: 8000,
  abertaEm: "2026-12-09T20:00:00Z",
  encerradaEm: "2026-12-09T21:10:00Z",
  metodos: ["pix"],
  ...extra,
});
const contas = [
  { id: MARINA, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
];

const base = (permissoes = ["relatorio:ver-vendas"], v = vendas(), comandas = [comanda()]) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json(contas),
  "GET /relatorios/vendas-do-dia": jsonDoContrato("get", "/relatorios/vendas-do-dia", 200, v),
  "GET /relatorios/historico-de-comandas": jsonDoContrato("get", "/relatorios/historico-de-comandas", 200, {
    comandas,
    total: comandas.length,
    origem: ORIGEM_NOVA,
  }),
});

describe("sales report screen", () => {
  it("shows the day's totals, methods and operators by name", async () => {
    stubRede(base());
    await renderEm("/gestao/relatorios");

    expect(await screen.findByRole("heading", { name: "Relatórios" })).toBeVisible();
    const resumo = await screen.findByRole("region", { name: "Resumo do dia" });
    expect(within(resumo).getByText(/R\$\s*200,00/)).toBeVisible();
    expect(within(resumo).getByText("Ticket médio")).toBeVisible();
    expect(await screen.findByText("2 pagamentos · 1 estornado")).toBeVisible();
    const operadores = screen.getByRole("list", { name: "Vendas por operador" });
    expect(await within(operadores).findByText("Marina Lopes")).toBeVisible();
    expect(within(operadores).getByText("Operador 0197")).toBeVisible();
  });

  it("says a closed day no longer changes", async () => {
    stubRede(base(["relatorio:ver-vendas"], vendas({ fechado: true })));
    await renderEm("/gestao/relatorios?dia=2026-12-08");
    expect(await screen.findByText(/Dia fechado/)).toBeVisible();
  });

  it("asks the server for the picked day and the filters of the history", async () => {
    const chamadas = stubRede(base());
    await renderEm("/gestao/relatorios?dia=2026-12-08");
    await userEvent.selectOptions(await screen.findByLabelText("Situação"), "fechada");
    const urls = () =>
      vi
        .mocked(fetch)
        .mock.calls.map(([entrada]) => new URL((entrada as Request).url))
        .filter((u) => u.pathname === "/relatorios/historico-de-comandas");
    await waitFor(() => expect(urls().at(-1)?.searchParams.get("estado")).toBe("fechada"));
    const ultima = urls().at(-1);
    expect(ultima?.searchParams.get("de")).toBe("2026-12-08");
    expect(ultima?.searchParams.get("ate")).toBe("2026-12-08");
    expect(ultima?.searchParams.get("deslocamento")).toBe("0");
    expect(chamadas.some((c) => c.path === "/relatorios/vendas-do-dia")).toBe(true);
  });

  it("shows an empty state, and an error with a retry", async () => {
    stubRede(base(["relatorio:ver-vendas"], vendas(), []));
    const { unmount } = await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Nenhuma comanda neste dia.")).toBeVisible();
    unmount();

    stubRede({ ...base(), "GET /relatorios/vendas-do-dia": json({}, { status: 500 }) });
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Não foi possível carregar as vendas.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("draws one empty state, not a summary of zeros, for a day with no movement", async () => {
    const zero = vendas({
      totais: {
        aplicadoCentavos: 0,
        estornadoCentavos: 0,
        liquidoCentavos: 0,
        gorjetaCentavos: 0,
        pagamentos: 0,
        estornos: 0,
        comandasFechadas: 0,
        comandasCanceladas: 0,
        ticketMedioCentavos: null,
      },
      porMetodo: [],
      porOperador: [],
    });
    stubRede(base(["relatorio:ver-vendas"], zero, []));
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Nenhuma venda neste dia.")).toBeVisible();
    expect(screen.queryByRole("region", { name: "Resumo do dia" })).toBeNull();
    expect(screen.queryByText("Formas de pagamento")).toBeNull();
  });

  it("answers a caller without the permission with a notice and no request", async () => {
    const chamadas = stubRede(base(["comanda:ver"]));
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Você não tem permissão para ver os relatórios.")).toBeVisible();
    expect(chamadas.some((c) => c.path.startsWith("/relatorios"))).toBe(false);
  });

  it("offers the rebuild only to who may, confirms it and reports the events replayed", async () => {
    const chamadas = stubRede({
      ...base(["relatorio:ver-vendas", "relatorio:reconstruir"]),
      "POST /relatorios/reconstruir": jsonDoContrato("post", "/relatorios/reconstruir", 200, {
        eventos: 42,
        ignorados: 0,
      }),
    });
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("button", { name: "Refazer números" }));
    const folha = await screen.findByRole("dialog", { name: "Refazer os números" });
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/relatorios/reconstruir")).toBe(false);
    await userEvent.click(within(folha).getByRole("button", { name: "Refazer números" }));
    expect(await screen.findByText("Números refeitos a partir de 42 eventos.")).toBeVisible();
  });

  it("hides the rebuild from a reader", async () => {
    stubRede(base());
    await renderEm("/gestao/relatorios");
    await screen.findByRole("region", { name: "Resumo do dia" });
    expect(screen.queryByRole("button", { name: "Refazer números" })).toBeNull();
  });
});
