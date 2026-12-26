import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

/** F4-0346: the windows of the finance screen that change something: what each one sends, and what it refuses before sending. */
afterEach(() => {
  vi.unstubAllGlobals();
});

type Esquemas = components["schemas"];
type Rotas = Parameters<typeof stubRede>[0];

const energia: Esquemas["ContaAPagarDto"] = {
  id: "c1",
  grupoId: "g1",
  parcela: 1,
  parcelas: 1,
  tipo: "avulsa",
  descricao: "Conta de energia",
  categoriaId: "k1",
  categoria: "Energia",
  valorCentavos: 124000,
  pagoCentavos: 0,
  saldoCentavos: 124000,
  venceEm: "2099-12-30",
  situacao: "aberta",
  versao: 4,
  motivoDoCancelamento: null,
};
const caixa: Esquemas["ContaFinanceiraDto"] = {
  id: "f1",
  nome: "Caixa da loja",
  tipo: "caixa",
  ativa: true,
  daOrganizacao: false,
  saldoInicialCentavos: 0,
  saldoInicialEm: "2026-01-01",
  saldoCentavos: 100000,
};
const banco = { ...caixa, id: "f2", nome: "Banco", tipo: "banco" };
const DESPESAS: Esquemas["CategoriaDeDespesaDto"][] = [
  { id: "k1", nome: "Energia", ativo: true, tipo: "despesa", grupo: "utilidades" },
  { id: "k2", nome: "Insumos", ativo: true, tipo: "despesa", grupo: "cmv" },
];
const RECEITA: Esquemas["CategoriaDeDespesaDto"] = {
  id: "r1",
  nome: "Eventos",
  ativo: true,
  tipo: "receita",
  grupo: "receitas",
};
const anexo: Esquemas["AnexoDaContaDto"] = {
  id: "x1",
  nome: "boleto.pdf",
  tipo: "application/pdf",
  tamanho: 2048,
  quando: "2026-12-08T15:00:00Z",
};

/** The server answers the expense categories unless another type is asked for, as the real route does. */
const categorias = () => {
  const ultimo = vi.mocked(fetch).mock.calls.at(-1)?.[0] as Request;
  const tipo = new URL(ultimo.url).searchParams.get("tipo");
  const lista = tipo === "receita" ? [RECEITA] : tipo === "todas" ? [RECEITA, ...DESPESAS] : DESPESAS;
  return jsonDoContrato("get", "/financeiro/categorias", 200, lista);
};
const detalhe = (anexos: Esquemas["AnexoDaContaDto"][] = []) =>
  jsonDoContrato("get", "/financeiro/contas-a-pagar/{id}", 200, { conta: energia, pagamentos: [], anexos });

const todas = (itens: Esquemas["ItemAReceberDto"][] = []) =>
  jsonDoContrato("get", "/financeiro/contas-a-receber/todas", 200, {
    itens,
    totais: [{ situacao: "prevista", quantidade: itens.length, valorCentavos: 0, saldoCentavos: 0 }],
    itensCortados: false,
  });

function rede(permissoes: string[], extra: Rotas = {}) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "conta-pagar:ver", ...permissoes] }),
    "GET /financeiro/categorias": categorias,
    "GET /financeiro/contas-a-pagar": jsonDoContrato("get", "/financeiro/contas-a-pagar", 200, {
      contas: [energia],
      totais: {
        quantidade: 1,
        valorCentavos: 124000,
        pagoCentavos: 0,
        saldoCentavos: 124000,
        atrasadoCentavos: 0,
      },
    }),
    "GET /financeiro/contas-a-pagar/c1": detalhe(),
    "GET /financeiro/contas-financeiras": jsonDoContrato("get", "/financeiro/contas-financeiras", 200, [caixa, banco]),
    "GET /financeiro/contas-a-receber/repasses": json([]),
    "GET /financeiro/contas-a-receber/todas": todas(),
    ...extra,
  });
}

type Chamadas = ReturnType<typeof stubRede>;
const enviado = (chamadas: Chamadas, method: string, path: string) =>
  chamadas.find((c) => c.method === method && c.path === path)?.body;
const janelaDe = async (name: string | RegExp) => within(await screen.findByRole("dialog", { name }));

async function abrirAba(nome: string) {
  await renderEm("/gestao/financeiro");
  const pessoa = userEvent.setup();
  await pessoa.click(await screen.findByRole("tab", { name: nome }));
  return pessoa;
}

async function abrirConta() {
  await renderEm("/gestao/financeiro");
  const pessoa = userEvent.setup();
  await pessoa.click(await screen.findByRole("button", { name: "Abrir Conta de energia" }));
  return { pessoa, conta: await janelaDe("Conta de energia") };
}

describe("Editar uma conta a pagar", () => {
  it("sends every field with the version, and refuses a zero value first", async () => {
    const chamadas = rede(["conta-pagar:editar"], { "PUT /financeiro/contas-a-pagar/c1": detalhe() });
    const { pessoa, conta } = await abrirConta();
    await pessoa.click(await conta.findByRole("button", { name: "Editar" }));
    const janela = await janelaDe("Editar: Conta de energia");

    await pessoa.clear(janela.getByLabelText("Valor"));
    await pessoa.click(janela.getByRole("button", { name: "Salvar" }));
    expect(await janela.findByText(/um valor maior que zero/)).toBeTruthy();
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);

    await pessoa.type(janela.getByLabelText("Valor"), "130000");
    await pessoa.clear(janela.getByLabelText("Descrição"));
    await pessoa.type(janela.getByLabelText("Descrição"), "Luz");
    await pessoa.selectOptions(janela.getByLabelText("Categoria"), "k2");
    await pessoa.clear(janela.getByLabelText("Vencimento"));
    await pessoa.type(janela.getByLabelText("Vencimento"), "2099-12-31");
    await pessoa.click(janela.getByRole("button", { name: "Salvar" }));

    await vi.waitFor(() =>
      expect(enviado(chamadas, "PUT", "/financeiro/contas-a-pagar/c1")).toEqual({
        categoriaId: "k2",
        valorCentavos: 130000,
        venceEm: "2099-12-31",
        versao: 4,
        descricao: "Luz",
      }),
    );
  });

  it("goes back to the bill when the window is dismissed", async () => {
    rede(["conta-pagar:editar"]);
    const { pessoa, conta } = await abrirConta();
    await pessoa.click(await conta.findByRole("button", { name: "Editar" }));
    await pessoa.click((await janelaDe("Editar: Conta de energia")).getByRole("button", { name: "Cancelar" }));
    expect((await janelaDe("Conta de energia")).getByRole("button", { name: "Fechar" })).toBeTruthy();
  });
});

describe("Pagar uma conta", () => {
  it("refuses a day that has not come", async () => {
    const chamadas = rede(["conta-pagar:pagar"]);
    const { pessoa, conta } = await abrirConta();
    await pessoa.click(await conta.findByRole("button", { name: "Pagar" }));
    const janela = await janelaDe(/Pagar: Conta de energia/);
    await pessoa.clear(janela.getByLabelText("Data do pagamento"));
    await pessoa.type(janela.getByLabelText("Data do pagamento"), "2099-01-01");
    await pessoa.click(janela.getByRole("button", { name: "Registrar pagamento" }));
    expect(await janela.findByText(/hoje ou antes/)).toBeTruthy();
    expect(chamadas.some((c) => c.path.endsWith("/pagamentos") && c.method === "POST")).toBe(false);
  });
});

describe("Anexos da conta", () => {
  const escolher = (arquivo: File) =>
    userEvent.setup().upload(document.querySelector('input[type="file"]') as HTMLInputElement, arquivo);

  it("sends the file in base64", async () => {
    const chamadas = rede(["conta-pagar:editar"], { "POST /financeiro/contas-a-pagar/c1/anexos": json(anexo) });
    const { conta } = await abrirConta();
    expect(await conta.findByText("Nenhum anexo.")).toBeTruthy();
    await escolher(new File(["abc"], "nota.pdf", { type: "application/pdf" }));
    await vi.waitFor(() =>
      expect(enviado(chamadas, "POST", "/financeiro/contas-a-pagar/c1/anexos")).toEqual({
        nome: "nota.pdf",
        conteudoBase64: btoa("abc"),
      }),
    );
  });

  it("refuses a file above the limit without sending it, and explains the server's limit of files", async () => {
    const chamadas = rede(["conta-pagar:editar"], {
      "POST /financeiro/contas-a-pagar/c1/anexos": json({ codigo: "anexos-demais" }, { status: 409 }),
    });
    const { conta } = await abrirConta();
    await conta.findByText("Nenhum anexo.");
    await escolher(new File([new Uint8Array(513 * 1024)], "grande.pdf", { type: "application/pdf" }));
    expect(await conta.findByText(/passa de 512 KB/)).toBeTruthy();
    expect(chamadas.some((c) => c.path.endsWith("/anexos"))).toBe(false);

    await escolher(new File(["abc"], "nota.pdf", { type: "application/pdf" }));
    expect(await conta.findByText("A conta já tem 5 anexos.")).toBeTruthy();
  });

  it("opens the file in another tab, or says it could not", async () => {
    let existe = true;
    rede([], {
      "GET /financeiro/contas-a-pagar/c1": detalhe([anexo]),
      "GET /financeiro/contas-a-pagar/c1/anexos/x1": () =>
        existe ? new Response("pdf") : new Response(null, { status: 404 }),
    });
    URL.createObjectURL = vi.fn(() => "blob:anexo");
    const abrir = vi.spyOn(window, "open").mockReturnValue(null);
    const { pessoa, conta } = await abrirConta();
    await pessoa.click(await conta.findByRole("button", { name: "Abrir boleto.pdf" }));
    await vi.waitFor(() => expect(abrir).toHaveBeenCalledWith("blob:anexo", "_blank", "noopener"));

    existe = false;
    await pessoa.click(conta.getByRole("button", { name: "Abrir boleto.pdf" }));
    expect(await conta.findByText("Não foi possível abrir o anexo.")).toBeTruthy();
    abrir.mockRestore();
  });
});

describe("Contas a receber avulsas", () => {
  const CRIAR = ["conta-receber:ver", "conta-receber:criar"];

  it("creates one with a revenue category, asking for what is missing", async () => {
    const chamadas = rede(CRIAR, { "POST /financeiro/contas-a-receber/avulsas": json({}, { status: 201 }) });
    const pessoa = await abrirAba("A receber");
    await pessoa.click(await screen.findByRole("button", { name: "Nova conta a receber" }));
    const janela = await janelaDe("Nova conta a receber");
    const criar = () => pessoa.click(janela.getByRole("button", { name: "Criar conta" }));

    await criar();
    expect(await janela.findByText("Descreva a conta.")).toBeTruthy();
    await pessoa.type(janela.getByLabelText("Descrição"), "Festa");
    await criar();
    expect(await janela.findByText("Informe o valor.")).toBeTruthy();
    await pessoa.type(janela.getByLabelText("Valor"), "90000");
    await criar();
    expect(await janela.findByText("Escolha a categoria de receita.")).toBeTruthy();

    // Only revenue categories are offered: the expense ones of the screen are not.
    await janela.findByRole("option", { name: "Eventos" });
    expect(janela.queryByRole("option", { name: "Energia" })).toBeNull();
    await pessoa.selectOptions(janela.getByLabelText("Categoria de receita"), "r1");
    await pessoa.clear(janela.getByLabelText("Vence em"));
    await pessoa.type(janela.getByLabelText("Vence em"), "2099-02-01");
    await criar();
    await vi.waitFor(() =>
      expect(enviado(chamadas, "POST", "/financeiro/contas-a-receber/avulsas")).toEqual({
        descricao: "Festa",
        valorCentavos: 90000,
        venceEm: "2099-02-01",
        categoriaDeReceitaId: "r1",
      }),
    );
  });

  it("changes the default term of store credit within 1 to 365 days", async () => {
    const chamadas = rede(CRIAR, {
      "GET /configuracoes": json([{ chave: "fiado.prazo-dias", valor: "30" }]),
      "PUT /configuracoes/fiado.prazo-dias": json({}),
    });
    const pessoa = await abrirAba("A receber");
    await pessoa.click(await screen.findByRole("button", { name: "Prazo padrão do fiado" }));
    const janela = await janelaDe("Prazo padrão do fiado");
    const prazo = janela.getByLabelText("Prazo em dias") as HTMLInputElement;
    await vi.waitFor(() => expect(prazo.value).toBe("30"));
    await pessoa.clear(prazo);
    await pessoa.type(prazo, "400");
    await pessoa.click(janela.getByRole("button", { name: "Salvar prazo" }));
    expect(await janela.findByText("Informe de 1 a 365 dias.")).toBeTruthy();
    await pessoa.clear(prazo);
    await pessoa.type(prazo, "45");
    await pessoa.click(janela.getByRole("button", { name: "Salvar prazo" }));
    await vi.waitFor(() =>
      expect(enviado(chamadas, "PUT", "/configuracoes/fiado.prazo-dias")).toMatchObject({
        camada: "organizacao",
        valor: "45",
      }),
    );
  });

  it("filters by situation, origin and due date", async () => {
    rede(["conta-receber:ver"]);
    const pessoa = await abrirAba("A receber");
    const secao = within(await screen.findByRole("region", { name: "Contas a receber" }));
    expect(await secao.findByText("Nenhuma conta a receber")).toBeTruthy();
    await pessoa.click(secao.getByRole("button", { name: /Atrasadas/ }));
    await pessoa.selectOptions(secao.getByLabelText("Origem"), "fiado");
    await pessoa.type(secao.getByLabelText("Vence de"), "2026-12-01");
    await pessoa.type(secao.getByLabelText("Vence até"), "2026-12-31");
    await vi.waitFor(() => {
      const pedidos = vi.mocked(fetch).mock.calls.map(([r]) => new URL((r as Request).url));
      const ultimo = pedidos.filter((u) => u.pathname === "/financeiro/contas-a-receber/todas").at(-1);
      expect(Object.fromEntries(ultimo?.searchParams ?? [])).toEqual({
        situacao: "atrasada",
        origem: "fiado",
        de: "2026-12-01",
        ate: "2026-12-31",
      });
    });
  });

  it("asks the API for the situations it knows and says when the list was cut", async () => {
    rede(["conta-receber:ver"], {
      "GET /financeiro/contas-a-receber/todas": jsonDoContrato("get", "/financeiro/contas-a-receber/todas", 200, {
        itens: [],
        totais: [
          { situacao: "prevista", quantidade: 7, valorCentavos: 700, saldoCentavos: 700 },
          { situacao: "recebida", quantidade: 900, valorCentavos: 90000, saldoCentavos: 0 },
        ],
        itensCortados: true,
      }),
    });
    const pessoa = await abrirAba("A receber");
    const secao = within(await screen.findByRole("region", { name: "Contas a receber" }));
    expect(await secao.findByText(/A lista mostra só parte das contas/)).toBeTruthy();
    expect(secao.getByRole("button", { name: /A vencer/ }).textContent).toContain("7");
    expect(secao.getByRole("button", { name: /Recebidas/ }).textContent).toContain("900");
    const pedida = () =>
      vi
        .mocked(fetch)
        .mock.calls.map(([r]) => new URL((r as Request).url))
        .filter((u) => u.pathname === "/financeiro/contas-a-receber/todas")
        .at(-1)
        ?.searchParams.get("situacao");
    await pessoa.click(secao.getByRole("button", { name: /A vencer/ }));
    await vi.waitFor(() => expect(pedida()).toBe("prevista"));
    await pessoa.click(await secao.findByRole("button", { name: /Recebidas/ }));
    await vi.waitFor(() => expect(pedida()).toBe("recebida"));
  });

  it("offers a retry when the list does not load", async () => {
    let falha = true;
    rede(["conta-receber:ver"], {
      "GET /financeiro/contas-a-receber/todas": () => (falha ? json({}, { status: 500 }) : todas()),
    });
    const pessoa = await abrirAba("A receber");
    expect(await screen.findByText("Não foi possível carregar as contas a receber.")).toBeTruthy();
    falha = false;
    await pessoa.click(screen.getByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByText("Nenhuma conta a receber")).toBeTruthy();
  });

  it("receives a one-off into another account on another day, never above what is left", async () => {
    const chamadas = rede(["conta-receber:ver", "conta-receber:baixar"], {
      "GET /financeiro/contas-a-receber/todas": todas([
        {
          origem: "avulsa",
          id: "a1",
          descricao: "Patrocínio",
          venceEm: "2099-12-01",
          valorCentavos: 50000,
          recebidoCentavos: 0,
          saldoCentavos: 50000,
          situacao: "prevista",
          diasDeAtraso: 0,
          clienteId: null,
          clienteNome: null,
        },
      ]),
      "POST /financeiro/contas-a-receber/avulsas/a1/recebimentos": json({}, { status: 201 }),
    });
    const pessoa = await abrirAba("A receber");
    await pessoa.click(await screen.findByRole("button", { name: "Receber Patrocínio" }));
    const janela = await janelaDe("Receber: Patrocínio");
    const valor = janela.getByLabelText("Valor recebido");
    await pessoa.clear(valor);
    await pessoa.type(valor, "50001");
    await pessoa.click(janela.getByRole("button", { name: "Receber" }));
    expect(await janela.findByText("Informe um valor de até o saldo.")).toBeTruthy();
    await pessoa.clear(valor);
    await pessoa.type(valor, "50000");
    await janela.findByRole("option", { name: "Banco" });
    await pessoa.selectOptions(janela.getByLabelText("Conta de destino"), "f2");
    await pessoa.clear(janela.getByLabelText("Recebido em"));
    await pessoa.type(janela.getByLabelText("Recebido em"), "2026-12-10");
    await pessoa.click(janela.getByRole("button", { name: "Receber" }));
    await vi.waitFor(() =>
      expect(enviado(chamadas, "POST", "/financeiro/contas-a-receber/avulsas/a1/recebimentos")).toEqual({
        valorCentavos: 50000,
        contaFinanceiraId: "f2",
        recebidoEm: "2026-12-10",
      }),
    );
  });
});

describe("Ações das contas financeiras", () => {
  const FIN = ["conta-financeira:ver", "conta-financeira:gerenciar", "conta-financeira:lancar"];

  it("creates a bank account with its opening balance", async () => {
    const chamadas = rede(FIN, { "POST /financeiro/contas-financeiras": json(banco, { status: 201 }) });
    const pessoa = await abrirAba("Contas financeiras");
    await pessoa.click(screen.getByRole("button", { name: "Nova conta financeira" }));
    const janela = await janelaDe("Nova conta financeira");
    await pessoa.type(janela.getByLabelText("Nome"), "Banco novo");
    await pessoa.selectOptions(janela.getByLabelText("Tipo"), "banco");
    await pessoa.clear(janela.getByLabelText("Saldo inicial"));
    await pessoa.type(janela.getByLabelText("Saldo inicial"), "70000");
    await pessoa.click(janela.getByRole("button", { name: "Criar conta" }));
    await vi.waitFor(() =>
      expect(enviado(chamadas, "POST", "/financeiro/contas-financeiras")).toEqual({
        nome: "Banco novo",
        tipo: "banco",
        saldoInicialCentavos: 70000,
        daOrganizacao: false,
      }),
    );
  });

  it("renames an account, never to an empty name", async () => {
    const chamadas = rede(FIN, { "PATCH /financeiro/contas-financeiras/f1": json(caixa) });
    const pessoa = await abrirAba("Contas financeiras");
    await pessoa.click(await screen.findByRole("button", { name: "Renomear Caixa da loja" }));
    const janela = await janelaDe("Renomear: Caixa da loja");
    await pessoa.clear(janela.getByLabelText("Nome"));
    await pessoa.click(janela.getByRole("button", { name: "Salvar" }));
    expect(await janela.findByText("Dê um nome à conta.")).toBeTruthy();
    await pessoa.type(janela.getByLabelText("Nome"), "Gaveta");
    await pessoa.click(janela.getByRole("button", { name: "Salvar" }));
    await vi.waitFor(() =>
      expect(enviado(chamadas, "PATCH", "/financeiro/contas-financeiras/f1")).toEqual({ nome: "Gaveta" }),
    );
  });

  it("deactivates an account, and says when the server refuses", async () => {
    const chamadas = rede(FIN, { "PATCH /financeiro/contas-financeiras/f1": json({}, { status: 409 }) });
    const pessoa = await abrirAba("Contas financeiras");
    await pessoa.click(await screen.findByRole("button", { name: "Desativar Caixa da loja" }));
    expect((await screen.findByRole("alert")).textContent).toBe("Não foi possível mudar a conta. Tente de novo.");
    expect(enviado(chamadas, "PATCH", "/financeiro/contas-financeiras/f1")).toEqual({ ativa: false });
  });

  it("posts a free entry with direction, category and reason", async () => {
    const chamadas = rede(FIN, { "POST /financeiro/contas-financeiras/f1/lancamentos": json({}, { status: 201 }) });
    const pessoa = await abrirAba("Contas financeiras");
    await pessoa.click(await screen.findByRole("button", { name: "Lançar em Caixa da loja" }));
    const janela = await janelaDe("Lançamento avulso: Caixa da loja");
    const lancar = () => pessoa.click(janela.getByRole("button", { name: "Lançar" }));
    await lancar();
    expect(await janela.findByText("Informe o valor.")).toBeTruthy();
    await pessoa.clear(janela.getByLabelText("Valor"));
    await pessoa.type(janela.getByLabelText("Valor"), "1500");
    await lancar();
    expect(await janela.findByText("Diga o motivo do lançamento.")).toBeTruthy();
    await pessoa.selectOptions(janela.getByLabelText("Tipo"), "saida");
    await pessoa.selectOptions(janela.getByLabelText("Categoria"), "k2");
    await pessoa.type(janela.getByLabelText("Motivo"), "Tarifa");
    await lancar();
    await vi.waitFor(() =>
      expect(enviado(chamadas, "POST", "/financeiro/contas-financeiras/f1/lancamentos")).toEqual({
        sentido: "saida",
        valorCentavos: 1500,
        categoriaId: "k2",
        motivo: "Tarifa",
      }),
    );
  });

  it("transfers to the chosen account", async () => {
    const chamadas = rede([...FIN, "conta-financeira:transferir"], {
      "GET /financeiro/contas-financeiras": json([caixa, banco, { ...banco, id: "f3", nome: "Cofre" }]),
      "POST /financeiro/transferencias": json({}, { status: 201 }),
    });
    const pessoa = await abrirAba("Contas financeiras");
    await pessoa.click(await screen.findByRole("button", { name: "Transferir de Caixa da loja" }));
    const janela = await janelaDe("Transferir de Caixa da loja");
    await pessoa.selectOptions(janela.getByLabelText("Para a conta"), "f3");
    await pessoa.clear(janela.getByLabelText("Valor"));
    await pessoa.type(janela.getByLabelText("Valor"), "2000");
    await pessoa.type(janela.getByLabelText("Motivo"), "Sangria");
    await pessoa.click(janela.getByRole("button", { name: "Transferir" }));
    await vi.waitFor(() =>
      expect(enviado(chamadas, "POST", "/financeiro/transferencias")).toEqual({
        contaDeOrigemId: "f1",
        contaDeDestinoId: "f3",
        valorCentavos: 2000,
        motivo: "Sangria",
      }),
    );
  });
});

describe("Plano de contas", () => {
  const PLANO = ["financeiro:categoria-gerenciar"];

  it("creates a revenue category in the only group revenue has", async () => {
    const chamadas = rede(PLANO, { "POST /financeiro/categorias": json(RECEITA, { status: 201 }) });
    const pessoa = await abrirAba("Categorias");
    await pessoa.click(screen.getByRole("button", { name: "Nova categoria" }));
    const janela = await janelaDe("Nova categoria");
    await pessoa.type(janela.getByLabelText("Nome"), "Locação");
    await pessoa.selectOptions(janela.getByLabelText("Tipo"), "receita");
    await pessoa.selectOptions(janela.getByLabelText("Grupo"), "receitas");
    await pessoa.click(janela.getByRole("button", { name: "Criar categoria" }));
    await vi.waitFor(() =>
      expect(enviado(chamadas, "POST", "/financeiro/categorias")).toEqual({
        nome: "Locação",
        tipo: "receita",
        grupo: "receitas",
      }),
    );
  });

  it("renames a category and moves it to another group", async () => {
    const chamadas = rede(PLANO, { "PATCH /financeiro/categorias/k1": json(DESPESAS[0]) });
    const pessoa = await abrirAba("Categorias");
    await pessoa.click(await screen.findByRole("button", { name: "Editar Energia" }));
    const janela = await janelaDe("Editar: Energia");
    await pessoa.clear(janela.getByLabelText("Nome"));
    await pessoa.click(janela.getByRole("button", { name: "Salvar" }));
    expect(await janela.findByText("Dê um nome à categoria.")).toBeTruthy();
    await pessoa.type(janela.getByLabelText("Nome"), "Luz");
    await pessoa.selectOptions(janela.getByLabelText("Grupo"), "ocupacao");
    await pessoa.click(janela.getByRole("button", { name: "Salvar" }));
    await vi.waitFor(() =>
      expect(enviado(chamadas, "PATCH", "/financeiro/categorias/k1")).toEqual({ nome: "Luz", grupo: "ocupacao" }),
    );
  });
});
