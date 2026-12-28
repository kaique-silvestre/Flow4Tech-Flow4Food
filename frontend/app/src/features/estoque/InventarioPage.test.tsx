import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const CONTAR = [...TODAS_AS_PERMISSOES, "estoque:inventario-contar"];
const APROVAR = [...CONTAR, "estoque:inventario-aprovar", "estoque:ver-custo"];

const resumo = (
  extra: Partial<components["schemas"]["InventarioResumoDto"]> = {},
): components["schemas"]["InventarioResumoDto"] => ({
  id: "c1",
  situacao: "aberta",
  abertaEm: "2026-12-08T15:00:00Z",
  abertaPor: "Bruno Costa",
  decididaPor: null,
  motivo: null,
  itens: 0,
  divergencias: null,
  valorCentavos: null,
  ...extra,
});

const item = (
  extra: Partial<components["schemas"]["InventarioItemDto"]> = {},
): components["schemas"]["InventarioItemDto"] => ({
  insumoId: "i1",
  nome: "Farinha",
  categoria: "Mercearia",
  unidadeBase: "g",
  embalagens: [{ nome: "Saco", quantidade: 25000 }],
  contado: null,
  saldo: null,
  diferenca: null,
  reservado: null,
  valorCentavos: null,
  movimentadoDepois: false,
  ...extra,
});

function rede(permissoes: string[], extra: Parameters<typeof stubRede>[0]) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    ...extra,
  });
}

describe("Inventário", () => {
  it("counts blind, in the measure chosen, zero included, and sends", async () => {
    const chamadas = rede(CONTAR, {
      "GET /estoque/contagens": jsonDoContrato("get", "/estoque/contagens", 200, [resumo()]),
      "GET /estoque/contagens/c1": jsonDoContrato("get", "/estoque/contagens/{id}", 200, {
        id: "c1",
        situacao: "aberta",
        abertaEm: "2026-12-08T15:00:00Z",
        itens: [item()],
      }),
      "PUT /estoque/contagens/c1/itens/i1": new Response(null, { status: 204 }),
      "POST /estoque/contagens/c1/enviar": new Response(null, { status: 204 }),
    });
    await renderEm("/gestao/inventario");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Contar" }));
    const folha = within(await screen.findByRole("dialog"));
    await pessoa.type(await folha.findByLabelText("Quantidade de Farinha"), "0");
    await pessoa.selectOptions(folha.getByLabelText("Medida de Farinha"), "Saco");
    await pessoa.click(folha.getByRole("button", { name: "Salvar Farinha" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ quantidade: 0, medida: "Saco" }),
    );
    expect(screen.queryByText(/Saldo/)).not.toBeInTheDocument();
    await pessoa.click(folha.getByRole("button", { name: "Enviar contagem" }));
    await vi.waitFor(() => expect(chamadas.some((c) => c.path === "/estoque/contagens/c1/enviar")).toBe(true));
  });

  it("counts closed bottles and the open one, showing the total before saving", async () => {
    const chamadas = rede(CONTAR, {
      "GET /estoque/contagens": jsonDoContrato("get", "/estoque/contagens", 200, [resumo()]),
      "GET /estoque/contagens/c1": jsonDoContrato("get", "/estoque/contagens/{id}", 200, {
        id: "c1",
        situacao: "aberta",
        abertaEm: "2026-12-08T15:00:00Z",
        itens: [
          item({
            insumoId: "i2",
            nome: "Cachaça",
            unidadeBase: "ml",
            embalagens: [{ nome: "Garrafa", quantidade: 750 }],
          }),
          item(),
          item({ insumoId: "i3", nome: "Suco", unidadeBase: "ml", embalagens: [] }),
          item({ insumoId: "i4", nome: "Lata", unidadeBase: "un", embalagens: [{ nome: "Caixa", quantidade: 12 }] }),
        ],
      }),
      "PUT /estoque/contagens/c1/itens/i2": new Response(null, { status: 204 }),
    });
    await renderEm("/gestao/inventario");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Contar" }));
    const folha = within(await screen.findByRole("dialog"));
    // Only the item in ml with a package offers it, and it starts closed.
    const chave = await folha.findByRole("switch");
    expect(chave).toHaveAccessibleName("Tem garrafa aberta de Cachaça?");
    expect(folha.queryByLabelText(/garrafa aberta de Cachaça$/)).not.toBeInTheDocument();

    await pessoa.click(chave);
    await pessoa.type(folha.getByLabelText("Garrafas fechadas de Cachaça"), "3");
    expect(folha.getByText("Total: 2,625 L")).toBeInTheDocument();
    await pessoa.selectOptions(folha.getByLabelText("Quanto tem na garrafa aberta de Cachaça"), "Em ml");
    expect(folha.queryByText(/Total/)).not.toBeInTheDocument();
    await pessoa.click(folha.getByRole("button", { name: "Salvar Cachaça" }));
    expect(folha.getByText(/Confira as fechadas/)).toBeInTheDocument();
    await pessoa.type(folha.getByLabelText("ml na garrafa aberta de Cachaça"), "120,5");
    expect(folha.getByText("Total: 2.370,5 ml")).toBeInTheDocument();
    await pessoa.click(folha.getByRole("button", { name: "Salvar Cachaça" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
        quantidade: 3,
        medida: "Garrafa",
        aberta: { ml: 120.5 },
      }),
    );
    expect(await folha.findByLabelText("Quantidade de Cachaça")).toBeInTheDocument();
  });

  it("shows the differences to the approver and says why the own count is refused", async () => {
    const chamadas = rede(APROVAR, {
      "GET /estoque/contagens": jsonDoContrato("get", "/estoque/contagens", 200, [
        resumo({ situacao: "enviada", itens: 1, divergencias: 1, valorCentavos: 300 }),
      ]),
      "GET /estoque/contagens/c1": jsonDoContrato("get", "/estoque/contagens/{id}", 200, {
        id: "c1",
        situacao: "enviada",
        abertaEm: "2026-12-08T15:00:00Z",
        itens: [
          item({
            contado: 7000,
            saldo: 10000,
            diferenca: -3000,
            reservado: 0,
            valorCentavos: 300,
            movimentadoDepois: true,
          }),
        ],
      }),
      "POST /estoque/contagens/c1/aprovar": json({ codigo: "autoaprovacao-nao-permitida" }, { status: 409 }),
    });
    await renderEm("/gestao/inventario");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Ver" }));
    const folha = within(await screen.findByRole("dialog"));
    expect(await folha.findByText(/−3 kg/)).toBeInTheDocument();
    expect(folha.getByText(/mexeu depois da contagem/)).toBeInTheDocument();
    await pessoa.type(folha.getByLabelText("Motivo"), "Conferido");
    await pessoa.click(folha.getByRole("button", { name: "Aprovar e ajustar" }));

    expect(await folha.findByText("Quem contou não aprova a própria contagem.")).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/estoque/contagens/c1/aprovar")?.body).toEqual({ motivo: "Conferido" });
  });

  it("offers nothing to whoever may not count", async () => {
    rede(TODAS_AS_PERMISSOES, {});
    await renderEm("/gestao/inventario");

    expect(await screen.findByText("Você não tem permissão para isso.")).toBeInTheDocument();
  });
});
