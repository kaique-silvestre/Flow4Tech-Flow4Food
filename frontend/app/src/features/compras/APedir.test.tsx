import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const VER = [...TODAS_AS_PERMISSOES, "fornecedor:ver", "estoque:ver", "compra:criar"];

const item = (
  insumo: string,
  extra: Partial<components["schemas"]["ItemAPedirDto"]> = {},
): components["schemas"]["ItemAPedirDto"] => ({
  insumoId: insumo,
  insumo,
  unidadeBase: "un",
  disponivel: 3,
  minimo: 10,
  duraDias: null,
  quantidade: 2,
  medida: "Caixa",
  quantidadeNaBase: 24,
  aChegar: [],
  ...extra,
});

const lista: components["schemas"]["APedirDto"] = {
  fornecedores: [
    {
      fornecedorId: "f1",
      fornecedor: "Alvorada",
      proximoPedido: {
        prazoEm: "2026-12-29T19:00:00Z",
        pedirAte: "2026-12-29",
        horarioLimite: "16:00",
        emDias: 1,
        entregaEm: "2026-12-30",
      },
      itens: [item("Água", { duraDias: 2 })],
    },
  ],
  semFornecedor: [item("Sal", { disponivel: 0, quantidade: 20, medida: null, quantidadeNaBase: 20 })],
  jaPedidos: [
    item("Gelo", {
      quantidade: null,
      medida: null,
      quantidadeNaBase: null,
      aChegar: [
        { compraId: "c1", numero: 12, previstoPara: "2099-01-05T12:00:00Z", quantidadeNaBase: 48, rascunho: false },
      ],
    }),
  ],
};

const fornecedor: components["schemas"]["FornecedorDto"] = {
  id: "f1",
  nome: "Alvorada",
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
};

const vazia: components["schemas"]["APedirDto"] = { fornecedores: [], semFornecedor: [], jaPedidos: [] };

async function abrir(permissoes: string[], aPedir = lista, fornecedores = [fornecedor], caminho = "/gestao/compras") {
  const chamadas = stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /compras": jsonDoContrato("get", "/compras", 200, { compras: [], proxima: null }),
    "GET /compras/fornecedores": jsonDoContrato("get", "/compras/fornecedores", 200, fornecedores),
    "GET /estoque/insumos": jsonDoContrato("get", "/estoque/insumos", 200, []),
    "GET /compras/a-pedir": jsonDoContrato("get", "/compras/a-pedir", 200, aPedir),
    "GET /compras/insumos/Sal/fornecedor-preferido": jsonDoContrato(
      "get",
      "/compras/insumos/{insumoId}/fornecedor-preferido",
      200,
      { origem: "nenhum", fornecedorId: null, fornecedor: null },
    ),
    "PUT /compras/insumos/Sal/fornecedor-preferido": jsonDoContrato(
      "put",
      "/compras/insumos/{insumoId}/fornecedor-preferido",
      200,
      { origem: "escolhido", fornecedorId: "f1", fornecedor: "Alvorada" },
    ),
  });
  await renderEm(caminho);
  if (caminho === "/gestao/compras") {
    await userEvent.click(await screen.findByRole("tab", { name: "A pedir" }));
  }

  return chamadas;
}

describe("A pedir", () => {
  it("says how many, from whom, until when and how much, and what is already ordered", async () => {
    await abrir(VER);

    expect(await screen.findByText("2 insumos para pedir.")).toBeInTheDocument();
    const alvorada = within(screen.getByRole("region", { name: "Alvorada" }));
    expect(alvorada.getByText("Pedir até amanhã, 16h")).toBeInTheDocument();
    expect(alvorada.getByText("Para chegar quarta, 30/12")).toBeInTheDocument();
    expect(alvorada.getByText("Tem 3 un · mínimo 10 un · dura 2 dias")).toBeInTheDocument();
    expect(alvorada.getByText("2 × Caixa (24 un)")).toBeInTheDocument();
    const sem = within(screen.getByRole("region", { name: "Sem fornecedor" }));
    expect(sem.getByText("Acabou · mínimo 10 un")).toBeInTheDocument();
    expect(sem.getByText("20 un")).toBeInTheDocument();
    // Without the permission to change suppliers there is nothing to press.
    expect(sem.queryByRole("button")).not.toBeInTheDocument();
    const pedido = within(screen.getByRole("region", { name: "Já pedido" }));
    expect(pedido.getByText("Já pedido: 48 un (#12), chega em 05/01")).toBeInTheDocument();
  });

  it("chooses the supplier of an item without one and reads the list again", async () => {
    const chamadas = await abrir([...VER, "fornecedor:gerenciar"]);
    await userEvent.click(await screen.findByRole("button", { name: "Escolher fornecedor de Sal" }));

    await userEvent.selectOptions(
      await within(await screen.findByRole("dialog", { name: "Sal" })).findByLabelText("Fornecedor preferido"),
      "f1",
    );

    await vi.waitFor(() => {
      expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ fornecedorId: "f1" });
      expect(chamadas.filter((c) => c.path === "/compras/a-pedir")).toHaveLength(2);
    });
  });

  it("opens the supplier form when there is no supplier to choose", async () => {
    await abrir([...VER, "fornecedor:gerenciar"], lista, []);
    await userEvent.click(await screen.findByRole("button", { name: "Escolher fornecedor de Sal" }));
    expect(await screen.findByRole("dialog", { name: "Novo fornecedor" })).toBeInTheDocument();
  });

  it("says when there is nothing to order, and why", async () => {
    await abrir(VER, vazia);
    expect(await screen.findByRole("heading", { name: "Nada a pedir agora" })).toBeInTheDocument();
    expect(screen.getByText(/Nenhum insumo está abaixo do mínimo/)).toBeInTheDocument();
  });

  it("opens by its address, as the assistant offers it, and gives way to another tab", async () => {
    await abrir(VER, lista, [fornecedor], "/gestao/compras?aba=a-pedir");
    expect(await screen.findByText("2 insumos para pedir.")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("tab", { name: "Fornecedores" }));
    expect(await screen.findByRole("list", { name: "Fornecedores" })).toBeInTheDocument();
    expect(screen.queryByText("2 insumos para pedir.")).not.toBeInTheDocument();
  });

  it("is not offered to who may not buy", async () => {
    stubRede({
      "POST /refresh": json(sessaoJson()),
      "GET /sessao/permissoes": json({ permissoes: VER.filter((p) => p !== "compra:criar") }),
      "GET /compras": jsonDoContrato("get", "/compras", 200, { compras: [], proxima: null }),
      "GET /compras/fornecedores": jsonDoContrato("get", "/compras/fornecedores", 200, []),
      "GET /estoque/insumos": jsonDoContrato("get", "/estoque/insumos", 200, []),
    });
    await renderEm("/gestao/compras?aba=a-pedir");
    expect(await screen.findByRole("tab", { name: "Fornecedores" })).toBeInTheDocument();
    expect(screen.queryByRole("tab", { name: "A pedir" })).not.toBeInTheDocument();
  });
});
