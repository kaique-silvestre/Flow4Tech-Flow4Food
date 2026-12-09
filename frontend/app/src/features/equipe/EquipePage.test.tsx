import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Colaborador = components["schemas"]["ColaboradorDto"];
type Comissao = components["schemas"]["ComissaoDto"];

const CENTRO = "0197e2e0-0000-7000-8000-0000000000a1";
const PRAIA = "0197e2e0-0000-7000-8000-0000000000a2";
const VER = [...TODAS_AS_PERMISSOES, "equipe:ver"];
const GERENCIAR = [...VER, "equipe:gerenciar"];
const TUDO = [...GERENCIAR, "comissao:configurar"];

const colab = (id: string, nome: string, extra: Partial<Colaborador> = {}): Colaborador => ({
  id,
  nome,
  funcao: "garcom",
  telefone: null,
  usuarioId: null,
  comissaoExcecaoPercentual: null,
  ativo: true,
  versao: 1,
  unidadeIds: [CENTRO],
  ...extra,
});

const rafael = colab("c1", "Rafael Souza", { usuarioId: "0197e2e0-0000-7000-8000-0000000000b1" });
const carlos = colab("c2", "Carlos Mendes", { comissaoExcecaoPercentual: 6 });
const paula = colab("c3", "Paula Nunes", { funcao: "caixa" });
const diego = colab("c4", "Diego Alves", { ativo: false });

const regraBase = { percentual: 5, incluirTaxaDeServico: false, abaterDescontos: false, travadaPelaOrganizacao: false };
const comissao = (extra: Partial<Comissao> = {}): Comissao => ({
  vigente: regraBase,
  daOrganizacao: regraBase,
  excecoes: [{ colaboradorId: "c2", nome: "Carlos Mendes", percentual: 6, ativo: true }],
  ...extra,
});

type Stubs = Parameters<typeof stubRede>[0];
const base = (extra: Stubs = {}, permissoes = TUDO): Stubs => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /unidades": jsonDoContrato("get", "/unidades", 200, [
    { id: CENTRO, nome: "Unidade Centro" },
    { id: PRAIA, nome: "Unidade Praia" },
  ]),
  "GET /equipe/colaboradores": jsonDoContrato("get", "/equipe/colaboradores", 200, [rafael, carlos, paula, diego]),
  "GET /equipe/comissao": jsonDoContrato("get", "/equipe/comissao", 200, comissao()),
  ...extra,
});

const linha = async (nome: string) => {
  const tabela = await screen.findByRole("table", { name: "Colaboradores" });
  const achada = within(tabela)
    .getAllByRole("row")
    .find((tr) => tr.querySelector("strong")?.textContent === nome);
  if (!achada) {
    throw new Error(`sem linha ${nome}`);
  }

  return within(achada);
};

describe("colaboradores", () => {
  it("lists the active people with role, unit, access and commission, hiding the inactive ones until asked", async () => {
    stubRede(base());
    await renderEm("/gestao/equipe");

    const r = await linha("Rafael Souza");
    expect(r.getByText("Garçom")).toBeVisible();
    expect(await r.findByText("Unidade Centro")).toBeVisible();
    expect(r.getByText("Com acesso ao sistema")).toBeVisible();
    expect(r.getByText("Regra padrão (5%)")).toBeVisible();
    expect((await linha("Carlos Mendes")).getByText("6% próprio")).toBeVisible();
    const p = await linha("Paula Nunes");
    expect(p.getByText("Sem acesso ao sistema")).toBeVisible();
    expect(p.getByText("Não comissiona")).toBeVisible();
    expect(screen.queryByText("Diego Alves")).toBeNull();

    await userEvent.click(screen.getByRole("button", { name: "Inativos" }));
    expect(screen.getByText("Diego Alves")).toBeVisible();
    expect(screen.queryByText("Rafael Souza")).toBeNull();
  });

  it("searches by name or role", async () => {
    stubRede(base());
    await renderEm("/gestao/equipe");
    await linha("Rafael Souza");
    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar colaborador" }), "caixa");
    expect(screen.queryByText("Rafael Souza")).toBeNull();
    expect(screen.getByText("Paula Nunes")).toBeVisible();
    await userEvent.clear(screen.getByRole("searchbox", { name: "Buscar colaborador" }));
    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar colaborador" }), "zzz");
    expect(await screen.findByText(/Nenhum colaborador encontrado/)).toBeVisible();
  });

  it("shows cards and no indicators on the phone", async () => {
    vi.stubGlobal("innerWidth", 390);
    stubRede(base());
    await renderEm("/gestao/equipe");
    const lista = await screen.findByRole("list", { name: "Colaboradores" });
    expect(within(lista).getAllByRole("listitem")).toHaveLength(3);
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.queryByRole("region", { name: "Resumo" })).toBeNull();
  });

  it("creates a collaborator in the active unit and reads the list again", async () => {
    const lista = vi.fn(() => jsonDoContrato("get", "/equipe/colaboradores", 200, [rafael]));
    const chamadas = stubRede(
      base({
        "GET /equipe/colaboradores": lista,
        "POST /equipe/colaboradores": jsonDoContrato("post", "/equipe/colaboradores", 201, colab("c9", "Ana Luz")),
      }),
    );
    await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("button", { name: "Novo colaborador" }));
    const janela = await screen.findByRole("dialog", { name: "Novo colaborador" });
    expect(within(janela).getByRole("checkbox", { name: "Unidade Centro" })).toBeChecked();
    await userEvent.type(within(janela).getByRole("textbox", { name: "Nome" }), "Ana Luz");
    await userEvent.selectOptions(within(janela).getByRole("combobox", { name: "Função" }), "caixa");
    await userEvent.click(within(janela).getByRole("button", { name: "Criar colaborador" }));

    await waitFor(() => expect(chamadas.find((c) => c.method === "POST")).toBeDefined());
    expect(chamadas.find((c) => c.path === "/equipe/colaboradores" && c.method === "POST")?.body).toMatchObject({
      nome: "Ana Luz",
      funcao: "caixa",
      telefone: null,
      unidadeIds: [CENTRO],
      ativo: true,
    });
    expect(await screen.findByText("“Ana Luz” cadastrado.")).toBeVisible();
    await waitFor(() => expect(lista).toHaveBeenCalledTimes(2));
  });

  it("asks for a name and a unit before sending", async () => {
    const chamadas = stubRede(base());
    await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("button", { name: "Novo colaborador" }));
    const janela = await screen.findByRole("dialog", { name: "Novo colaborador" });
    await userEvent.click(within(janela).getByRole("checkbox", { name: "Unidade Centro" }));
    await userEvent.click(within(janela).getByRole("button", { name: "Criar colaborador" }));
    expect(await within(janela).findByText("Informe o nome, com 2 a 80 letras.")).toBeVisible();
    expect(within(janela).getByText("Escolha ao menos uma unidade.")).toBeVisible();
    expect(chamadas.some((c) => c.path === "/equipe/colaboradores" && c.method === "POST")).toBe(false);
  });

  it("deactivates one with the version it read and keeps the account link", async () => {
    const chamadas = stubRede(
      base({
        "PUT /equipe/colaboradores/:id": jsonDoContrato(
          "put",
          "/equipe/colaboradores/{id}",
          200,
          colab("c1", "Rafael Souza", { ativo: false }),
        ),
      }),
    );
    await renderEm("/gestao/equipe");
    await userEvent.click((await linha("Rafael Souza")).getByRole("cell", { name: "Garçom" }));
    const janela = await screen.findByRole("dialog", { name: "Rafael Souza" });
    await userEvent.click(within(janela).getByRole("switch", { name: "Ativo" }));
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar" }));

    await waitFor(() => expect(chamadas.find((c) => c.method === "PUT")).toBeDefined());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({
      ativo: false,
      versao: 1,
      usuarioId: "0197e2e0-0000-7000-8000-0000000000b1",
    });
    expect(await screen.findByText("“Rafael Souza” salvo.")).toBeVisible();
  });

  it("words a name already in use and keeps the window open", async () => {
    stubRede(
      base({
        "POST /equipe/colaboradores": json({ codigo: "nome-em-uso" }, { status: 409 }),
      }),
    );
    await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("button", { name: "Novo colaborador" }));
    const janela = await screen.findByRole("dialog", { name: "Novo colaborador" });
    await userEvent.type(within(janela).getByRole("textbox", { name: "Nome" }), "Rafael Souza");
    await userEvent.click(within(janela).getByRole("button", { name: "Criar colaborador" }));
    expect(await within(janela).findByText("Já existe um colaborador com este nome.")).toBeVisible();
  });

  it("only reads without equipe:gerenciar: no create button and no save", async () => {
    stubRede(base({}, VER));
    await renderEm("/gestao/equipe");
    await linha("Rafael Souza");
    expect(screen.queryByRole("button", { name: "Novo colaborador" })).toBeNull();
    expect(screen.getByText("Você só consulta a equipe.")).toBeVisible();
    expect(screen.queryByRole("tab", { name: "Regra de comissão" })).toBeNull();
    await userEvent.click((await linha("Rafael Souza")).getByRole("cell", { name: "Garçom" }));
    const janela = await screen.findByRole("dialog", { name: "Rafael Souza" });
    expect(within(janela).queryByRole("button", { name: "Salvar" })).toBeNull();
  });

  it("says no permission to who sees neither section", async () => {
    stubRede(base({}, TODAS_AS_PERMISSOES));
    await renderEm("/gestao/equipe");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });

  it("offers a retry when the list does not load", async () => {
    stubRede(base({ "GET /equipe/colaboradores": json({}, { status: 500 }) }));
    await renderEm("/gestao/equipe");
    expect(await screen.findByText("Não foi possível carregar os colaboradores.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("shows the empty state with the create button", async () => {
    stubRede(base({ "GET /equipe/colaboradores": jsonDoContrato("get", "/equipe/colaboradores", 200, []) }));
    await renderEm("/gestao/equipe");
    expect(await screen.findByText("Nenhum colaborador ainda.")).toBeVisible();
  });
});

describe("regra de comissão", () => {
  const abrirRegra = async () => {
    await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("tab", { name: "Regra de comissão" }));
  };

  it("saves the organization layer with the base and the lock", async () => {
    const chamadas = stubRede(base({ "PUT /equipe/comissao": new Response(null, { status: 204 }) }));
    await abrirRegra();
    const campo = (await screen.findAllByRole("textbox", { name: "Percentual (%)" }))[0] as HTMLElement;
    await userEvent.clear(campo);
    await userEvent.type(campo, "7,5");
    await userEvent.click(screen.getByRole("checkbox", { name: /Incluir a taxa de serviço na base/ }));
    await userEvent.click(screen.getByRole("switch", { name: "Travar para as unidades" }));
    await userEvent.click(screen.getByRole("button", { name: "Salvar regra" }));

    expect(await screen.findByText("Regra da organização salva.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      camada: "organizacao",
      percentual: 7.5,
      incluirTaxaDeServico: true,
      abaterDescontos: false,
      travado: true,
    });
  });

  it("refuses a percentage out of range without calling the server", async () => {
    const chamadas = stubRede(base());
    await abrirRegra();
    const campo = (await screen.findAllByRole("textbox", { name: "Percentual (%)" }))[0] as HTMLElement;
    await userEvent.clear(campo);
    await userEvent.type(campo, "101");
    await userEvent.click(screen.getByRole("button", { name: "Salvar regra" }));
    expect(await screen.findByText(/de 0 a 100/)).toBeVisible();
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);
  });

  it("sends the unit layer with blanks as inheriting", async () => {
    const chamadas = stubRede(base({ "PUT /equipe/comissao": new Response(null, { status: 204 }) }));
    await abrirRegra();
    await userEvent.type(await screen.findByRole("textbox", { name: "Percentual da unidade (%)" }), "8");
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Abater os descontos da base" }), "sim");
    await userEvent.click(screen.getByRole("button", { name: "Salvar nesta unidade" }));
    expect(await screen.findByText("Regra da unidade salva.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      camada: "unidade",
      percentual: 8,
      incluirTaxaDeServico: null,
      abaterDescontos: true,
    });
  });

  it("blocks the unit form when the organization locked the rule", async () => {
    stubRede(
      base({
        "GET /equipe/comissao": jsonDoContrato(
          "get",
          "/equipe/comissao",
          200,
          comissao({
            vigente: { ...regraBase, travadaPelaOrganizacao: true },
            daOrganizacao: { ...regraBase, travadaPelaOrganizacao: true },
          }),
        ),
      }),
    );
    await abrirRegra();
    expect(await screen.findByText("Travada pela organização")).toBeVisible();
    expect(screen.getByRole("textbox", { name: "Percentual da unidade (%)" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Salvar nesta unidade" })).toBeDisabled();
  });

  it("lists the waiters with their own percentage and removes one", async () => {
    const chamadas = stubRede(base({ "PUT /equipe/colaboradores/:id/comissao": json(carlos) }));
    await abrirRegra();
    const lista = await screen.findByRole("list", { name: "Garçons com percentual próprio" });
    expect(within(lista).getByText("6%")).toBeVisible();
    await userEvent.click(within(lista).getByRole("button", { name: "Remover o percentual próprio de Carlos Mendes" }));
    expect(await screen.findByText("Percentual próprio removido.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.path).toBe("/equipe/colaboradores/c2/comissao");
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ percentual: null });
  });

  it("adds an exception for a waiter that has none", async () => {
    const chamadas = stubRede(base({ "PUT /equipe/colaboradores/:id/comissao": json(rafael) }));
    await abrirRegra();
    await userEvent.selectOptions(await screen.findByRole("combobox", { name: "Garçom" }), "c1");
    const campos = screen.getAllByRole("textbox", { name: "Percentual (%)" });
    await userEvent.type(campos[campos.length - 1] as HTMLElement, "4,5");
    await userEvent.click(screen.getByRole("button", { name: "Definir" }));
    expect(await screen.findByText("Percentual próprio salvo.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ percentual: 4.5 });
  });

  it("says the lock when the unit tries to change a locked rule", async () => {
    stubRede(base({ "PUT /equipe/comissao": json({ codigo: "travada" }, { status: 409 }) }));
    await abrirRegra();
    await userEvent.type(await screen.findByRole("textbox", { name: "Percentual da unidade (%)" }), "8");
    await userEvent.click(screen.getByRole("button", { name: "Salvar nesta unidade" }));
    expect(await screen.findByText(/travou esta regra/)).toBeVisible();
  });
});
