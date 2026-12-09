import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const farinha: components["schemas"]["InsumoDto"] = {
  id: "i1",
  nome: "Farinha",
  categoria: "Mercearia",
  unidadeBase: "g",
  codigoDeBarras: null,
  controlaEstoque: true,
  ativo: true,
  versao: 1,
  embalagens: [{ nome: "Saco", quantidade: 25000 }],
  custo: null,
  saldo: { quantidade: 4000, reservado: 0, disponivel: 4000, divergente: false },
};

function rede(permissoes: string[], resposta = new Response(null, { status: 204 })) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, ...permissoes] }),
    "GET /estoque/insumos": jsonDoContrato("get", "/estoque/insumos", 200, [farinha]),
    "GET /estoque/insumos/i1/movimentos": jsonDoContrato("get", "/estoque/insumos/{id}/movimentos", 200, {
      movimentos: [],
      proxima: null,
    }),
    "GET /estoque/transferencias/destinos": jsonDoContrato("get", "/estoque/transferencias/destinos", 200, [
      { id: "u2", nome: "Filial" },
    ]),
    "POST /estoque/insumos/i1/transferencias": resposta,
  });
}

async function abrirInsumo() {
  await renderEm("/gestao/estoque");
  const pessoa = userEvent.setup();
  await pessoa.click((await screen.findAllByRole("button", { name: /Farinha/ }))[0] as HTMLElement);
  return { pessoa, ficha: within(await screen.findByRole("dialog")) };
}

const PODE = ["estoque:ver", "estoque:transferir"];

describe("Transferência", () => {
  it("sends the quantity in the chosen measure to the chosen unit", async () => {
    const chamadas = rede(PODE);
    const { pessoa, ficha } = await abrirInsumo();

    await pessoa.click(await ficha.findByRole("button", { name: "Transferir" }));
    const folha = within(await screen.findByRole("dialog", { name: "Transferir para outra unidade" }));
    await pessoa.click(folha.getByRole("button", { name: "Transferir" }));
    expect((await folha.findByRole("alert")).textContent).toBe("Informe a quantidade e escolha a unidade de destino.");

    await pessoa.type(folha.getByLabelText("Quantidade"), "2,5");
    await pessoa.selectOptions(folha.getByLabelText("Para"), "u2");
    await pessoa.click(folha.getByRole("button", { name: "Transferir" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/estoque/insumos/i1/transferencias")?.body).toEqual({
        unidadeDestinoId: "u2",
        quantidade: 2.5,
        medida: "kg",
        observacao: null,
        chave: expect.any(String),
      }),
    );
  });

  it("says when this unit does not have enough", async () => {
    rede(PODE, jsonDoContrato("post", "/estoque/insumos/{id}/transferencias", 409, { codigo: "saldo-insuficiente" }));
    const { pessoa, ficha } = await abrirInsumo();

    await pessoa.click(await ficha.findByRole("button", { name: "Transferir" }));
    const folha = within(await screen.findByRole("dialog", { name: "Transferir para outra unidade" }));
    await pessoa.type(folha.getByLabelText("Quantidade"), "9");
    await pessoa.selectOptions(folha.getByLabelText("Para"), "u2");
    await pessoa.click(folha.getByRole("button", { name: "Transferir" }));

    expect((await folha.findByRole("alert")).textContent).toBe("Saldo insuficiente nesta unidade.");
  });

  it("is not offered without the permission", async () => {
    const chamadas = rede(["estoque:ver"]);
    const { ficha } = await abrirInsumo();

    await ficha.findByText("Nenhuma.");
    expect(ficha.queryByRole("button", { name: "Transferir" })).not.toBeInTheDocument();
    expect(chamadas.some((c) => c.path === "/estoque/transferencias/destinos")).toBe(false);
  });
});
