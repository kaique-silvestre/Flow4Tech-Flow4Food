import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";
import { hojeIso } from "./logica";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Conta = components["schemas"]["ContaAPagarDto"];

const VER = [...TODAS_AS_PERMISSOES, "conta-pagar:ver"];
const TUDO = [
  ...VER,
  "conta-pagar:criar",
  "conta-pagar:editar",
  "conta-pagar:pagar",
  "conta-pagar:estornar",
  "conta-pagar:cancelar",
];

const dias = (n: number) => {
  const d = new Date();
  d.setDate(d.getDate() + n);
  return hojeIso(d);
};

const energia: Conta = {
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
  venceEm: dias(3),
  situacao: "aberta",
  versao: 1,
  motivoDoCancelamento: null,
};
const boleto: Conta = {
  ...energia,
  id: "c2",
  descricao: "Boleto Ambev",
  categoriaId: "k2",
  categoria: "Insumos",
  valorCentavos: 421000,
  saldoCentavos: 421000,
  venceEm: dias(-2),
  situacao: "atrasada",
};
const paga: Conta = {
  ...energia,
  id: "c3",
  descricao: "Internet",
  situacao: "paga",
  pagoCentavos: 28990,
  saldoCentavos: 0,
  valorCentavos: 28990,
};

const categorias: components["schemas"]["CategoriaDeDespesaDto"][] = [
  { id: "k1", nome: "Energia", ativo: true, tipo: "despesa", grupo: "outras" },
  { id: "k2", nome: "Insumos", ativo: true, tipo: "despesa", grupo: "outras" },
];

const caixa: components["schemas"]["ContaFinanceiraDto"] = {
  id: "f1",
  nome: "Caixa da loja",
  tipo: "caixa",
  ativa: true,
  daOrganizacao: false,
  saldoInicialCentavos: 0,
  saldoInicialEm: "2026-01-01",
  saldoCentavos: 100000,
};
const banco = { ...caixa, id: "f2", nome: "Banco", tipo: "banco", saldoCentavos: 500000 };

const detalhe = (conta: Conta, pagamentos: components["schemas"]["PagamentoDaContaDto"][] = []) =>
  jsonDoContrato("get", "/financeiro/contas-a-pagar/{id}", 200, { conta, pagamentos, anexos: [] });

const lista = (contas: Conta[]) =>
  jsonDoContrato("get", "/financeiro/contas-a-pagar", 200, {
    contas,
    totais: {
      quantidade: contas.length,
      valorCentavos: contas.reduce((s, c) => s + Number(c.valorCentavos), 0),
      pagoCentavos: contas.reduce((s, c) => s + Number(c.pagoCentavos), 0),
      saldoCentavos: contas.reduce((s, c) => s + Number(c.saldoCentavos), 0),
      atrasadoCentavos: contas
        .filter((c) => c.situacao === "atrasada")
        .reduce((s, c) => s + Number(c.saldoCentavos), 0),
    },
  });

function rede(permissoes: string[], contas = [energia, boleto, paga], extra: Parameters<typeof stubRede>[0] = {}) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /financeiro/categorias": jsonDoContrato("get", "/financeiro/categorias", 200, categorias),
    "GET /financeiro/contas-a-pagar": lista(contas),
    "GET /financeiro/contas-financeiras": jsonDoContrato("get", "/financeiro/contas-financeiras", 200, [caixa, banco]),
    ...extra,
  });
}

const nbsp = (t: string) => t.replace(/\s/g, " ");

describe("Contas a pagar", () => {
  it("lists the bills with their situation in words and the totals of the filter", async () => {
    rede(VER);
    await renderEm("/gestao/financeiro");

    const tabela = within(await screen.findByRole("table", { name: "Contas a pagar" }));
    expect(tabela.getByText("Vence em 3 dias")).toBeTruthy();
    expect(tabela.getByText("Vencida há 2 dias")).toBeTruthy();
    expect(tabela.getByText("Paga")).toBeTruthy();
    const resumo = within(screen.getByRole("region", { name: "Resumo" }));
    expect(nbsp(resumo.getByText(/R\$ 5\.450,00/).textContent ?? "")).toContain("5.450,00");
    expect(resumo.getByText("Venceu e ainda não foi paga")).toBeTruthy();
    // Without the permission to pay or create, the actions are absent.
    expect(screen.queryByRole("button", { name: /^Pagar / })).toBeNull();
    expect(screen.queryByRole("button", { name: "Nova conta a pagar" })).toBeNull();
  });

  it("pays part of a bill with the method and the date, from the row", async () => {
    const chamadas = rede(TUDO, [energia], {
      "GET /financeiro/contas-a-pagar/c1": detalhe(energia),
      "POST /financeiro/contas-a-pagar/c1/pagamentos": detalhe({
        ...energia,
        pagoCentavos: 50000,
        saldoCentavos: 74000,
      }),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Pagar Conta de energia" }));
    const janela = within(await screen.findByRole("dialog", { name: /Pagar: Conta de energia/ }));
    const valor = janela.getByLabelText("Valor");
    await pessoa.clear(valor);
    await pessoa.type(valor, "50000");
    await pessoa.selectOptions(janela.getByLabelText("Conta financeira"), "f2");
    await pessoa.selectOptions(janela.getByLabelText("Pago com"), "boleto");
    await pessoa.click(janela.getByRole("button", { name: "Registrar pagamento" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "POST" && c.path.endsWith("/pagamentos"))?.body).toEqual({
        valorCentavos: 50000,
        contaFinanceiraId: "f2",
        metodo: "boleto",
        pagoEm: hojeIso(),
      }),
    );
  });

  it("refuses a payment above what is left, before asking the server", async () => {
    const chamadas = rede(TUDO, [energia], { "GET /financeiro/contas-a-pagar/c1": detalhe(energia) });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Pagar Conta de energia" }));
    const janela = within(await screen.findByRole("dialog", { name: /Pagar: Conta de energia/ }));
    const valor = janela.getByLabelText("Valor");
    await pessoa.clear(valor);
    await pessoa.type(valor, "999999");
    await pessoa.click(janela.getByRole("button", { name: "Registrar pagamento" }));

    expect((await janela.findByText(/O valor passa do que falta pagar/)).textContent).toContain("1.240,00");
    expect(chamadas.some((c) => c.method === "POST" && c.path.startsWith("/financeiro"))).toBe(false);
  });

  it("shows the refusal of the server inside the window when the limit says no", async () => {
    rede(TUDO, [energia], {
      "GET /financeiro/contas-a-pagar/c1": detalhe(energia),
      "POST /financeiro/contas-a-pagar/c1/pagamentos": json({}, { status: 403 }),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Pagar Conta de energia" }));
    const janela = within(await screen.findByRole("dialog", { name: /Pagar: Conta de energia/ }));
    await pessoa.click(janela.getByRole("button", { name: "Registrar pagamento" }));

    expect(await janela.findByText("Você não tem permissão para isso.")).toBeTruthy();
  });

  it("lets who edits see the bill but not pay it", async () => {
    rede([...VER, "conta-pagar:criar", "conta-pagar:editar"], [energia], {
      "GET /financeiro/contas-a-pagar/c1": detalhe(energia),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    expect(screen.queryByRole("button", { name: /^Pagar / })).toBeNull();
    await pessoa.click(await screen.findByRole("button", { name: "Abrir Conta de energia" }));
    const detalheAberto = within(await screen.findByRole("dialog", { name: "Conta de energia" }));

    expect(await detalheAberto.findByRole("button", { name: "Editar" })).toBeTruthy();
    expect(detalheAberto.queryByRole("button", { name: "Pagar" })).toBeNull();
    expect(detalheAberto.getByText(/Seu perfil não paga contas/)).toBeTruthy();
  });

  it("splits a new bill in installments and sends the total", async () => {
    const chamadas = rede(TUDO, [], {
      "POST /financeiro/contas-a-pagar": jsonDoContrato("post", "/financeiro/contas-a-pagar", 201, {
        contas: [energia],
      }),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Nova conta a pagar" }));
    const janela = within(await screen.findByRole("dialog", { name: "Nova conta a pagar" }));
    await pessoa.type(janela.getByLabelText("Descrição"), "Freezer");
    await pessoa.selectOptions(janela.getByLabelText("Categoria"), "k2");
    await pessoa.type(janela.getByLabelText("Valor"), "10000");
    await pessoa.type(janela.getByLabelText("Vencimento"), "2026-12-30");
    await pessoa.selectOptions(janela.getByLabelText("Como lançar"), "parcelas");
    await pessoa.clear(janela.getByLabelText("Número de parcelas"));
    await pessoa.type(janela.getByLabelText("Número de parcelas"), "3");
    expect(nbsp(janela.getByText(/3 parcelas de/).textContent ?? "")).toContain("R$ 33,34 (a última de R$ 33,33)");
    await pessoa.click(janela.getByRole("button", { name: "Criar conta" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "POST" && c.path === "/financeiro/contas-a-pagar")?.body).toEqual({
        categoriaId: "k2",
        valorCentavos: 10000,
        venceEm: "2026-12-30",
        descricao: "Freezer",
        parcelas: 3,
      }),
    );
  });

  it("cancels only with a reason and keeps the payments out of it", async () => {
    const chamadas = rede(TUDO, [energia], {
      "GET /financeiro/contas-a-pagar/c1": detalhe(energia),
      "POST /financeiro/contas-a-pagar/c1/cancelamento": detalhe({ ...energia, situacao: "cancelada" }),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Conta de energia" }));
    await pessoa.click(await screen.findByRole("button", { name: "Cancelar conta" }));
    const janela = within(await screen.findByRole("dialog", { name: /Cancelar: Conta de energia/ }));
    await pessoa.click(janela.getByRole("button", { name: "Cancelar conta" }));
    expect(await janela.findByText("Diga o motivo.")).toBeTruthy();
    expect(chamadas.some((c) => c.method === "POST" && c.path.startsWith("/financeiro"))).toBe(false);

    await pessoa.type(janela.getByLabelText("Motivo"), "lançada em duplicidade");
    await pessoa.click(janela.getByRole("button", { name: "Cancelar conta" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path.endsWith("/cancelamento"))?.body).toEqual({
        motivo: "lançada em duplicidade",
      }),
    );
  });

  it("reverses a payment with a reason, and shows the reversed one in the history", async () => {
    const pago = { ...energia, pagoCentavos: 50000, saldoCentavos: 74000 };
    const chamadas = rede(TUDO, [pago], {
      "GET /financeiro/contas-a-pagar/c1": detalhe(pago, [
        {
          id: "p1",
          valorCentavos: 50000,
          metodo: "pix",
          pagoEm: dias(-1),
          quem: "Helena",
          quando: "2026-12-08T15:00:00Z",
          estorno: null,
        },
        {
          id: "p0",
          valorCentavos: 1000,
          metodo: "dinheiro",
          pagoEm: dias(-5),
          quem: "Helena",
          quando: "2026-12-04T15:00:00Z",
          estorno: { quem: "Rui", quando: "2026-12-05T15:00:00Z", motivo: "valor errado" },
        },
      ]),
      "POST /financeiro/contas-a-pagar/c1/pagamentos/p1/estorno": detalhe(energia),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Conta de energia" }));
    const detalheAberto = within(await screen.findByRole("dialog", { name: "Conta de energia" }));
    expect(await detalheAberto.findByText("Estornado")).toBeTruthy();
    expect(detalheAberto.getByText(/valor errado/)).toBeTruthy();
    // The cancel button is gone once there is a payment: it is the reversal first.
    expect(detalheAberto.queryByRole("button", { name: "Cancelar conta" })).toBeNull();
    expect(detalheAberto.getByRole("button", { name: "Pagar o restante" })).toBeTruthy();
    await pessoa.click(detalheAberto.getByRole("button", { name: /^Estornar pagamento de/ }));
    const janela = within(await screen.findByRole("dialog", { name: /Estornar pagamento de/ }));
    await pessoa.type(janela.getByLabelText("Motivo"), "pago na conta errada");
    await pessoa.click(janela.getByRole("button", { name: "Confirmar estorno" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path.endsWith("/estorno"))?.body).toEqual({ motivo: "pago na conta errada" }),
    );
  });

  it("says plainly when there is no bill at all, without indicators or filters", async () => {
    rede(TUDO, []);
    await renderEm("/gestao/financeiro");

    expect(await screen.findByText("Nenhuma conta a pagar")).toBeTruthy();
    expect(screen.queryByRole("region", { name: "Resumo" })).toBeNull();
    expect(screen.queryByRole("group", { name: "Situação" })).toBeNull();
    expect(screen.getAllByRole("button", { name: "Nova conta a pagar" }).length).toBeGreaterThan(0);
  });

  it("says when a filter finds nothing and clears it", async () => {
    // The server answers only the filter it was asked: paid bills, none here.
    let filtrado = false;
    rede(VER, [energia], { "GET /financeiro/contas-a-pagar": () => (filtrado ? lista([]) : lista([energia])) });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();
    await screen.findByRole("table", { name: "Contas a pagar" });

    filtrado = true;
    await pessoa.click(screen.getByRole("button", { name: "Pagas" }));
    expect(await screen.findByText("Nenhuma conta encontrada")).toBeTruthy();
    // The indicators and the filters stay: the search is not over.
    expect(screen.getByRole("region", { name: "Resumo" })).toBeTruthy();

    filtrado = false;
    await pessoa.click(screen.getByRole("button", { name: "Limpar filtros" }));
    expect(await screen.findByRole("table", { name: "Contas a pagar" })).toBeTruthy();
    expect(screen.getByRole("button", { name: "Todas" }).getAttribute("aria-pressed")).toBe("true");
  });

  it("offers a retry when the bills do not load", async () => {
    rede(VER, [], { "GET /financeiro/contas-a-pagar": json({}, { status: 500 }) });
    await renderEm("/gestao/financeiro");

    expect((await screen.findByRole("alert")).textContent).toContain("Não foi possível carregar as contas a pagar.");
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeTruthy();
  });

  it("does not show the screen to who may not see the bills", async () => {
    rede(TODAS_AS_PERMISSOES);
    await renderEm("/gestao/financeiro");

    expect(await screen.findByText("Você não tem permissão para isso.")).toBeTruthy();
  });

  it("keeps the categories to who manages them", async () => {
    const chamadas = rede([...VER, "financeiro:categoria-gerenciar"], [energia], {
      "POST /financeiro/categorias": jsonDoContrato("post", "/financeiro/categorias", 201, {
        id: "k3",
        nome: "Manutenção",
        ativo: true,
        tipo: "despesa",
        grupo: "outras",
      }),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("tab", { name: "Categorias" }));
    expect(await screen.findByRole("list", { name: "Categorias de despesa" })).toBeTruthy();
    await pessoa.click(screen.getByRole("button", { name: "Nova categoria" }));
    const janela = within(await screen.findByRole("dialog", { name: "Nova categoria" }));
    await pessoa.type(janela.getByLabelText("Nome"), "Manutenção");
    await pessoa.click(janela.getByRole("button", { name: "Criar categoria" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/financeiro/categorias" && c.method === "POST")?.body).toEqual({
        nome: "Manutenção",
        tipo: "despesa",
        grupo: "outras",
      }),
    );
  });

  it("renames, deactivates and deletes a category, saying why a used one cannot go", async () => {
    const chamadas = rede([...VER, "financeiro:categoria-gerenciar"], [energia], {
      "PATCH /financeiro/categorias/k1": jsonDoContrato("patch", "/financeiro/categorias/{id}", 200, {
        id: "k1",
        nome: "Energia",
        tipo: "despesa",
        grupo: "outras",
        ativo: false,
      }),
      "DELETE /financeiro/categorias/k2": json({ codigo: "categoria-em-uso" }, { status: 409 }),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("tab", { name: "Categorias" }));
    await pessoa.click(await screen.findByRole("button", { name: "Desativar Energia" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/financeiro/categorias/k1" && c.method === "PATCH")?.body).toEqual({
        ativo: false,
      }),
    );

    await pessoa.click(screen.getByRole("button", { name: "Apagar Insumos" }));
    const janela = within(await screen.findByRole("dialog", { name: "Apagar: Insumos" }));
    await pessoa.click(janela.getByRole("button", { name: "Apagar categoria" }));
    expect(await janela.findByText("Esta categoria tem contas ou orçamento: desative em vez de apagar.")).toBeTruthy();
  });

  it("splits a bill among the units in percent", async () => {
    const chamadas = rede(TUDO, [energia], {
      "GET /unidades": json([
        { id: "u1", nome: "Centro" },
        { id: "u2", nome: "Norte" },
      ]),
      "GET /financeiro/contas-a-pagar/c1/rateio": json({ partilhas: [] }),
      "PUT /financeiro/contas-a-pagar/c1/rateio": json({ partilhas: [] }),
      "GET /financeiro/contas-a-pagar/c1": detalhe(energia),
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Abrir Conta de energia" }));
    await pessoa.click(await screen.findByRole("button", { name: "Ratear" }));
    const janela = within(await screen.findByRole("dialog", { name: /Ratear/ }));
    await pessoa.type(await janela.findByLabelText("Centro (%)"), "60");
    await pessoa.type(janela.getByLabelText("Norte (%)"), "30");
    await pessoa.click(janela.getByRole("button", { name: "Salvar rateio" }));
    expect(await janela.findByText("As partes precisam somar 100%.")).toBeTruthy();
    await pessoa.clear(janela.getByLabelText("Norte (%)"));
    await pessoa.type(janela.getByLabelText("Norte (%)"), "40");
    await pessoa.click(janela.getByRole("button", { name: "Salvar rateio" }));
    await vi.waitFor(() =>
      expect(
        chamadas.find((c) => c.path === "/financeiro/contas-a-pagar/c1/rateio" && c.method === "PUT")?.body,
      ).toEqual({
        partilhas: [
          { unidadeDoRateioId: "u1", percentualBp: 6000 },
          { unidadeDoRateioId: "u2", percentualBp: 4000 },
        ],
      }),
    );
  });
});

describe("Contas financeiras", () => {
  const FIN = [
    ...VER,
    "conta-financeira:ver",
    "conta-financeira:gerenciar",
    "conta-financeira:lancar",
    "conta-financeira:transferir",
  ];

  async function abrirAba() {
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();
    await pessoa.click(await screen.findByRole("tab", { name: "Contas financeiras" }));
    return pessoa;
  }

  it("lists the accounts with their balance and creates one", async () => {
    const chamadas = rede(FIN, [energia], {
      "POST /financeiro/contas-financeiras": json(caixa, { status: 201 }),
    });
    const pessoa = await abrirAba();
    const lista = within(await screen.findByRole("list", { name: "Contas financeiras" }));
    expect(nbsp(lista.getByText(/5\.000,00/).textContent ?? "")).toContain("5.000,00");

    await pessoa.click(screen.getByRole("button", { name: "Nova conta financeira" }));
    const janela = within(await screen.findByRole("dialog", { name: "Nova conta financeira" }));
    await pessoa.type(janela.getByLabelText("Nome"), "Cofre");
    await pessoa.click(janela.getByRole("button", { name: "Criar conta" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "POST" && c.path === "/financeiro/contas-financeiras")?.body).toEqual({
        nome: "Cofre",
        tipo: "caixa",
        saldoInicialCentavos: 0,
        daOrganizacao: false,
      }),
    );
  });

  it("shows the extract with the balance after each entry", async () => {
    rede(FIN, [energia], {
      "GET /financeiro/contas-financeiras/f1/extrato": json({
        conta: caixa,
        de: "2026-01-01",
        ate: "2026-12-31",
        saldoAnteriorCentavos: 0,
        linhas: [
          {
            lancamento: {
              id: "l1",
              valorCentavos: 30000,
              competencia: "2026-12-01",
              caixaEm: "2026-12-01",
              categoriaId: null,
              origem: "avulso",
              origemId: null,
              grupoId: null,
              motivo: "Rendimento",
              quem: "u1",
              quando: "2026-12-01T10:00:00Z",
            },
            saldoAposCentavos: 30000,
          },
        ],
      }),
    });
    const pessoa = await abrirAba();
    await pessoa.click(await screen.findByRole("button", { name: "Extrato de Caixa da loja" }));
    const tabela = within(await screen.findByRole("table", { name: "Extrato de Caixa da loja" }));
    expect(tabela.getByText("Rendimento")).toBeTruthy();
    expect(tabela.getAllByText(/300,00/).length).toBe(2);
  });

  it("says why a transfer above the limit was refused", async () => {
    rede(FIN, [energia], { "POST /financeiro/transferencias": json({}, { status: 403 }) });
    const pessoa = await abrirAba();
    await pessoa.click(await screen.findByRole("button", { name: "Transferir de Caixa da loja" }));
    const janela = within(await screen.findByRole("dialog", { name: /Transferir de Caixa da loja/ }));
    await pessoa.type(janela.getByLabelText("Valor"), "5000");
    await pessoa.type(janela.getByLabelText("Motivo"), "Reforço");
    await pessoa.click(janela.getByRole("button", { name: "Transferir" }));
    expect(await janela.findByText(/passa do seu limite de transferência/)).toBeTruthy();
  });

  it("hides the tab without the permission to see accounts", async () => {
    rede(TUDO, [energia]);
    await renderEm("/gestao/financeiro");
    await screen.findByRole("table", { name: "Contas a pagar" });
    expect(screen.queryByRole("tab", { name: "Contas financeiras" })).toBeNull();
  });
});

describe("Exportar contas (F4-0314)", () => {
  const csv = () =>
    new Response("a;b", {
      headers: { "content-type": "text/csv", "content-disposition": 'attachment; filename="contas.csv"' },
    });

  it("is hidden without exportacao:executar", async () => {
    rede(VER);
    await renderEm("/gestao/financeiro");
    await screen.findByRole("table", { name: "Contas a pagar" });
    expect(screen.queryByRole("button", { name: "Exportar CSV" })).toBeNull();
  });

  it("downloads with the filters of the screen", async () => {
    rede([...VER, "exportacao:executar"], [energia, boleto, paga], { "GET /exportacoes": csv });
    URL.createObjectURL = vi.fn(() => "blob:x");
    URL.revokeObjectURL = vi.fn();
    const baixados: string[] = [];
    vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      baixados.push(this.download);
    });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Atrasadas" }));
    await pessoa.click(screen.getByRole("button", { name: "Exportar Excel" }));

    await vi.waitFor(() => expect(baixados).toEqual(["contas.csv"]));
    const url = new URL(
      vi
        .mocked(fetch)
        .mock.calls.map(([e]) => (e as Request).url)
        .find((u) => u.includes("/exportacoes")) ?? "",
    );
    expect(url.searchParams.get("formato")).toBe("xlsx");
    expect(url.searchParams.get("lista")).toBe("contas-a-pagar");
    expect(url.searchParams.get("situacao")).toBe("atrasada");
  });

  it.each([
    [403, "Você não tem permissão para exportar esta lista."],
    [400, "Os filtros da tela não puderam ser exportados."],
    [422, "A lista tem linhas demais para um arquivo."],
  ])("explains a %i", async (status, texto) => {
    rede([...VER, "exportacao:executar"], [energia], { "GET /exportacoes": () => new Response("{}", { status }) });
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Exportar CSV" }));
    expect(await screen.findByText(new RegExp(texto))).toBeTruthy();
  });
});
