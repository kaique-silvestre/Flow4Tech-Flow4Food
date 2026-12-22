import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

const csv = (nome: string) => () =>
  new Response("a;b", {
    headers: { "content-type": "text/csv", "content-disposition": `attachment; filename="${nome}"` },
  });

const rede = (permissoes: string[], exportar?: () => Response) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([]),
  "GET /relatorios/vendas-do-dia": json({}, { status: 500 }),
  "GET /relatorios/historico-de-comandas": json({}, { status: 500 }),
  ...(exportar ? { "GET /relatorios/exportar-vendas": exportar } : {}),
});

const urls = () => vi.mocked(fetch).mock.calls.map(([e]) => new URL((e as Request).url));

describe("sales export of the period (F4-0290)", () => {
  it("is hidden without relatorio:exportar", async () => {
    stubRede(rede(["relatorio:ver-vendas"]));
    await renderEm("/gestao/relatorios");

    await screen.findByText("Não foi possível carregar as vendas.");
    expect(screen.queryByRole("button", { name: "Exportar vendas do período" })).toBeNull();
  });

  it("downloads both files for the period chosen", async () => {
    let n = 0;
    stubRede(rede(["relatorio:ver-vendas", "relatorio:exportar"], () => csv(`arquivo-${++n}.csv`)()));
    URL.createObjectURL = vi.fn(() => "blob:x");
    URL.revokeObjectURL = vi.fn();
    const baixados: string[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      baixados.push(this.download);
    });
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.type(await screen.findByLabelText("De"), "2026-12-01");
    await user.type(screen.getByLabelText("Até"), "2026-12-07");
    await user.click(screen.getByRole("button", { name: "Exportar vendas do período" }));

    expect(await screen.findByText(/Dois arquivos CSV gerados/)).toBeVisible();
    const chamadas = urls().filter((u) => u.pathname === "/relatorios/exportar-vendas");
    expect(chamadas.map((u) => u.searchParams.get("arquivo")).sort()).toEqual(["comandas", "pagamentos"]);
    expect(
      chamadas.every((u) => u.searchParams.get("de") === "2026-12-01" && u.searchParams.get("ate") === "2026-12-07"),
    ).toBe(true);
    expect(baixados).toHaveLength(2);
  });

  it("says a period over the limit in words and downloads nothing", async () => {
    stubRede(
      rede(
        ["relatorio:ver-vendas", "relatorio:exportar"],
        () => new Response(JSON.stringify({ erro: "excede-o-limite" }), { status: 422 }),
      ),
    );
    const clique = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(() => undefined);
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Exportar vendas do período" }));

    expect(await screen.findByText(/vendas demais para um arquivo/)).toBeVisible();
    expect(clique).not.toHaveBeenCalled();
  });

  it("refuses a final date before the initial one", async () => {
    stubRede(rede(["relatorio:ver-vendas", "relatorio:exportar"], csv("x.csv")));
    await renderEm("/gestao/relatorios");
    const user = userEvent.setup();

    await user.type(await screen.findByLabelText("De"), "2026-12-07");
    await user.type(screen.getByLabelText("Até"), "2026-12-01");

    expect(screen.getByText("A data final vem antes da inicial.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Exportar vendas do período" })).toBeDisabled();
  });
});
