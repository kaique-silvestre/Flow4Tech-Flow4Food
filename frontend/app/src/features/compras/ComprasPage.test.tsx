import type { components } from "@flow4tech/api-client";
import { fireEvent, screen, within } from "@testing-library/react";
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
  rotina: {
    diasDeEntrega: [2, 5],
    horarioLimite: "16:00",
    antecedenciaDias: 1,
    condicaoDePagamento: "Boleto em 28 dias",
    mostraPrecosNoPedido: false,
  },
  proximoPedido: {
    prazoEm: "2026-12-28T19:00:00Z",
    pedirAte: "2026-12-28",
    horarioLimite: "16:00",
    emDias: 1,
    entregaEm: "2026-12-29",
  },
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
      linha: 1,
      quantidadeRecebidaNaBase: 50000,
      valorRecebidoCentavos: 4000,
      semPreco: false,
    },
  ],
  previstoPara: null,
  venceEm: null,
  recebidoCentavos: 4000,
  motivoDoFim: null,
  recebimentos: [],
  pedido: null,
  versao: 1,
  enviadoEm: null,
  observacao: null,
};

const agendada: components["schemas"]["CompraDto"] = {
  ...compra,
  tipo: "agendada",
  situacao: "aguardando",
  previstoPara: "2026-12-20T13:00:00Z",
  recebidoCentavos: 0,
  itens: [{ ...compra.itens[0]!, entrouNoEstoque: false, quantidadeRecebidaNaBase: 0, valorRecebidoCentavos: 0 }],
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

const SEM_AUMENTO = {
  "GET /compras/precos/aumentos": jsonDoContrato("get", "/compras/precos/aumentos", 200, {
    limitePercentual: 10,
    itens: [],
  }),
};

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
        tipo: "vista",
        previstoPara: null,
        venceEm: null,
        itens: [{ insumoId: "i1", quantidade: 2, medida: "Saco", valorTotalCentavos: 4000 }],
      }),
    );
  });

  it("opens a purchase and shows its lines, with prices only for who may see them", async () => {
    rede(VER, [
      {
        ...compra,
        totalCentavos: null,
        itens: [{ ...compra.itens[0]!, valorTotalCentavos: null, valorRecebidoCentavos: null }],
        recebidoCentavos: null,
      },
    ]);
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: /Compra #7/ }));
    const folha = within(await screen.findByRole("dialog"));

    expect(folha.getByText("Farinha")).toBeTruthy();
    expect(folha.queryByText(/R\$/)).toBeNull();
    expect(screen.queryByRole("button", { name: "Nova compra" })).toBeNull();
  });

  it("schedules a purchase with the expected date and no stock entry yet", async () => {
    const chamadas = rede(TUDO, [], { "POST /compras": jsonDoContrato("post", "/compras", 201, agendada) });
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Nova compra" }));
    const folha = within(await screen.findByRole("dialog"));
    await pessoa.selectOptions(folha.getByLabelText("Tipo"), "agendada");
    await pessoa.selectOptions(folha.getByLabelText("Fornecedor"), "f1");
    fireEvent.change(folha.getByLabelText("Entrega prevista"), { target: { value: "2026-12-20T10:00" } });
    await pessoa.selectOptions(folha.getByLabelText("Insumo 1"), "i1");
    await pessoa.type(folha.getByLabelText("Quantidade 1"), "2");
    await pessoa.type(folha.getByLabelText("Valor 1"), "4000");
    await pessoa.click(folha.getByRole("button", { name: "Agendar compra" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "POST" && c.path === "/compras")?.body).toMatchObject({
        tipo: "agendada",
        previstoPara: new Date("2026-12-20T10:00").toISOString(),
        venceEm: null,
      }),
    );
  });

  it("receives part of a scheduled purchase in the measure it was bought in", async () => {
    const chamadas = rede(TUDO, [agendada], {
      "POST /compras/c1/recebimentos": jsonDoContrato("post", "/compras/{id}/recebimentos", 200, agendada),
    });
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: /Compra #7/ }));
    await pessoa.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Receber" }));
    const folha = within(await screen.findByRole("dialog", { name: "Receber compra #7" }));
    const campo = folha.getByLabelText("Chegou de Farinha (Saco)");
    expect((campo as HTMLInputElement).value).toBe("2");
    await pessoa.clear(campo);
    await pessoa.type(campo, "1");
    await pessoa.click(folha.getByRole("button", { name: "Dar entrada" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/compras/c1/recebimentos")?.body).toEqual({
        chave: expect.any(String),
        itens: [{ linha: 1, quantidade: 1, valorTotalCentavos: null }],
        observacao: null,
        encerrar: false,
        versao: 1,
      }),
    );
  });

  it("offers only the reversal for a received purchase, with a reason, and cancel only before", async () => {
    const chamadas = rede([...TUDO, "compra:cancelar"], [compra], {
      "POST /compras/c1/estorno": jsonDoContrato("post", "/compras/{id}/estorno", 200, compra),
    });
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: /Compra #7/ }));
    const detalhe = within(await screen.findByRole("dialog"));
    expect(detalhe.queryByRole("button", { name: "Cancelar compra" })).toBeNull();
    expect(detalhe.queryByRole("button", { name: "Receber" })).toBeNull();
    await pessoa.click(detalhe.getByRole("button", { name: "Estornar compra" }));
    const folha = within(await screen.findByRole("dialog", { name: "Estornar compra #7" }));
    await pessoa.type(folha.getByLabelText("Motivo"), "Nota errada");
    await pessoa.click(folha.getByRole("button", { name: "Confirmar estorno" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/compras/c1/estorno")?.body).toEqual({ motivo: "Nota errada" }),
    );
  });

  it("shows the price history of an item to who may see prices", async () => {
    rede(TUDO, [], {
      ...SEM_AUMENTO,
      "GET /compras/precos/ranking": jsonDoContrato("get", "/compras/precos/ranking", 200, []),
      "GET /compras/precos": jsonDoContrato("get", "/compras/precos", 200, [
        {
          numero: 7,
          fornecedorId: "f1",
          fornecedor: "Alvorada",
          insumoId: "i1",
          insumo: "Farinha",
          quando: "2026-12-08T15:00:00Z",
          quantidadeNaBase: 50000,
          valorCentavos: 4000,
          precoCentavos: 80,
          por: "kg",
        },
      ]),
    });
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("tab", { name: "Preços" }));
    await pessoa.selectOptions(screen.getByLabelText("Insumo"), "i1");

    expect(await screen.findByText(/0,80\/kg/)).toBeTruthy();
  });

  it("opens on the prices from a notice, says what rose and ranks the suppliers of the item touched", async () => {
    const chamadas = rede(TUDO, [], {
      "GET /compras/precos/aumentos": jsonDoContrato("get", "/compras/precos/aumentos", 200, {
        limitePercentual: 10,
        itens: [
          {
            insumoId: "i1",
            insumo: "Farinha",
            fornecedorId: "f1",
            fornecedor: "Alvorada",
            mediaCentavos: 500,
            ultimoCentavos: 625,
            por: "kg",
            variacaoPercentual: 25,
            numero: 7,
            quando: "2026-12-08T15:00:00Z",
          },
        ],
      }),
      "GET /compras/precos/ranking": jsonDoContrato("get", "/compras/precos/ranking", 200, [
        {
          fornecedorId: "f2",
          fornecedor: "Sul",
          ultimoCentavos: 450,
          menorCentavos: 450,
          por: "kg",
          variacaoPercentual: null,
          compras: 1,
          quando: "2026-12-07T15:00:00Z",
          melhorPreco: true,
        },
        {
          fornecedorId: "f1",
          fornecedor: "Alvorada",
          ultimoCentavos: 625,
          menorCentavos: 400,
          por: "kg",
          variacaoPercentual: 25,
          compras: 3,
          quando: "2026-12-08T15:00:00Z",
          melhorPreco: false,
        },
      ]),
      "GET /compras/precos": jsonDoContrato("get", "/compras/precos", 200, []),
    });
    await renderEm("/gestao/compras?aba=precos");
    const pessoa = userEvent.setup();

    expect(await screen.findByRole("heading", { name: "1 insumo ficou mais caro" })).toBeTruthy();
    expect(screen.getByText(/média R\$\s5,00\/kg, agora R\$\s6,25\/kg/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Mudar limite" })).toBeNull();
    await pessoa.click(screen.getByRole("button", { name: "Comparar fornecedores de Farinha" }));

    const linhas = within(await screen.findByRole("list", { name: /do mais barato/ })).getAllByRole("listitem");
    expect(linhas.map((l) => within(l).queryByText("Melhor preço") !== null)).toEqual([true, false]);
    expect(linhas[1]).toHaveTextContent("+25%");
    expect(chamadas.some((c) => c.path === "/compras/precos/ranking")).toBe(true);

    await pessoa.click(screen.getByRole("tab", { name: "Compras" }));
    expect(await screen.findByText("Nenhuma compra nesta unidade")).toBeTruthy();
  });

  it("changes the limit of the unit for who configures it, and refuses what is not a percentage", async () => {
    const chamadas = rede([...TUDO, "organizacao:configurar"], [], {
      ...SEM_AUMENTO,
      "PUT /configuracoes/compras.aumento-percentual": () => new Response(null, { status: 204 }),
    });
    await renderEm("/gestao/compras?aba=precos");
    const pessoa = userEvent.setup();

    expect(await screen.findByRole("heading", { name: "Nenhum insumo ficou mais caro" })).toBeTruthy();
    await pessoa.click(screen.getByRole("button", { name: "Mudar limite" }));
    const folha = within(await screen.findByRole("dialog"));
    const campo = folha.getByLabelText(/Avisar quando subir/);
    await pessoa.clear(campo);
    await pessoa.type(campo, "0");
    await pessoa.click(folha.getByRole("button", { name: "Salvar" }));
    expect((await folha.findByRole("alert")).textContent).toBe("Informe um número de 1 a 100.");
    await pessoa.clear(campo);
    await pessoa.type(campo, "15");
    await pessoa.click(folha.getByRole("button", { name: "Salvar" }));

    await vi.waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({ camada: "unidade", valor: "15" });
  });

  it("never shows the prices to who may not see them, also by the address", async () => {
    const chamadas = rede(VER);
    await renderEm("/gestao/compras?aba=precos");

    expect(await screen.findByRole("button", { name: /Compra #7/ })).toBeTruthy();
    expect(screen.queryByRole("tab", { name: "Preços" })).toBeNull();
    expect(chamadas.some((c) => c.path.startsWith("/compras/precos"))).toBe(false);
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
      rotina: {
        diasDeEntrega: [],
        horarioLimite: null,
        antecedenciaDias: 1,
        condicaoDePagamento: null,
        mostraPrecosNoPedido: false,
      },
    });
  });

  it("says until when to order and saves the routine changed under the optional part", async () => {
    const chamadas = rede(TUDO, [], {
      "PUT /compras/fornecedores/f1": jsonDoContrato("put", "/compras/fornecedores/{id}", 200, fornecedor),
    });
    await renderEm("/gestao/compras");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("tab", { name: "Fornecedores" }));
    expect(screen.getByText(/^Pedir até amanhã, 16h · /)).toBeVisible();
    await pessoa.click(screen.getByRole("button", { name: "Alvorada" }));
    const folha = within(await screen.findByRole("dialog"));
    expect(folha.getByText("Pedir até amanhã, 16h").parentElement).toHaveTextContent("para chegar terça, 29/12.");

    await pessoa.click(folha.getByText("Entrega e pagamento (opcional)"));
    const dias = within(folha.getByRole("group", { name: "Dias de entrega" }));
    expect(dias.getByRole("checkbox", { name: "ter" })).toBeChecked();
    await pessoa.click(dias.getByRole("checkbox", { name: "ter" }));
    await pessoa.click(dias.getByRole("checkbox", { name: "dom" }));
    await pessoa.selectOptions(folha.getByLabelText("Pedir com antecedência"), "2 dias antes");
    fireEvent.change(folha.getByLabelText(/Horário limite/), { target: { value: "" } });
    await pessoa.click(folha.getByRole("switch", { name: "Mostrar preços no pedido" }));
    await pessoa.click(folha.getByRole("button", { name: "Salvar" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({
        versao: 1,
        rotina: {
          diasDeEntrega: [5, 0],
          horarioLimite: null,
          antecedenciaDias: 2,
          condicaoDePagamento: "Boleto em 28 dias",
          mostraPrecosNoPedido: true,
        },
      }),
    );
  });
});

const nota: components["schemas"]["NotaDto"] = {
  chaveDeAcesso: "35261211222333000181550010000482131123456780",
  numero: 48213,
  cnpj: "11222333000181",
  emitente: "Distribuidora Exemplo",
  totalCentavos: 18000,
  venceEm: null,
  fornecedorId: "f1",
  fornecedor: "Alvorada",
  jaImportadaNaCompra: null,
  itens: [
    {
      linha: 1,
      codigo: "F-1",
      descricao: "FARINHA 25KG",
      unidade: "SC",
      quantidade: 2,
      valorCentavos: 18000,
      insumoId: null,
      quantidadeSugerida: null,
      medida: null,
      casadoPor: null,
      ignorado: false,
    },
  ],
  pendentes: [],
};

describe("Importar NF-e", () => {
  const PODE = [...TUDO, "compra:importar-nfe"];

  async function abrir() {
    const pessoa = userEvent.setup();
    await pessoa.click(await screen.findByRole("button", { name: "Importar NF-e" }));
    const arquivo = await screen.findByLabelText("Arquivo XML");
    await pessoa.upload(arquivo, new File(["<nfe/>"], "nota.xml", { type: "text/xml" }));
    await pessoa.click(screen.getByRole("button", { name: "Ler nota" }));
    return pessoa;
  }

  it("reads the file, lets the item be matched and confirms the whole note", async () => {
    const chamadas = rede(PODE, [], {
      "POST /compras/nfe/leitura": jsonDoContrato("post", "/compras/nfe/leitura", 200, nota),
      "POST /compras/nfe": jsonDoContrato("post", "/compras/nfe", 201, compra),
    });
    await renderEm("/gestao/compras");
    const pessoa = await abrir();

    const conferir = await screen.findByRole("dialog", { name: "Conferir nota 48213 · Alvorada" });
    await pessoa.selectOptions(within(conferir).getByLabelText("Insumo 1"), "i1");
    await pessoa.type(within(conferir).getByLabelText("Quantidade 1"), "2");
    await pessoa.selectOptions(within(conferir).getByLabelText("Medida 1"), "Saco");
    await pessoa.click(within(conferir).getByRole("button", { name: "Confirmar e dar entrada" }));

    await vi.waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/compras/nfe")?.body).toMatchObject({
      compraId: null,
      tipo: "vista",
      itens: [{ linha: 1, insumoId: "i1", quantidade: 2, medida: "Saco" }],
    });
  });

  it("says why a refused file was not read", async () => {
    rede(PODE, [], { "POST /compras/nfe/leitura": json({ codigo: "nao-e-nfe" }, { status: 400 }) });
    await renderEm("/gestao/compras");
    await abrir();

    expect(await screen.findByRole("alert")).toHaveTextContent("Este XML não é uma NF-e.");
  });

  it("is not offered without the permission", async () => {
    rede(TUDO, []);
    await renderEm("/gestao/compras");

    await screen.findByRole("button", { name: "Nova compra" });
    expect(screen.queryByRole("button", { name: "Importar NF-e" })).toBeNull();
  });
});
