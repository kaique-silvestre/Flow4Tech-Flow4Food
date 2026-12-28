import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  json,
  jsonDoContrato,
  renderEm,
  sessaoJson,
  stubRede,
  TODAS_AS_FUNCIONALIDADES,
  TODAS_AS_PERMISSOES,
} from "../../test-utils";
import type { ChaveDeIa, Configuracao } from "./dados";

afterEach(() => {
  vi.unstubAllGlobals();
});

const TELA = "/gestao/agenda/assistente";
const CHAVE = "chave-inventada-do-teste-9876";
const chave = (extra: Partial<ChaveDeIa> = {}): ChaveDeIa => ({
  provedor: "anthropic",
  final: "9876",
  modelo: "modelo-a",
  modeloNome: "Modelo A",
  aceitoEm: "2026-12-28T12:00:00Z",
  aceitarDeNovo: false,
  ...extra,
});
const configuracao = (extra: Partial<Configuracao> = {}): Configuracao => ({
  disponivel: true,
  avisoVersao: 1,
  provedores: [{ id: "anthropic", nome: "Anthropic", aviso: ["As perguntas vão para a Anthropic."] }],
  daOrganizacao: null,
  daUnidade: null,
  unidadeSemIa: false,
  ...extra,
});
const modelos = () =>
  jsonDoContrato("post", "/assistente/chave/testar", 200, {
    modelos: [
      { id: "modelo-a", nome: "Modelo A" },
      { id: "modelo-b", nome: "Modelo B" },
    ],
  });
const base = (dados: Configuracao = configuracao(), extra: Parameters<typeof stubRede>[0] = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/contexto": json({ organizacao: "Bar A", unidade: "Praia", usuario: "Dono" }),
  "GET /sessao/permissoes": json({
    permissoes: [...TODAS_AS_PERMISSOES, "organizacao:configurar", "ia:configurar-chave"],
  }),
  "GET /funcionalidades": json({ ligadas: [...TODAS_AS_FUNCIONALIDADES, "assistente"] }),
  "GET /configuracoes": retencao("90"),
  "GET /assistente/configuracao": jsonDoContrato("get", "/assistente/configuracao", 200, dados),
  ...extra,
});
const retencao = (valor: string) =>
  jsonDoContrato("get", "/configuracoes", 200, [
    {
      chave: "assistente.retencao-dias",
      tipo: "Inteiro",
      descricao: "",
      camadas: ["organizacao", "unidade"],
      exigeVigencia: false,
      padrao: "90",
      valor,
      origem: "padrao",
      travadaPelaOrganizacao: false,
      valorDaOrganizacao: null,
      valorDaUnidade: null,
    },
  ]);
const vazio = () => new Response(null, { status: 204 });

describe("assistente de IA", () => {
  it("lets who sets the options of the house choose for how long the conversations are kept", async () => {
    const usuario = userEvent.setup();
    const chamadas = stubRede(base(configuracao(), { "PUT /configuracoes/assistente.retencao-dias": vazio() }));
    await renderEm(TELA);

    const prazo = await screen.findByRole("combobox", { name: "Guardar por" });
    expect(prazo).toHaveValue("90");
    await usuario.selectOptions(prazo, "30 dias");
    await waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
        camada: "organizacao",
        valor: "30",
        travado: false,
        vigenteAPartirDe: null,
        motivo: null,
      }),
    );
  });

  it("lets the owner choose what the AI may look at, one subject at a time", async () => {
    const usuario = userEvent.setup();
    let ligada = true;
    const chamadas = stubRede(
      base(configuracao(), {
        "GET /sessao/permissoes": json({
          permissoes: [...TODAS_AS_PERMISSOES, "ia:configurar-chave", "ia:configurar-dados"],
        }),
        "GET /assistente/dados": () =>
          jsonDoContrato("get", "/assistente/dados", 200, [
            { id: "vendas", ligada: true },
            { id: "financeiro", ligada },
          ]),
        "PUT /assistente/dados/financeiro": () => {
          ligada = false;
          return vazio();
        },
      }),
    );
    await renderEm(TELA);

    const contas = await screen.findByRole("switch", { name: "Contas e resultado (DRE)" });
    expect(contas).toBeChecked();
    await usuario.click(contas);
    await waitFor(() => expect(contas).not.toBeChecked());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ ligada: false });
    expect(screen.getByRole("switch", { name: "Vendas e comandas" })).toBeChecked();
  });

  it("does not show the choice of data to who may only set the key", async () => {
    const chamadas = stubRede(base());
    await renderEm(TELA);

    await screen.findByRole("button", { name: "Cadastrar chave" });
    expect(screen.queryByText("O que a IA pode consultar")).toBeNull();
    expect(chamadas.some((c) => c.path === "/assistente/dados")).toBe(false);
  });

  it("tests the key first, then asks for the model and the notice, and only then saves", async () => {
    const usuario = userEvent.setup();
    const chamadas = stubRede(
      base(configuracao(), { "POST /assistente/chave/testar": modelos(), "PUT /assistente/chave": vazio() }),
    );
    await renderEm(TELA);

    await usuario.click(await screen.findByRole("button", { name: "Cadastrar chave" }));
    const janela = await screen.findByRole("dialog", { name: "Cadastrar chave" });
    expect(within(janela).queryByRole("combobox", { name: "Modelo" })).toBeNull();
    await usuario.click(within(janela).getByRole("button", { name: "Testar chave" }));
    expect(within(janela).getByText("Cole a chave para testar.")).toBeVisible();

    const campo = within(janela).getByLabelText("Chave da Anthropic");
    expect(campo).toHaveAttribute("type", "password");
    await usuario.type(campo, ` ${CHAVE} `);
    await usuario.click(within(janela).getByRole("button", { name: "Testar chave" }));
    const modelo = await within(janela).findByRole("combobox", { name: "Modelo" });
    expect(within(janela).getByText("As perguntas vão para a Anthropic.")).toBeVisible();

    await usuario.click(within(janela).getByRole("button", { name: "Salvar" }));
    expect(within(janela).getByText("Escolha um modelo.")).toBeVisible();
    expect(within(janela).getByText("Para ligar, leia e aceite o aviso.")).toBeVisible();
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);

    await usuario.selectOptions(modelo, "modelo-b");
    await usuario.click(within(janela).getByRole("checkbox", { name: /Li e aceito/ }));
    await usuario.click(within(janela).getByRole("button", { name: "Salvar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.find((c) => c.path === "/assistente/chave/testar")?.body).toEqual({
      camada: "organizacao",
      provedor: "anthropic",
      chave: CHAVE,
    });
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      camada: "organizacao",
      provedor: "anthropic",
      chave: CHAVE,
      modelo: "modelo-b",
      avisoVersao: 1,
    });
  });

  it("switches to another provider with its own key, place to create it and notice", async () => {
    const usuario = userEvent.setup();
    const chamadas = stubRede(
      base(
        configuracao({
          provedores: [
            { id: "anthropic", nome: "Anthropic", aviso: ["As perguntas vão para a Anthropic."] },
            { id: "openai", nome: "OpenAI", aviso: ["As perguntas vão para a OpenAI."] },
            { id: "google", nome: "Google", aviso: ["As perguntas vão para a Google."] },
          ],
          daOrganizacao: chave(),
        }),
        { "POST /assistente/chave/testar": modelos(), "PUT /assistente/chave": vazio() },
      ),
    );
    await renderEm(TELA);
    await usuario.click(await screen.findByRole("button", { name: "Trocar chave" }));
    await usuario.click(await screen.findByRole("radio", { name: "Google" }));
    expect(screen.getByText(/aistudio\.google\.com/)).toBeVisible();
    await usuario.click(screen.getByRole("radio", { name: "OpenAI" }));
    expect(screen.getByText(/platform\.openai\.com/)).toBeVisible();
    await usuario.type(screen.getByLabelText("Chave da OpenAI"), CHAVE);
    await usuario.click(screen.getByRole("button", { name: "Testar chave" }));
    await usuario.selectOptions(await screen.findByRole("combobox", { name: "Modelo" }), "modelo-b");
    expect(screen.getByText("As perguntas vão para a OpenAI.")).toBeVisible();
    await usuario.click(screen.getByRole("checkbox", { name: "Li e aceito enviar esses dados à OpenAI" }));
    await usuario.click(screen.getByRole("button", { name: "Salvar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({
      provedor: "openai",
      chave: CHAVE,
      avisoVersao: 1,
    });
  });

  it("forgets the answer of the test when the key changes", async () => {
    const usuario = userEvent.setup();
    stubRede(base(configuracao(), { "POST /assistente/chave/testar": modelos() }));
    await renderEm(TELA);
    await usuario.click(await screen.findByRole("button", { name: "Cadastrar chave" }));
    await usuario.type(await screen.findByLabelText("Chave da Anthropic"), CHAVE);
    await usuario.click(screen.getByRole("button", { name: "Testar chave" }));
    await screen.findByRole("combobox", { name: "Modelo" });
    await usuario.type(screen.getByLabelText("Chave da Anthropic"), "x");
    expect(screen.queryByRole("combobox", { name: "Modelo" })).toBeNull();
    expect(screen.getByRole("button", { name: "Testar chave" })).toBeVisible();
  });

  it.each([
    ["chave-recusada", /não aceitou essa chave/],
    ["sem-credito", /sem crédito/],
    ["provedor-fora", /não respondeu/],
  ])("says in plain words what to do on %s", async (codigo, frase) => {
    const usuario = userEvent.setup();
    stubRede(base(configuracao(), { "POST /assistente/chave/testar": json({ codigo }, { status: 422 }) }));
    await renderEm(TELA);
    await usuario.click(await screen.findByRole("button", { name: "Cadastrar chave" }));
    await usuario.type(await screen.findByLabelText("Chave da Anthropic"), CHAVE);
    await usuario.click(screen.getByRole("button", { name: "Testar chave" }));
    expect(await screen.findByText(frase)).toBeVisible();
    expect(screen.getByRole("dialog")).toBeVisible();
  });

  it("changes only the model with the stored key, without asking for the notice again", async () => {
    const usuario = userEvent.setup();
    const chamadas = stubRede(
      base(configuracao({ daOrganizacao: chave() }), {
        "POST /assistente/chave/testar": modelos(),
        "PUT /assistente/chave": vazio(),
      }),
    );
    await renderEm(TELA);
    expect(await screen.findByText("termina em 9876")).toBeVisible();
    await usuario.click(screen.getByRole("button", { name: "Trocar modelo" }));
    const modelo = await screen.findByRole("combobox", { name: "Modelo" });
    expect(modelo).toHaveValue("modelo-a");
    expect(screen.queryByRole("checkbox")).toBeNull();
    await usuario.selectOptions(modelo, "modelo-b");
    await usuario.click(screen.getByRole("button", { name: "Salvar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({
      chave: null,
      modelo: "modelo-b",
      avisoVersao: null,
    });
  });

  it("asks to accept again when the notice changed", async () => {
    const usuario = userEvent.setup();
    stubRede(
      base(configuracao({ daOrganizacao: chave({ aceitarDeNovo: true }) }), {
        "POST /assistente/chave/testar": modelos(),
      }),
    );
    await renderEm(TELA);
    await usuario.click(await screen.findByRole("button", { name: "Ler e aceitar" }));
    expect(await screen.findByRole("checkbox", { name: /Li e aceito/ })).not.toBeChecked();
  });

  it("removes the key of the house and leaves the unit without AI only after a confirmation", async () => {
    const usuario = userEvent.setup();
    const chamadas = stubRede(
      base(configuracao({ daOrganizacao: chave() }), {
        "DELETE /assistente/chave": vazio(),
        "PUT /assistente/unidade/sem-ia": vazio(),
      }),
    );
    await renderEm(TELA);
    await usuario.click(await screen.findByRole("button", { name: "Remover" }));
    expect(chamadas.some((c) => c.method === "DELETE")).toBe(false);
    await usuario.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Remover" }));
    await waitFor(() => expect(chamadas.some((c) => c.method === "DELETE")).toBe(true));

    await usuario.click(await screen.findByText("Só em Praia"));
    await usuario.click(screen.getByRole("button", { name: "Deixar sem IA" }));
    await usuario.click(within(await screen.findByRole("dialog")).getByRole("button", { name: "Deixar sem IA" }));
    await waitFor(() => expect(chamadas.some((c) => c.path === "/assistente/unidade/sem-ia")).toBe(true));
  });

  it("opens the part of the unit by itself when the unit is different from the house", async () => {
    stubRede(base(configuracao({ daOrganizacao: chave(), unidadeSemIa: true })));
    await renderEm(TELA);
    expect(await screen.findByText("Ninguém usa o assistente nesta unidade.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Voltar a usar a da casa" })).toBeVisible();
  });

  it("says it is not available when the server has no master key", async () => {
    stubRede(base(configuracao({ disponivel: false })));
    await renderEm(TELA);
    expect(await screen.findByText("Ainda não disponível")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Cadastrar chave" })).toBeNull();
  });

  it("asks nothing of the server and says no for who may not", async () => {
    const chamadas = stubRede({
      ...base(),
      "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }),
    });
    await renderEm(TELA);
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(chamadas.some((c) => c.path.startsWith("/assistente"))).toBe(false);
  });
});

describe("entrada em Configurações", () => {
  const agenda = json({
    diaOperacional: "2026-11-17",
    fuso: "America/Sao_Paulo",
    virada: "05:00",
    semana: [null, null, null, null, null, null, null],
    excecoes: [],
    estendidoAte: null,
    janelaDeHoje: null,
    abertoAgora: true,
  });

  it("is a tab beside the opening hours while the area is on", async () => {
    stubRede(base(configuracao(), { "GET /agenda": agenda }));
    await renderEm("/gestao/agenda");
    const abas = await screen.findByRole("navigation", { name: "Configurações" });
    expect(within(abas).getByRole("link", { name: "Assistente de IA" })).toHaveAttribute("href", TELA);
  });

  it("has no tab while the area is off", async () => {
    stubRede(
      base(configuracao(), {
        "GET /agenda": agenda,
        "GET /funcionalidades": json({ ligadas: TODAS_AS_FUNCIONALIDADES }),
      }),
    );
    await renderEm("/gestao/agenda");
    expect(await screen.findByRole("heading", { level: 1, name: /Horário de funcionamento$/ })).toBeVisible();
    expect(screen.queryByRole("link", { name: "Assistente de IA" })).toBeNull();
  });

  it("takes who may only set the assistant straight to it", async () => {
    stubRede(
      base(configuracao(), {
        "GET /sessao/permissoes": json({ permissoes: ["comanda:ver", "ia:configurar-chave"] }),
      }),
    );
    await renderEm("/gestao/agenda");
    expect(await screen.findByRole("button", { name: "Cadastrar chave" })).toBeVisible();
  });
});
