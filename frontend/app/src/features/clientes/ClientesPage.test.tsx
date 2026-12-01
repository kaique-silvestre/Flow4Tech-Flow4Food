import { screen, within } from "@testing-library/react";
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

const TUDO = [
  "cliente:ver",
  "cliente:cadastrar",
  "cliente:editar",
  "cliente:ver-dados-pessoais",
  "cliente:anonimizar",
  "cliente:vincular",
  "comanda:ver",
];

type Cliente = ReturnType<typeof cliente>;

function cliente(extra: Record<string, unknown> = {}) {
  return {
    id: "k1",
    nome: "Dona Maria",
    telefone: "31998712204" as string | null,
    email: "maria@email.com" as string | null,
    documento: null as string | null,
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
    ...extra,
  };
}

const mascarado = cliente({ telefone: "***-**04", email: "m***@***", dadosMascarados: true });

function rede(
  clientes: Cliente[] = [cliente()],
  permissoes: string[] = TUDO,
  extra: Parameters<typeof stubRede>[0] = {},
) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /mesas": json([]),
    "GET /sessao/permissoes": json({ permissoes }),
    "GET /clientes": json(clientes),
    "GET /clientes/:id": json(clientes[0] ?? cliente()),
    "GET /comandas": json([]),
    ...extra,
  });
}

/** The URLs the screen asked the list with (the stub keeps only the path). */
const buscas = () =>
  vi
    .mocked(fetch)
    .mock.calls.map(([entrada]) => new URL((entrada as Request).url))
    .filter((url) => url.pathname === "/clientes")
    .map((url) => url.searchParams.get("busca"));

const aba = (ficha: HTMLElement, nome: string) => userEvent.click(within(ficha).getByRole("tab", { name: nome }));
const secaoDeComandas = async () => {
  await userEvent.click(await screen.findByRole("tab", { name: "Comandas" }));
  return screen.findByRole("list", { name: "Comandas abertas" });
};

/** The control that asks for a one-way action on the Privacidade tab: the consent switch (turning it off) or the button. */
const gatilho = (ficha: HTMLElement, nome: string) =>
  within(ficha).queryByRole(nome === "Atendimento" ? "switch" : "button", { name: nome });

/** Opens the confirmation of a one-way action from the Privacidade tab and returns its dialog. */
async function pedir(ficha: HTMLElement, nome: string, janela: string) {
  if (!gatilho(ficha, nome)) {
    await aba(ficha, "Privacidade");
  }

  await userEvent.click(gatilho(ficha, nome) as HTMLElement);
  return screen.findByRole("dialog", { name: janela });
}

const escritas = (chamadas: Chamada[]) => chamadas.filter((c) => c.method !== "GET" && c.path !== "/refresh");

describe("clientes: the list", () => {
  it("lists name, contacts and situation in a table on the computer, with the tab in the menu", async () => {
    rede([
      cliente(),
      cliente({
        id: "k2",
        nome: "Rodrigo",
        telefone: null,
        email: null,
        consentimento: { ...cliente().consentimento, revogadoEm: "2026-11-21T12:00:00Z" },
      }),
    ]);

    await renderEm("/gestao/clientes");

    const tabela = await screen.findByRole("table", { name: "Clientes" });
    expect(
      within(tabela)
        .getAllByRole("columnheader")
        .map((c) => c.textContent),
    ).toEqual(["Cliente", "Contato", "Situação", "Abrir"]);
    const maria = within(tabela).getByRole("row", { name: /Dona Maria/ });
    expect(maria).toHaveTextContent("(31) 99871-2204");
    expect(maria).toHaveTextContent("maria@email.com");
    // Only what is out of the ordinary is marked.
    expect(maria).not.toHaveTextContent("Ativo");
    expect(within(maria).getByText("DM")).toHaveAttribute("aria-hidden", "true");
    const rodrigo = within(tabela).getByRole("row", { name: /Rodrigo/ });
    expect(rodrigo).toHaveTextContent("Sem telefone");
    expect(rodrigo).toHaveTextContent("Consentimento retirado");
    expect(screen.getByRole("link", { name: "Clientes" })).toHaveAttribute("aria-current", "page");
    expect(screen.queryByText(/mascarados/)).toBeNull();
  });

  it("pages over what came, back to the first page on a new search", async () => {
    rede(Array.from({ length: 12 }, (_, i) => cliente({ id: `k${i}`, nome: `Cliente ${i + 1}` })));
    await renderEm("/gestao/clientes");
    await screen.findByRole("table", { name: "Clientes" });

    expect(screen.getByText("Mostrando 1 a 10 de 12")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Próxima" }));
    expect(screen.getByText("Mostrando 11 a 12 de 12")).toBeVisible();
    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar cliente" }), "c");
    expect(screen.getByText("Mostrando 1 a 10 de 12")).toBeVisible();
  });

  it("shows what is owed and filters who owes, for who may see the store credit", async () => {
    rede([cliente(), cliente({ id: "k2", nome: "Bruno" })], [...TUDO, "fiado:ver"], {
      "GET /clientes/fiado": json([
        { clienteId: "k2", nome: "Bruno", limiteCentavos: 20000, dividaCentavos: 18000, disponivelCentavos: 2000 },
      ]),
    });
    await renderEm("/gestao/clientes");

    const resumo = await screen.findByRole("region", { name: "Resumo" });
    expect(resumo).toHaveTextContent(/Fiado em aberto.*180,00.*1 cliente/);
    expect(screen.getByRole("row", { name: /Bruno/ })).toHaveTextContent(/Fiado.*180,00/);
    await userEvent.click(screen.getByRole("button", { name: "Com fiado em aberto 1" }));
    expect(screen.queryByRole("row", { name: /Dona Maria/ })).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Todos 2" }));
    expect(screen.getByRole("row", { name: /Dona Maria/ })).toBeVisible();
  });

  it("says when nobody owes, also under the filter", async () => {
    rede([cliente()], [...TUDO, "fiado:ver"], { "GET /clientes/fiado": json([]) });
    await renderEm("/gestao/clientes");

    expect(await screen.findByRole("region", { name: "Resumo" })).toHaveTextContent("Ninguém devendo");
    await userEvent.click(screen.getByRole("button", { name: "Com fiado em aberto 0" }));
    expect(screen.getByText("Mude a busca ou os filtros.")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Limpar filtros" }));
    expect(screen.getByRole("table", { name: "Clientes" })).toBeVisible();
  });

  it("asks nothing about the store credit without fiado:ver", async () => {
    const chamadas = rede();
    await renderEm("/gestao/clientes");
    await screen.findByRole("table", { name: "Clientes" });

    expect(screen.queryByRole("region", { name: "Resumo" })).toBeNull();
    expect(chamadas.some((c) => c.path === "/clientes/fiado")).toBe(false);
  });

  it("draws cards on the phone", async () => {
    largura(390);
    rede();

    await renderEm("/gestao/clientes");

    const lista = await screen.findByRole("list", { name: "Clientes" });
    const maria = within(lista).getByRole("link", { name: /Dona Maria/ });
    expect(maria).toHaveTextContent("(31) 99871-2204 · maria@email.com");
    expect(maria).not.toHaveTextContent("Ativo");
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("shows the contacts as the server masks them and says so", async () => {
    rede([mascarado], ["cliente:ver"]);

    await renderEm("/gestao/clientes");

    const linha = await screen.findByRole("row", { name: /Dona Maria/ });
    expect(linha).toHaveTextContent("***-**04");
    expect(linha).toHaveTextContent("m***@***");
    expect(screen.getByText(/Dados pessoais mascarados para o seu perfil/)).toBeVisible();
  });

  it("searches on the server by what is typed, and says when nothing matches", async () => {
    let n = 0;
    rede([], TUDO, { "GET /clientes": () => json(n++ === 0 ? [cliente()] : []) });
    await renderEm("/gestao/clientes");
    await screen.findByRole("table");

    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar cliente" }), "xyz");

    expect(await screen.findByText("Nada com “xyz”. Tente o nome ou o telefone.")).toBeVisible();
    expect(buscas()).toEqual([null, "xyz"]);

    await userEvent.click(screen.getByRole("button", { name: "Limpar busca" }));
    expect(screen.getByRole("searchbox", { name: "Buscar cliente" })).toHaveValue("");
  });

  it("never says that nothing matches before the server answers the new search", async () => {
    let n = 0;
    rede([], TUDO, {
      "GET /clientes": () => (n++ < 2 ? json(n === 1 ? [cliente()] : []) : new Promise<Response>(() => undefined)),
    });
    await renderEm("/gestao/clientes");
    await screen.findByRole("table");
    const campo = screen.getByRole("searchbox", { name: "Buscar cliente" });
    await userEvent.type(campo, "xy");
    await screen.findByText(/Nada com “xy”/);

    await userEvent.type(campo, "z");
    await vi.waitFor(() => expect(buscas()).toHaveLength(3));

    expect(screen.queryByText(/Nada com/)).toBeNull();
    expect(screen.getByRole("status", { name: "Carregando os clientes" })).toBeVisible();
  });

  it("warns that only the first 50 come back", async () => {
    rede(
      Array.from({ length: 50 }, (_, i) => cliente({ id: `k${i}`, nome: `Cliente ${i}` })),
      [...TUDO, "fiado:ver"],
      { "GET /clientes/fiado": json([]) },
    );

    await renderEm("/gestao/clientes");

    expect(await screen.findByText(/Mostrando os primeiros 50/)).toBeVisible();
    // A list cut at the limit cannot say how many owe: no filter over it.
    await screen.findByRole("region", { name: "Resumo" });
    expect(screen.queryByRole("button", { name: /Com fiado/ })).toBeNull();
  });

  it("shows the skeleton while loading and the empty state for an organization without customers", async () => {
    let soltar: (r: Response) => void = () => undefined;
    rede([], TUDO, {
      "GET /clientes": () =>
        new Promise<Response>((resolve) => {
          soltar = resolve;
        }),
    });

    await renderEm("/gestao/clientes");

    // The same skeleton shows while the permissions load: wait for the list to be asked before answering it.
    await vi.waitFor(() => expect(buscas()).toHaveLength(1));
    expect(screen.getByRole("status", { name: "Carregando os clientes" })).toBeVisible();
    soltar(json([]));
    expect(await screen.findByText(/Nenhum cliente cadastrado/)).toBeVisible();
  });

  it("offers to try again when the list does not load", async () => {
    let n = 0;
    rede([], TUDO, { "GET /clientes": () => (n++ === 0 ? new Response(null, { status: 500 }) : json([cliente()])) });
    await renderEm("/gestao/clientes");

    expect(await screen.findByRole("alert")).toHaveTextContent("Não foi possível carregar os clientes.");
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));

    expect(await screen.findByRole("table")).toBeVisible();
  });

  it("is absent for a caller without cliente:ver, and asks nothing", async () => {
    const chamadas = rede([], ["comanda:ver"]);

    await renderEm("/gestao/clientes");

    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Clientes" })).toBeNull();
    expect(chamadas.some((c) => c.path === "/clientes")).toBe(false);
  });

  it("words a 403 of the list without saying why", async () => {
    rede([], TUDO, { "GET /clientes": new Response(null, { status: 403 }) });

    await renderEm("/gestao/clientes");

    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });
});

describe("clientes: the registration", () => {
  const abrirNovo = async () => {
    await userEvent.click(await screen.findByRole("button", { name: "Novo cliente" }));
    return screen.findByRole("dialog", { name: "Novo cliente" });
  };
  const consentir = (folha: HTMLElement) => userEvent.click(within(folha).getByRole("switch", { name: "Atendimento" }));

  it("is absent without cliente:cadastrar", async () => {
    rede([cliente()], ["cliente:ver"]);

    await renderEm("/gestao/clientes");
    await screen.findByRole("table");

    expect(screen.queryByRole("button", { name: "Novo cliente" })).toBeNull();
  });

  it("does not send without the consent, which starts off", async () => {
    const chamadas = rede();
    await renderEm("/gestao/clientes");
    const folha = await abrirNovo();
    expect(within(folha).getByRole("switch")).not.toBeChecked();
    expect(within(folha).getByRole("group", { name: "O cliente autorizou" })).toBeVisible();
    expect(within(folha).getByRole("switch", { name: "Atendimento" })).toHaveAccessibleDescription(
      "Reserva, fiado, aviso de pedido pronto e contato sobre a conta.",
    );

    await userEvent.type(within(folha).getByLabelText("Nome"), "Ana");
    await userEvent.click(within(folha).getByRole("button", { name: "Criar cliente" }));

    expect(within(folha).getByRole("alert")).toHaveTextContent("O cadastro só segue com o consentimento do cliente.");
    expect(escritas(chamadas)).toEqual([]);
  });

  it("marks the bad fields and sends nothing", async () => {
    const chamadas = rede();
    await renderEm("/gestao/clientes");
    const folha = await abrirNovo();
    await consentir(folha);

    await userEvent.type(within(folha).getByLabelText("Telefone"), "123");
    await userEvent.click(within(folha).getByRole("button", { name: "Criar cliente" }));

    expect(within(folha).getByText("Informe o nome.")).toBeVisible();
    expect(within(folha).getByText("Use DDD e número.")).toBeVisible();
    expect(escritas(chamadas)).toEqual([]);
  });

  it("registers with the consent, closes and says so", async () => {
    const chamadas = rede([cliente()], TUDO, {
      "POST /clientes": jsonDoContrato("post", "/clientes", 201, cliente({ id: "k9", nome: "Ana" })),
    });
    await renderEm("/gestao/clientes");
    const folha = await abrirNovo();

    await userEvent.type(within(folha).getByLabelText("Nome"), "Ana");
    await userEvent.type(within(folha).getByLabelText("Telefone"), "31998124410");
    await consentir(folha);
    await userEvent.click(within(folha).getByRole("button", { name: "Criar cliente" }));

    expect(await screen.findByText("Cliente cadastrado: Ana.")).toBeVisible();
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(escritas(chamadas).map((c) => c.body)).toEqual([
      {
        nome: "Ana",
        telefone: "31998124410",
        email: null,
        documento: null,
        consentimento: { concedido: true, finalidade: "atendimento", versaoDoTexto: "1" },
        confirmarDuplicidade: false,
      },
    ]);
    expect(buscas().length).toBeGreaterThan(1);
  });

  it("warns of a possible duplicate and registers only after the confirmation", async () => {
    let n = 0;
    const chamadas = rede([], TUDO, {
      "POST /clientes": () =>
        n++ === 0
          ? jsonDoContrato("post", "/clientes", 409, { codigo: "possivel-duplicidade", candidatos: [mascarado] })
          : jsonDoContrato("post", "/clientes", 201, cliente({ id: "k9", nome: "Maria Souza" })),
    });
    await renderEm("/gestao/clientes");
    const folha = await abrirNovo();
    await userEvent.type(within(folha).getByLabelText("Nome"), "Maria Souza");
    await userEvent.type(within(folha).getByLabelText("Telefone"), "31998712204");
    await consentir(folha);
    await userEvent.click(within(folha).getByRole("button", { name: "Criar cliente" }));

    const candidatos = await within(folha).findByRole("list", { name: "Cadastros parecidos" });
    expect(candidatos).toHaveTextContent("Dona Maria");
    expect(candidatos).toHaveTextContent("***-**04 · m***@***");
    expect(within(folha).getByLabelText("Nome")).toHaveValue("Maria Souza");

    await userEvent.click(within(folha).getByRole("button", { name: "Cadastrar mesmo assim" }));

    expect(await screen.findByText("Cliente cadastrado: Maria Souza.")).toBeVisible();
    expect(escritas(chamadas).map((c) => (c.body as { confirmarDuplicidade: boolean }).confirmarDuplicidade)).toEqual([
      false,
      true,
    ]);
  });

  it("forgets the confirmation when a field changes", async () => {
    rede([], TUDO, {
      "POST /clientes": jsonDoContrato("post", "/clientes", 409, {
        codigo: "possivel-duplicidade",
        candidatos: [cliente()],
      }),
    });
    await renderEm("/gestao/clientes");
    const folha = await abrirNovo();
    await userEvent.type(within(folha).getByLabelText("Nome"), "Maria");
    await consentir(folha);
    await userEvent.click(within(folha).getByRole("button", { name: "Criar cliente" }));
    await within(folha).findByRole("button", { name: "Cadastrar mesmo assim" });

    await userEvent.type(within(folha).getByLabelText("Telefone"), "3");

    expect(within(folha).queryByRole("list", { name: "Cadastros parecidos" })).toBeNull();
    expect(within(folha).getByRole("button", { name: "Criar cliente" })).toBeEnabled();
  });

  it("opens the record that already exists instead of creating another", async () => {
    rede([], TUDO, {
      "POST /clientes": jsonDoContrato("post", "/clientes", 409, {
        codigo: "possivel-duplicidade",
        candidatos: [cliente()],
      }),
    });
    const { router } = await renderEm("/gestao/clientes");
    const folha = await abrirNovo();
    await userEvent.type(within(folha).getByLabelText("Nome"), "Maria");
    await consentir(folha);
    await userEvent.click(within(folha).getByRole("button", { name: "Criar cliente" }));

    await userEvent.click(await within(folha).findByRole("button", { name: "Abrir cadastro de Dona Maria" }));

    expect(await screen.findByRole("dialog", { name: "Dona Maria" })).toBeVisible();
    expect(screen.queryByRole("dialog", { name: "Novo cliente" })).toBeNull();
    expect(router.state.location.search).toEqual({ cliente: "k1" });
  });

  it("keeps what was typed when the server refuses or the connection drops", async () => {
    let n = 0;
    rede([], TUDO, {
      "POST /clientes": () => {
        if (n++ === 0) {
          return new Response(null, { status: 403 });
        }

        throw new TypeError("offline");
      },
    });
    await renderEm("/gestao/clientes");
    const folha = await abrirNovo();
    await userEvent.type(within(folha).getByLabelText("Nome"), "Ana");
    await consentir(folha);

    await userEvent.click(within(folha).getByRole("button", { name: "Criar cliente" }));
    expect(await within(folha).findByText("Você não tem permissão para isso.")).toBeVisible();

    await userEvent.click(within(folha).getByRole("button", { name: "Criar cliente" }));
    expect(await within(folha).findByText("Sem conexão. Tente de novo.")).toBeVisible();
    expect(within(folha).getByLabelText("Nome")).toHaveValue("Ana");
  });
});

describe("clientes: the record", () => {
  const abrir = async (caminho = "/gestao/clientes?cliente=k1") => {
    const render = await renderEm(caminho);
    return { ...render, ficha: await screen.findByRole("dialog", { name: "Dona Maria" }) };
  };

  it("opens from the list, keeps the id in the address and closes back to the list", async () => {
    rede();
    const { router } = await renderEm("/gestao/clientes");

    await userEvent.click(await screen.findByRole("link", { name: "Dona Maria" }));
    const ficha = await screen.findByRole("dialog", { name: "Dona Maria" });
    expect(router.state.location.search).toEqual({ cliente: "k1" });
    expect(ficha).toHaveTextContent("Cliente desde 20/11/2026");

    await userEvent.keyboard("{Escape}");

    await vi.waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(router.state.location.search).toEqual({});
  });

  it("is the record window from 500px, and keeps what was typed when the tab changes", async () => {
    rede();
    const { ficha } = await abrir();
    expect(ficha).toHaveAttribute("data-size", "ficha");
    expect(within(ficha).getByRole("button", { name: "Fechar" })).toBeVisible();
    await userEvent.type(within(ficha).getByLabelText("Nome"), " Souza");

    await aba(ficha, "Privacidade");
    expect(within(ficha).queryByRole("textbox")).toBeNull();
    await aba(ficha, "Cadastro");

    expect(within(ficha).getByLabelText("Nome")).toHaveValue("Dona Maria Souza");
  });

  it("opens from anywhere in the row of the table", async () => {
    rede();
    const { router } = await renderEm("/gestao/clientes");

    // The name stays in the tab order: the row alone would not tell a screen reader that it opens anything.
    expect(await screen.findByRole("link", { name: "Dona Maria" })).not.toHaveAttribute("tabindex");
    await userEvent.click(screen.getByRole("cell", { name: /maria@email\.com/ }));

    await screen.findByRole("dialog", { name: "Dona Maria" });
    expect(router.state.location.search).toEqual({ cliente: "k1" });
  });

  it("says when the customer of the address does not exist", async () => {
    rede([], TUDO, {
      "GET /clientes/:id": jsonDoContrato("get", "/clientes/{clienteId}", 404, { codigo: "nao-encontrado" }),
    });

    await renderEm("/gestao/clientes?cliente=sumiu");

    expect(await screen.findByText("Cliente não encontrado.")).toBeVisible();
  });

  it("saves the name and the contacts", async () => {
    const chamadas = rede([cliente()], TUDO, {
      "PUT /clientes/k1": jsonDoContrato("put", "/clientes/{clienteId}", 200, cliente({ email: null })),
    });
    const { ficha } = await abrir();

    await userEvent.clear(within(ficha).getByLabelText("E-mail"));
    await userEvent.click(within(ficha).getByRole("button", { name: "Salvar cadastro" }));

    expect(await within(ficha).findByText("Cadastro salvo.")).toBeVisible();
    expect(escritas(chamadas).map((c) => c.body)).toEqual([
      { nome: "Dona Maria", telefone: "(31) 99871-2204", email: null, documento: null, confirmarDuplicidade: false },
    ]);
  });

  it("asks for the confirmation of a duplicate when editing too", async () => {
    let n = 0;
    const chamadas = rede([cliente()], TUDO, {
      "PUT /clientes/k1": () =>
        n++ === 0
          ? jsonDoContrato("put", "/clientes/{clienteId}", 409, {
              codigo: "possivel-duplicidade",
              candidatos: [cliente({ id: "k2", nome: "Maria Souza" })],
            })
          : jsonDoContrato("put", "/clientes/{clienteId}", 200, cliente()),
    });
    const { ficha } = await abrir();

    await userEvent.click(within(ficha).getByRole("button", { name: "Salvar cadastro" }));
    expect(await within(ficha).findByRole("list", { name: "Cadastros parecidos" })).toHaveTextContent("Maria Souza");
    await userEvent.click(within(ficha).getByRole("button", { name: "Salvar mesmo assim" }));

    expect(await within(ficha).findByText("Cadastro salvo.")).toBeVisible();
    expect(escritas(chamadas).map((c) => (c.body as { confirmarDuplicidade: boolean }).confirmarDuplicidade)).toEqual([
      false,
      true,
    ]);
  });

  it("only reads a masked record, even for who may edit: saving would overwrite what cannot be seen", async () => {
    rede([mascarado], ["cliente:ver", "cliente:editar"]);
    const { ficha } = await abrir();

    expect(ficha).toHaveTextContent("***-**04");
    expect(ficha).toHaveTextContent(/não pode ser alterado por quem vê os dados mascarados/);
    expect(within(ficha).queryByRole("textbox")).toBeNull();
    expect(within(ficha).queryByRole("button", { name: "Salvar cadastro" })).toBeNull();
    await aba(ficha, "Privacidade");
    expect(within(ficha).getByRole("switch", { name: "Atendimento" })).toBeEnabled();
    expect(within(ficha).queryByRole("button", { name: "Anonimizar cliente" })).toBeNull();
  });

  it("only reads without cliente:editar", async () => {
    rede([cliente()], ["cliente:ver", "cliente:ver-dados-pessoais"]);
    const { ficha } = await abrir();

    expect(ficha).toHaveTextContent("(31) 99871-2204");
    expect(within(ficha).queryByRole("textbox")).toBeNull();
    await aba(ficha, "Privacidade");
    expect(within(ficha).getByRole("switch", { name: "Atendimento" })).toBeChecked();
    expect(within(ficha).getByRole("switch", { name: "Atendimento" })).toBeDisabled();
    expect(ficha).toHaveTextContent("Consentiu em 20/11/2026");
  });

  it("revokes the consent only after the confirmation, and then the record is read only", async () => {
    const revogado = cliente({
      consentimento: { ...cliente().consentimento, revogadoEm: "2026-11-27T12:00:00Z" },
    });
    let atual = cliente();
    const chamadas = rede([], TUDO, {
      "GET /clientes/:id": () => json(atual),
      "POST /clientes/k1/revogar-consentimento": () => {
        atual = revogado;
        return jsonDoContrato("post", "/clientes/{clienteId}/revogar-consentimento", 200, revogado);
      },
    });
    const { ficha } = await abrir();

    const janela = await pedir(ficha, "Atendimento", "Retirar o consentimento de Dona Maria");
    expect(escritas(chamadas)).toEqual([]);
    expect(janela).toHaveTextContent(/Não há como registrar de novo por aqui/);
    await userEvent.click(within(janela).getByRole("button", { name: "Confirmar retirada" }));

    expect(await within(ficha).findByText("Consentimento retirado em 27/11/2026.")).toBeVisible();
    expect(within(ficha).queryByRole("textbox")).toBeNull();
    // Off, and there is no way to record it again here.
    expect(within(ficha).getByRole("switch", { name: "Atendimento" })).not.toBeChecked();
    expect(within(ficha).getByRole("switch", { name: "Atendimento" })).toBeDisabled();
    expect(within(ficha).getByRole("button", { name: "Anonimizar cliente" })).toBeVisible();
  });

  it("anonymizes only after the confirmation", async () => {
    const apagado = cliente({
      nome: "Cliente anonimizado",
      telefone: null,
      email: null,
      estado: "anonimizado",
      consentimento: { ...cliente().consentimento, revogadoEm: "2026-11-27T12:00:00Z" },
    });
    let atual = cliente();
    const chamadas = rede([], TUDO, {
      "GET /clientes/:id": () => json(atual),
      "POST /clientes/k1/anonimizar": () => {
        atual = apagado;
        return jsonDoContrato("post", "/clientes/{clienteId}/anonimizar", 200, apagado);
      },
    });
    const { ficha } = await abrir();

    const primeira = await pedir(ficha, "Anonimizar cliente", "Anonimizar Dona Maria");
    await userEvent.click(within(primeira).getByRole("button", { name: "Cancelar" }));
    expect(escritas(chamadas)).toEqual([]);
    await vi.waitFor(() => expect(within(ficha).getByRole("button", { name: "Anonimizar cliente" })).toHaveFocus());
    const janela = await pedir(ficha, "Anonimizar cliente", "Anonimizar Dona Maria");
    expect(janela).toHaveTextContent(/não voltam/);
    const confirmar = within(janela).getByRole("button", { name: "Confirmar anonimização" });
    expect(confirmar).toHaveAttribute("data-variant", "danger");
    expect(janela).toHaveAttribute("data-dialogo", "true");
    await userEvent.click(confirmar);

    const depois = await screen.findByRole("dialog", { name: "Cliente anonimizado" });
    expect(depois).toHaveTextContent("Cadastro anonimizado: não se edita.");
    expect(within(depois).queryByRole("button", { name: "Anonimizar cliente" })).toBeNull();
    expect(within(depois).queryByRole("textbox")).toBeNull();
  });

  it("words the refusal of the anonymization and keeps the record", async () => {
    rede([cliente()], TUDO, { "POST /clientes/k1/anonimizar": new Response(null, { status: 403 }) });
    const { ficha } = await abrir();

    const janela = await pedir(ficha, "Anonimizar cliente", "Anonimizar Dona Maria");
    await userEvent.click(within(janela).getByRole("button", { name: "Confirmar anonimização" }));

    expect(await within(ficha).findByRole("alert")).toHaveTextContent("Você não tem permissão para isso.");
  });

  it("says that the debt comes first when the customer owes, and keeps the record", async () => {
    rede([cliente()], TUDO, {
      "POST /clientes/k1/anonimizar": json(
        { codigo: "fiado-em-aberto", mensagem: "Quite o fiado antes de anonimizar." },
        { status: 409 },
      ),
    });
    const { ficha } = await abrir();

    const janela = await pedir(ficha, "Anonimizar cliente", "Anonimizar Dona Maria");
    await userEvent.click(within(janela).getByRole("button", { name: "Confirmar anonimização" }));

    expect(await within(ficha).findByRole("alert")).toHaveTextContent("Quite o fiado antes de anonimizar.");
    expect(within(ficha).getByRole("button", { name: "Anonimizar cliente" })).toBeEnabled();
  });
});

describe("clientes: the optional link to a comanda", () => {
  const comanda = (n: number, extra: Record<string, unknown> = {}) => ({
    id: `c${n}`,
    unidadeId: "u1",
    numero: n,
    numeroTexto: `#${n}`,
    identificacao: `Balcão ${n}`,
    mesaId: null,
    canal: "salao",
    garcomId: "g1",
    pessoas: null,
    estado: "aberta",
    taxaServicoPercentual: 10,
    taxaServicoRemovida: false,
    versao: 3,
    abertaEm: "2026-11-27T20:00:00Z",
    observacao: null,
    clienteId: null as string | null,
    ...extra,
  });
  const comComandas = (
    comandas: unknown[],
    extra: Parameters<typeof stubRede>[0] = {},
    permissoes = TUDO,
    c = cliente(),
  ) => rede([c], permissoes, { "GET /comandas": json(comandas), ...extra });

  it("links an open comanda with its version", async () => {
    const chamadas = comComandas([comanda(7)], { "PUT /comandas/c7/cliente": json(comanda(7, { clienteId: "k1" })) });
    await renderEm("/gestao/clientes?cliente=k1");

    await userEvent.click(within(await secaoDeComandas()).getByRole("button", { name: "Vincular Balcão 7 #7" }));

    expect(await screen.findByText("Cliente vinculado à comanda #7.")).toBeVisible();
    expect(escritas(chamadas).map((c) => c.body)).toEqual([{ versao: 3, clienteId: "k1" }]);
  });

  it("unlinks the one that is linked and says when another customer would be replaced", async () => {
    const chamadas = comComandas([comanda(7, { clienteId: "k1" }), comanda(8, { clienteId: "outro" })], {
      "PUT /comandas/c7/cliente": json(comanda(7)),
    });
    await renderEm("/gestao/clientes?cliente=k1");
    const lista = await secaoDeComandas();
    expect(within(lista).getByRole("button", { name: "Substituir cliente Balcão 8 #8" })).toBeVisible();
    expect(lista).toHaveTextContent("Com outro cliente");

    await userEvent.click(within(lista).getByRole("button", { name: "Desvincular Balcão 7 #7" }));

    expect(await screen.findByText("Cliente desvinculado da comanda #7.")).toBeVisible();
    expect(escritas(chamadas).map((c) => c.body)).toEqual([{ versao: 3, clienteId: null }]);
  });

  it("warns of a comanda changed on another device and reloads it", async () => {
    // The phone has no side menu, which reads the comandas on its own.
    largura(390);
    let leituras = 0;
    comComandas([], {
      "GET /comandas": () => json([comanda(7, { versao: ++leituras })]),
      "PUT /comandas/c7/cliente": jsonDoContrato("put", "/comandas/{comandaId}/cliente", 409, {
        codigo: "versao-desatualizada",
        versaoAtual: 2,
      }),
    });
    await renderEm("/gestao/clientes?cliente=k1");

    await userEvent.click(within(await secaoDeComandas()).getByRole("button", { name: "Vincular Balcão 7 #7" }));

    expect(await screen.findByText("Esta comanda foi alterada. Confira e tente de novo.")).toBeVisible();
    await vi.waitFor(() => expect(leituras).toBe(2));
  });

  it.each([
    ["without cliente:vincular", ["cliente:ver", "comanda:ver"]],
    ["without comanda:ver", ["cliente:ver", "cliente:vincular"]],
  ])("is absent %s", async (_nome, permissoes) => {
    // The phone has no side menu, which reads the comandas on its own.
    largura(390);
    const chamadas = comComandas([comanda(7)], {}, permissoes);
    await renderEm("/gestao/clientes?cliente=k1");
    await screen.findByRole("dialog", { name: "Dona Maria" });
    await screen.findByRole("tab", { name: "Privacidade" });

    expect(screen.queryByRole("tab", { name: "Comandas" })).toBeNull();
    expect(chamadas.some((c) => c.path === "/comandas")).toBe(false);
  });

  it("only offers to unlink a customer who revoked the consent", async () => {
    comComandas(
      [comanda(7, { clienteId: "k1" }), comanda(8)],
      {},
      TUDO,
      cliente({ consentimento: { ...cliente().consentimento, revogadoEm: "2026-11-27T12:00:00Z" } }),
    );
    await renderEm("/gestao/clientes?cliente=k1");

    const lista = await secaoDeComandas();

    expect(within(lista).getAllByRole("listitem")).toHaveLength(1);
    expect(within(lista).getByRole("button", { name: "Desvincular Balcão 7 #7" })).toBeVisible();
  });

  it("says when there is no open comanda", async () => {
    comComandas([]);
    await renderEm("/gestao/clientes?cliente=k1");
    await userEvent.click(await screen.findByRole("tab", { name: "Comandas" }));

    expect(await screen.findByText("Nenhuma comanda aberta para vincular.")).toBeVisible();
  });
});
