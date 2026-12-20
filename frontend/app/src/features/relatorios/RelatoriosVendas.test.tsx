import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type PorGarcom = components["schemas"]["VendasPorGarcomDto"];
type PorProduto = components["schemas"]["VendasPorProdutoDto"];
type Pico = components["schemas"]["PicoDeVendasDto"];

const CARLOS = "0197e2e0-0000-7000-8000-0000000000b2";
const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const periodo = { de: "2026-12-09", ate: "2026-12-09", unidadeId: UNIDADE };
const anterior = { de: "2026-12-08", ate: "2026-12-08" };

const ORIGEM_NOVA = {
  origem: "novo",
  diasImportados: 0,
  incluiLegado: false,
  completo: true,
  motivo: null,
  motivos: [],
  diasEmConflito: [],
};
const garcons: PorGarcom = {
  ...periodo,
  comandas: 4,
  totalCentavos: 40_000,
  ticketMedioCentavos: 10_000,
  itens: 12,
  receitaDosItensCentavos: 40_000,
  origem: ORIGEM_NOVA,
  anterior: {
    origem: ORIGEM_NOVA,
    ...anterior,
    comandas: 2,
    totalCentavos: 32_000,
    itens: 8,
    receitaDosItensCentavos: 32_000,
    variacaoDoTotalPontosBase: 2500,
    variacaoDosItensPontosBase: 5000,
  },
  garcons: [
    {
      garcomId: CARLOS,
      comandas: 3,
      totalCentavos: 30_000,
      ticketMedioCentavos: 10_000,
      itens: 9,
      receitaDosItensCentavos: 30_000,
      origem: "novo",
      nome: null,
      comandasLegado: 0,
      totalLegadoCentavos: 0,
    },
    {
      garcomId: null,
      comandas: 1,
      totalCentavos: 10_000,
      ticketMedioCentavos: 10_000,
      itens: 3,
      receitaDosItensCentavos: 10_000,
      origem: "novo",
      nome: null,
      comandasLegado: 0,
      totalLegadoCentavos: 0,
    },
  ],
};

const produtos: PorProduto = {
  ...periodo,
  ordem: "quantidade",
  totalDeProdutos: 2,
  quantidade: 15,
  receitaCentavos: 40_000,
  origem: ORIGEM_NOVA,
  anterior: {
    origem: ORIGEM_NOVA,
    ...anterior,
    quantidade: 0,
    receitaCentavos: 0,
    variacaoDaQuantidadePontosBase: null,
    variacaoDaReceitaPontosBase: null,
  },
  produtos: [
    {
      produtoId: "p1",
      produtoNome: "Chope 300ml",
      quantidade: 10,
      receitaCentavos: 25_000,
      participacaoPontosBase: 6250,
      origem: "novo",
      quantidadeLegado: 0,
      receitaLegadoCentavos: 0,
    },
    {
      produtoId: "p2",
      produtoNome: "Porção de batata",
      quantidade: 5,
      receitaCentavos: 15_000,
      participacaoPontosBase: 3750,
      origem: "novo",
      quantidadeLegado: 0,
      receitaLegadoCentavos: 0,
    },
  ],
};

const pico: Pico = {
  ...periodo,
  origem: ORIGEM_NOVA,
  comandas: 4,
  comandasSemHorario: 1,
  pico: { diaDaSemana: 3, hora: 21, comandas: 2, totalCentavos: 22_000 },
  celulas: [{ diaDaSemana: 3, hora: 21, comandas: 2, totalCentavos: 22_000 }],
  porHora: [
    { hora: 19, comandas: 1, totalCentavos: 8000 },
    { hora: 20, comandas: 0, totalCentavos: 0 },
    { hora: 21, comandas: 2, totalCentavos: 22_000 },
  ],
  porDiaDaSemana: [
    { diaDaSemana: 3, comandas: 3, totalCentavos: 30_000 },
    { diaDaSemana: 4, comandas: 0, totalCentavos: 0 },
  ],
};

const rede = (permissoes: string[], extra: Record<string, Response> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([
    { id: CARLOS, nome: "Carlos Alves", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
  ]),
  "GET /cardapio/categorias": json([{ id: "k1", nome: "Chopes", ativa: true, versao: 1, categoriaPaiId: null }]),
  "GET /relatorios/vendas-por-garcom": jsonDoContrato("get", "/relatorios/vendas-por-garcom", 200, garcons),
  "GET /relatorios/vendas-por-produto": jsonDoContrato("get", "/relatorios/vendas-por-produto", 200, produtos),
  "GET /relatorios/pico-de-vendas": jsonDoContrato("get", "/relatorios/pico-de-vendas", 200, pico),
  "GET /relatorios/vendas-do-dia": json({}, { status: 500 }),
  "GET /relatorios/historico-de-comandas": json({}, { status: 500 }),
  ...extra,
});

const urls = () => vi.mocked(fetch).mock.calls.map(([e]) => new URL((e as Request).url));

describe("sales reports: waiter, product and peak", () => {
  it("shows the waiter totals with the comparison said in words", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Por garçom" }));
    const resumo = await screen.findByRole("region", { name: "Resumo das vendas por garçom" });
    expect(within(resumo).getByText(/R\$\s*400,00/)).toBeVisible();
    expect(within(resumo).getByText("25,0% a mais que 08/12/2026.")).toBeVisible();
    expect(await screen.findByRole("cell", { name: "Carlos Alves" })).toBeVisible();
    expect(screen.getByText("Sem garçom registrado")).toBeVisible();
  });

  it("combines the filters in one request and clears them", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Por garçom" }));
    await screen.findByRole("cell", { name: "Carlos Alves" });
    await user.selectOptions(screen.getByLabelText("Garçom"), CARLOS);
    await user.selectOptions(screen.getByLabelText("Forma de pagamento"), "pix");
    await waitFor(() => {
      const ultima = urls()
        .filter((u) => u.pathname === "/relatorios/vendas-por-garcom")
        .at(-1);
      expect(ultima?.searchParams.get("garcomId")).toBe(CARLOS);
      expect(ultima?.searchParams.get("metodo")).toBe("pix");
    });

    await user.click(screen.getByRole("button", { name: "Limpar 2 filtros" }));
    await waitFor(() => {
      const ultima = urls()
        .filter((u) => u.pathname === "/relatorios/vendas-por-garcom")
        .at(-1);
      expect(ultima?.searchParams.has("garcomId")).toBe(false);
    });
  });

  it("ranks products and explains a missing previous period", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Produtos" }));
    expect(await screen.findByText("Chope 300ml")).toBeVisible();
    expect(screen.getByText("62,5%")).toBeVisible();
    expect(screen.getAllByText("Sem vendas em 08/12/2026 para comparar.").length).toBeGreaterThan(0);

    await user.click(screen.getByRole("button", { name: "Receita" }));
    await waitFor(() => {
      const ultima = urls()
        .filter((u) => u.pathname === "/relatorios/vendas-por-produto")
        .at(-1);
      expect(ultima?.searchParams.get("ordem")).toBe("receita");
    });
  });

  it("shows the peak by hour and by weekday, without empty hours", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Pico de vendas" }));
    const horas = await screen.findByRole("list", { name: "Vendas por horário" });
    expect(within(horas).getByText("21h")).toBeVisible();
    expect(within(horas).queryByText("20h")).toBeNull();
    expect(within(horas).getByText("Mais forte")).toBeVisible();
    expect(screen.getByText("1 comanda sem horário registrado.")).toBeVisible();
    expect(
      within(screen.getByRole("list", { name: "Vendas por dia da semana" })).getByText("Quarta-feira"),
    ).toBeVisible();
  });

  it("draws one empty state, with no summary, and a way out when filters caused it", async () => {
    stubRede(
      rede(["relatorio:ver-vendas"], {
        "GET /relatorios/vendas-por-produto": jsonDoContrato("get", "/relatorios/vendas-por-produto", 200, {
          ...produtos,
          produtos: [],
          totalDeProdutos: 0,
          quantidade: 0,
          receitaCentavos: 0,
        }),
      }),
    );
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Produtos" }));
    expect(await screen.findByText("Nenhuma venda neste período.")).toBeVisible();
    expect(screen.queryByRole("region", { name: "Resumo das vendas por produto" })).toBeNull();
    await user.selectOptions(screen.getByLabelText("Forma de pagamento"), "pix");
    expect(await screen.findByText("Nenhuma venda com esses filtros.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Limpar filtros" })).toBeVisible();
  });

  it("offers a retry when the report fails", async () => {
    stubRede(rede(["relatorio:ver-vendas"], { "GET /relatorios/vendas-por-garcom": json({}, { status: 500 }) }));
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Por garçom" }));
    expect(await screen.findByText("Não foi possível carregar as vendas por garçom.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("disables a filter with the reason when its list is not available", async () => {
    stubRede(rede(["relatorio:ver-vendas"], { "GET /cardapio/categorias": new Response(null, { status: 403 }) }));
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Por garçom" }));
    await screen.findByRole("cell", { name: "Carlos Alves" });
    await waitFor(() => expect(screen.getByLabelText("Categoria")).toBeDisabled());
    expect(within(screen.getByLabelText("Categoria")).getByText("Indisponível para o seu perfil")).toBeInTheDocument();
  });

  it("exports only with the right, with the period and filters on the screen", async () => {
    stubRede(
      rede(["relatorio:ver-vendas", "relatorio:exportar"], {
        "GET /relatorios/exportar": new Response("a;b", {
          headers: { "content-type": "text/csv", "content-disposition": 'attachment; filename="vendas.csv"' },
        }),
      }),
    );
    URL.createObjectURL = vi.fn(() => "blob:x");
    URL.revokeObjectURL = vi.fn();
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => undefined);
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Produtos" }));
    await screen.findByText("Chope 300ml");
    await user.selectOptions(screen.getByLabelText("Forma de pagamento"), "pix");
    await user.click(screen.getByRole("button", { name: "Exportar CSV" }));

    expect(await screen.findByText(/Arquivo CSV gerado/)).toBeVisible();
    const chamada = urls().find((u) => u.pathname === "/relatorios/exportar");
    expect(chamada?.searchParams.get("relatorio")).toBe("vendas-por-produto");
    expect(chamada?.searchParams.get("metodo")).toBe("pix");
  });

  it("has no export button without relatorio:exportar", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Pico de vendas" }));
    await screen.findByRole("list", { name: "Vendas por horário" });
    expect(screen.queryByRole("button", { name: "Exportar CSV" })).toBeNull();
  });

  it("says a refused export in words", async () => {
    stubRede(
      rede(["relatorio:ver-vendas", "relatorio:exportar"], {
        "GET /relatorios/exportar": new Response(null, { status: 403 }),
      }),
    );
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("tab", { name: "Por garçom" }));
    await user.click(await screen.findByRole("button", { name: "Exportar CSV" }));
    expect(await screen.findByText("Você não tem permissão para exportar este relatório.")).toBeVisible();
  });
});
