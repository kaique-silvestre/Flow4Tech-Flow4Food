import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const ROTA = "/compras/insumos/{insumoId}/fornecedor-preferido";
const VER = [...TODAS_AS_PERMISSOES, "estoque:ver", "insumo:editar", "fornecedor:ver"];

const fornecedor = (id: string, nome: string, extra = {}): components["schemas"]["FornecedorDto"] => ({
  id,
  nome,
  cnpj: null,
  contato: null,
  telefone: null,
  email: null,
  ativo: true,
  versao: 1,
  insumoIds: [],
  rotina: {
    diasDeEntrega: [],
    horarioLimite: null,
    antecedenciaDias: 1,
    condicaoDePagamento: null,
    mostraPrecosNoPedido: false,
  },
  proximoPedido: null,
  ...extra,
});

const FORNECEDORES = [
  fornecedor("f1", "Alvorada"),
  fornecedor("f2", "Boa Safra", { insumoIds: ["i1"] }),
  fornecedor("f3", "Parado", { ativo: false, insumoIds: ["i1"] }),
];

async function abrir(
  permissoes: string[],
  preferido: components["schemas"]["FornecedorPreferidoDto"],
  extra: Parameters<typeof stubRede>[0] = {},
) {
  const chamadas = stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /estoque/insumos": jsonDoContrato("get", "/estoque/insumos", 200, [
      {
        id: "i1",
        nome: "Limão",
        categoria: "Hortifruti",
        unidadeBase: "un",
        codigoDeBarras: null,
        controlaEstoque: false,
        ativo: true,
        versao: 1,
        embalagens: [],
        custo: null,
        saldo: null,
      },
    ]),
    "GET /compras/fornecedores": jsonDoContrato("get", "/compras/fornecedores", 200, FORNECEDORES),
    "GET /compras/insumos/i1/fornecedor-preferido": jsonDoContrato("get", ROTA, 200, preferido),
    ...extra,
  });
  await renderEm("/gestao/estoque");
  await userEvent.click(await screen.findByRole("button", { name: /Limão/ }));
  return { chamadas, folha: within(await screen.findByRole("dialog")) };
}

describe("Fornecedor preferido", () => {
  it("says when several bring the item and saves the choice at once, whoever brings it first", async () => {
    const { chamadas, folha } = await abrir(
      [...VER, "fornecedor:gerenciar"],
      { origem: "varios", fornecedorId: null, fornecedor: null },
      {
        "PUT /compras/insumos/i1/fornecedor-preferido": jsonDoContrato("put", ROTA, 200, {
          origem: "escolhido",
          fornecedorId: "f2",
          fornecedor: "Boa Safra",
        }),
      },
    );

    const campo = await folha.findByLabelText(/^Fornecedor preferido/);
    expect(
      within(campo)
        .getAllByRole("option")
        .map((o) => o.textContent),
    ).toEqual(["Sem fornecedor preferido", "Boa Safra", "Alvorada"]);
    await userEvent.selectOptions(campo, "Boa Safra");

    await vi.waitFor(() => expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ fornecedorId: "f2" }));
  });

  it("names the only supplier without asking for a choice and says why a refused one was not saved", async () => {
    const { folha } = await abrir(
      [...VER, "fornecedor:gerenciar"],
      { origem: "unico", fornecedorId: "f2", fornecedor: "Boa Safra" },
      {
        "PUT /compras/insumos/i1/fornecedor-preferido": jsonDoContrato("put", ROTA, 409, {
          codigo: "fornecedor-inativo",
        }),
      },
    );

    const campo = await folha.findByLabelText(/^Fornecedor preferido/);
    expect(campo).toHaveDisplayValue("Boa Safra (único que fornece)");
    await userEvent.selectOptions(campo, "Alvorada");
    expect(await folha.findByText("Este fornecedor está inativo.")).toBeVisible();
  });

  it("only tells it to who cannot manage suppliers, and asks nothing for who cannot see them", async () => {
    const { folha } = await abrir(VER, { origem: "escolhido", fornecedorId: "f1", fornecedor: "Alvorada" });
    expect(await folha.findByText("Fornecedor preferido: Alvorada")).toBeVisible();
    expect(folha.queryByLabelText(/^Fornecedor preferido/)).toBeNull();
  });

  it("does not appear without the permission to see suppliers", async () => {
    const { chamadas } = await abrir(
      VER.filter((p) => p !== "fornecedor:ver"),
      { origem: "nenhum", fornecedorId: null, fornecedor: null },
    );
    expect(screen.queryByText(/Fornecedor preferido/)).toBeNull();
    expect(chamadas.some((c) => c.path.startsWith("/compras"))).toBe(false);
  });
});
