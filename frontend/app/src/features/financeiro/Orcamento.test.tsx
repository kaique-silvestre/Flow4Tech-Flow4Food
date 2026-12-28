import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";
import { type CategoriaDoOrcamento, fraseDoMes, mudancasDoOrcamento, nomeDoMes, outroMes } from "./orcamento";

afterEach(() => vi.unstubAllGlobals());

type Mes = components["schemas"]["OrcamentoDoMesDto"];

const categoria = (nome: string, orcado: number | null, gasto: number): CategoriaDoOrcamento => {
  const percentual = orcado === null ? null : Math.floor((gasto * 100) / orcado);
  return {
    categoriaId: nome.toLowerCase(),
    categoria: nome,
    grupo: "outras",
    ativa: true,
    orcadoCentavos: orcado,
    gastoCentavos: gasto,
    faltaCentavos: orcado === null ? null : orcado - gasto,
    percentual,
    faixa: percentual === null || percentual < 80 ? 0 : percentual < 100 ? 80 : 100,
  };
};

const mes = (categorias: CategoriaDoOrcamento[], copiaveisDoMesAnterior = 0): Mes => {
  const com = categorias.filter((c) => c.orcadoCentavos !== null);
  const orcado = com.reduce((s, c) => s + Number(c.orcadoCentavos), 0);
  const gasto = com.reduce((s, c) => s + Number(c.gastoCentavos), 0);
  return {
    mes: "2026-12-01",
    orcadoCentavos: orcado,
    gastoCentavos: categorias.reduce((s, c) => s + Number(c.gastoCentavos), 0),
    gastoComOrcamentoCentavos: gasto,
    faltaCentavos: orcado - gasto,
    copiaveisDoMesAnterior,
    categorias,
  };
};

const rede = (
  resposta: Parameters<typeof stubRede>[0][string],
  extra: Parameters<typeof stubRede>[0] = {},
  permissoes = ["orcamento:ver", "orcamento:gerenciar"],
) =>
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "conta-pagar:ver", ...permissoes] }),
    "GET /financeiro/categorias": json([]),
    "GET /financeiro/contas-a-pagar": json({
      contas: [],
      totais: { quantidade: 0, valorCentavos: 0, pagoCentavos: 0, saldoCentavos: 0, atrasadoCentavos: 0 },
    }),
    "GET /financeiro/orcamento": resposta,
    ...extra,
  });

const abrir = async () => {
  await renderEm("/gestao/financeiro");
  await userEvent.click(await screen.findByRole("tab", { name: "Orçamento" }));
};

describe("regras do orçamento", () => {
  it("walks the months across the year and names them", () => {
    expect(outroMes("2026-12-01", 1)).toBe("2027-01-01");
    expect(outroMes("2026-01-01", -1)).toBe("2025-12-01");
    expect(nomeDoMes("2026-12-01")).toBe("dezembro de 2026");
  });

  it("opens with the worst news first", () => {
    const luz = categoria("Luz", 1000, 850);
    const agua = categoria("Água", 1000, 1200);
    expect(fraseDoMes(mes([luz, agua]))).toEqual({
      tom: "error",
      texto: "1 categoria passou do orçamento: Água.",
    });
    expect(fraseDoMes(mes([luz, categoria("Gás", 100, 100)])).texto).toBe(
      "2 categorias estão perto do limite: Luz, Gás.",
    );
    expect(fraseDoMes(mes([categoria("Luz", 1000, 100)])).texto).toMatch(/^Tudo dentro do orçamento/);
    expect(fraseDoMes(mes([categoria("Luz", null, 100)])).texto).toMatch(/ainda não tem orçamento/);
  });

  it("sends only what changed; empty or zero takes the budget away", () => {
    const lista = [categoria("Luz", 1000, 0), categoria("Gás", 500, 0), categoria("Água", null, 0)];
    expect(mudancasDoOrcamento(lista, { luz: "1000", gás: "", água: "0" })).toEqual([
      { categoriaDeDespesaId: "gás", valorCentavos: null },
    ]);
    expect(mudancasDoOrcamento(lista, { água: "700" })).toEqual([{ categoriaDeDespesaId: "água", valorCentavos: 700 }]);
  });
});

describe("aba Orçamento", () => {
  it("opens on the tab the notice names and leaves it", async () => {
    rede(json(mes([categoria("Energia", 100000, 85000)])));
    await renderEm("/gestao/financeiro?aba=orcamento");
    expect(await screen.findByRole("tab", { name: "Orçamento", selected: true })).toBeVisible();
    await userEvent.click(screen.getByRole("tab", { name: "Contas a pagar" }));
    expect(await screen.findByRole("tab", { name: "Contas a pagar", selected: true })).toBeVisible();
  });

  it("shows each ceiling with what is left and, apart, only the spending of what has no budget", async () => {
    rede(
      json(
        mes([
          categoria("Energia", 100000, 85000),
          categoria("Aluguel", 50000, 65000),
          categoria("Limpeza", null, 4200),
          categoria("Software", null, 0),
        ]),
      ),
    );
    await abrir();
    const com = await screen.findByRole("list", { name: "Categorias com orçamento" });
    expect(within(com).getByText(/Faltam R\$\s150,00/)).toBeInTheDocument();
    expect(within(com).getByText(/Passou R\$\s150,00/)).toBeInTheDocument();
    expect(within(com).getByText(/R\$\s850,00 de R\$\s1\.000,00 \(85%\)/)).toBeInTheDocument();
    const sem = screen.getByRole("list", { name: "Gastos sem orçamento" });
    expect(within(sem).getAllByRole("listitem")).toHaveLength(1);
    expect(within(sem).getByText(/R\$\s42,00/)).toBeInTheDocument();
    // Nothing to copy: the action is absent.
    expect(screen.queryByRole("button", { name: "Copiar do mês anterior" })).toBeNull();
  });

  it("saves only the category that changed", async () => {
    const chamadas = rede(json(mes([categoria("Energia", 100000, 0), categoria("Aluguel", null, 0)])), {
      "PUT /financeiro/orcamento": new Response(null, { status: 204 }),
    });
    await abrir();
    await userEvent.click(await screen.findByRole("button", { name: "Mudar orçamento" }));
    const janela = await screen.findByRole("dialog");
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar orçamento" }));
    expect(await within(janela).findByText(/Nada mudou/)).toBeInTheDocument();
    await userEvent.type(within(janela).getByLabelText("Aluguel"), "550000");
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar orçamento" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.filter((c) => c.method === "PUT").map((c) => c.body)).toEqual([
      { mes: "2026-12-01", itens: [{ categoriaDeDespesaId: "aluguel", valorCentavos: 550000 }] },
    ]);
  });

  it("copies the month before and says how many came", async () => {
    rede(json(mes([categoria("Energia", null, 0)], 3)), {
      "POST /financeiro/orcamento/copia": json({ copiadas: 3 }),
    });
    await abrir();
    await userEvent.click(await screen.findByRole("button", { name: "Copiar do mês anterior" }));
    expect(await screen.findByText("3 categorias copiadas do mês anterior.")).toBeInTheDocument();
  });

  it("says when the copy or the reading failed", async () => {
    rede(json(mes([], 1)), { "POST /financeiro/orcamento/copia": new Response(null, { status: 500 }) });
    await abrir();
    await userEvent.click(await screen.findByRole("button", { name: "Copiar do mês anterior" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Não foi possível copiar");
  });

  it("offers a retry when the month cannot be read", async () => {
    rede(new Response(null, { status: 500 }));
    await abrir();
    expect(await screen.findByText("Não foi possível carregar o orçamento.")).toBeInTheDocument();
  });

  it("has no change to make for who only sees it", async () => {
    rede(json(mes([categoria("Energia", 100000, 0)], 2)), {}, ["orcamento:ver"]);
    await abrir();
    await screen.findByRole("list", { name: "Categorias com orçamento" });
    expect(screen.queryByRole("button", { name: /orçamento|Copiar/ })).toBeNull();
  });

  it("does not exist when the area is off or without the permission", async () => {
    rede(json(mes([])), { "GET /funcionalidades": json({ ligadas: ["financeiro"] }) }, [
      "orcamento:ver",
      "financeiro:ver",
    ]);
    await renderEm("/gestao/financeiro");
    expect(await screen.findByRole("tab", { name: "Visão geral" })).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: "Orçamento" })).toBeNull();
  });
});
