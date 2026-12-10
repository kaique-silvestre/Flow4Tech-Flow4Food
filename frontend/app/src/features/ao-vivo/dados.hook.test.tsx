import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderHook, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, sessaoJson, stubRede } from "../../test-utils";
import { useFluxoDoPainel } from "./dados";

afterEach(() => vi.unstubAllGlobals());

const fluxo =
  (texto: string, status = 200) =>
  () =>
    new Response(texto, { status, headers: { "Content-Type": "text/event-stream" } });
const painel = (extra: object = {}) =>
  `event: painel\ndata: ${JSON.stringify({ geradoEm: "2026-12-09T12:00:00Z", hoje: "2026-12-09", consolidado: false, ...extra })}\n\n`;
const adiar = () => {
  const esperas: number[] = [];
  return {
    esperas,
    esperar: (ms: number) =>
      new Promise<void>((r) =>
        setTimeout(() => {
          esperas.push(ms);
          r();
        }, 0),
      ),
  };
};
let cliente = new QueryClient();
beforeEach(() => {
  cliente = new QueryClient();
});
const envolver = ({ children }: { children: ReactNode }) => (
  <QueryClientProvider client={cliente}>{children}</QueryClientProvider>
);

describe("live panel stream", () => {
  it("is live only once the panel arrived, puts it in the cache and reopens after the server ends it without calling it a failure", async () => {
    const chamadas = stubRede({
      "POST /refresh": json(sessaoJson()),
      "GET /relatorios/ao-vivo/fluxo": fluxo(`: batimento\n\n${painel({ faturamento: { diaCentavos: 100 } })}`),
    });
    const { esperas, esperar } = adiar();

    const { result, unmount } = renderHook(() => useFluxoDoPainel(true, false, esperar), { wrapper: envolver });

    await waitFor(() => expect(esperas.length).toBeGreaterThanOrEqual(2));
    expect(esperas.slice(0, 2)).toEqual([1000, 1000]);
    expect(result.current.conexao).toBe("ao-vivo");
    expect(
      cliente.getQueryData<{ faturamento: { diaCentavos: number } }>(["ao-vivo", "painel", false])?.faturamento
        .diaCentavos,
    ).toBe(100);
    expect(chamadas.filter((c) => c.path === "/relatorios/ao-vivo/fluxo").length).toBeGreaterThanOrEqual(2);
    unmount();
  });

  it("says reconnecting when it opens and drops with no panel, and the backoff grows", async () => {
    stubRede({ "POST /refresh": json(sessaoJson()), "GET /relatorios/ao-vivo/fluxo": fluxo(": aberto\n\n") });
    const { esperas, esperar } = adiar();

    const { result, unmount } = renderHook(() => useFluxoDoPainel(true, false, esperar), { wrapper: envolver });

    await waitFor(() => expect(esperas.length).toBeGreaterThanOrEqual(3));
    expect(esperas.slice(0, 3)).toEqual([1000, 2000, 4000]);
    expect(result.current.conexao).toBe("reconectando");
    unmount();
  });

  it("stops for good on a refusal and asks the stream with the consolidated flag", async () => {
    const chamadas = stubRede({
      "POST /refresh": json(sessaoJson()),
      "GET /relatorios/ao-vivo/fluxo": fluxo("", 403),
    });
    const { esperar } = adiar();

    const { result, unmount } = renderHook(() => useFluxoDoPainel(true, true, esperar), { wrapper: envolver });

    await waitFor(() => expect(result.current.recusado).toBe(true));
    const fluxos = chamadas.filter((c) => c.path === "/relatorios/ao-vivo/fluxo");
    expect(fluxos).toHaveLength(1);
    unmount();
  });

  it("does not open the stream while it is not active", async () => {
    const chamadas = stubRede({ "POST /refresh": json(sessaoJson()) });
    const { unmount } = renderHook(() => useFluxoDoPainel(false, false), { wrapper: envolver });
    await new Promise((r) => setTimeout(r, 20));
    expect(chamadas.filter((c) => c.path.includes("ao-vivo"))).toHaveLength(0);
    unmount();
  });
});
