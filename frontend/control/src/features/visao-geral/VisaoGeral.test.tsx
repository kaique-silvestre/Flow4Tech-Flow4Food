import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const serie = Array.from({ length: 14 }, (_, i) => ({
  dia: `2026-12-${String(7 + i).padStart(2, "0")}`,
  comandas: i === 13 ? 9 : i,
}));

const visao = (extra: Record<string, unknown> = {}) => ({
  ativas: 4,
  emTeste: 3,
  emTesteAcabando: 1,
  emAtraso: 2,
  comandasHoje: 9,
  serie,
  atencao: [
    { organizacaoId: "o1", nome: "Bar do Zé", nivel: "critico", motivo: "Cadeia de auditoria violada" },
    { organizacaoId: "o2", nome: "Padaria Sol", nivel: "info", motivo: "Suspensa" },
  ],
  uso: [
    {
      organizacaoId: "o1",
      nome: "Bar do Zé",
      situacao: "ativa",
      unidades: 2,
      usuarios: 5,
      comandasHoje: 9,
      comandasNoPeriodo: 70,
      ultimoAcesso: "2026-12-20T14:30:00Z",
    },
    {
      organizacaoId: "o2",
      nome: "Padaria Sol",
      situacao: "suspensa",
      unidades: 1,
      usuarios: 2,
      comandasHoje: 0,
      comandasNoPeriodo: 3,
      ultimoAcesso: null,
    },
  ],
  total: 2,
  pagina: 1,
  tamanho: 10,
  ...extra,
});

const base = { "POST /control/renovar": json(sessao()), "GET /control/eu": json(perfilSuper) };

describe("visão geral", () => {
  it("shows the numbers, the 14 days, what needs attention in words and the usage table", async () => {
    const { chamadas } = simularApi({ ...base, "GET /control/api/visao-geral": json(visao()) });
    renderizarControl("/visao-geral");

    expect(await screen.findByText("Organizações ativas")).toBeInTheDocument();
    expect(screen.getByText("1 acabam em até 3 dias")).toBeInTheDocument();
    expect(screen.getByText("ativas além do vencimento")).toBeInTheDocument();
    expect(screen.getByRole("img", { name: /comandas em 14 dias; hoje 9/ })).toBeInTheDocument();
    const atencao = screen.getByRole("heading", { name: "Precisa de atenção" }).closest("section") as HTMLElement;
    expect(within(atencao).getByText("Crítico")).toBeInTheDocument();
    expect(within(atencao).getByText(/Cadeia de auditoria violada/)).toBeInTheDocument();
    const tabela = screen.getByRole("table", { name: "Uso por organização" });
    expect(within(tabela).getByText("Padaria Sol")).toBeInTheDocument();
    expect(within(tabela).getByText("Suspensa")).toBeInTheDocument();
    expect(within(tabela).getByText("Nunca")).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/control/api/visao-geral")?.search).toBe(
      "?pagina=1&tamanho=10&situacao=todas",
    );
  });

  it("sends the situation chip and the search to the server", async () => {
    const { chamadas } = simularApi({ ...base, "GET /control/api/visao-geral": json(visao()) });
    renderizarControl("/visao-geral");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: /Suspensas/ }));
    await user.type(screen.getByLabelText("Buscar organização"), "Sol");

    await vi.waitFor(() => {
      const ultima = chamadas.filter((c) => c.path === "/control/api/visao-geral").at(-1);
      expect(ultima?.search).toBe("?pagina=1&tamanho=10&situacao=suspensa&busca=Sol");
    });
  });

  it("says nothing needs attention when the list is empty", async () => {
    simularApi({ ...base, "GET /control/api/visao-geral": json(visao({ atencao: [], uso: [], total: 0 })) });
    renderizarControl("/visao-geral");

    expect(await screen.findByText("Nada pedindo atenção agora.")).toBeInTheDocument();
    expect(screen.getByText("Nada encontrado")).toBeInTheDocument();
  });

  it("shows the revenue with the money in delay when the administrator may see billing, and the delay count when not", async () => {
    simularApi({
      ...base,
      "GET /control/api/visao-geral": json(
        visao({ receita: { mrrEmCentavos: 3000000, emAtrasoEmCentavos: 69800, moeda: "BRL" } }),
      ),
    });
    renderizarControl("/visao-geral");
    const numeros = await screen.findByRole("region", { name: "Números da plataforma" });
    expect(within(numeros).getByText("Receita mensal (MRR)")).toBeInTheDocument();
    expect(within(numeros).getByText(/30\.000,00/)).toBeInTheDocument();
    expect(within(numeros).getByText(/2 em atraso \(R\$\s698,00\)/)).toBeInTheDocument();
    expect(within(numeros).queryByText("ativas além do vencimento")).not.toBeInTheDocument();
  });
});
