import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

/** F4-0254: the reports say where a number comes from, and never present an incomplete one as the whole period. */
const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const ZEROS = "00000000-0000-0000-0000-000000000000";
const periodo = { de: "2026-11-01", ate: "2026-11-30", unidadeId: UNIDADE };
const MOTIVO: string | null = null;
const NOVO = { origem: "novo", diasImportados: 0, incluiLegado: false, completo: true, motivo: MOTIVO };
const MISTO = { origem: "misto", diasImportados: 3, incluiLegado: true, completo: true, motivo: MOTIVO };
const incompleto = (motivo: string) => ({
  origem: "misto",
  diasImportados: 3,
  incluiLegado: false,
  completo: false,
  motivo,
});

const linhaDeProduto = (produtoId: string | null, produtoNome: string, origem: string, quantidade: number) => ({
  produtoId,
  produtoNome,
  quantidade,
  receitaCentavos: quantidade * 1000,
  participacaoPontosBase: 2500,
  origem,
  quantidadeLegado: origem === "novo" ? 0 : quantidade,
  receitaLegadoCentavos: origem === "novo" ? 0 : quantidade * 1000,
});

const produtos = (origem: Record<string, unknown> = MISTO) => ({
  ...periodo,
  ordem: "quantidade",
  totalDeProdutos: 4,
  quantidade: 40,
  receitaCentavos: 40_000,
  origem,
  anterior: {
    de: "2026-10-01",
    ate: "2026-10-31",
    quantidade: 0,
    receitaCentavos: 0,
    variacaoDaQuantidadePontosBase: null,
    variacaoDaReceitaPontosBase: null,
    origem: NOVO,
  },
  produtos: [
    linhaDeProduto("0197e2e0-0000-7000-8000-0000000000c1", "Chope 300ml", "misto", 10),
    linhaDeProduto(ZEROS, "Porção antiga", "legado", 10),
    linhaDeProduto(ZEROS, "Combo da casa", "legado", 10),
    linhaDeProduto(null, "Suco de laranja", "legado", 10),
  ],
});

const rede = (permissoes: string[], extra: Record<string, Response> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([]),
  "GET /cardapio/categorias": json([]),
  "GET /relatorios/vendas-do-dia": json({}, { status: 500 }),
  "GET /relatorios/historico-de-comandas": json({}, { status: 500 }),
  ...extra,
});

describe("origin in the reports", () => {
  it("lists text-only products by name, each as its own row, with the old-system mark", async () => {
    stubRede(rede(["relatorio:ver-vendas"], { "GET /relatorios/vendas-por-produto": json(produtos()) }));
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("tab", { name: "Produtos" }));
    const tabela = await screen.findByRole("table", { name: "Produtos mais vendidos" });
    const linhas = within(tabela).getAllByRole("row").slice(1);
    expect(linhas).toHaveLength(4);
    expect(linhas.map((l) => within(l).getAllByRole("cell")[1]?.textContent)).toEqual([
      "Chope 300mlNovo e antigo",
      "Porção antigaSistema antigo",
      "Combo da casaSistema antigo",
      "Suco de laranjaSistema antigo",
    ]);
  });

  it("says the period includes imported days when the number is complete", async () => {
    stubRede(rede(["relatorio:ver-vendas"], { "GET /relatorios/vendas-por-produto": json(produtos()) }));
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("tab", { name: "Produtos" }));
    expect(await screen.findByText("Inclui dias do sistema antigo")).toBeVisible();
    expect(screen.getByText(/3 dias importados do sistema antigo/)).toBeVisible();
    expect(screen.queryByText(/incompleto/)).toBeNull();
  });

  it("warns that a filter leaves the old days out and the number is not the period", async () => {
    stubRede(
      rede(["relatorio:ver-vendas"], { "GET /relatorios/vendas-por-produto": json(produtos(incompleto("filtro"))) }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("tab", { name: "Produtos" }));
    expect(await screen.findByText("Número incompleto: há dias do sistema antigo")).toBeVisible();
    expect(screen.getByText(/tire os filtros/)).toBeVisible();
  });

  it("names a waiter without account by the name the old system gave", async () => {
    stubRede(
      rede(["relatorio:ver-vendas"], {
        "GET /relatorios/vendas-por-garcom": json({
          ...periodo,
          comandas: 4,
          totalCentavos: 40_000,
          ticketMedioCentavos: null,
          itens: 0,
          receitaDosItensCentavos: 0,
          origem: incompleto("sem-comandas"),
          anterior: {
            de: "2026-10-01",
            ate: "2026-10-31",
            comandas: 0,
            totalCentavos: 0,
            itens: 0,
            receitaDosItensCentavos: 0,
            variacaoDoTotalPontosBase: null,
            variacaoDosItensPontosBase: null,
            origem: NOVO,
          },
          garcons: [
            {
              garcomId: null,
              nome: "Zé do Bar",
              origem: "legado",
              comandas: 0,
              totalCentavos: 20_000,
              ticketMedioCentavos: null,
              itens: 0,
              receitaDosItensCentavos: 0,
              comandasLegado: 0,
              totalLegadoCentavos: 20_000,
            },
            {
              garcomId: null,
              nome: "Maria Antiga",
              origem: "legado",
              comandas: 0,
              totalCentavos: 20_000,
              ticketMedioCentavos: null,
              itens: 0,
              receitaDosItensCentavos: 0,
              comandasLegado: 0,
              totalLegadoCentavos: 20_000,
            },
          ],
        }),
      }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("tab", { name: "Por garçom" }));
    expect(await screen.findByText("Zé do Bar")).toBeVisible();
    expect(screen.getByText("Maria Antiga")).toBeVisible();
    expect(screen.getByText(/ticket médio/)).toBeVisible();
  });

  it("does not break and does not stay silent when an answer carries no origin", async () => {
    stubRede(
      rede(["relatorio:ver-caixa"], {
        "GET /relatorios/fechamento-de-caixa": json({
          ...periodo,
          esperadoCentavos: 0,
          contadoCentavos: 0,
          diferencaCentavos: 0,
          porOperador: [],
          turnos: [],
        }),
      }),
    );
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Origem do número não confirmada")).toBeVisible();
    expect(screen.getByText(/Não foi possível confirmar se há dias do sistema antigo/)).toBeVisible();
  });

  it("tells the cash tab it has no old-system data, and never says it is complete", async () => {
    const corpo = {
      ...periodo,
      esperadoCentavos: 0,
      contadoCentavos: 0,
      diferencaCentavos: 0,
      porOperador: [],
      turnos: [],
    };
    stubRede(
      rede(["relatorio:ver-caixa"], {
        "GET /relatorios/fechamento-de-caixa": json({ ...corpo, origem: incompleto("legado-sem-dados") }),
      }),
    );
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Número incompleto: há dias do sistema antigo")).toBeVisible();
    expect(screen.getByText(/não traz este dado/)).toBeVisible();
  });

  it("shows an imported day as its own total with three separate views, not as an empty day", async () => {
    stubRede(
      rede(["relatorio:ver-vendas"], {
        "GET /relatorios/vendas-do-dia": json({
          dia: "2025-11-15",
          unidadeId: UNIDADE,
          fechado: true,
          totais: {
            aplicadoCentavos: 345_000,
            estornadoCentavos: 0,
            liquidoCentavos: 345_000,
            gorjetaCentavos: 0,
            pagamentos: 0,
            estornos: 0,
            comandasFechadas: 0,
            comandasCanceladas: 0,
            ticketMedioCentavos: null,
          },
          porMetodo: [],
          porOperador: [],
          origem: incompleto("sem-comandas"),
          legado: {
            totalCentavos: 345_000,
            comandas: null,
            porProduto: [{ nome: "Chopp", referenciaId: null, metodo: null, quantidade: 100, valorCentavos: 345_000 }],
            porMetodo: [{ nome: "Pix", referenciaId: null, metodo: "pix", quantidade: 0, valorCentavos: 345_000 }],
            porGarcom: [],
          },
        }),
        "GET /relatorios/historico-de-comandas": json({ total: 0, comandas: [], origem: NOVO }),
      }),
    );
    await renderEm("/gestao/relatorios?dia=2025-11-15");
    expect(await screen.findByText("Dia importado do sistema antigo")).toBeVisible();
    expect(screen.queryByText("Nenhuma venda neste dia.")).toBeNull();
    expect(screen.getByText(/três visões do mesmo total do dia/)).toBeVisible();
    expect(screen.queryByText("Nenhum pagamento neste dia.")).toBeNull();
    expect(screen.getAllByText(/sem pagamentos individuais/).length).toBeGreaterThan(0);
    // The same day total sits at the foot of each view that has lines: three views of one amount.
    for (const nome of ["Por produto", "Por forma de pagamento"]) {
      expect(
        within(screen.getByRole("region", { name: nome })).getByText("Total do dia").parentElement,
      ).toHaveTextContent(/3\.450,00/);
    }
    // One day on screen: the notice speaks of that day, not of a count of days.
    expect(screen.getByText(/Este dia veio do sistema antigo\./)).toBeVisible();
    expect(screen.queryByText(/3 dias importados/)).toBeNull();
    for (const nome of ["Por produto", "Por forma de pagamento", "Por garçom"]) {
      expect(screen.getByRole("region", { name: nome })).toBeVisible();
    }
    expect(screen.getByText(/importado sem a divisão por garçom/)).toBeVisible();
  });

  it("offers the history import only to who may import it", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    const { unmount } = await renderEm("/gestao/relatorios");
    await screen.findByRole("tab", { name: "Vendas" }).catch(() => null);
    expect(screen.queryByRole("link", { name: "Importar histórico" })).toBeNull();
    unmount();
    stubRede(rede(["relatorio:ver-vendas", "relatorio:importar-historico"]));
    await renderEm("/gestao/relatorios");
    expect(await screen.findByRole("link", { name: "Importar histórico" })).toHaveAttribute(
      "href",
      "/gestao/relatorios/importar-historico",
    );
  });

  it("tells the peak tab it has no old-system data, even when it is empty", async () => {
    stubRede(
      rede(["relatorio:ver-vendas"], {
        "GET /relatorios/pico-de-vendas": json({
          ...periodo,
          comandas: 0,
          comandasSemHorario: 0,
          pico: null,
          celulas: [],
          porHora: [],
          porDiaDaSemana: [],
          origem: incompleto("legado-sem-dados"),
        }),
      }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("tab", { name: "Pico de vendas" }));
    expect(await screen.findByText("Número incompleto: há dias do sistema antigo")).toBeVisible();
    expect(screen.getByText(/não traz este dado/)).toBeVisible();
  });
});
