import { fireEvent, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { type Chamada, json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
  largura(1024);
});

function largura(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

const GERENTE = [
  "cliente:ver",
  "cliente:cadastrar",
  "cliente:anonimizar",
  "pagamento:ver",
  "fiado:ver",
  "fiado:definir-limite",
  "fiado:receber",
  "voucher:ver",
  "voucher:emitir",
];
const CAIXA = ["cliente:ver", "pagamento:ver", "fiado:ver", "fiado:receber", "voucher:ver"];

const maria = {
  id: "k1",
  nome: "Dona Maria",
  telefone: "31998712204",
  email: null,
  documento: null,
  dadosMascarados: false,
  consentimento: {
    concedido: true,
    quando: "2026-11-20T12:00:00Z",
    finalidade: "atendimento",
    versaoDoTexto: "1",
    registradoPor: "u9",
    revogadoEm: null as string | null,
  },
  estado: "ativo",
  criadoEm: "2026-11-20T12:00:00Z",
};
const retirado = { ...maria, consentimento: { ...maria.consentimento, revogadoEm: "2026-11-25T12:00:00Z" } };

const devedor = (clienteId: string, nome: string, limite: number, divida: number) => ({
  clienteId,
  nome,
  limiteCentavos: limite,
  dividaCentavos: divida,
  disponivelCentavos: Math.max(0, limite - divida),
});
const DEVEDORES = [
  devedor("k1", "Dona Maria", 30000, 12000),
  devedor("k2", "José Antônio", 10000, 0),
  devedor("k3", "Bruno", 5000, 8000),
];

const lancamento = (id: string, tipo: string, valor: number, apos: number, metodoNome: string | null = null) => ({
  id,
  unidadeId: "u1",
  tipo,
  valorCentavos: valor,
  dividaAposCentavos: apos,
  comandaId: null,
  pagamentoId: null,
  turnoId: null,
  metodoNome,
  operadorId: "u9",
  registradoEm: "2026-11-26T21:30:00Z",
});
const conta = (limite = 30000, divida = 12000, lancamentos = [lancamento("l1", "venda", 12000, 12000)]) => ({
  clienteId: "k1",
  limiteCentavos: limite,
  dividaCentavos: divida,
  disponivelCentavos: Math.max(0, limite - divida),
  lancamentos,
});
const semConta = conta(0, 0, []);

const metodo = (id: string, chave: string | null, nome: string, ativo = true, ordem = 1) => ({
  id,
  chave,
  nome,
  dinheiro: chave === "dinheiro",
  ativo,
  ordem,
});
const METODOS = [
  metodo("m1", "dinheiro", "Dinheiro", true, 1),
  metodo("m2", "pix", "Pix", true, 2),
  metodo("m3", "debito", "Débito", false, 3),
  metodo("m4", "conta-credito", "Fiado", true, 4),
  metodo("m5", "vale", "Voucher", true, 5),
];

const voucher = (id: string, extra: Record<string, unknown> = {}) => ({
  id,
  clienteId: "k1",
  unidadeId: "u1",
  emitidoCentavos: 5000,
  saldoCentavos: 5000,
  validade: null as string | null,
  vencido: false,
  motivo: "Aniversário",
  emitidoPor: "u9",
  emitidoEm: "2026-11-20T12:00:00Z",
  ...extra,
});

function rede(permissoes: string[] = GERENTE, extra: Parameters<typeof stubRede>[0] = {}) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /mesas": json([]),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /clientes": json([maria]),
    "GET /clientes/:id": json(maria),
    "GET /clientes/fiado": jsonDoContrato("get", "/clientes/fiado", 200, DEVEDORES),
    "GET /clientes/k1/fiado": jsonDoContrato("get", "/clientes/{clienteId}/fiado", 200, conta()),
    "GET /clientes/k1/vouchers": jsonDoContrato("get", "/clientes/{clienteId}/vouchers", 200, []),
    "GET /pagamentos/metodos": json(METODOS),
    ...extra,
  });
}

const escritas = (chamadas: Chamada[]) => chamadas.filter((c) => c.method !== "GET" && c.path !== "/refresh");

describe("fiado: the tab of the screen", () => {
  const abrirAba = async () => {
    await userEvent.click(await screen.findByRole("tab", { name: "Fiado" }));
    return screen.findByRole("table", { name: "Fiado" });
  };

  it("is absent without fiado:ver, and asks nothing about it", async () => {
    const chamadas = rede(["cliente:ver"]);

    await renderEm("/gestao/clientes?ltab=fiado");

    expect(await screen.findByRole("table", { name: "Clientes" })).toBeVisible();
    expect(screen.queryByRole("tab", { name: "Fiado" })).toBeNull();
    expect(chamadas.some((c) => c.path === "/clientes/fiado")).toBe(false);
  });

  it("lists limit, debt, available and situation, with the totals of the house", async () => {
    rede();
    const { router } = await renderEm("/gestao/clientes");

    const tabela = await abrirAba();

    expect(router.state.location.search).toEqual({ ltab: "fiado" });
    expect(
      within(tabela)
        .getAllByRole("columnheader")
        .map((c) => c.textContent),
    ).toEqual(["Cliente", "Limite", "Em aberto", "Disponível", "Situação"]);
    const linha = within(tabela).getByRole("row", { name: /Dona Maria/ });
    expect(linha).toHaveTextContent("R$ 300,00");
    expect(linha).toHaveTextContent("R$ 120,00");
    expect(linha).toHaveTextContent("R$ 180,00");
    expect(linha).toHaveTextContent("Em aberto");
    expect(within(tabela).getByRole("row", { name: /Bruno/ })).toHaveTextContent("Acima do limite");
    expect(within(tabela).getByRole("row", { name: /José/ })).toHaveTextContent("Em dia");
    const resumo = screen.getByLabelText("Resumo do fiado");
    expect(resumo).toHaveTextContent("Em aberto · 2 clientes devendoR$ 200,00");
    expect(resumo).toHaveTextContent("Limite concedido · 3 clientes com limiteR$ 450,00");
    // "Novo cliente" belongs to the registrations.
    expect(screen.queryByRole("button", { name: "Novo cliente" })).toBeNull();
  });

  it("puts the limit under the name on the tablet, so the name keeps room", async () => {
    largura(820);
    rede();
    await renderEm("/gestao/clientes?ltab=fiado");

    const tabela = await screen.findByRole("table", { name: "Fiado" });

    expect(
      within(tabela)
        .getAllByRole("columnheader")
        .map((c) => c.textContent),
    ).toEqual(["Cliente", "Em aberto", "Disponível", "Situação"]);
    const [cliente] = within(within(tabela).getByRole("row", { name: /Dona Maria/ })).getAllByRole("cell");
    expect(cliente).toHaveTextContent("Dona MariaLimite R$ 300,00");
  });

  it("searches the list by name on the device", async () => {
    const chamadas = rede();
    await renderEm("/gestao/clientes?ltab=fiado");
    await screen.findByRole("table", { name: "Fiado" });

    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar cliente com fiado" }), "antonio");
    expect(screen.getAllByRole("row")).toHaveLength(2);

    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar cliente com fiado" }), "zzz");
    expect(screen.getByText("Nada com “antoniozzz” no fiado.")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Limpar busca" }));
    expect(screen.getAllByRole("row")).toHaveLength(4);
    expect(chamadas.filter((c) => c.path === "/clientes/fiado")).toHaveLength(1);
  });

  it("shows the skeleton, then says nobody has credit and how to start", async () => {
    let soltar: (r: Response) => void = () => undefined;
    rede(GERENTE, {
      "GET /clientes/fiado": () =>
        new Promise<Response>((resolve) => {
          soltar = resolve;
        }),
    });
    await renderEm("/gestao/clientes?ltab=fiado");

    expect(await screen.findByRole("status", { name: "Carregando o fiado" })).toBeVisible();
    await vi.waitFor(() => expect(vi.mocked(fetch).mock.calls.length).toBeGreaterThan(3));
    soltar(json([]));

    expect(await screen.findByText(/Nenhum cliente com fiado\./)).toHaveTextContent(
      "Abra um cadastro na aba Clientes e libere o fiado com um limite.",
    );
    expect(screen.queryByLabelText("Resumo do fiado")).toBeNull();
  });

  it("offers to try again when the list fails, and words a 403", async () => {
    let n = 0;
    rede(GERENTE, {
      "GET /clientes/fiado": () => new Response(null, { status: n++ === 0 ? 500 : 403 }),
    });
    await renderEm("/gestao/clientes?ltab=fiado");

    expect(await screen.findByRole("alert")).toHaveTextContent("Não foi possível carregar o fiado.");
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));

    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });

  it("draws cards on the phone that open the record on its fiado", async () => {
    largura(390);
    rede();
    const { router } = await renderEm("/gestao/clientes?ltab=fiado");

    const lista = await screen.findByRole("list", { name: "Fiado" });
    const cartao = within(lista).getByRole("link", { name: /Dona Maria/ });
    expect(cartao).toHaveTextContent("Em aberto R$ 120,00");
    expect(cartao).toHaveTextContent("Limite R$ 300,00 · disponível R$ 180,00");
    await userEvent.click(cartao);

    const ficha = await screen.findByRole("dialog", { name: "Dona Maria" });
    expect(within(ficha).getByRole("tab", { name: "Fiado" })).toHaveAttribute("aria-selected", "true");
    expect(router.state.location.search).toEqual({ ltab: "fiado", cliente: "k1", ktab: "fiado" });

    await userEvent.click(within(ficha).getByRole("button", { name: "Fechar" }));
    await vi.waitFor(() => expect(router.state.location.search).toEqual({ ltab: "fiado" }));
  });

  it("updates the list after receiving from a row and says whose debt it was", async () => {
    let lista = DEVEDORES;
    rede(CAIXA, {
      "GET /clientes/fiado": () => json(lista),
      "POST /clientes/k1/fiado/recebimentos": () => {
        lista = [devedor("k1", "Dona Maria", 30000, 0)];
        return json(
          { lancamento: lancamento("l9", "recebimento", -12000, 0, "Pix"), conta: conta(30000, 0) },
          { status: 201 },
        );
      },
    });
    await renderEm("/gestao/clientes?ltab=fiado");
    await userEvent.click(await screen.findByRole("button", { name: "Receber de Dona Maria" }));
    const janela = await screen.findByRole("dialog", { name: "Receber fiado · Dona Maria" });
    await userEvent.click(await within(janela).findByRole("button", { name: "Pix" }));

    await userEvent.click(within(janela).getByRole("button", { name: "Registrar recebimento" }));

    expect(await screen.findByText("Recebido R$ 120,00 de Dona Maria. Fiado quitado.")).toBeVisible();
    await vi.waitFor(() => expect(screen.queryByRole("button", { name: "Receber de Dona Maria" })).toBeNull());
    expect(screen.getByRole("row", { name: /Dona Maria/ })).toHaveTextContent("Em dia");
  });

  it("opens the record from a row, and receives straight from the list who owes", async () => {
    rede(CAIXA);
    await renderEm("/gestao/clientes?ltab=fiado");
    const tabela = await screen.findByRole("table", { name: "Fiado" });

    expect(within(tabela).queryByRole("button", { name: "Receber de José Antônio" })).toBeNull();
    await userEvent.click(within(tabela).getByRole("button", { name: "Receber de Dona Maria" }));

    const janela = await screen.findByRole("dialog", { name: "Receber fiado · Dona Maria" });
    expect(janela).toHaveTextContent("Em aberto: R$ 120,00.");
    expect(screen.queryByRole("dialog", { name: "Dona Maria" })).toBeNull();
    await userEvent.click(within(janela).getByRole("button", { name: "Voltar" }));

    await userEvent.click(within(tabela).getByRole("cell", { name: /300,00/ }));
    expect(await screen.findByRole("dialog", { name: "Dona Maria" })).toBeVisible();
  });
});

const ficha = async () => screen.findByRole("dialog", { name: "Dona Maria" });
const abaDaFicha = async (nome: string) => {
  const janela = await ficha();
  await userEvent.click(await within(janela).findByRole("tab", { name: nome }));
  return janela;
};
const noFiado = async () => {
  await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");
  const janela = await ficha();
  await within(janela).findByLabelText("Saldo do fiado");
  return janela;
};

describe("fiado: on the record of the customer", () => {
  it("has the tabs only for who may see each balance", async () => {
    const chamadas = rede(["cliente:ver"]);
    await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");

    const janela = await ficha();

    expect(await within(janela).findByRole("tab", { name: "Cadastro" })).toHaveAttribute("aria-selected", "true");
    expect(within(janela).queryByRole("tab", { name: "Fiado" })).toBeNull();
    expect(within(janela).queryByRole("tab", { name: "Vouchers" })).toBeNull();
    expect(chamadas.some((c) => c.path.includes("fiado") || c.path.includes("vouchers"))).toBe(false);
  });

  it("shows limit, debt, available and the statement in words, newest first", async () => {
    rede(GERENTE, {
      "GET /clientes/k1/fiado": jsonDoContrato(
        "get",
        "/clientes/{clienteId}/fiado",
        200,
        conta(30000, 7000, [
          lancamento("l3", "estorno", -2000, 7000),
          lancamento("l2", "recebimento", -3000, 9000, "Pix"),
          lancamento("l1", "venda", 12000, 12000),
        ]),
      ),
    });

    const janela = await noFiado();

    const saldo = within(janela).getByLabelText("Saldo do fiado");
    expect(saldo).toHaveTextContent("LimiteR$ 300,00");
    expect(saldo).toHaveTextContent("Em abertoR$ 70,00");
    expect(saldo).toHaveTextContent("DisponívelR$ 230,00");
    const linhas = within(within(janela).getByRole("list", { name: "Extrato do fiado" })).getAllByRole("listitem");
    expect(linhas[0]).toHaveTextContent(/Estorno de venda.*−R\$ 20,00.*em aberto depois: R\$ 70,00/);
    expect(linhas[1]).toHaveTextContent(/Pagamento recebido.*−R\$ 30,00.*Pix/);
    expect(linhas[2]).toHaveTextContent(/Venda fiada.*R\$ 120,00.*26\/11/);
    expect(janela).not.toHaveTextContent("lançamentos mais recentes");
  });

  it("says the statement is cut at 100 and warns of a debt over the limit", async () => {
    const cem = Array.from({ length: 100 }, (_, i) => lancamento(`l${i}`, "venda", 100, 8000));
    rede(GERENTE, { "GET /clientes/k1/fiado": json(conta(5000, 8000, cem)) });

    const janela = await noFiado();

    expect(janela).toHaveTextContent("A dívida passou do limite. Novas vendas fiadas ficam bloqueadas.");
    expect(janela).toHaveTextContent("Mostrando os 100 lançamentos mais recentes.");
  });

  it("offers a first limit to who may set it, to a customer with a consent in force", async () => {
    rede(GERENTE, { "GET /clientes/k1/fiado": json(semConta) });
    await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");
    const janela = await ficha();

    expect(await within(janela).findByRole("button", { name: "Liberar fiado" })).toBeVisible();
    expect(janela).toHaveTextContent("Fiado não liberado");
    expect(within(janela).queryByLabelText("Saldo do fiado")).toBeNull();
  });

  it.each([
    ["without fiado:definir-limite", CAIXA, maria, "Seu perfil não libera fiado."],
    ["without a consent in force", GERENTE, retirado, "Sem consentimento vigente, o cliente não compra fiado."],
  ])("offers no first limit %s", async (_caso, permissoes, cliente, texto) => {
    rede(permissoes, { "GET /clientes/:id": json(cliente), "GET /clientes/k1/fiado": json(semConta) });
    await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");
    const janela = await ficha();

    expect(await within(janela).findByText(texto)).toBeVisible();
    expect(within(janela).queryByRole("button", { name: "Liberar fiado" })).toBeNull();
  });

  it("keeps receiving and lowering the limit of who withdrew the consent", async () => {
    rede(GERENTE, { "GET /clientes/:id": json(retirado) });

    const janela = await noFiado();

    expect(janela).toHaveTextContent(
      "Sem consentimento vigente: não há venda fiada nova nem aumento de limite. A dívida ainda pode ser recebida.",
    );
    expect(within(janela).getByRole("button", { name: "Receber pagamento" })).toBeVisible();
    expect(within(janela).getByRole("button", { name: "Alterar limite" })).toBeVisible();
  });

  it("leaves the limit out for the cashier, who still receives", async () => {
    rede(CAIXA);

    const janela = await noFiado();

    expect(within(janela).getByRole("button", { name: "Receber pagamento" })).toBeVisible();
    expect(within(janela).queryByRole("button", { name: "Alterar limite" })).toBeNull();
  });

  it.each([
    ["nothing is owed", GERENTE, conta(30000, 0)],
    ["the caller may not list the methods", ["cliente:ver", "fiado:ver", "fiado:receber"], conta()],
    ["the caller may not receive", ["cliente:ver", "pagamento:ver", "fiado:ver"], conta()],
  ])("has no receipt when %s", async (_caso, permissoes, saldo) => {
    rede(permissoes, { "GET /clientes/k1/fiado": json(saldo) });

    const janela = await noFiado();

    expect(within(janela).queryByRole("button", { name: "Receber pagamento" })).toBeNull();
  });

  it("offers to try again when the balance fails, and words a 403", async () => {
    const respostas = [500, 403];
    rede(GERENTE, { "GET /clientes/k1/fiado": () => new Response(null, { status: respostas.shift() ?? 403 }) });
    await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");
    const janela = await ficha();

    expect(await within(janela).findByText("Não foi possível carregar o fiado.")).toBeVisible();
    await userEvent.click(within(janela).getByRole("button", { name: "Tentar novamente" }));

    expect(await within(janela).findByText("Você não tem permissão para isso.")).toBeVisible();
  });

  it("shows why a customer who owes is not anonymized", async () => {
    rede(GERENTE, { "POST /clientes/k1/anonimizar": json({ codigo: "fiado-em-aberto" }, { status: 409 }) });
    await renderEm("/gestao/clientes?cliente=k1");
    const janela = await abaDaFicha("Privacidade");
    await userEvent.click(within(janela).getByRole("button", { name: "Anonimizar cliente" }));
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar anonimização" }));

    expect(await within(janela).findByText("Quite o fiado antes de anonimizar.")).toBeVisible();
  });
});

describe("fiado: the limit", () => {
  const abrirLimite = async (botao: string) => {
    const janela = await ficha();
    await userEvent.click(await within(janela).findByRole("button", { name: botao }));
    return screen.findByRole("dialog", { name: `${botao} · Dona Maria` });
  };

  it("opens the first limit with nothing typed and asks for more than zero", async () => {
    const chamadas = rede(GERENTE, {
      "GET /clientes/k1/fiado": json(semConta),
      "PUT /clientes/k1/fiado/limite": jsonDoContrato(
        "put",
        "/clientes/{clienteId}/fiado/limite",
        200,
        conta(25000, 0, []),
      ),
    });
    await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");
    const janela = await abrirLimite("Liberar fiado");
    const campo = within(janela).getByLabelText("Limite");
    expect(campo).toHaveValue("");

    await userEvent.click(within(janela).getByRole("button", { name: "Liberar fiado" }));
    expect(within(janela).getByRole("alert")).toHaveTextContent("Informe o limite.");
    expect(escritas(chamadas)).toHaveLength(0);

    await userEvent.type(campo, "25000");
    await userEvent.click(within(janela).getByRole("button", { name: "Liberar fiado" }));

    await vi.waitFor(() => expect(screen.queryByRole("dialog", { name: /^Liberar fiado/ })).toBeNull());
    expect(escritas(chamadas)).toMatchObject([
      { method: "PUT", path: "/clientes/k1/fiado/limite", body: { limiteCentavos: 25000 } },
    ]);
  });

  it("starts from the current limit, shows the new balance and says so", async () => {
    let atual = conta();
    const chamadas = rede(GERENTE, {
      "GET /clientes/k1/fiado": () => json(atual),
      "PUT /clientes/k1/fiado/limite": () => {
        atual = conta(5000, 12000);
        return json(atual);
      },
    });
    await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");
    const janela = await abrirLimite("Alterar limite");
    expect(janela).toHaveTextContent("Em aberto: R$ 120,00. Com o limite abaixo disso");
    const campo = within(janela).getByLabelText("Novo limite");
    expect(campo).toHaveDisplayValue(/300,00/);

    await userEvent.clear(campo);
    await userEvent.type(campo, "5000");
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar limite" }));

    const registro = await ficha();
    expect(await within(registro).findByText("Limite do fiado: R$ 50,00.")).toBeVisible();
    expect(within(registro).getByLabelText("Saldo do fiado")).toHaveTextContent("LimiteR$ 50,00");
    expect(registro).toHaveTextContent("A dívida passou do limite.");
    expect(escritas(chamadas)).toHaveLength(1);
    await vi.waitFor(() => expect(within(registro).getByRole("button", { name: "Alterar limite" })).toHaveFocus());
  });

  it.each([
    [409, "cliente-indisponivel", "Sem consentimento vigente, o limite deste cliente não pode aumentar."],
    [403, undefined, "Você não tem permissão para isso."],
  ])("keeps the window and what was typed after a %s", async (status, codigo, texto) => {
    rede(GERENTE, { "PUT /clientes/k1/fiado/limite": () => json({ codigo }, { status }) });
    await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");
    const janela = await abrirLimite("Alterar limite");
    await userEvent.type(within(janela).getByLabelText("Novo limite"), "0");

    await userEvent.click(within(janela).getByRole("button", { name: "Salvar limite" }));

    expect(await within(janela).findByRole("alert")).toHaveTextContent(texto);
    expect(within(janela).getByLabelText("Novo limite")).toHaveDisplayValue(/3\.000,00/);
  });

  it("goes back without writing, with the focus on the button that asked", async () => {
    const chamadas = rede();
    await renderEm("/gestao/clientes?cliente=k1&ktab=fiado");
    const janela = await abrirLimite("Alterar limite");

    await userEvent.click(within(janela).getByRole("button", { name: "Voltar" }));

    await vi.waitFor(async () =>
      expect(within(await ficha()).getByRole("button", { name: "Alterar limite" })).toHaveFocus(),
    );
    expect(escritas(chamadas)).toHaveLength(0);
  });
});

describe("fiado: receiving", () => {
  const abrirRecebimento = async () => {
    const janela = await noFiado();
    await userEvent.click(within(janela).getByRole("button", { name: "Receber pagamento" }));
    const dialogo = await screen.findByRole("dialog", { name: "Receber fiado · Dona Maria" });
    await within(dialogo).findByRole("group", { name: "Forma de pagamento" });
    return dialogo;
  };
  const resposta = (divida: number) => ({
    lancamento: lancamento("l9", "recebimento", -(12000 - divida), divida, "Pix"),
    conta: conta(30000, divida),
  });
  const registrar = (janela: HTMLElement) => within(janela).getByRole("button", { name: "Registrar recebimento" });

  it("starts with the whole debt, offers only methods that settle, and asks for one", async () => {
    rede();
    const janela = await abrirRecebimento();

    expect(within(janela).getByLabelText("Valor recebido")).toHaveDisplayValue(/120,00/);
    expect(
      within(within(janela).getByRole("group", { name: "Forma de pagamento" }))
        .getAllByRole("button")
        .map((b) => b.textContent),
    ).toEqual(["Dinheiro", "Pix"]);
    expect(registrar(janela)).toBeDisabled();
    expect(janela).toHaveTextContent("Escolha a forma de pagamento.");
  });

  it("does not take more than the debt nor nothing", async () => {
    rede();
    const janela = await abrirRecebimento();
    await userEvent.click(within(janela).getByRole("button", { name: "Pix" }));
    const campo = within(janela).getByLabelText("Valor recebido");

    await userEvent.type(campo, "1");
    expect(within(janela).getByRole("alert")).toHaveTextContent("O valor passa do que está em aberto (R$ 120,00).");
    expect(registrar(janela)).toBeDisabled();

    await userEvent.clear(campo);
    expect(within(janela).getByRole("alert")).toHaveTextContent("Informe o valor.");
    expect(registrar(janela)).toBeDisabled();
  });

  it("settles part of the debt and says what is left", async () => {
    let atual = conta();
    const chamadas = rede(GERENTE, {
      "GET /clientes/k1/fiado": () => json(atual),
      "POST /clientes/k1/fiado/recebimentos": () => {
        atual = conta(30000, 7000);
        return json(resposta(7000), { status: 201 });
      },
    });
    const janela = await abrirRecebimento();
    const campo = within(janela).getByLabelText("Valor recebido");
    await userEvent.clear(campo);
    await userEvent.type(campo, "5000");
    await userEvent.click(within(janela).getByRole("button", { name: "Pix" }));

    await userEvent.click(registrar(janela));

    const registro = await ficha();
    expect(await within(registro).findByText("Recebido R$ 50,00 de Dona Maria. Restam R$ 70,00.")).toBeVisible();
    expect(within(registro).getByLabelText("Saldo do fiado")).toHaveTextContent("Em abertoR$ 70,00");
    expect(escritas(chamadas)).toMatchObject([
      { path: "/clientes/k1/fiado/recebimentos", body: { metodoId: "m2", valorCentavos: 5000 } },
    ]);
    expect(escritas(chamadas)[0]?.body).toHaveProperty("recebimentoId", expect.stringMatching(/^[0-9a-f-]{36}$/));
  });

  it("says the debt is settled", async () => {
    rede(GERENTE, { "POST /clientes/k1/fiado/recebimentos": () => json(resposta(0), { status: 201 }) });
    const janela = await abrirRecebimento();
    await userEvent.click(within(janela).getByRole("button", { name: "Dinheiro" }));

    await userEvent.click(registrar(janela));

    expect(await screen.findByText("Recebido R$ 120,00 de Dona Maria. Fiado quitado.")).toBeVisible();
  });

  it("repeats the same settlement after a lost answer, never a second one", async () => {
    let n = 0;
    const chamadas = rede(GERENTE, {
      "POST /clientes/k1/fiado/recebimentos": () => {
        if (n++ === 0) {
          throw new TypeError("offline");
        }

        return json(resposta(0));
      },
    });
    const janela = await abrirRecebimento();
    await userEvent.click(within(janela).getByRole("button", { name: "Pix" }));
    await userEvent.click(registrar(janela));
    expect(await within(janela).findByRole("alert")).toHaveTextContent("não é gravado duas vezes");

    await userEvent.click(registrar(janela));

    await vi.waitFor(() => expect(screen.queryByRole("dialog", { name: /^Receber fiado/ })).toBeNull());
    const [primeira, segunda] = escritas(chamadas);
    expect(segunda?.body).toEqual(primeira?.body);
  });

  it("makes a new id when the old one was already used for another value", async () => {
    let n = 0;
    const chamadas = rede(GERENTE, {
      "POST /clientes/k1/fiado/recebimentos": () =>
        n++ === 0 ? json({ codigo: "id-em-uso" }, { status: 409 }) : json(resposta(0)),
    });
    const janela = await abrirRecebimento();
    await userEvent.click(within(janela).getByRole("button", { name: "Pix" }));
    await userEvent.click(registrar(janela));
    expect(await within(janela).findByRole("alert")).toHaveTextContent("Confira o saldo antes de registrar outro.");

    await userEvent.click(registrar(janela));

    await vi.waitFor(() => expect(escritas(chamadas)).toHaveLength(2));
    const [primeira, segunda] = escritas(chamadas).map((c) => (c.body as { recebimentoId: string }).recebimentoId);
    expect(segunda).not.toBe(primeira);
  });

  it("reads the balance again after a refusal and keeps the window", async () => {
    let atual = conta();
    rede(GERENTE, {
      "GET /clientes/k1/fiado": () => json(atual),
      "POST /clientes/k1/fiado/recebimentos": () => {
        atual = conta(30000, 4000);
        return json({ codigo: "excede-divida" }, { status: 409 });
      },
    });
    const janela = await abrirRecebimento();
    await userEvent.click(within(janela).getByRole("button", { name: "Pix" }));

    await userEvent.click(registrar(janela));

    await vi.waitFor(() => expect(janela).toHaveTextContent("Em aberto: R$ 40,00."));
    expect(janela).toHaveTextContent("O valor passa do que está em aberto. Confira o saldo.");
  });

  it("waits for the answer without closing or sending twice", async () => {
    const chamadas = rede(GERENTE, {
      "POST /clientes/k1/fiado/recebimentos": () => new Promise<Response>(() => undefined),
    });
    const janela = await abrirRecebimento();
    await userEvent.click(within(janela).getByRole("button", { name: "Pix" }));

    await userEvent.click(registrar(janela));
    await userEvent.keyboard("{Escape}");

    expect(janela).toHaveAttribute("aria-busy", "true");
    expect(registrar(janela)).toBeDisabled();
    expect(within(janela).getByRole("button", { name: "Voltar" })).toBeDisabled();
    expect(escritas(chamadas)).toHaveLength(1);
  });

  it("says when no method can settle, and offers to load them again", async () => {
    let n = 0;
    rede(GERENTE, {
      "GET /pagamentos/metodos": () =>
        n++ === 0 ? new Response(null, { status: 500 }) : json([metodo("m4", "conta-credito", "Fiado")]),
    });
    const janela = await noFiado();
    await userEvent.click(within(janela).getByRole("button", { name: "Receber pagamento" }));
    const dialogo = await screen.findByRole("dialog", { name: "Receber fiado · Dona Maria" });

    await userEvent.click(await within(dialogo).findByRole("button", { name: "Tentar novamente" }));

    expect(await within(dialogo).findByText("Nenhuma forma de pagamento ativa.")).toBeVisible();
    expect(registrar(dialogo)).toBeDisabled();
  });
});

describe("vouchers", () => {
  // The server answers oldest first.
  const LISTA = [
    voucher("v1", { saldoCentavos: 0, motivo: "Troca" }),
    voucher("v2", { saldoCentavos: 900, validade: "2026-11-01", vencido: true }),
    voucher("v3", { saldoCentavos: 1500, validade: "2026-12-31", emitidoEm: "2026-11-27T12:00:00Z" }),
  ];
  const noVoucher = async () => {
    await renderEm("/gestao/clientes?cliente=k1");
    return abaDaFicha("Vouchers");
  };
  const comLista = () => ({ "GET /clientes/k1/vouchers": json(LISTA) });

  it("lists balance, validity and situation, newest first, with what can still be spent", async () => {
    rede(GERENTE, comLista());

    const janela = await noVoucher();

    const itens = within(await within(janela).findByRole("list", { name: "Vouchers" })).getAllByRole("listitem");
    expect(itens[0]).toHaveTextContent(/R\$ 15,00.*de R\$ 50,00.*Usado em parte.*Válido até 31\/12\/2026/);
    expect(itens[0]).toHaveTextContent("Aniversário · emitido em 27/11/2026");
    expect(itens[1]).toHaveTextContent(/R\$ 9,00.*Vencido.*Válido até 01\/11\/2026/);
    expect(itens[2]).toHaveTextContent(/R\$ 0,00.*Usado.*Sem validade/);
    expect(janela).toHaveTextContent("Saldo para usarR$ 15,00");
  });

  it("shows the failure with a retry, then the empty state", async () => {
    let n = 0;
    rede(GERENTE, {
      "GET /clientes/k1/vouchers": () => (n++ === 0 ? new Response(null, { status: 500 }) : json([])),
    });
    const janela = await noVoucher();

    expect(await within(janela).findByText("Não foi possível carregar os vouchers.")).toBeVisible();
    await userEvent.click(within(janela).getByRole("button", { name: "Tentar novamente" }));

    expect(await within(janela).findByText("Nenhum voucher para este cliente.")).toBeVisible();
    expect(janela).not.toHaveTextContent("Saldo para usar");
  });

  it("offers no issue when the server refuses the list", async () => {
    rede(GERENTE, { "GET /clientes/k1/vouchers": () => new Response(null, { status: 403 }) });

    const janela = await noVoucher();

    expect(await within(janela).findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(within(janela).queryByRole("button", { name: "Emitir voucher" })).toBeNull();
  });

  it("is issued only by who may", async () => {
    rede(CAIXA, comLista());

    const janela = await noVoucher();

    await within(janela).findByRole("list", { name: "Vouchers" });
    expect(within(janela).queryByRole("button", { name: "Emitir voucher" })).toBeNull();
  });

  it("is not issued to who withdrew the consent", async () => {
    rede(GERENTE, { "GET /clientes/:id": json(retirado), ...comLista() });

    const janela = await noVoucher();

    expect(await within(janela).findByText("Sem consentimento vigente, o cliente não recebe voucher.")).toBeVisible();
    expect(within(janela).queryByRole("button", { name: "Emitir voucher" })).toBeNull();
  });

  const abrirEmissao = async () => {
    const janela = await noVoucher();
    await userEvent.click(await within(janela).findByRole("button", { name: "Emitir voucher" }));
    return screen.findByRole("dialog", { name: "Emitir voucher · Dona Maria" });
  };
  const emitir = (janela: HTMLElement) =>
    userEvent.click(within(janela).getByRole("button", { name: "Emitir voucher" }));

  it("asks for the value and the reason before sending", async () => {
    const chamadas = rede();
    const janela = await abrirEmissao();
    expect(janela).toHaveTextContent("não movimenta o caixa");

    await emitir(janela);

    expect(within(janela).getByLabelText("Valor")).toHaveAccessibleDescription(/Informe o valor\./);
    expect(within(janela).getByLabelText("Motivo")).toHaveAccessibleDescription(/Diga o motivo\./);
    expect(escritas(chamadas)).toHaveLength(0);
  });

  it("issues without validity and lists it", async () => {
    let lista: unknown[] = [];
    const chamadas = rede(GERENTE, {
      "GET /clientes/k1/vouchers": () => json(lista),
      "POST /clientes/k1/vouchers": () => {
        lista = [voucher("v9", { motivo: "Cortesia" })];
        return json(lista[0], { status: 201 });
      },
    });
    const janela = await abrirEmissao();
    await userEvent.type(within(janela).getByLabelText("Valor"), "5000");
    await userEvent.type(within(janela).getByLabelText("Motivo"), "  Cortesia  ");

    await emitir(janela);

    const registro = await ficha();
    expect(await within(registro).findByText("Voucher de R$ 50,00 emitido.")).toBeVisible();
    expect(await within(registro).findByRole("list", { name: "Vouchers" })).toHaveTextContent("Cortesia");
    expect(escritas(chamadas)[0]?.body).toMatchObject({ valorCentavos: 5000, motivo: "Cortesia", validade: null });
  });

  it("does not issue a voucher that never expires out of a half typed date", async () => {
    const chamadas = rede();
    const janela = await abrirEmissao();
    await userEvent.type(within(janela).getByLabelText("Valor"), "1000");
    await userEvent.type(within(janela).getByLabelText("Motivo"), "Cortesia");
    // What the native date field reports for "12/__/____": an empty value and bad input.
    Object.defineProperty(within(janela).getByLabelText("Validade (opcional)"), "validity", {
      value: { badInput: true },
    });

    await emitir(janela);

    expect(within(janela).getByRole("alert")).toHaveTextContent("Complete a data ou deixe em branco.");
    expect(escritas(chamadas)).toHaveLength(0);
  });

  it("sends the chosen last day, words its refusal and keeps the same id on a retry", async () => {
    let n = 0;
    const chamadas = rede(GERENTE, {
      "POST /clientes/k1/vouchers": () => {
        if (n++ === 0) {
          throw new TypeError("offline");
        }

        return json({ codigo: "validade-passada" }, { status: 400 });
      },
    });
    const janela = await abrirEmissao();
    await userEvent.type(within(janela).getByLabelText("Valor"), "1000");
    await userEvent.type(within(janela).getByLabelText("Motivo"), "Cortesia");
    fireEvent.change(within(janela).getByLabelText("Validade (opcional)"), { target: { value: "2026-01-01" } });

    await emitir(janela);
    expect(await within(janela).findByRole("alert")).toHaveTextContent("não emite um segundo voucher");
    await emitir(janela);
    await vi.waitFor(() =>
      expect(within(janela).getByRole("alert")).toHaveTextContent("A validade não pode ser anterior a hoje."),
    );

    const [primeira, segunda] = escritas(chamadas);
    expect(primeira?.body).toMatchObject({ validade: "2026-01-01" });
    expect(segunda?.body).toEqual(primeira?.body);
  });
});
