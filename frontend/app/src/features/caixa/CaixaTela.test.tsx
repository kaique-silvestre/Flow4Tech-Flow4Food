import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";
import { act, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, onTestFinished, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

const brl = (centavos: number) => formatBRL(centavos).replace(/ /g, " ");
const texto = (el: Element) => (el.textContent ?? "").replace(/ /g, " ");
const LARGURA = window.innerWidth;

afterEach(() => {
  window.innerWidth = LARGURA;
  vi.unstubAllGlobals();
});

const PIX = "0197e2e0-0000-7000-8000-0000000000b1";
const turno = (extra: Partial<components["schemas"]["TurnoDto"]> = {}): components["schemas"]["TurnoDto"] => ({
  id: "t1",
  unidadeId: "u1",
  operadorId: "o1",
  abertoEm: new Date(Date.now() - (5 * 60 + 8) * 60_000).toISOString(),
  fundoCentavos: 10_000,
  fechadoEm: null,
  contadoCentavos: null,
  esperadoCentavos: null,
  esperadoOculto: false,
  diferencaCentavos: null,
  diferencaTexto: null,
  recebidoDinheiroCentavos: 2_750,
  ...extra,
});
const comanda = (id: string, numero: number, contaPedidaEm: string | null, identificacao = `Comanda ${numero}`) => ({
  id,
  numero,
  numeroTexto: `#${numero}`,
  identificacao,
  mesaId: null,
  abertaEm: new Date(Date.now() - 30 * 60_000).toISOString(),
  versao: 1,
  estado: "aberta",
  garcomId: "g1",
  garcomNome: "Carlos",
  contaPedidaEm,
});
const conta = (saldoCentavos: number, versao = 1) =>
  json({
    consumoCentavos: saldoCentavos,
    taxaServicoCentavos: 0,
    totalCentavos: saldoCentavos,
    pagoCentavos: 0,
    saldoCentavos,
    taxaServicoRemovida: false,
    taxaServicoPercentual: 10,
    versao,
    estado: "aberta",
    descontoCentavos: 0,
  });

const RECEBE = ["caixa:ver", "caixa:fechar", "comanda:ver", "comanda:fechar", "comanda:receber-pagamento"];
const rede = (extra: Record<string, Response> = {}, permissoes: readonly string[] = RECEBE) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /caixa/turnos/atual/resumo": json({
    turno: turno(),
    cego: false,
    suprimentosCentavos: 0,
    sangriasCentavos: 0,
    esperadoCentavos: 12_750,
    porMetodo: [{ metodoId: PIX, metodoNome: "Pix", esperadoCentavos: 4_000 }],
  }),
  "GET /caixa/turnos/atual/movimentos": json([
    {
      id: "m1",
      turnoId: "t1",
      tipo: "sangria",
      valorCentavos: 2_000,
      motivo: "Ao cofre",
      destino: "Cofre",
      operadorId: "o1",
      criadoEm: "2026-11-06T15:00:00Z",
    },
  ]),
  ...extra,
});

describe("indicators and payment methods", () => {
  it("says how long the shift is open and where, and what each method recorded, without adding them up", async () => {
    stubRede(rede());
    await renderEm("/salao/caixa");

    const resumo = await screen.findByRole("region", { name: "Resumo do seu turno" });
    expect(within(resumo).getByText("5 h 08 min")).toBeVisible();
    expect(await within(resumo).findByText(/· Unidade Centro$/)).toBeVisible();
    expect(screen.getByText("Recebimentos do turno, sangria e fechamento. Unidade Centro.")).toBeVisible();
    const formas = screen.getByRole("table", { name: "Valores por forma de pagamento" });
    expect(texto(within(formas).getByRole("row", { name: /Pix/ }))).toContain(brl(4_000));
    // Cash comes before refunds and the other methods after them: no total adds the two.
    const dinheiro = within(formas).getByRole("row", { name: /Dinheiro recebido, antes de estornos/ });
    expect(texto(dinheiro)).toContain(brl(2_750));
    expect(within(formas).queryByRole("row", { name: /Total/ })).toBeNull();
    expect(within(resumo).getByText("Sem o fundo de troco, antes de estornos.")).toBeVisible();
  });
});

describe("comandas waiting for the cash register", () => {
  it("lists them by the longest wait with the balance the server computed, and leads to the comandas", async () => {
    stubRede(
      rede({
        "GET /comandas": json([
          comanda("c1", 1, null),
          comanda("c2", 2, "2026-11-06T16:00:00Z", "Ana"),
          comanda("c3", 3, "2026-11-06T15:00:00Z", "Beto"),
        ]),
        "GET /comandas/c2/conta": conta(7_810),
        "GET /comandas/c3/conta": new Response(null, { status: 500 }),
      }),
    );
    const { router } = await renderEm("/salao/caixa");

    const cartao = await screen.findByRole("region", { name: "Comandas esperando o caixa" });
    const linhas = await within(cartao).findAllByRole("listitem");
    expect(linhas.map((l) => within(l).getByRole("link").getAttribute("href"))).toEqual([
      "/salao/comanda/c3",
      "/salao/comanda/c2",
    ]);
    expect(await within(cartao).findByText((t) => t.replace(/ /g, " ") === brl(7_810))).toBeVisible();
    expect(await within(cartao).findByText("Valor indisponível")).toBeVisible();
    // With more than one waiting the lines are the way in: a single button could not say which.
    expect(within(cartao).queryByRole("link", { name: "Registrar recebimento" })).toBeNull();

    await userEvent.click(within(cartao).getByRole("link", { name: "Abrir Comandas" }));
    expect(router.state.location.pathname).toBe("/salao");
  });

  it("reads the balance again when the list shows the comanda changed on another device", async () => {
    let versao = 1;
    const rotas = rede();
    stubRede({
      ...rotas,
      "GET /comandas": () => json([{ ...comanda("c2", 2, "2026-11-06T16:00:00Z", "Ana"), versao }]),
      "GET /comandas/c2/conta": () => conta(versao === 1 ? 7_810 : 9_000, versao),
    });
    const { queryClient } = await renderEm("/salao/caixa");
    const cartao = await screen.findByRole("region", { name: "Comandas esperando o caixa" });
    const valor = (centavos: number) =>
      within(cartao).findByText((t) => t.replace(/\s/g, " ") === brl(centavos).replace(/\s/g, " "));
    expect(await valor(7_810)).toBeVisible();

    versao = 2;
    // Only the list is read again, as its own timer does.
    await act(() => queryClient.invalidateQueries({ queryKey: ["comandas"], exact: true }));

    expect(await valor(9_000)).toBeVisible();
  });

  it("reads the balance again on a timer, for what leaves the version as it was (a refund)", async () => {
    vi.useFakeTimers({ shouldAdvanceTime: true });
    onTestFinished(() => {
      vi.useRealTimers();
    });
    let saldo = 7_810;
    stubRede({
      ...rede(),
      "GET /comandas": () => json([comanda("c2", 2, "2026-11-06T16:00:00Z", "Ana")]),
      "GET /comandas/c2/conta": () => conta(saldo),
    });
    await renderEm("/salao/caixa");
    const cartao = await screen.findByRole("region", { name: "Comandas esperando o caixa" });
    const valor = (centavos: number) =>
      within(cartao).findByText((t) => t.replace(/\s/g, " ") === brl(centavos).replace(/\s/g, " "));
    expect(await valor(7_810)).toBeVisible();

    saldo = 9_000;
    await act(() => vi.advanceTimersByTimeAsync(15_000));

    expect(await valor(9_000)).toBeVisible();
  });

  it("offers to receive when exactly one waits, asking the comanda to open its closing sheet", async () => {
    stubRede(
      rede({
        "GET /comandas": json([comanda("c2", 2, "2026-11-06T16:00:00Z", "Ana")]),
        "GET /comandas/c2/conta": conta(7_810),
      }),
    );
    await renderEm("/salao/caixa");

    const receber = await screen.findByRole("link", { name: "Registrar recebimento" });
    expect(receber).toHaveAttribute("href", "/salao/comanda/c2");
  });

  it("does not offer to receive to who may not", async () => {
    stubRede(
      rede(
        {
          "GET /comandas": json([comanda("c2", 2, "2026-11-06T16:00:00Z", "Ana")]),
          "GET /comandas/c2/conta": conta(7_810),
        },
        ["caixa:ver", "comanda:ver"],
      ),
    );
    await renderEm("/salao/caixa");

    const cartao = await screen.findByRole("region", { name: "Comandas esperando o caixa" });
    expect(await within(cartao).findByText("Ana")).toBeVisible();
    expect(within(cartao).queryByRole("link", { name: "Registrar recebimento" })).toBeNull();
  });

  it("says when none waits, and is absent for who may not see comandas", async () => {
    stubRede(rede());
    await renderEm("/salao/caixa");
    expect(await screen.findByText("Nenhuma comanda esperando pagamento.")).toBeVisible();

    stubRede(rede({}, ["caixa:ver"]));
    await renderEm("/salao/caixa");
    expect(await screen.findAllByRole("region", { name: "Resumo do seu turno" })).not.toHaveLength(0);
  });

  it("offers a retry when the comandas fail, and warns in the closing window how many stay out", async () => {
    let falhar = true;
    stubRede({
      ...rede({ "GET /comandas/c2/conta": conta(100) }),
      "GET /comandas": () =>
        falhar ? new Response(null, { status: 500 }) : json([comanda("c2", 2, "2026-11-06T16:00:00Z", "Ana")]),
    });
    await renderEm("/salao/caixa");
    const cartao = await screen.findByRole("region", { name: "Comandas esperando o caixa" });
    const tentar = await within(cartao).findByRole("button", { name: "Tentar novamente" });
    falhar = false;
    await userEvent.click(tentar);
    expect(await within(cartao).findByText("Ana")).toBeVisible();

    await userEvent.click(screen.getByRole("button", { name: "Fechar caixa" }));
    const folha = await screen.findByRole("dialog", { name: "Fechar caixa" });
    expect(texto(folha)).toContain("1 comanda aguarda pagamento e não entra neste fechamento.");
  });
});

describe("pending banner", () => {
  const pendente = (id: string) => turno({ id, fechadoEm: "2026-11-05T22:00:00Z", diferencaCentavos: -300 });

  it.each([
    [1, "1 fechamento com diferença aguarda aprovação"],
    [2, "2 fechamentos com diferença aguardam aprovação"],
  ])("counts %i and takes the manager to the list", async (quantos, frase) => {
    stubRede(
      rede({ "GET /caixa/turnos/pendentes": json([pendente("t8"), pendente("t9")].slice(0, quantos)) }, [
        "caixa:ver",
        "caixa:ver-todos",
      ]),
    );
    await renderEm("/salao/caixa");

    expect(await screen.findByText(frase)).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Ver aprovações" }));
    expect(screen.getByRole("tab", { name: /Aprovações/ })).toHaveAttribute("aria-selected", "true");
    await vi.waitFor(() => expect(screen.getByRole("heading", { level: 1, name: "Caixa" })).toHaveFocus());
  });
});

describe("opening window", () => {
  const fechado = {
    "GET /caixa/turnos/atual/resumo": new Response(JSON.stringify({ codigo: "sem-turno-aberto" }), { status: 404 }),
    "GET /caixa/turnos": json([
      turno({ id: "t0", abertoEm: "2026-11-04T12:00:00Z", fundoCentavos: 5_000 }),
      turno({ id: "t1", abertoEm: "2026-11-05T12:00:00Z", fundoCentavos: 15_000 }),
    ]),
  };

  it("tells the float of the latest shift as a reference, without filling it in, and cancels", async () => {
    stubRede(rede(fechado, ["caixa:ver", "caixa:abrir"]));
    await renderEm("/salao/caixa");
    await userEvent.click(await screen.findByRole("button", { name: "Abrir caixa" }));
    const folha = await screen.findByRole("dialog", { name: "Abrir caixa" });

    expect(await within(folha).findByText(/Último fundo informado/)).toBeVisible();
    expect(texto(folha)).toContain(brl(15_000));
    expect(within(folha).getByLabelText("Fundo de troco")).toHaveValue("");
    await userEvent.click(within(folha).getByRole("button", { name: "Cancelar" }));
    expect(screen.queryByRole("dialog")).toBeNull();
  });
});

describe("a shift that changes under an open window", () => {
  it("does not bring the opening window back after it was refused and the shift was closed", async () => {
    let estado: "fechado" | "aberto" = "fechado";
    const base = rede({}, ["caixa:ver", "caixa:abrir", "caixa:fechar"]);
    stubRede({
      ...base,
      "GET /caixa/turnos": json([]),
      "GET /caixa/turnos/atual/resumo": () =>
        estado === "aberto"
          ? base["GET /caixa/turnos/atual/resumo"].clone()
          : new Response(JSON.stringify({ codigo: "sem-turno-aberto" }), { status: 404 }),
      "POST /caixa/turnos": () => {
        estado = "aberto";
        return json({ codigo: "turno-ja-aberto" }, { status: 409 });
      },
      "POST /caixa/turnos/atual/fechar": () => {
        estado = "fechado";
        return json(turno({ fechadoEm: "2026-11-06T22:00:00Z", contadoCentavos: 0, diferencaCentavos: 0 }));
      },
    });
    await renderEm("/salao/caixa");
    await userEvent.click(await screen.findByRole("button", { name: "Abrir caixa" }));
    await userEvent.type(await screen.findByLabelText("Fundo de troco"), "0");
    await userEvent.click(screen.getByRole("button", { name: "Abrir caixa" }));
    await userEvent.click(await screen.findByRole("button", { name: "Atualizar" }));

    await userEvent.click(await screen.findByRole("button", { name: "Fechar caixa" }));
    await userEvent.type(within(await screen.findByRole("dialog")).getByLabelText("Dinheiro contado"), "0");
    await userEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Fechar caixa" }));
    await userEvent.click(await screen.findByRole("button", { name: "Concluir" }));

    expect(await screen.findByText("Caixa fechado. Abra o caixa para receber.")).toBeVisible();
    expect(screen.queryByRole("dialog")).toBeNull();
  });
});

describe("the phone", () => {
  it("reads movements and the count of a closed shift as lines", async () => {
    window.innerWidth = 390;
    stubRede(
      rede({
        "POST /caixa/turnos/atual/fechar": json(
          turno({
            fechadoEm: "2026-11-06T22:00:00Z",
            contadoCentavos: 12_750,
            esperadoCentavos: 12_750,
            diferencaCentavos: 0,
            diferencaTexto: "Confere",
          }),
        ),
      }),
    );
    await renderEm("/salao/caixa");

    const movimentos = await screen.findByRole("region", { name: "Movimentos do turno" });
    expect(await within(movimentos).findByText("Ao cofre · Cofre")).toBeVisible();
    expect(within(movimentos).queryByRole("table")).toBeNull();

    await userEvent.click(screen.getByRole("button", { name: "Fechar caixa" }));
    await userEvent.type(within(await screen.findByRole("dialog")).getByLabelText("Dinheiro contado"), "12750");
    await userEvent.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Fechar caixa" }));
    const resultado = await screen.findByRole("dialog", { name: "Caixa fechado" });
    const linhas = within(resultado).getByRole("list", { name: "Conferência por método" });
    expect(texto(linhas)).toContain(`Esperado ${brl(12_750)} · Contado ${brl(12_750)}`);
  });
});
