import { onlineManager } from "@tanstack/react-query";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { type Chamada, json, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
  Object.defineProperty(window.navigator, "onLine", { configurable: true, value: true });
  onlineManager.setOnline(true);
});

const comanda = (n: number, identificacao: string, extra: Record<string, unknown> = {}) => ({
  id: `c${n}`,
  unidadeId: "u1",
  numero: n,
  numeroTexto: `#${n}`,
  identificacao,
  mesaId: null,
  canal: "salao",
  garcomId: "g1",
  pessoas: null,
  estado: "aberta",
  taxaServicoPercentual: 10,
  taxaServicoRemovida: false,
  versao: 2,
  abertaEm: new Date(Date.now() - 12 * 60_000).toISOString(),
  garcomNome: "Marina",
  consumoCentavos: 2500,
  ultimaAtividadeEm: new Date(Date.now() - 5 * 60_000).toISOString(),
  ...extra,
});
const abertas = [comanda(7, "Ana"), comanda(12, "Beto")];
const pagamento = {
  id: "p1",
  comandaId: "c12",
  turnoId: "t1",
  metodo: "dinheiro",
  recebidoCentavos: 1000,
  aplicadoCentavos: 1000,
  trocoCentavos: 0,
  saldoRestanteCentavos: 1750,
  comandaVersao: 2,
  registradoEm: "2026-11-23T15:00:00Z",
  operadorId: "o1",
  metodoId: "m1",
  metodoNome: "Dinheiro",
  gorjetaCentavos: 0,
  estado: "confirmado",
  divisaoId: null,
  divisaoParte: null,
};
const pagamentos = {
  "GET /comandas/c12/pagamentos": json([pagamento]),
  "GET /pagamentos/p1/estornos": json({
    pagamentoId: "p1",
    comandaId: "c12",
    aplicadoCentavos: 1000,
    estornadoCentavos: 0,
    saldoEstornavelCentavos: 1000,
    estornos: [],
  }),
  "POST /pagamentos/p1/estornos": json({ estorno: { id: "e1" }, saldoEstornavelCentavos: 0 }, { status: 201 }),
};
const permissoes = (...lista: string[]) => json({ permissoes: lista });
const estornosFeitos = (chamadas: Chamada[]) =>
  chamadas.filter((c) => c.method === "POST" && c.path.endsWith("/estornos")).map((c) => c.body);

async function estornarTudo(user: ReturnType<typeof userEvent.setup>) {
  const janela = within(await screen.findByRole("dialog", { name: "Estornar pagamento" }));
  await user.click(await janela.findByRole("button", { name: "Erro de digitação" }));
  await user.click(janela.getByRole("button", { name: "Estornar" }));
}

describe("refund shortcut of the comandas screen on the web", () => {
  const central = {
    "POST /refresh": json(sessaoJson()),
    "GET /mesas": json([]),
    "GET /comandas": json(abertas),
  };

  // The old address of the central de comandas still leads to it.
  it.each(["/gestao/comandas", "/salao?vista=tabela"])("is absent for who cannot see payments (%s)", async (rota) => {
    stubRede({ ...central, "GET /sessao/permissoes": permissoes("comanda:ver") });
    const user = userEvent.setup();

    await renderEm(rota);

    await screen.findByRole("link", { name: /#7/ });
    const menu = screen.queryByRole("button", { name: "Ações da comanda #7" });
    if (menu) {
      await user.click(menu);
    }

    expect(screen.queryByRole("menuitem", { name: /Estornar/ })).toBeNull();
    expect(screen.queryByRole("button", { name: /Estornar/ })).toBeNull();
  });

  it.each(["/gestao/comandas", "/salao?vista=tabela"])(
    "opens the refund window of the comanda chosen and says it was done (%s)",
    async (rota) => {
      const chamadas = stubRede({
        ...central,
        ...pagamentos,
        "GET /sessao/permissoes": permissoes("comanda:ver", "pagamento:estornar"),
      });
      const user = userEvent.setup();
      await renderEm(rota);

      await user.click(await screen.findByRole("button", { name: "Ações da comanda #12" }));
      await user.click(screen.getByRole("menuitem", { name: "Estornar pagamento" }));
      expect(await screen.findByRole("dialog", { name: "Estornar pagamento" })).toHaveAccessibleDescription(
        /^Beto, #12\./,
      );
      await estornarTudo(user);

      await waitFor(() =>
        expect(estornosFeitos(chamadas)).toEqual([{ valorCentavos: null, motivo: "Erro de digitação" }]),
      );
      expect(await screen.findByText("Estorno feito na comanda #12.")).toBeVisible();
      expect(screen.queryByRole("dialog")).toBeNull();
    },
  );
});

describe("refund shortcut of the caixa", () => {
  const resumo = {
    turno: {
      id: "t1",
      unidadeId: "u1",
      operadorId: "o1",
      abertoEm: "2026-11-23T14:30:00Z",
      fundoCentavos: 10_000,
      fechadoEm: null,
      contadoCentavos: null,
      esperadoCentavos: null,
      esperadoOculto: false,
      diferencaCentavos: null,
      diferencaTexto: null,
      recebidoDinheiroCentavos: 1000,
    },
    cego: false,
    suprimentosCentavos: 0,
    sangriasCentavos: 0,
    esperadoCentavos: 11_000,
    porMetodo: [],
  };
  const caixa = {
    "POST /refresh": json(sessaoJson()),
    "GET /caixa/turnos/atual/resumo": json(resumo),
    "GET /caixa/turnos/atual/movimentos": json([]),
    "GET /comandas": json(abertas),
  };
  const podeTudo = permissoes("caixa:ver", "comanda:ver", "pagamento:estornar");

  async function abrirEscolha(user: ReturnType<typeof userEvent.setup>) {
    await user.click(await screen.findByRole("button", { name: "Estornar pagamento" }));
    return within(await screen.findByRole("dialog", { name: "Estornar de qual comanda?" }));
  }

  it.each([
    [["caixa:ver", "comanda:ver"]],
    [["caixa:ver", "pagamento:estornar"]],
    // The Caixa profile: sees comandas and payments, holds no refund rule.
    [["caixa:ver", "comanda:ver", "pagamento:ver"]],
  ])("is absent without both seeing comandas and holding a refund rule (%j)", async (lista) => {
    stubRede({ ...caixa, "GET /sessao/permissoes": permissoes(...lista) });

    await renderEm("/salao/caixa");

    await screen.findByRole("region", { name: "Resumo do seu turno" });
    expect(screen.queryByRole("button", { name: "Estornar pagamento" })).toBeNull();
  });

  it("picks an open comanda by number, refunds it and reads the shift again", async () => {
    const chamadas = stubRede({ ...caixa, ...pagamentos, "GET /sessao/permissoes": podeTudo });
    const user = userEvent.setup();
    await renderEm("/salao/caixa");
    const escolha = await abrirEscolha(user);

    expect(await escolha.findByRole("button", { name: /Ana/ })).toBeVisible();
    await user.type(escolha.getByRole("searchbox", { name: "Buscar comanda" }), "12");
    expect(escolha.queryByRole("button", { name: /Ana/ })).toBeNull();
    await user.click(escolha.getByRole("button", { name: /Beto.*#12/ }));
    const leiturasAntes = chamadas.filter((c) => c.path === "/caixa/turnos/atual/resumo").length;
    await estornarTudo(user);

    expect(await screen.findByText("Estorno feito na comanda #12.")).toBeVisible();
    expect(estornosFeitos(chamadas)).toEqual([{ valorCentavos: null, motivo: "Erro de digitação" }]);
    await waitFor(() =>
      expect(chamadas.filter((c) => c.path === "/caixa/turnos/atual/resumo").length).toBeGreaterThan(leiturasAntes),
    );
  });

  it("says when nothing matches the search and when there is no open comanda", async () => {
    stubRede({ ...caixa, "GET /sessao/permissoes": podeTudo });
    const user = userEvent.setup();
    await renderEm("/salao/caixa");
    const escolha = await abrirEscolha(user);

    await escolha.findByRole("button", { name: /Ana/ });
    await user.type(escolha.getByRole("searchbox", { name: "Buscar comanda" }), "zeca");

    expect(escolha.getByText("Nada com “zeca”. Tente o número ou o nome.")).toBeVisible();
  });

  it("says there is no open comanda", async () => {
    stubRede({ ...caixa, "GET /comandas": json([]), "GET /sessao/permissoes": podeTudo });
    const user = userEvent.setup();
    await renderEm("/salao/caixa");
    const escolha = await abrirEscolha(user);

    expect(await escolha.findByText("Nenhuma comanda aberta.")).toBeVisible();
  });

  it("offers to try again when the comandas do not load", async () => {
    let voltou = false;
    stubRede({
      ...caixa,
      // The menu of the shell reads the same list: it fails until the person asks again.
      "GET /comandas": () => (voltou ? json(abertas) : json({}, { status: 500 })),
      "GET /sessao/permissoes": podeTudo,
    });
    const user = userEvent.setup();
    await renderEm("/salao/caixa");
    const escolha = await abrirEscolha(user);

    const tentar = await escolha.findByRole("button", { name: "Tentar novamente" });
    voltou = true;
    await user.click(tentar);

    expect(await escolha.findByRole("button", { name: /Ana/ })).toBeVisible();
  });

  it("says that a refund needs the connection", async () => {
    stubRede({ ...caixa, "GET /sessao/permissoes": podeTudo });
    const user = userEvent.setup();
    await renderEm("/salao/caixa");
    await screen.findByRole("button", { name: "Estornar pagamento" });
    Object.defineProperty(window.navigator, "onLine", { configurable: true, value: false });
    window.dispatchEvent(new Event("offline"));
    onlineManager.setOnline(false);

    const escolha = await abrirEscolha(user);

    expect(escolha.getByText("Sem conexão. Estornar precisa do servidor e não fica na fila.")).toBeVisible();
  });
});
