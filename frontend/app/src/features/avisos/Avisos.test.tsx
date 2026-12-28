import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { ajustesDe, destinoDoAviso, nomeDoSino, recebimentoDe, rotuloDoTipo } from "./rotulos";

afterEach(() => vi.unstubAllGlobals());

const aviso = (extra = {}) => ({
  id: "0197e2e0-0000-7000-8000-000000000001",
  tipo: "conta-a-pagar-vence",
  area: "financeiro",
  gravidade: "atencao",
  natureza: "acao",
  titulo: "Conta vence hoje",
  texto: "Uma conta vence hoje.",
  link: "/gestao/financeiro",
  criadoEm: "2026-12-20T12:00:00Z",
  lida: false,
  resolvida: false,
  ...extra,
});

const lista = (itens: unknown[], acoes: number, avisos: number) =>
  jsonDoContrato("get", "/avisos", 200, { contadores: { acoes, avisos }, itens } as never);

const base = (extra: Parameters<typeof stubRede>[0] = {}, permissoes = ["notificacao:ver-proprios"]) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /avisos/fluxo": () => new Response(new ReadableStream(), { headers: { "Content-Type": "text/event-stream" } }),
  ...extra,
});

describe("regras", () => {
  it("names the bell by the Actions first, then the Notices", () => {
    expect(nomeDoSino(2, 5)).toBe("Avisos: 2 ações pendentes");
    expect(nomeDoSino(0, 1)).toBe("Avisos: 1 aviso novo");
    expect(nomeDoSino(0, 0)).toBe("Avisos");
  });

  it("sends the finance links to the screen that exists", () => {
    expect(destinoDoAviso("/financeiro?aba=receber")).toBe("/gestao/financeiro?aba=receber");
    expect(destinoDoAviso("/financeiro?aba=pagar")).toBe("/gestao/financeiro?aba=pagar");
    expect(destinoDoAviso("/gestao/financeiro")).toBe("/gestao/financeiro");
  });

  it("names the low profit notice and keeps its link to the tab of the menu", () => {
    expect(rotuloDoTipo("margem.produto-abaixo")).toBe("Lucro abaixo do alvo");
    expect(destinoDoAviso("/salao/cardapio?aba=lucro")).toBe("/salao/cardapio?aba=lucro");
  });

  it("sends only the profiles that left the default", () => {
    const a = ajustesDe({ x: "padrao", y: "recebe", z: "nao-recebe" });
    expect(a).toEqual([
      { perfilId: "y", recebe: true },
      { perfilId: "z", recebe: false },
    ]);
    expect(recebimentoDe(a, "z")).toBe("nao-recebe");
    expect(recebimentoDe(a, "x")).toBe("padrao");
  });
});

describe("sino", () => {
  it("shows the Actions counter and opens the panel with the tabs", async () => {
    stubRede(base({ "GET /avisos": lista([aviso()], 3, 1) }));
    await renderEm("/salao");
    const sino = await screen.findByRole("button", { name: "Avisos: 3 ações pendentes" });
    await userEvent.click(sino);
    const painel = await screen.findByRole("region", { name: "Central de avisos" });
    expect(within(painel).getByRole("tab", { name: /Ações/ })).toBeVisible();
    expect(within(painel).getByRole("tab", { name: /Avisos/ })).toBeVisible();
    expect(await within(painel).findByText("Conta vence hoje")).toBeVisible();
  });

  it("marks a notice as read", async () => {
    const chamadas = stubRede(
      base({
        "GET /avisos": lista([aviso({ natureza: "aviso" })], 0, 1),
        "POST /avisos/lidos": json({ marcados: 1 }),
      }),
    );
    await renderEm("/salao");
    await userEvent.click(await screen.findByRole("button", { name: "Avisos: 1 aviso novo" }));
    await userEvent.click(await screen.findByRole("button", { name: "Marcar como lida" }));
    await waitFor(() =>
      expect(chamadas.some((c) => c.method === "POST" && c.path.endsWith("/avisos/lidos"))).toBe(true),
    );
  });

  it("is absent without the permission", async () => {
    stubRede(base({}, ["comanda:ver"]));
    await renderEm("/salao");
    await screen.findByRole("main");
    expect(screen.queryByRole("button", { name: /^Avisos/ })).toBeNull();
  });
});

describe("quem recebe cada aviso", () => {
  const tipos = jsonDoContrato("get", "/avisos/destinatarios", 200, {
    tipos: [
      { chave: "conta-a-pagar-vence", area: "financeiro", gravidade: "atencao", obrigatorio: false, ajustes: [] },
      { chave: "login-novo", area: "seguranca", gravidade: "critico", obrigatorio: true, ajustes: [] },
    ],
  } as never);
  const perfis = json([{ id: "0197e2e0-0000-7000-8000-0000000000c1", nome: "Gerente", ativo: true }]);

  it("locks the required kinds and saves the adjustment of the others", async () => {
    const chamadas = stubRede(
      base(
        {
          "GET /avisos": lista([], 0, 0),
          "GET /avisos/destinatarios": tipos,
          "GET /perfis": perfis,
          "PUT /avisos/destinatarios": json({ tipos: [] }),
        },
        ["notificacao:ver-proprios", "notificacao:destinatarios-definir"],
      ),
    );
    await renderEm("/gestao/avisos/destinatarios");
    const selects = await screen.findAllByRole("combobox", { name: "Gerente" });
    expect(selects[1]).toBeDisabled();
    await userEvent.selectOptions(selects[0] as HTMLElement, "nao-recebe");
    await userEvent.click(screen.getAllByRole("button", { name: "Salvar" })[0] as HTMLElement);
    await waitFor(() => expect(chamadas.some((c) => c.method === "PUT")).toBe(true));
  });

  it("says there is no permission", async () => {
    stubRede(base({ "GET /avisos": lista([], 0, 0) }));
    await renderEm("/gestao/avisos/destinatarios");
    expect(await screen.findByText(/não tem permissão/)).toBeVisible();
  });
});
