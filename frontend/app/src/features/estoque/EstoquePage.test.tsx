import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Dto = components["schemas"]["InsumoDto"];

const VER = [...TODAS_AS_PERMISSOES, "estoque:ver"];
const TUDO = [...VER, "estoque:ver-custo", "insumo:criar", "insumo:editar", "insumo:desativar"];

const farinha: Dto = {
  id: "i1",
  nome: "Farinha",
  categoria: "Mercearia",
  unidadeBase: "g",
  codigoDeBarras: "7891234567895",
  controlaEstoque: true,
  ativo: true,
  versao: 1,
  embalagens: [{ nome: "Saco", quantidade: 25000 }],
  custo: { valorEmEstoqueCentavos: 2468, custoMedioCentavos: 617, custoMedioPor: "kg" },
};

function rede(permissoes: string[], lista: Dto[] = [farinha], extra: Parameters<typeof stubRede>[0] = {}) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /estoque/insumos": jsonDoContrato("get", "/estoque/insumos", 200, lista),
    ...extra,
  });
}

describe("Estoque", () => {
  it("registers an item with a package typed in kilos", async () => {
    const chamadas = rede(TUDO, [], {
      "POST /estoque/insumos": jsonDoContrato("post", "/estoque/insumos", 201, farinha),
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Novo insumo" }));
    const folha = within(await screen.findByRole("dialog"));
    await pessoa.type(folha.getByLabelText("Nome"), "Farinha");
    await pessoa.type(folha.getByLabelText("Categoria"), "Mercearia");
    await pessoa.selectOptions(folha.getByLabelText("Unidade de medida"), "g");
    await pessoa.click(folha.getByRole("button", { name: "Adicionar embalagem" }));
    await pessoa.type(folha.getByLabelText("Nome da embalagem 1"), "Saco");
    await pessoa.type(folha.getByLabelText("Quantidade da embalagem 1"), "2,5");
    await pessoa.click(folha.getByRole("button", { name: "Criar insumo" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "POST" && c.path === "/estoque/insumos")?.body).toEqual({
        nome: "Farinha",
        categoria: "Mercearia",
        unidadeBase: "g",
        codigoDeBarras: null,
        controlaEstoque: true,
        embalagens: [{ nome: "Saco", quantidade: 2.5, medida: "kg" }],
      }),
    );
  });

  it("keeps the window open and says what the server refused", async () => {
    rede(TUDO, [], {
      "POST /estoque/insumos": jsonDoContrato("post", "/estoque/insumos", 409, { codigo: "nome-em-uso" }),
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Novo insumo" }));
    const folha = within(await screen.findByRole("dialog"));
    await pessoa.type(folha.getByLabelText("Nome"), "Farinha");
    await pessoa.type(folha.getByLabelText("Categoria"), "Mercearia");
    await pessoa.click(folha.getByRole("button", { name: "Criar insumo" }));

    expect((await folha.findByRole("alert")).textContent).toBe("Já existe um insumo com este nome.");
  });

  it("edits and deactivates an item, each with the version it holds", async () => {
    const chamadas = rede(TUDO, [farinha], {
      "PUT /estoque/insumos/i1/ativo": jsonDoContrato("put", "/estoque/insumos/{id}/ativo", 200, {
        ...farinha,
        ativo: false,
        versao: 2,
        custo: null,
      }),
      "PUT /estoque/insumos/i1": jsonDoContrato("put", "/estoque/insumos/{id}", 200, { ...farinha, versao: 3 }),
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Farinha" }));
    const folha = within(await screen.findByRole("dialog"));
    expect((folha.getByLabelText("Unidade de medida") as HTMLSelectElement).disabled).toBe(true);
    await pessoa.click(folha.getByRole("switch", { name: "Insumo ativo" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/estoque/insumos/i1/ativo")?.body).toEqual({ ativo: false, versao: 1 }),
    );
    await pessoa.click(folha.getByRole("button", { name: "Salvar" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT" && c.path === "/estoque/insumos/i1")?.body).toEqual({
        nome: "Farinha",
        categoria: "Mercearia",
        codigoDeBarras: "7891234567895",
        controlaEstoque: true,
        embalagens: [{ nome: "Saco", quantidade: 25, medida: "kg" }],
        versao: 2,
      }),
    );
  });

  it("shows cost to who may see it", async () => {
    rede(TUDO);
    await renderEm("/gestao/estoque");

    expect(await screen.findByRole("columnheader", { name: "Custo médio" })).toBeTruthy();
    expect(screen.getByText(/6,17/)).toBeTruthy();
  });

  it("leaves cost and the writing actions out for who may only look", async () => {
    rede(VER, [{ ...farinha, custo: null }]);
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Farinha" }));

    const folha = within(await screen.findByRole("dialog"));
    expect(folha.getByText("Você só consulta o cadastro.")).toBeTruthy();
    expect(folha.queryByRole("button", { name: "Salvar" })).toBeNull();
    expect(folha.queryByRole("switch", { name: "Insumo ativo" })).toBeNull();
    expect(screen.queryByText("Custo médio")).toBeNull();
    expect(screen.queryByText("Valor em estoque")).toBeNull();
    expect(screen.queryByRole("button", { name: "Novo insumo", hidden: true })).toBeNull();
  });

  it("says there is no permission without estoque:ver", async () => {
    rede(TODAS_AS_PERMISSOES);
    await renderEm("/gestao/estoque");

    expect(await screen.findByText("Você não tem permissão para isso.")).toBeTruthy();
  });
});
