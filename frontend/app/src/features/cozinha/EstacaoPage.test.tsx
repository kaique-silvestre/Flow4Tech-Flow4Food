import { act, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { type Chamada, fluxoControlavel, json, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { alturaDoPapel, papelDeTeste } from "./imprimir";

/** What was on the paper each time the browser was asked to print. */
let papeis: string[] = [];

beforeEach(() => {
  papeis = [];
  window.localStorage.clear();
  vi.spyOn(window, "print").mockImplementation(() => {
    papeis.push(document.querySelector(".coz-papel")?.textContent ?? "");
    window.dispatchEvent(new Event("afterprint"));
  });
});

afterEach(() => {
  vi.restoreAllMocks();
  vi.unstubAllGlobals();
  window.localStorage.clear();
});

const IMPRESSORA = {
  id: "i1",
  nome: "Impressora do bar",
  largura: 80,
  ativa: true,
  pracaIds: [],
  conectada: false,
  ultimaImpressaoEm: null,
};
const FALHA = {
  trabalhoId: "t9",
  pedidoId: "p9",
  impressoraNome: "Impressora do bar",
  pracaNome: "Bar",
  comandaNumero: 42,
  comandaIdentificacao: "Ana",
  mesa: "7",
  desde: "2026-11-27T21:00:00Z",
};
const papel = (id: string, tentativa = 1) => ({
  id,
  tentativa,
  largura: 80,
  colunas: 48,
  linhas: [
    { texto: `Comanda ${id}`, grande: true },
    { texto: "-".repeat(48), grande: false },
  ],
});
const evento = (nome: string, dados: unknown) => `event: ${nome}\ndata: ${JSON.stringify(dados)}\n\n`;

function rede(extra: Record<string, unknown> = {}, impressao: Record<string, unknown> = {}) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /comandas": json([]),
    "GET /sessao/permissoes": json({ permissoes: ["cozinha:ver-fila"] }),
    "GET /cozinha/impressao": json({
      modo: "automatica",
      impressoras: [IMPRESSORA],
      falhas: [],
      pracasSemImpressora: [],
      ...impressao,
    }),
    "POST /cozinha/estacao/trabalhos/:id/retirar": (c: Chamada) => json(papel(c.path.split("/")[4] as string)),
    "POST /cozinha/estacao/trabalhos/:id/confirmar": () => new Response(null, { status: 204 }),
    ...extra,
  } as never);
}

const feitos = (chamadas: Chamada[], fim: string) =>
  chamadas.filter((c) => c.path.endsWith(fim)).map((c) => c.path.split("/")[4]);
const guardada = (ligada: boolean) =>
  window.localStorage.setItem("f4t-cozinha-estacao", JSON.stringify({ id: "estacao-1", impressoraId: "i1", ligada }));

describe("estação de impressão", () => {
  it("picks the printer, then prints what waits and what arrives, once each and in order", async () => {
    const fluxo = fluxoControlavel();
    const chamadas = rede({ "GET /cozinha/estacao/fluxo": fluxo.resposta });
    await renderEm("/gestao/cozinha/estacao");

    expect(await screen.findByRole("button", { name: "Começar a imprimir" })).toBeDisabled();
    await userEvent.click(screen.getByRole("radio", { name: "Impressora do bar" }));
    await userEvent.click(screen.getByRole("button", { name: "Começar a imprimir" }));
    act(() => fluxo.enviar(evento("resync", { trabalhos: [{ id: "t1", tentativa: 1 }] })));
    expect(await screen.findByText("Pronta para imprimir")).toBeVisible();
    act(() => {
      fluxo.enviar(evento("trabalho", { id: "t2", tentativa: 1 }));
      fluxo.enviar(evento("trabalho", { id: "t2", tentativa: 1 }));
    });

    await waitFor(() => expect(feitos(chamadas, "/confirmar")).toEqual(["t1", "t2"]));
    expect(papeis.map((p) => p.slice(0, 10))).toEqual(["Comanda t1", "Comanda t2"]);
    expect(chamadas.find((c) => c.path.endsWith("/confirmar"))?.body).toEqual({
      estacaoId: expect.any(String),
      tentativa: 1,
    });
    expect(screen.getByText("Comanda t2")).toBeVisible();
    // Nothing of the paper stays in the page.
    expect(document.querySelector(".coz-papel")).toBeNull();
  });

  it("goes on by itself after a reload: what was printed is only confirmed, what broke in the middle is left for a person", async () => {
    guardada(true);
    window.localStorage.setItem(
      "f4t-cozinha-estacao-papeis",
      JSON.stringify([
        ["t1:1", "foi"],
        ["t2:1", "indo"],
      ]),
    );
    const fluxo = fluxoControlavel();
    const chamadas = rede({ "GET /cozinha/estacao/fluxo": fluxo.resposta });
    await renderEm("/gestao/cozinha/estacao");
    await screen.findByRole("button", { name: "Parar" });
    act(() =>
      fluxo.enviar(
        evento("resync", {
          trabalhos: [
            { id: "t1", tentativa: 1 },
            { id: "t2", tentativa: 1 },
            { id: "t3", tentativa: 1 },
          ],
        }),
      ),
    );

    await waitFor(() => expect(feitos(chamadas, "/confirmar")).toEqual(["t1", "t3"]));
    expect(feitos(chamadas, "/retirar")).toEqual(["t3"]);
    expect(papeis).toHaveLength(1);
  });

  it("a lost confirmation reopens the stream and is sent again without another paper", async () => {
    guardada(true);
    const fluxos = [fluxoControlavel(), fluxoControlavel()];
    let conexao = 0;
    let confirmacoes = 0;
    const chamadas = rede({
      "GET /cozinha/estacao/fluxo": () => {
        const atual = fluxos[Math.min(conexao, 1)] as ReturnType<typeof fluxoControlavel>;
        conexao += 1;
        atual.enviar(evento("resync", { trabalhos: [{ id: "t1", tentativa: 1 }] }));
        return atual.resposta();
      },
      "POST /cozinha/estacao/trabalhos/:id/confirmar": () => {
        confirmacoes += 1;
        return new Response(null, { status: confirmacoes === 1 ? 503 : 204 });
      },
    });
    await renderEm("/gestao/cozinha/estacao");

    expect(await screen.findByText("Sem conexão")).toBeVisible();
    await waitFor(() => expect(feitos(chamadas, "/confirmar")).toEqual(["t1", "t1"]), { timeout: 4000 });
    expect(papeis).toHaveLength(1);
    expect(await screen.findByText("Pronta para imprimir")).toBeVisible();
  });

  it("does not print what another station took, and stops when the printer is off", async () => {
    guardada(true);
    const fluxo = fluxoControlavel();
    const chamadas = rede({
      "GET /cozinha/estacao/fluxo": fluxo.resposta,
      "POST /cozinha/estacao/trabalhos/:id/retirar": json({ codigo: "de-outra-estacao" }, { status: 409 }),
    });
    const { unmount } = await renderEm("/gestao/cozinha/estacao");
    await screen.findByRole("button", { name: "Parar" });
    act(() => fluxo.enviar(evento("resync", { trabalhos: [{ id: "t1", tentativa: 1 }] })));
    await waitFor(() => expect(feitos(chamadas, "/retirar")).toEqual(["t1"]));
    expect(feitos(chamadas, "/confirmar")).toEqual([]);
    expect(papeis).toEqual([]);
    unmount();

    rede({ "GET /cozinha/estacao/fluxo": json({ codigo: "nao-encontrada" }, { status: 404 }) });
    await renderEm("/gestao/cozinha/estacao");
    expect(await screen.findByText("Impressora desligada no sistema")).toBeVisible();
  });

  it("asks again for the paper that did not come out, prints a test and says when printing is off", async () => {
    guardada(false);
    const chamadas = rede(
      { "POST /cozinha/pedidos/p9/imprimir": () => new Response(null, { status: 204 }) },
      { modo: "nao", falhas: [FALHA] },
    );
    await renderEm("/gestao/cozinha/estacao");

    expect(await screen.findByText("A impressão está desligada nesta unidade")).toBeVisible();
    expect(screen.getByText("1 pedido não saiu no papel")).toBeVisible();
    expect(screen.getByText("Nº 42 · Ana · 7")).toBeVisible();
    expect(screen.getByText("Bar · Impressora do bar")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: /Imprimir de novo a comanda 42/ }));
    await waitFor(() => expect(chamadas.some((c) => c.path === "/cozinha/pedidos/p9/imprimir")).toBe(true));

    await userEvent.click(screen.getByRole("button", { name: "Imprimir um teste" }));
    await waitFor(() => expect(papeis).toHaveLength(1));
    expect(papeis[0]).toContain("TESTE");
  });

  it("the board of the kitchen shows the orders without paper and leads to the station", async () => {
    rede(
      {
        "GET /cozinha/fila": json({
          usaFila: true,
          versao: 1,
          tempoAlvoMinutos: 15,
          etapas: "completa",
          agora: new Date().toISOString(),
          pracas: [],
          pedidos: [],
          temMais: false,
        }),
      },
      { falhas: [FALHA] },
    );
    await renderEm("/gestao/cozinha");
    expect(await screen.findByText("1 pedido não saiu no papel")).toBeVisible();
    expect(screen.getByRole("link", { name: "Estação de impressão" })).toHaveAttribute(
      "href",
      "/gestao/cozinha/estacao",
    );
  });

  it("is refused to who does not see the kitchen", async () => {
    rede({ "GET /sessao/permissoes": json({ permissoes: ["comanda:ver"] }) });
    await renderEm("/gestao/cozinha/estacao");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });
});

describe("o papel", () => {
  it("is as long as its text and the test fits both widths", () => {
    expect(alturaDoPapel({ linhas: [] })).toBe(10);
    for (const largura of [58, 80]) {
      const teste = papelDeTeste(largura, "Impressora com um nome muito comprido do salão de cima", new Date());
      for (const l of teste.linhas) {
        expect(l.texto.length).toBeLessThanOrEqual(Number(teste.colunas) / (l.grande ? 2 : 1));
      }
    }
  });
});
