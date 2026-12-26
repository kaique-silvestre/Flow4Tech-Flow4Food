import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { duracaoEmPalavras } from "./logica";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Tempos = components["schemas"]["TemposDaCozinha"];
type Resumo = components["schemas"]["ResumoDeTempos"];

const tempo = (mediaSegundos: number, p90Segundos: number) => ({ medidos: 10, mediaSegundos, p90Segundos });
const resumo = (extra: Partial<Resumo> = {}): Resumo => ({
  pedidos: 12,
  itens: 20,
  semPronto: 0,
  espera: tempo(150, 240),
  preparo: tempo(840, 1320),
  entrega: tempo(45, 120),
  avaliados: 12,
  noAlvo: 9,
  noAlvoPontosBase: 7500,
  ...extra,
});
const SEM_TEMPO = { semPronto: 2, espera: null, preparo: null, entrega: null, avaliados: 0, noAlvo: 0 };
const tempos: Tempos = {
  de: "2026-12-09",
  ate: "2026-12-09",
  unidadeId: "0197e2e0-0000-7000-8000-0000000000a1",
  alvosMinutos: [15],
  total: resumo({ semPronto: 2 }),
  pracas: [
    { pracaId: "0197e2e0-0000-7000-8000-0000000000c1", nome: "Cozinha", tempos: resumo() },
    { pracaId: null, nome: null, tempos: resumo({ ...SEM_TEMPO, noAlvoPontosBase: null }) },
  ],
  produtos: [
    {
      produtoId: "0197e2e0-0000-7000-8000-0000000000d1",
      nome: "Picanha na chapa",
      tempos: resumo({ preparo: tempo(1500, 1800) }),
    },
  ],
  horas: [
    { hora: 20, tempos: resumo({ preparo: tempo(1200, 1500) }) },
    { hora: 1, tempos: resumo({ preparo: tempo(400, 500) }) },
  ],
};

const rede = (permissoes: string[], extra: Parameters<typeof stubRede>[0] = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([]),
  ...extra,
});
const contrato = (corpo: Tempos) => jsonDoContrato("get", "/relatorios/tempos-da-cozinha", 200, corpo);

describe("kitchen times tab", () => {
  it("shows the summary, the stations, the hours and the products, and says what was left out", async () => {
    stubRede(rede(["relatorio:ver-cozinha"], { "GET /relatorios/tempos-da-cozinha": contrato(tempos) }));
    await renderEm("/gestao/relatorios");

    const cartoes = await screen.findByRole("region", { name: "Resumo dos tempos da cozinha" });
    expect(within(cartoes).getByText("14 min")).toBeVisible();
    expect(within(cartoes).getByText("9 em cada 10 em até 22 min.")).toBeVisible();
    expect(within(cartoes).getByText("75,0%")).toBeVisible();
    expect(within(cartoes).getByText("9 de 12 pedidos. Alvo: 15 min.")).toBeVisible();
    expect(within(cartoes).getByText("2 min 30 s")).toBeVisible();
    expect(screen.getByText("2 itens ainda não foram marcados como prontos e ficaram fora dos tempos.")).toBeVisible();
    expect(screen.getByText("Cozinha")).toBeVisible();
    expect(screen.getByText("Sem praça")).toBeVisible();
    expect(screen.getByText("Picanha na chapa")).toBeVisible();

    const horas = within(screen.getByRole("list", { name: "Tempo até ficar pronto por horário" })).getAllByRole(
      "listitem",
    );
    expect(horas.map((h) => h.textContent)).toEqual([
      expect.stringMatching(/^20h.*Mais demorado20 min$/),
      expect.stringMatching(/^1h.*6 min 40 s$/),
    ]);
    expect(screen.queryByRole("button", { name: "Exportar CSV" })).toBeNull();
  });

  it("tells a range when the target changed along the period", async () => {
    stubRede(
      rede(["relatorio:ver-cozinha"], {
        "GET /relatorios/tempos-da-cozinha": contrato({ ...tempos, alvosMinutos: [15, 20] }),
      }),
    );
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("9 de 12 pedidos. Alvo: 15 a 20 min.")).toBeVisible();
  });

  it("asks for a quarter and exports the period on the screen", async () => {
    URL.createObjectURL = vi.fn(() => "blob:x");
    URL.revokeObjectURL = vi.fn();
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => undefined);
    stubRede(
      rede(["relatorio:ver-cozinha", "relatorio:exportar"], {
        "GET /relatorios/tempos-da-cozinha": () => contrato(tempos),
        "GET /relatorios/exportar": new Response("a;b", { status: 200, headers: { "content-type": "text/csv" } }),
      }),
    );
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();
    await user.click(await screen.findByText("90 dias"));
    await user.click(await screen.findByRole("button", { name: "Exportar CSV" }));

    expect(await screen.findByText("Arquivo CSV gerado com o período da tela.")).toBeVisible();
    const urls = vi.mocked(fetch).mock.calls.map(([pedido]) => new URL((pedido as Request).url));
    const lida = urls.filter((u) => u.pathname === "/relatorios/tempos-da-cozinha").at(-1)?.searchParams;
    const exportada = urls.find((u) => u.pathname === "/relatorios/exportar")?.searchParams;
    const dias = (Date.parse(lida?.get("ate") ?? "") - Date.parse(lida?.get("de") ?? "")) / 86_400_000 + 1;
    expect(dias).toBe(90);
    expect([exportada?.get("relatorio"), exportada?.get("de"), exportada?.get("ate")]).toEqual([
      "tempos-da-cozinha",
      lida?.get("de"),
      lida?.get("ate"),
    ]);
  });

  it("explains an empty period", async () => {
    const vazio = resumo({ ...SEM_TEMPO, pedidos: 0, itens: 0, semPronto: 0, noAlvoPontosBase: null });
    stubRede(
      rede(["relatorio:ver-cozinha", "relatorio:exportar"], {
        "GET /relatorios/tempos-da-cozinha": contrato({
          ...tempos,
          alvosMinutos: [],
          total: vazio,
          pracas: [],
          produtos: [],
          horas: [],
        }),
      }),
    );
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Nenhum pedido na cozinha neste período.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Exportar CSV" })).toBeNull();
  });

  it("has no tab without the right", async () => {
    stubRede(rede(["relatorio:ver-caixa"], { "GET /relatorios/fechamento-de-caixa": json({}, { status: 500 }) }));
    await renderEm("/gestao/relatorios");
    await screen.findByText("Não foi possível carregar o fechamento de caixa.");
    expect(screen.queryByRole("tab", { name: "Tempos da cozinha" })).toBeNull();
  });
});

describe("duracaoEmPalavras", () => {
  it("drops the seconds from ten minutes on", () => {
    expect([0, 45, 60, 150, 599, 600, 860].map(duracaoEmPalavras)).toEqual([
      "0 s",
      "45 s",
      "1 min",
      "2 min 30 s",
      "9 min 59 s",
      "10 min",
      "14 min",
    ]);
  });
});
