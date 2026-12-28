import type { components } from "@flow4tech/api-client";
import { fireEvent, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Compra = components["schemas"]["CompraDto"];

const VER = [...TODAS_AS_PERMISSOES, "fornecedor:ver", "estoque:ver", "compra:criar"];
const TUDO = [
  ...VER,
  "compra:receber",
  "compra:cancelar",
  "compra:ver-precos",
  "pedido-compra:criar",
  "pedido-compra:enviar",
];

const fornecedor: components["schemas"]["FornecedorDto"] = {
  id: "f1",
  nome: "Alvorada",
  cnpj: null,
  contato: null,
  telefone: null,
  email: null,
  ativo: true,
  versao: 1,
  insumoIds: ["i1"],
  rotina: {
    diasDeEntrega: [2],
    horarioLimite: null,
    antecedenciaDias: 1,
    condicaoDePagamento: null,
    mostraPrecosNoPedido: false,
  },
  proximoPedido: {
    prazoEm: "2026-12-28T19:00:00Z",
    pedirAte: "2026-12-28",
    horarioLimite: null,
    emDias: 0,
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

const rascunho: Compra = {
  id: "c1",
  numero: 7,
  fornecedorId: "f1",
  fornecedor: "Alvorada",
  tipo: "agendada",
  situacao: "rascunho",
  quem: "Bruno Costa",
  quando: "2026-12-08T15:00:00Z",
  totalCentavos: 4000,
  itens: [
    {
      linha: 1,
      insumoId: "i1",
      insumo: "Farinha",
      unidadeBase: "g",
      quantidade: 2,
      medida: "Saco",
      quantidadeNaBase: 50000,
      valorTotalCentavos: 4000,
      entrouNoEstoque: false,
      quantidadeRecebidaNaBase: 0,
      valorRecebidoCentavos: 0,
      semPreco: false,
    },
  ],
  previstoPara: new Date("2026-12-29T12:00").toISOString(),
  venceEm: null,
  recebidoCentavos: 0,
  motivoDoFim: null,
  recebimentos: [],
  pedido: "rascunho",
  versao: 3,
  enviadoEm: null,
  observacao: null,
};
const enviado: Compra = { ...rascunho, situacao: "aguardando", pedido: "enviado", enviadoEm: "2026-12-28T12:00:00Z" };

async function abrir(compras: Compra[], permissoes = TUDO, extra: Parameters<typeof stubRede>[0] = {}) {
  const chamadas = stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /compras": jsonDoContrato("get", "/compras", 200, { compras, proxima: null }),
    "GET /compras/fornecedores": jsonDoContrato("get", "/compras/fornecedores", 200, [fornecedor]),
    "GET /estoque/insumos": jsonDoContrato("get", "/estoque/insumos", 200, [farinha]),
    "GET /compras/a-pedir": jsonDoContrato("get", "/compras/a-pedir", 200, {
      fornecedores: [
        {
          fornecedorId: "f1",
          fornecedor: "Alvorada",
          proximoPedido: null,
          itens: [
            {
              insumoId: "i1",
              insumo: "Farinha",
              unidadeBase: "g",
              disponivel: 0,
              minimo: 1000,
              duraDias: null,
              quantidade: 2,
              medida: "Saco",
              quantidadeNaBase: 50000,
              aChegar: [],
            },
          ],
        },
      ],
      semFornecedor: [],
      jaPedidos: [],
    }),
    ...extra,
  });
  await renderEm("/gestao/compras");
  const pessoa = userEvent.setup();
  if (compras.length > 0) {
    await pessoa.click(await screen.findByRole("button", { name: /Pedido #7/ }));
  }

  return { chamadas, pessoa };
}

const dialogo = async (name: string) => within(await screen.findByRole("dialog", { name }));

describe("Pedido ao fornecedor", () => {
  it("starts from what is missing and opens the draft to be sent", async () => {
    const { chamadas, pessoa } = await abrir([], TUDO, {
      "POST /compras/pedidos": jsonDoContrato("post", "/compras/pedidos", 201, rascunho),
    });
    await pessoa.click(await screen.findByRole("tab", { name: "A pedir" }));
    await pessoa.click(await screen.findByRole("button", { name: "Criar pedido para Alvorada" }));
    const folha = await dialogo("Novo pedido");
    await pessoa.click(folha.getByRole("button", { name: "Salvar rascunho" }));

    expect((await dialogo("Pedido #7")).getByText(/Ainda é um rascunho/)).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/compras/pedidos")?.body).toEqual({
      fornecedorId: "f1",
      chave: expect.any(String),
      previstoPara: new Date("2026-12-29T12:00").toISOString(),
      venceEm: null,
      observacao: null,
      itens: [{ insumoId: "i1", quantidade: 2, medida: "Saco", valorTotalCentavos: null }],
    });
  });

  it("asks for the supplier and the items of an order started from nothing", async () => {
    const { chamadas, pessoa } = await abrir([]);
    await pessoa.click(await screen.findByRole("tab", { name: "A pedir" }));
    await pessoa.click(screen.getByRole("button", { name: "Novo pedido" }));
    const folha = await dialogo("Novo pedido");
    await pessoa.click(folha.getByRole("button", { name: "Salvar rascunho" }));
    expect(folha.getByRole("alert")).toHaveTextContent("Escolha o fornecedor");
    await pessoa.selectOptions(folha.getByLabelText("Fornecedor"), "f1");
    expect(folha.getByLabelText(/Entrega prevista/)).toHaveValue("2026-12-29");
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/compras/pedidos")).toBe(false);
  });

  it("sends the version seen, then shows it as sent and offers the confirmation", async () => {
    const { chamadas, pessoa } = await abrir([rascunho], TUDO, {
      "POST /compras/c1/pedido/envio": jsonDoContrato("post", "/compras/{id}/pedido/envio", 200, enviado),
      "POST /compras/c1/pedido/confirmacao": jsonDoContrato("post", "/compras/{id}/pedido/confirmacao", 200, {
        ...enviado,
        pedido: "confirmado",
      }),
    });
    const folha = await dialogo("Pedido #7");
    expect(folha.queryByRole("button", { name: "Receber" })).not.toBeInTheDocument();
    await pessoa.click(folha.getByRole("button", { name: "Marcar como enviado" }));
    await pessoa.click(await folha.findByRole("button", { name: "Fornecedor confirmou" }));

    expect(await folha.findByText(/O fornecedor confirmou/)).toBeInTheDocument();
    expect(folha.getByRole("button", { name: "Receber" })).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/compras/c1/pedido/envio")?.body).toEqual({ versao: 3 });
  });

  it("changes a sent order, saying it goes back to draft, and forgets the value of a changed quantity", async () => {
    const { chamadas, pessoa } = await abrir([enviado], TUDO, {
      "PUT /compras/c1/pedido": jsonDoContrato("put", "/compras/{id}/pedido", 200, {
        ...rascunho,
        versao: 4,
        enviadoEm: enviado.enviadoEm,
      }),
    });
    await pessoa.click((await dialogo("Pedido #7")).getByRole("button", { name: "Editar" }));
    const folha = await dialogo("Editar pedido #7");
    expect(folha.getByText(/volta a rascunho/)).toBeInTheDocument();
    expect(folha.queryByLabelText("Fornecedor")).not.toBeInTheDocument();
    await pessoa.clear(folha.getByLabelText("Quantidade 1"));
    await pessoa.type(folha.getByLabelText("Quantidade 1"), "3");
    await pessoa.type(folha.getByLabelText("Observação"), " Portão lateral ");
    fireEvent.change(folha.getByLabelText("Vencimento"), { target: { value: "2027-01-10" } });
    await pessoa.click(folha.getByRole("button", { name: "Salvar rascunho" }));

    expect((await dialogo("Pedido #7")).getByText(/ainda tem a versão antiga/)).toBeInTheDocument();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      versao: 3,
      previstoPara: rascunho.previstoPara,
      venceEm: "2027-01-10",
      observacao: "Portão lateral",
      itens: [{ insumoId: "i1", quantidade: 3, medida: "Saco", valorTotalCentavos: null }],
    });
  });

  it("keeps the value of a line nobody touched", async () => {
    const { chamadas, pessoa } = await abrir([rascunho], TUDO, {
      "PUT /compras/c1/pedido": jsonDoContrato("put", "/compras/{id}/pedido", 200, rascunho),
    });
    await pessoa.click((await dialogo("Pedido #7")).getByRole("button", { name: "Editar" }));
    const folha = await dialogo("Editar pedido #7");
    await pessoa.click(folha.getByRole("button", { name: "Adicionar item" }));
    await pessoa.click(folha.getByRole("button", { name: "Remover linha 2" }));
    await pessoa.click(folha.getByRole("button", { name: "Salvar rascunho" }));
    await dialogo("Pedido #7");
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({ itens: [{ valorTotalCentavos: 4000 }] });
  });

  it("says when someone else changed it first, and reads it again", async () => {
    const { chamadas, pessoa } = await abrir([rascunho], TUDO, {
      "POST /compras/c1/pedido/envio": jsonDoContrato("post", "/compras/{id}/pedido/envio", 409, {
        codigo: "versao-desatualizada",
      }),
    });
    const folha = await dialogo("Pedido #7");
    await pessoa.click(folha.getByRole("button", { name: "Marcar como enviado" }));
    expect(await folha.findByRole("alert")).toHaveTextContent("Outra pessoa mudou isto. Feche e abra de novo.");
    expect(chamadas.filter((c) => c.path === "/compras").length).toBeGreaterThan(1);
  });

  it("throws away a draft never sent, after asking", async () => {
    const { chamadas, pessoa } = await abrir([rascunho], TUDO, {
      "POST /compras/c1/pedido/descarte": jsonDoContrato("post", "/compras/{id}/pedido/descarte", 200, {
        ...rascunho,
        situacao: "cancelada",
      }),
    });
    const folha = await dialogo("Pedido #7");
    expect(folha.queryByRole("button", { name: "Cancelar pedido" })).not.toBeInTheDocument();
    await pessoa.click(folha.getByRole("button", { name: "Descartar" }));
    await pessoa.click((await dialogo("Descartar pedido #7")).getByRole("button", { name: "Descartar rascunho" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/compras/c1/pedido/descarte")?.body).toEqual({ versao: 3 }),
    );
    await vi.waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
  });

  it("asks what was charged for an item without a price, even of who may not see prices", async () => {
    const semPreco: Compra = {
      ...enviado,
      totalCentavos: null,
      recebidoCentavos: null,
      itens: [{ ...enviado.itens[0]!, valorTotalCentavos: null, valorRecebidoCentavos: null, semPreco: true }],
    };
    const { pessoa } = await abrir(
      [semPreco],
      TUDO.filter((p) => p !== "compra:ver-precos"),
      {
        "POST /compras/c1/recebimentos": jsonDoContrato("post", "/compras/{id}/recebimentos", 400, {
          codigo: "valor-nao-informado",
        }),
      },
    );
    await pessoa.click((await dialogo("Pedido #7")).getByRole("button", { name: "Receber" }));
    const folha = await dialogo("Receber pedido #7");
    expect(folha.getByText("Pedido: 2 Saco")).toBeInTheDocument();
    expect(folha.getByLabelText("Valor cobrado de Farinha")).toBeInTheDocument();
    await pessoa.click(folha.getByRole("button", { name: "Dar entrada" }));
    expect(await folha.findByRole("alert")).toHaveTextContent("Informe o valor cobrado dos itens sem preço.");
  });

  it("only shows the order to who may neither write nor send one", async () => {
    await abrir([rascunho], VER);
    const folha = await dialogo("Pedido #7");
    expect(folha.getAllByRole("button").map((b) => b.textContent)).toEqual(["Baixar PDF", "Fechar"]);
    expect(screen.queryByRole("button", { name: "Novo pedido" })).not.toBeInTheDocument();
  });
});

describe("PDF do pedido", () => {
  const PDF = { "GET /compras/c1/pedido/pdf": () => new Response(new Blob(["%PDF"]), { status: 200 }) };
  const baixados: string[] = [];

  beforeEach(() => {
    baixados.length = 0;
    vi.spyOn(URL, "createObjectURL").mockReturnValue("blob:pdf");
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      baixados.push(this.download);
    });
  });

  afterEach(() => {
    vi.restoreAllMocks();
    Reflect.deleteProperty(navigator, "share");
    Reflect.deleteProperty(navigator, "canShare");
  });

  /** A phone, with what its sharing sheet does each time it is opened. */
  function noCelular(...respostas: (string | null)[]) {
    vi.stubGlobal("matchMedia", (consulta: string) => ({
      matches: consulta === "(pointer: coarse)",
      addEventListener: () => {},
      removeEventListener: () => {},
    }));
    const share = vi.fn(async (_: ShareData) => {
      const erro = respostas.shift();
      if (erro) {
        throw new DOMException("", erro);
      }
    });
    Object.assign(navigator, { share, canShare: () => true });
    return share;
  }

  it("downloads on a computer and asks before marking the order as sent", async () => {
    const { chamadas, pessoa } = await abrir([rascunho], TUDO, {
      ...PDF,
      "POST /compras/c1/pedido/envio": jsonDoContrato("post", "/compras/{id}/pedido/envio", 200, enviado),
    });
    const folha = await dialogo("Pedido #7");
    await pessoa.click(folha.getByRole("button", { name: "Baixar PDF" }));

    expect(await folha.findByText("O pedido já foi para o fornecedor?")).toBeInTheDocument();
    expect(baixados).toEqual(["pedido-7.pdf"]);
    expect(chamadas.some((c) => c.method === "POST" && c.path.startsWith("/compras"))).toBe(false);

    await pessoa.click(folha.getByRole("button", { name: "Ainda não" }));
    expect(folha.getByText(/Ainda é um rascunho/)).toBeInTheDocument();
    await pessoa.click(folha.getByRole("button", { name: "Baixar PDF" }));
    await pessoa.click(await folha.findByRole("button", { name: "Sim, marcar como enviado" }));
    expect(await folha.findByText(/O fornecedor já tem o pedido/)).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/compras/c1/pedido/envio")?.body).toEqual({ versao: 3 });
  });

  it("asks nothing of an order already sent", async () => {
    const { pessoa } = await abrir([enviado], TUDO, PDF);
    const folha = await dialogo("Pedido #7");
    await pessoa.click(folha.getByRole("button", { name: "Baixar PDF" }));
    await vi.waitFor(() => expect(baixados).toHaveLength(1));
    expect(folha.queryByText("O pedido já foi para o fornecedor?")).not.toBeInTheDocument();
  });

  it("shares the file on a phone, and giving up asks nothing", async () => {
    const share = noCelular("AbortError", null);
    const { pessoa } = await abrir([rascunho], TUDO, PDF);
    const folha = await dialogo("Pedido #7");
    await pessoa.click(folha.getByRole("button", { name: "Compartilhar PDF" }));
    await vi.waitFor(() => expect(share).toHaveBeenCalledTimes(1));
    expect(folha.queryByText("O pedido já foi para o fornecedor?")).not.toBeInTheDocument();

    await pessoa.click(await folha.findByRole("button", { name: "Compartilhar PDF" }));
    expect(await folha.findByText("O pedido já foi para o fornecedor?")).toBeInTheDocument();
    expect(share.mock.calls[1]?.[0].files?.[0]).toMatchObject({ name: "pedido-7.pdf", type: "application/pdf" });
    expect(baixados).toEqual([]);
  });

  it("asks for another touch when the phone forgot the first, without reading the file again", async () => {
    const share = noCelular("NotAllowedError", null);
    const { chamadas, pessoa } = await abrir([rascunho], TUDO, PDF);
    const folha = await dialogo("Pedido #7");
    await pessoa.click(folha.getByRole("button", { name: "Compartilhar PDF" }));
    expect(await folha.findByText(/O PDF está pronto/)).toBeInTheDocument();
    await pessoa.click(folha.getByRole("button", { name: "Compartilhar PDF" }));
    expect(await folha.findByText("O pedido já foi para o fornecedor?")).toBeInTheDocument();
    expect(share).toHaveBeenCalledTimes(2);
    expect(chamadas.filter((c) => c.path.endsWith("/pdf"))).toHaveLength(1);
  });

  it("downloads when the phone refuses to share the file", async () => {
    noCelular("NotAllowedError", "NotAllowedError");
    const { pessoa } = await abrir([rascunho], TUDO, PDF);
    const folha = await dialogo("Pedido #7");
    await pessoa.click(folha.getByRole("button", { name: "Compartilhar PDF" }));
    await folha.findByText(/O PDF está pronto/);
    await pessoa.click(folha.getByRole("button", { name: "Compartilhar PDF" }));
    await vi.waitFor(() => expect(baixados).toEqual(["pedido-7.pdf"]));
  });

  it("says when the order changed meanwhile", async () => {
    const { pessoa } = await abrir([rascunho], TUDO, {
      "GET /compras/c1/pedido/pdf": jsonDoContrato("get", "/compras/{id}/pedido/pdf", 409, {
        codigo: "situacao-nao-permite",
      }),
    });
    const folha = await dialogo("Pedido #7");
    await pessoa.click(folha.getByRole("button", { name: "Baixar PDF" }));
    expect(await folha.findByRole("alert")).toHaveTextContent("O pedido mudou. Feche e abra de novo.");
    expect(folha.queryByText("O pedido já foi para o fornecedor?")).not.toBeInTheDocument();
  });

  it("shows the note, and has no PDF of an order cancelled", async () => {
    await abrir([{ ...rascunho, situacao: "cancelada", observacao: "Portão lateral" }]);
    const folha = await dialogo("Pedido #7");
    expect(folha.getByText("Observação: Portão lateral")).toBeInTheDocument();
    expect(folha.queryByRole("button", { name: "Baixar PDF" })).not.toBeInTheDocument();
  });
});
