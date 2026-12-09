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
const MOVER = [...TUDO, "estoque:entrada-manual", "estoque:estornar-movimento"];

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
  saldo: { quantidade: 4000, reservado: 1000, disponivel: 3000, divergente: false },
};

type Movimento = components["schemas"]["MovimentoDeEstoqueDto"];

const entrada: Movimento = {
  id: "m1",
  sequencia: 1,
  tipo: "entrada-manual",
  quantidade: 4000,
  saldoQuantidade: 4000,
  motivo: "Compra sem nota",
  quem: "Bruno Costa",
  quando: "2026-12-08T15:00:00Z",
  estornaId: null,
  estornadoPorId: null,
  valorCentavos: 2468,
  saldoValorCentavos: 2468,
  itemDeComandaId: null,
  baixaId: null,
};

const extrato = (movimentos: Movimento[]) => ({
  "GET /estoque/insumos/i1/movimentos": jsonDoContrato("get", "/estoque/insumos/{id}/movimentos", 200, {
    movimentos,
    proxima: null,
  }),
});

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
    await pessoa.click(folha.getByRole("tab", { name: "Cadastro" }));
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
    rede(VER, [{ ...farinha, custo: null }], extrato([{ ...entrada, valorCentavos: null, saldoValorCentavos: null }]));
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Farinha" }));

    const folha = within(await screen.findByRole("dialog"));
    expect(folha.queryByRole("button", { name: "Entrada" })).toBeNull();
    await pessoa.click(folha.getByRole("tab", { name: "Cadastro" }));
    expect(folha.getByText("Você só consulta o cadastro.")).toBeTruthy();
    expect(folha.queryByRole("button", { name: "Salvar" })).toBeNull();
    expect(folha.queryByRole("switch", { name: "Insumo ativo" })).toBeNull();
    expect(screen.queryByText("Custo médio")).toBeNull();
    expect(screen.queryByText("Valor em estoque")).toBeNull();
    expect(screen.queryByRole("button", { name: "Novo insumo", hidden: true })).toBeNull();
  });

  it("shows the balance, the reserved and the available of an item", async () => {
    rede(TUDO, [farinha], extrato([entrada]));
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    expect(await screen.findByRole("columnheader", { name: "Em estoque" })).toBeTruthy();
    await pessoa.click(screen.getByRole("button", { name: "Abrir Farinha" }));

    const resumo = within(await screen.findByRole("region", { name: "Saldo" }));
    expect(resumo.getByText("4 kg")).toBeTruthy();
    expect(resumo.getByText("1 kg")).toBeTruthy();
    expect(resumo.getByText("3 kg")).toBeTruthy();
  });

  it("warns that a balance does not match its movements", async () => {
    rede(TUDO, [{ ...farinha, saldo: { quantidade: 99, reservado: 0, disponivel: 99, divergente: true } }]);
    await renderEm("/gestao/estoque");

    expect(await screen.findByText(/saldo não confere com as movimentações: Farinha/)).toBeTruthy();
  });

  it("records an entry with its reason, its price and one key, kept on a retry", async () => {
    let vez = 0;
    const chamadas = rede(MOVER, [farinha], {
      ...extrato([]),
      "POST /estoque/insumos/i1/entradas": () => {
        vez += 1;
        if (vez === 1) {
          throw new TypeError("sem rede");
        }

        return new Response(JSON.stringify(entrada), {
          status: 201,
          headers: { "Content-Type": "application/json" },
        });
      },
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Farinha" }));
    await pessoa.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Entrada" }));
    const folha = within(await screen.findByRole("dialog", { name: "Entrada manual" }));
    await pessoa.type(folha.getByLabelText("Quantidade"), "2");
    await pessoa.selectOptions(folha.getByLabelText("Medida"), "Saco");
    await pessoa.selectOptions(folha.getByLabelText("Motivo"), "Doação");
    await pessoa.type(folha.getByLabelText("Observação"), "do vizinho");
    await pessoa.type(folha.getByLabelText("Valor total pago"), "4000");
    await pessoa.click(folha.getByRole("button", { name: "Registrar" }));
    expect((await folha.findByRole("alert")).textContent).toBe("Sem conexão. Tente de novo.");
    await pessoa.click(folha.getByRole("button", { name: "Registrar" }));

    await vi.waitFor(() => expect(screen.queryByRole("dialog", { name: "Entrada manual" })).toBeNull());
    const [primeira, segunda] = chamadas.filter((c) => c.path === "/estoque/insumos/i1/entradas");
    expect(segunda?.body).toEqual({
      quantidade: 2,
      medida: "Saco",
      motivo: "Doação, do vizinho",
      valorTotalCentavos: 4000,
      chave: (primeira?.body as { chave: string } | undefined)?.chave,
    });
  });

  it("shows the statement and reverses an entry with a reason", async () => {
    const chamadas = rede(MOVER, [farinha], {
      ...extrato([entrada]),
      "POST /estoque/insumos/i1/movimentos/m1/estorno": jsonDoContrato(
        "post",
        "/estoque/insumos/{id}/movimentos/{movimentoId}/estorno",
        201,
        { ...entrada, id: "m2", tipo: "estorno", estornaId: "m1" },
      ),
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Farinha" }));
    const ficha = within(await screen.findByRole("dialog"));
    await pessoa.click(ficha.getByRole("tab", { name: "Extrato" }));
    expect(await ficha.findByText(/Bruno Costa/)).toBeTruthy();
    expect(ficha.getByText(/saldo após 4 kg/)).toBeTruthy();
    await pessoa.click(ficha.getByRole("button", { name: /Estornar/ }));
    const folha = within(await screen.findByRole("dialog", { name: "Estornar movimentação" }));
    await pessoa.type(folha.getByLabelText("Motivo"), "Digitei errado");
    await pessoa.click(folha.getByRole("button", { name: "Estornar" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path.endsWith("/estorno"))?.body).toMatchObject({ motivo: "Digitei errado" }),
    );
  });

  it("tells courtesy apart in the statement and gives the sold item back to stock", async () => {
    const cortesia: Movimento = {
      ...entrada,
      tipo: "saida-cortesia",
      quantidade: -200,
      motivo: "Fechamento da comanda #007",
      itemDeComandaId: "it1",
    };
    const chamadas = rede(MOVER, [farinha], {
      ...extrato([cortesia]),
      "POST /comandas/itens/it1/devolver-estoque": new Response(null, { status: 204 }),
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Farinha" }));
    const ficha = within(await screen.findByRole("dialog"));
    await pessoa.click(ficha.getByRole("tab", { name: "Extrato" }));
    expect(await ficha.findByText(/Cortesia · /)).toBeTruthy();
    await pessoa.click(ficha.getByRole("button", { name: /Devolver Cortesia/ }));
    const folha = within(await screen.findByRole("dialog", { name: "Devolver ao estoque" }));
    await pessoa.type(folha.getByLabelText("Motivo"), "Voltou fechada");
    await pessoa.click(folha.getByRole("button", { name: "Devolver" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path.endsWith("/devolver-estoque"))?.body).toEqual({ motivo: "Voltou fechada" }),
    );
  });

  it("says there is no permission without estoque:ver", async () => {
    rede(TODAS_AS_PERMISSOES);
    await renderEm("/gestao/estoque");

    expect(await screen.findByText("Você não tem permissão para isso.")).toBeTruthy();
  });
});

describe("Perdas e consumo interno", () => {
  const BAIXAR = [...MOVER, "estoque:registrar-perda", "estoque:consumo-interno", "estoque:consumo-interno-estornar"];
  const baixa = {
    id: "b1",
    tipo: "consumo-interno",
    quantidade: 500,
    motivo: "Degustação",
    consumidor: "Ana",
    custoCentavos: 309,
    custoCompleto: true,
    quando: "2026-12-09T15:00:00Z",
  };

  it("registers internal consumption of an item with who consumed it", async () => {
    const chamadas = rede(BAIXAR, [farinha], {
      ...extrato([entrada]),
      "POST /estoque/consumos": jsonDoContrato("post", "/estoque/consumos", 201, baixa),
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Farinha" }));
    await pessoa.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Consumo" }));
    const folha = within(await screen.findByRole("dialog", { name: "Consumo interno" }));
    await pessoa.type(folha.getByLabelText("Quantidade"), "0,5");
    await pessoa.selectOptions(folha.getByLabelText("Motivo"), "Degustação");
    await pessoa.type(folha.getByLabelText("Quem consumiu"), "Ana");
    await pessoa.click(folha.getByRole("button", { name: "Registrar" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/estoque/consumos")?.body).toEqual({
        quantidade: 0.5,
        motivo: "Degustação",
        insumoId: "i1",
        produtoId: null,
        medida: "kg",
        consumidor: "Ana",
        chave: expect.any(String),
      }),
    );
  });

  it("reverses a consumption from the statement, only for who may", async () => {
    const saida: Movimento = { ...entrada, id: "m2", tipo: "saida-consumo", quantidade: -500, baixaId: "b1" };
    const chamadas = rede(BAIXAR, [farinha], {
      ...extrato([saida]),
      "POST /estoque/baixas/b1/estorno": jsonDoContrato("post", "/estoque/baixas/{id}/estorno", 201, baixa),
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Farinha" }));
    const ficha = within(await screen.findByRole("dialog"));
    await pessoa.click(ficha.getByRole("tab", { name: "Extrato" }));
    await pessoa.click(await ficha.findByRole("button", { name: /Estornar Consumo interno/ }));
    const folha = within(await screen.findByRole("dialog", { name: "Estornar movimentação" }));
    await pessoa.type(folha.getByLabelText("Motivo"), "Lancei errado");
    await pessoa.click(folha.getByRole("button", { name: "Estornar" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/estoque/baixas/b1/estorno")?.body).toEqual({
        motivo: "Lancei errado",
        chave: expect.any(String),
      }),
    );
  });
});
