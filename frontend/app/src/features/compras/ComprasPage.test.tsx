import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const VER = [...TODAS_AS_PERMISSOES, "fornecedor:ver", "estoque:ver"];
const TUDO = [...VER, "fornecedor:gerenciar", "compra:criar", "compra:receber", "compra:ver-precos"];

const fornecedor: components["schemas"]["FornecedorDto"] = {
  id: "f1",
  nome: "Alvorada",
  cnpj: "11222333000181",
  contato: "Rui",
  telefone: null,
  email: null,
  ativo: true,
  versao: 1,
  insumoIds: ["i1"],
};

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
  saldo: null,
};

const compra: components["schemas"]["CompraDto"] = {
  id: "c1",
  numero: 7,
  fornecedorId: "f1",
  fornecedor: "Alvorada",
  tipo: "vista",
  situacao: "recebida",
  quem: "Bruno Costa",
  quando: "2026-12-08T15:00:00Z",
  totalCentavos: 4000,
  itens: [
    {
      insumoId: "i1",
      insumo: "Farinha",
      unidadeBase: "g",
      quantidade: 2,
      medida: "Saco",
      quantidadeNaBase: 50000,
      valorTotalCentavos: 4000,
      entrouNoEstoque: true,
    },
  ],
};

function rede(permissoes: string[], compras = [compra], extra: Parameters<typeof stubRede>[0] = {}) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /compras": jsonDoContrato("get", "/compras", 200, { compras, proxima: null }),
    "GET /compras/fornecedores": jsonDoContrato("get", "/compras/fornecedores", 200, [fornecedor]),
    "GET /estoque/insumos": jsonDoContrato("get", "/estoque/insumos", 200, [farinha]),
    ...extra,
  });
}

describe("Compras", () => {
  it("registers an immediate purchase with the line typed in a package", async () => {
    const chamadas = rede(TUDO, [], {
      "POST /compras": jsonDoContrato("post", "/compras", 201, compra),
    });
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Nova compra" }));
    const folha = within(await screen.findByRole("dialog"));
    await pessoa.selectOptions(folha.getByLabelText("Fornecedor"), "f1");
    await pessoa.selectOptions(folha.getByLabelText("Insumo 1"), "i1");
    await pessoa.type(folha.getByLabelText("Quantidade 1"), "2");
    await pessoa.selectOptions(folha.getByLabelText("Medida 1"), "Saco");
    await pessoa.type(folha.getByLabelText("Valor pago 1"), "4000");
    await pessoa.click(folha.getByRole("button", { name: "Registrar e receber" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "POST" && c.path === "/compras")?.body).toEqual({
        fornecedorId: "f1",
        chave: expect.any(String),
        itens: [{ insumoId: "i1", quantidade: 2, medida: "Saco", valorTotalCentavos: 4000 }],
      }),
    );
  });

  it("opens a purchase and shows its lines, with prices only for who may see them", async () => {
    rede(VER, [{ ...compra, totalCentavos: null, itens: [{ ...compra.itens[0]!, valorTotalCentavos: null }] }]);
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: /Compra #7/ }));
    const folha = within(await screen.findByRole("dialog"));

    expect(folha.getByText("Farinha")).toBeTruthy();
    expect(folha.queryByText(/R\$/)).toBeNull();
    expect(screen.queryByRole("button", { name: "Nova compra" })).toBeNull();
  });

  it("registers a supplier with the items it supplies and says what the server refused", async () => {
    const chamadas = rede(TUDO, [], {
      "POST /compras/fornecedores": jsonDoContrato("post", "/compras/fornecedores", 409, { codigo: "cnpj-em-uso" }),
    });
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("tab", { name: "Fornecedores" }));
    await pessoa.click(await screen.findByRole("button", { name: "Novo fornecedor" }));
    const folha = within(await screen.findByRole("dialog"));
    await pessoa.type(folha.getByLabelText("Nome"), "Boa Safra");
    await pessoa.type(folha.getByLabelText("CNPJ"), "11.222.333/0001-81");
    await pessoa.click(folha.getByRole("checkbox", { name: "Farinha" }));
    await pessoa.click(folha.getByRole("button", { name: "Criar fornecedor" }));

    expect((await folha.findByRole("alert")).textContent).toBe("Já existe um fornecedor com este CNPJ.");
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/compras/fornecedores")?.body).toEqual({
      nome: "Boa Safra",
      cnpj: "11.222.333/0001-81",
      contato: null,
      telefone: null,
      email: null,
      insumoIds: ["i1"],
      ativo: true,
      versao: 0,
    });
  });
});
