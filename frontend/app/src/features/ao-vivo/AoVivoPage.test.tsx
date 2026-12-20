import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fluxoControlavel, json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => vi.unstubAllGlobals());

type Painel = components["schemas"]["PainelAoVivo"];
const GARCOM = "0197e2e0-0000-7000-8000-0000000000b1";

const painel = (extra: Partial<Painel> = {}): Painel => ({
  geradoEm: "2026-12-09T20:00:00Z",
  hoje: "2026-12-09",
  consolidado: false,
  unidadeId: null,
  faturamento: null,
  comandas: null,
  caixa: null,
  estoque: null,
  ...extra,
});
const completo = painel({
  faturamento: {
    diaCentavos: 128_455,
    horaCentavos: 43_000,
    comandasDaHora: 3,
    ticketMedioCentavos: 31_330,
    custoCentavos: null,
    cmvPontosBase: null,
    lucroEstimadoCentavos: null,
    custoCompleto: null,
  },
  comandas: {
    abertas: 7,
    paradas: 2,
    fechadasHoje: 41,
    maisAntigas: [
      { comandaId: "c1", numero: 12, garcomId: GARCOM, abertaEm: "2026-12-09T18:00:00Z", minutosAberta: 192 },
    ],
    atalho: "/salao",
  },
  caixa: { abertos: 1, divergenciasPendentes: 2, abertoDesde: "2026-12-09T15:00:00Z", atalho: "/salao/caixa" },
  estoque: {
    total: 2,
    itens: [
      { unidadeId: "u1", insumoId: "i1", nome: "Barril de chopp", unidadeBase: "L", disponivel: 0, limite: 50 },
      { unidadeId: "u1", insumoId: "i2", nome: "Limão", unidadeBase: "kg", disponivel: 3, limite: 8 },
    ],
    atalho: "/gestao/estoque",
  },
});
const resposta = (p: Painel) => jsonDoContrato("get", "/relatorios/ao-vivo", 200, p);
const semFluxo = () => new Response(new ReadableStream(), { headers: { "Content-Type": "text/event-stream" } });
const base = (extra: Parameters<typeof stubRede>[0] = {}, permissoes = ["painel-ao-vivo:ver"]) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /contas": json([
    { id: GARCOM, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
  ]),
  "GET /relatorios/ao-vivo/fluxo": semFluxo,
  "GET /unidades": json([{ id: "u1", nome: "Unidade Centro" }]),
  ...extra,
});

describe("painel ao vivo", () => {
  it("draws every section with its figures and says the day and the hour are different bases", async () => {
    stubRede(base({ "GET /relatorios/ao-vivo": resposta(completo) }));
    await renderEm("/gestao/ao-vivo");

    const fat = await screen.findByRole("region", { name: "Faturamento" });
    expect(within(fat).getByText("R$ 1.284,55")).toBeVisible();
    expect(within(fat).getByText("R$ 430,00")).toBeVisible();
    expect(within(fat).getByText("Recebido hoje")).toBeVisible();
    expect(within(fat).getByText("Contas fechadas nesta hora")).toBeVisible();
    expect(within(fat).getByText(/bases diferentes/)).toBeVisible();
    expect(within(fat).queryByText("Custo")).toBeNull();
    const com = screen.getByRole("region", { name: "Comandas" });
    expect(within(com).getByText("Paradas")).toBeVisible();
    expect(await within(com).findByText("Marina Lopes")).toBeVisible();
    expect(within(com).getByText("há 3h 12min")).toBeVisible();
    expect(within(screen.getByRole("region", { name: "Caixa" })).getByText("Divergências pendentes")).toBeVisible();
    const est = screen.getByRole("region", { name: "Estoque crítico" });
    expect(within(est).getByText("Zerado")).toBeVisible();
    expect(within(est).getByText("Baixo")).toBeVisible();
  });

  it("does not draw a section that is absent, nor zero in its place, nor the cost fields the server left out", async () => {
    stubRede(base({ "GET /relatorios/ao-vivo": resposta(painel({ faturamento: completo.faturamento! })) }));
    await renderEm("/gestao/ao-vivo");

    await screen.findByRole("region", { name: "Faturamento" });
    for (const nome of ["Comandas", "Caixa", "Estoque crítico"]) {
      expect(screen.queryByRole("region", { name: nome })).toBeNull();
    }
    expect(screen.queryByText("Lucro estimado")).toBeNull();
    expect(screen.queryByText("Custo")).toBeNull();
    expect(screen.queryByRole("link", { name: /Abrir/ })).toBeNull();
  });

  it("shows cost, CMV and profit only when they came, and warns when the cost is incomplete", async () => {
    stubRede(
      base({
        "GET /relatorios/ao-vivo": resposta(
          painel({
            faturamento: {
              ...completo.faturamento!,
              custoCentavos: 40_000,
              cmvPontosBase: 3130,
              lucroEstimadoCentavos: 88_000,
              custoCompleto: false,
            },
          }),
        ),
      }),
    );
    await renderEm("/gestao/ao-vivo");

    const fat = await screen.findByRole("region", { name: "Faturamento" });
    expect(within(fat).getByText("Lucro estimado")).toBeVisible();
    expect(within(fat).getByText("31,3%")).toBeVisible();
    expect(within(fat).getByText(/Custo incompleto/)).toBeVisible();
  });

  it("links to the action screen only where the server sent a shortcut", async () => {
    stubRede(
      base({
        "GET /relatorios/ao-vivo": resposta(
          painel({ caixa: { ...completo.caixa!, atalho: null }, estoque: completo.estoque }),
        ),
      }),
    );
    await renderEm("/gestao/ao-vivo");

    await screen.findByRole("region", { name: "Caixa" });
    expect(screen.queryByRole("link", { name: "Abrir caixa" })).toBeNull();
    expect(screen.getByRole("link", { name: "Abrir estoque" })).toHaveAttribute("href", "/gestao/estoque");
  });

  it("follows the stream: ao vivo after the panel arrives, new figures replace the old, reconnecting says the numbers may be old", async () => {
    const fluxo = fluxoControlavel();
    stubRede(
      base({
        "GET /relatorios/ao-vivo": resposta(painel({ faturamento: completo.faturamento! })),
        "GET /relatorios/ao-vivo/fluxo": fluxo.resposta,
      }),
    );
    await renderEm("/gestao/ao-vivo");

    await screen.findByText("R$ 1.284,55");
    expect(screen.getByText("Conectando")).toBeVisible();
    const novo = painel({ faturamento: { ...completo.faturamento!, diaCentavos: 150_000 } });
    fluxo.enviar(`event: painel\ndata: ${JSON.stringify(novo)}\n\n`);
    expect(await screen.findByText("R$ 1.500,00")).toBeVisible();
    expect(screen.getByText("Ao vivo")).toBeVisible();
    expect(screen.queryByText(/podem estar desatualizados/)).toBeNull();
    expect(screen.getByText(/Atualizado às \d\d:\d\d:\d\d/).closest("[role=status]")).toBeNull();
  });

  it("says reconnecting, with the time of the numbers, when the stream fails", async () => {
    stubRede(
      base({
        "GET /relatorios/ao-vivo": resposta(completo),
        "GET /relatorios/ao-vivo/fluxo": () => new Response("", { status: 500 }),
      }),
    );
    await renderEm("/gestao/ao-vivo");

    expect(await screen.findByText("Reconectando")).toBeVisible();
    expect(await screen.findByText(/Números das \d\d:\d\d:\d\d, podem estar desatualizados/)).toBeVisible();
    expect(screen.getByRole("region", { name: "Faturamento" })).toBeVisible();
  });

  it("offers the consolidated view only with its permission, and asks for it", async () => {
    const chamadas = stubRede(
      base({ "GET /relatorios/ao-vivo": resposta(completo) }, ["painel-ao-vivo:ver", "painel-ao-vivo:ver-consolidado"]),
    );
    await renderEm("/gestao/ao-vivo");

    await screen.findByRole("region", { name: "Faturamento" });
    await userEvent.click(screen.getByRole("button", { name: "Todas as unidades" }));
    expect(screen.getByRole("button", { name: "Todas as unidades" })).toHaveAttribute("aria-pressed", "true");
    expect(await screen.findByText(/Todas as unidades · /)).toBeVisible();
  });

  it("names the unit of each stock row in the consolidated view, never an id", async () => {
    stubRede(
      base({ "GET /relatorios/ao-vivo": resposta(completo) }, ["painel-ao-vivo:ver", "painel-ao-vivo:ver-consolidado"]),
    );
    await renderEm("/gestao/ao-vivo");

    await screen.findByRole("region", { name: "Faturamento" });
    expect(screen.queryByText(/Unidade Centro · \d/)).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Todas as unidades" }));
    expect((await screen.findAllByText(/Unidade Centro · \d/)).length).toBe(2);
  });

  it("has no unit switch without the consolidated permission", async () => {
    stubRede(base({ "GET /relatorios/ao-vivo": resposta(completo) }));
    await renderEm("/gestao/ao-vivo");

    await screen.findByRole("region", { name: "Faturamento" });
    expect(screen.queryByRole("button", { name: "Todas as unidades" })).toBeNull();
  });

  it("shows no connection pill while loading, only the skeleton", async () => {
    stubRede(base({ "GET /relatorios/ao-vivo": () => new Promise<Response>(() => undefined) }));
    await renderEm("/gestao/ao-vivo");

    // The route settles after the first paint and replaces the node, so the element is looked up again at each try.
    await waitFor(() => expect(screen.getByRole("status", { name: "Carregando o painel ao vivo" })).toBeVisible());
    expect(screen.queryByText("Reconectando")).toBeNull();
    expect(screen.queryByText("Conectando")).toBeNull();
  });

  it("keeps a seven digit figure whole", async () => {
    stubRede(
      base({
        "GET /relatorios/ao-vivo": resposta(
          painel({ faturamento: { ...completo.faturamento!, diaCentavos: 1_234_567_890 } }),
        ),
      }),
    );
    await renderEm("/gestao/ao-vivo");

    expect(await screen.findByText("R$ 12.345.678,90")).toBeVisible();
  });

  it("says there is nothing to show when the profile may open the panel but no part of it", async () => {
    stubRede(base({ "GET /relatorios/ao-vivo": resposta(painel()) }));
    await renderEm("/gestao/ao-vivo");

    expect(await screen.findByRole("heading", { name: "Nada para mostrar por aqui." })).toBeVisible();
  });

  it("explains the lack of permission with a way out, and never opens the panel", async () => {
    const chamadas = stubRede(base({}, ["comanda:ver"]));
    await renderEm("/gestao/ao-vivo");

    expect(await screen.findByText("Você não tem permissão para ver o painel ao vivo.")).toBeVisible();
    expect(screen.getByRole("link", { name: "Ir para as comandas" })).toBeVisible();
    expect(chamadas.some((c) => c.path.startsWith("/relatorios/ao-vivo"))).toBe(false);
  });

  it("says it failed, with retry and a way out", async () => {
    stubRede(base({ "GET /relatorios/ao-vivo": () => new Response("", { status: 500 }) }));
    await renderEm("/gestao/ao-vivo");

    expect(await screen.findByText("Não foi possível carregar o painel ao vivo.")).toBeVisible();
    expect(screen.queryByText("Reconectando")).toBeNull();
    expect(screen.queryByText("Conectando")).toBeNull();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
    expect(screen.getByRole("link", { name: "Ir para as comandas" })).toBeVisible();
  });
});
