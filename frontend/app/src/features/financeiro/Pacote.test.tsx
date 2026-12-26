import type { components } from "@flow4tech/api-client";
import { screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { destinoDoAviso } from "../avisos/rotulos";

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

type Pacote = components["schemas"]["PacoteDoContadorDto"];

const pacote = (extra: Partial<Pacote>): Pacote => ({
  id: "p1",
  mes: "2026-11-01",
  unidades: ["u1"],
  estado: "pronto",
  criadoEm: "2026-12-02T12:00:00Z",
  prontoEm: "2026-12-02T12:01:00Z",
  expiraEm: "2026-12-09T12:01:00Z",
  tamanhoBytes: 2048,
  sha256: "a".repeat(64),
  arquivos: 11,
  ...extra,
});

const BASE = ["conta-pagar:ver", "financeiro:exportar"];

const rede = (permissoes: string[], extra: Parameters<typeof stubRede>[0] = {}) =>
  stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /financeiro/categorias": json([]),
    "GET /financeiro/contas-a-pagar": json({
      contas: [],
      totais: { quantidade: 0, valorCentavos: 0, pagoCentavos: 0, saldoCentavos: 0, atrasadoCentavos: 0 },
    }),
    "GET /unidades": json([
      { id: "u1", nome: "Centro" },
      { id: "u2", nome: "Filial" },
    ]),
    "GET /financeiro/pacotes-contador": () => json({ pacotes: [] }),
    ...extra,
  });

async function abrir() {
  await renderEm("/gestao/financeiro");
  await userEvent.click(await screen.findByRole("tab", { name: "Pacote do contador" }));
}

describe("accountant package (F4-0316)", () => {
  it("has no tab without financeiro:exportar", async () => {
    rede(["conta-pagar:ver", "financeiro:ver"]);
    await renderEm("/gestao/financeiro");
    await screen.findByRole("tab", { name: "Visão geral" });
    expect(screen.queryByRole("tab", { name: "Pacote do contador" })).toBeNull();
  });

  it("asks for a month and the chosen units, and lists it as being prepared", async () => {
    let pedidos: Pacote[] = [];
    const chamadas = rede([...BASE, "relatorio:ver-todas-unidades"], {
      "GET /financeiro/pacotes-contador": () => json({ pacotes: pedidos }),
      "POST /financeiro/pacotes-contador": () => {
        pedidos = [
          pacote({ estado: "pendente", prontoEm: null, expiraEm: null, unidades: ["u1", "u2"], mes: "2026-10-01" }),
        ];
        return json(pedidos[0], { status: 202 });
      },
    });
    await abrir();
    expect(await screen.findByText("Nenhum pacote pedido")).toBeVisible();

    const mes = screen.getByLabelText("Mês");
    await userEvent.clear(mes);
    await userEvent.type(mes, "2026-10");
    await userEvent.click(await screen.findByRole("button", { name: "Centro" }));
    await userEvent.click(screen.getByRole("button", { name: "Filial" }));
    await userEvent.click(screen.getByRole("button", { name: "Gerar pacote" }));

    expect(await screen.findByText("Preparando")).toBeVisible();
    expect(screen.getByText("outubro de 2026")).toBeVisible();
    expect(screen.getByText(/Centro, Filial/)).toBeVisible();
    expect(screen.queryByRole("button", { name: /Baixar/ })).toBeNull();
    const envio = chamadas.find((c) => c.method === "POST" && c.path === "/financeiro/pacotes-contador");
    expect(envio?.body).toEqual({ mes: "2026-10-01", unidadeIds: ["u1", "u2"] });
  });

  it("downloads a ready package and offers no download for the others", async () => {
    rede(BASE, {
      "GET /financeiro/pacotes-contador": () =>
        json({
          pacotes: [
            pacote({}),
            pacote({ id: "p2", mes: "2026-10-01", estado: "expirado" }),
            pacote({ id: "p3", mes: "2026-09-01", estado: "falhou", prontoEm: null, expiraEm: null }),
          ],
        }),
      "GET /financeiro/pacotes-contador/p1/arquivo": () =>
        new Response("PK", {
          headers: {
            "content-type": "application/zip",
            "content-disposition": 'attachment; filename="pacote-contador-2026-11.zip"',
          },
        }),
    });
    URL.createObjectURL = vi.fn(() => "blob:x");
    URL.revokeObjectURL = vi.fn();
    const baixados: string[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      baixados.push(this.download);
    });
    await abrir();

    expect(await screen.findByText(/Disponível até 09\/12\/2026/)).toBeVisible();
    expect(screen.getByText("Expirado")).toBeVisible();
    expect(screen.getByText("Falhou")).toBeVisible();
    expect(screen.getAllByRole("button", { name: /Baixar/ })).toHaveLength(1);
    await userEvent.click(screen.getByRole("button", { name: "Baixar o pacote de novembro de 2026" }));
    await vi.waitFor(() => expect(baixados).toEqual(["pacote-contador-2026-11.zip"]));
  });

  it("says in words that the link expired", async () => {
    rede(BASE, {
      "GET /financeiro/pacotes-contador": () => json({ pacotes: [pacote({})] }),
      "GET /financeiro/pacotes-contador/p1/arquivo": () => json({ erro: "expirado" }, { status: 410 }),
    });
    await abrir();
    await userEvent.click(await screen.findByRole("button", { name: /Baixar/ }));
    expect(await screen.findByText("O link expirou. Gere o pacote de novo.")).toBeVisible();
  });

  it("says why a package could not be asked for", async () => {
    rede(BASE, { "POST /financeiro/pacotes-contador": () => json({ erro: "indisponivel" }, { status: 503 }) });
    await abrir();
    await userEvent.click(await screen.findByRole("button", { name: "Gerar pacote" }));
    expect(await screen.findByText(/armazenamento dos pacotes não está configurado/)).toBeVisible();
  });

  it("opens on the package when coming from the notice", async () => {
    expect(destinoDoAviso("/financeiro?pacote=p1")).toBe("/gestao/financeiro?pacote=p1");
    rede(BASE);
    await renderEm("/gestao/financeiro?pacote=p1");
    expect(await screen.findByRole("tab", { name: "Pacote do contador", selected: true })).toBeVisible();
  });
});
