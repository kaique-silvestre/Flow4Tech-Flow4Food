import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Ranking = components["schemas"]["RankingDeEventos"];

const linha = (nome: string | null, eventos: number, naMesmaHora: number, vendas: number, resultado: number) => ({
  nome,
  eventos,
  naMesmaHora,
  vendasCentavos: vendas * eventos,
  custoDoVendidoCentavos: 0,
  custosCentavos: 80000 * eventos,
  resultadoCentavos: resultado * eventos,
  vendasMediaCentavos: vendas,
  resultadoMedioCentavos: resultado,
});
const evento = (
  titulo: string,
  dia: string,
  atracao: string | null,
  naMesmaHora: boolean,
  vendas: number,
  resultado: number,
) => ({
  itemId: `${titulo}-${dia}`,
  dia,
  titulo,
  tipo: null,
  atracao,
  naMesmaHora,
  vendasCentavos: vendas,
  custoDoVendidoCentavos: 0,
  custosCentavos: 80000,
  resultadoCentavos: resultado,
  faltaCusto: false,
});
const RANKING: Ranking = {
  de: "2026-08-30",
  ate: "2026-11-27",
  porAtracao: [
    linha("Grupo Raiz do Samba", 5, 0, 702000, 268000),
    linha("Banda Lua", 3, 1, 540000, 121000),
    linha(null, 2, 1, 310000, -18000),
  ],
  porTipo: [linha("Música ao vivo", 8, 1, 641000, 212000), linha("Jogo", 2, 1, 310000, -18000)],
  eventos: [
    evento("Pagode de sexta", "2026-11-20", "Grupo Raiz do Samba", false, 780000, 324000),
    evento("Pagode de sexta", "2026-11-13", "Banda Lua", true, 540000, 121000),
    evento("Jogo do Brasil", "2026-11-13", null, true, 540000, -18000),
  ],
  provisorios: 1,
  semVendas: 0,
};

const LIGADAS = ["relatorios", "resultado-de-evento"];
const PERMISSOES = ["evento:ver-resultado", "relatorio:exportar"];
const rede = (extra: Parameters<typeof stubRede>[0] = {}, permissoes = PERMISSOES, ligadas = LIGADAS) =>
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /funcionalidades": json({ ligadas }),
    "GET /comandas": json([]),
    "GET /contas": json([]),
    ...extra,
  });
const responde = (r: Ranking) => () => jsonDoContrato("get", "/relatorios/eventos", 200, r);

describe("ranking of events tab", () => {
  it("answers who to call again and marks the events that share the hours", async () => {
    rede({ "GET /relatorios/eventos": responde(RANKING) });
    await renderEm("/gestao/relatorios?aba=eventos");
    expect(
      await screen.findByText("Grupo Raiz do Samba é a atração que mais deixa: R$ 2.680,00 por evento."),
    ).toBeVisible();
    expect(screen.getByText(/então os totais deles repetem vendas\. 1 evento ficou de fora/)).toBeVisible();
    const atracoes = within(screen.getByRole("table", { name: "Por atração" }))
      .getAllByRole("row")
      .slice(1);
    expect(atracoes.map((l) => l.textContent)).toEqual([
      expect.stringMatching(/^Grupo Raiz do Samba 5R\$/),
      expect.stringMatching(/^Banda Lua 1 na mesma hora/),
      expect.stringMatching(/^Sem atração 1 na mesma hora/),
    ]);
    expect(screen.getAllByText("Na mesma hora")).toHaveLength(2);
  });

  it("sums the period when there are no acts to compare", async () => {
    const jogo = linha("Jogo", 2, 0, 310000, -18000);
    rede({
      "GET /relatorios/eventos": responde({
        ...RANKING,
        porAtracao: [{ ...jogo, nome: null }],
        porTipo: [jogo],
        eventos: RANKING.eventos.slice(1),
      }),
    });
    await renderEm("/gestao/relatorios?aba=eventos");
    expect(await screen.findByText("2 eventos: faltou R$ 360,00 no total.")).toBeVisible();
    expect(screen.queryByText("Por atração")).toBeNull();
  });

  it("asks for a year and exports the period on the screen", async () => {
    URL.createObjectURL = vi.fn(() => "blob:x");
    URL.revokeObjectURL = vi.fn();
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => undefined);
    rede({
      "GET /relatorios/eventos": responde(RANKING),
      "GET /relatorios/eventos/exportar": new Response("a;b", { status: 200, headers: { "content-type": "text/csv" } }),
    });
    await renderEm("/gestao/relatorios?aba=eventos");
    await userEvent.click(await screen.findByText("1 ano"));
    await userEvent.click(await screen.findByRole("button", { name: "Exportar CSV" }));
    expect(await screen.findByText("Arquivo CSV gerado com o período da tela.")).toBeVisible();
    const urls = vi.mocked(fetch).mock.calls.map(([pedido]) => new URL((pedido as Request).url));
    const [lida, exportada] = ["/relatorios/eventos", "/relatorios/eventos/exportar"].map(
      (rota) => urls.filter((u) => u.pathname === rota).at(-1)?.search,
    );
    expect(exportada).toBe(lida);
    const p = new URLSearchParams(lida);
    expect((Date.parse(p.get("ate") ?? "") - Date.parse(p.get("de") ?? "")) / 86_400_000 + 1).toBe(365);
  });

  it("says where to start when nothing is filled in", async () => {
    rede({
      "GET /relatorios/eventos": responde({ ...RANKING, porAtracao: [], porTipo: [], eventos: [], provisorios: 0 }),
    });
    await renderEm("/gestao/relatorios?aba=eventos");
    expect(await screen.findByText("Nenhum evento com resultado neste período.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Exportar CSV" })).toBeNull();
  });

  it.each([
    ["the area off", PERMISSOES, ["relatorios"]],
    ["no right to see values", ["relatorio:exportar"], LIGADAS],
  ])("is not offered with %s", async (_, permissoes, ligadas) => {
    rede(
      { "GET /relatorios/fechamento-de-caixa": json({}, { status: 500 }) },
      [...permissoes, "relatorio:ver-caixa", "relatorio:ver-perdas"],
      ligadas,
    );
    await renderEm("/gestao/relatorios?aba=eventos");
    expect(await screen.findByRole("tab", { name: "Caixa" })).toBeVisible();
    expect(screen.queryByRole("tab", { name: "Eventos" })).toBeNull();
  });
});
