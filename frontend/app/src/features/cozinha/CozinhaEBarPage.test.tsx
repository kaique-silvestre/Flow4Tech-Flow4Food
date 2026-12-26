import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { type Chamada, json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const SO_PRACAS = [...TODAS_AS_PERMISSOES, "cozinha:configurar-pracas"];
const TUDO = [...SO_PRACAS, "organizacao:configurar"];
const praca = (id: string, nome: string, extra: Record<string, unknown> = {}) => ({
  id,
  nome,
  ordem: 1,
  ativa: true,
  naUnidade: true,
  padrao: false,
  ...extra,
});
const opcao = (chave: string, valor: string, extra: Record<string, unknown> = {}) => ({
  chave,
  tipo: "Texto",
  descricao: "",
  camadas: ["sistema", "organizacao", "unidade"],
  exigeVigencia: false,
  padrao: valor,
  valor,
  origem: "sistema",
  travadaPelaOrganizacao: false,
  valorDaOrganizacao: null,
  valorDaUnidade: null,
  ...extra,
});
const base = (extra: Record<string, unknown> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes: TUDO }),
  "GET /cozinha/pracas": json([
    praca("cozinha", "Cozinha", { padrao: true }),
    praca("bar", "Bar", { ordem: 2 }),
    praca("copa", "Copa", { ordem: 3, ativa: false, naUnidade: false }),
  ]),
  "GET /configuracoes": json([
    opcao("cozinha.tempo-alvo-minutos", "20", { origem: "unidade", valorDaUnidade: "20", padrao: "15" }),
    opcao("cozinha.fila-de-preparo", "false"),
    opcao("cozinha.impressao", "nao", { travadaPelaOrganizacao: true, valorDaOrganizacao: "nao" }),
    opcao("estoque.alerta-percentual", "20"),
  ]),
  "GET /configuracoes/:chave/historico": json([]),
  ...extra,
});
const enviados = (chamadas: Chamada[], metodo: string) =>
  chamadas.filter((c) => c.method === metodo && c.path !== "/refresh").map((c) => [c.path, c.body]);
const linha = async (nome: string) =>
  (await screen.findByText(nome, { selector: "strong" })).closest("li") as HTMLElement;

describe("cozinha e bar", () => {
  it("lists the stations with the default and changes the default and the ones in use", async () => {
    const chamadas = stubRede(
      base({ "PUT /cozinha/pracas-da-unidade": () => new Response(null, { status: 204 }) }) as never,
    );
    await renderEm("/gestao/cozinha-e-bar");

    const cozinha = await linha("Cozinha");
    expect(within(cozinha).getByRole("radio", { name: "Padrão Cozinha" })).toBeChecked();
    // The default cannot leave while another station is in use.
    expect(within(cozinha).getByRole("switch", { name: "Usar nesta unidade: Cozinha" })).toBeDisabled();
    expect(within(await linha("Copa")).getByText("Desativada")).toBeVisible();

    await userEvent.click(screen.getByRole("radio", { name: "Padrão Bar" }));
    await userEvent.click(await screen.findByRole("switch", { name: "Usar nesta unidade: Bar" }));
    await waitFor(() =>
      expect(enviados(chamadas, "PUT")).toEqual([
        ["/cozinha/pracas-da-unidade", { pracaIds: ["cozinha", "bar"], pracaPadraoId: "bar" }],
        ["/cozinha/pracas-da-unidade", { pracaIds: ["cozinha"], pracaPadraoId: "cozinha" }],
      ]),
    );
  });

  it("creates a station and says in words why one cannot be retired", async () => {
    const chamadas = stubRede(
      base({
        "POST /cozinha/pracas": json(praca("chapa", "Chapa"), { status: 201 }),
        "PUT /cozinha/pracas/cozinha": json({ codigo: "praca-padrao" }, { status: 409 }),
      }) as never,
    );
    await renderEm("/gestao/cozinha-e-bar");

    await userEvent.click(await screen.findByRole("button", { name: "Nova praça" }));
    await userEvent.click(screen.getByRole("button", { name: "Criar" }));
    expect(screen.getByText("Dê um nome à praça.")).toBeVisible();
    await userEvent.type(screen.getByRole("textbox", { name: "Nome" }), "Chapa");
    await userEvent.click(screen.getByRole("button", { name: "Criar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(enviados(chamadas, "POST")).toEqual([["/cozinha/pracas", { nome: "Chapa" }]]);

    await userEvent.click(await screen.findByRole("button", { name: "Editar Cozinha" }));
    await userEvent.click(screen.getByRole("switch", { name: "Ativa" }));
    expect(screen.getByText(/passam para a praça padrão/)).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    expect(await screen.findByText(/Escolha outra padrão antes de desativar/)).toBeVisible();
  });

  it("changes an option for the unit, goes back to the organization and restores an old value", async () => {
    const versao = (n: number, valor: string, emVigor: boolean) => ({
      versao: n,
      valor,
      travado: false,
      vigenteAPartirDe: "2026-12-20T12:00:00Z",
      criadoEm: "2026-12-20T12:00:00Z",
      criadoPor: null,
      motivo: null,
      restauraVersao: null,
      emVigor,
      agendada: false,
      substituida: !emVigor,
    });
    const ok = () => new Response(null, { status: 204 });
    const chamadas = stubRede(
      base({
        "GET /configuracoes/:chave/historico": json([versao(2, "20", true), versao(1, "10", false)]),
        "PUT /configuracoes/cozinha.tempo-alvo-minutos": ok,
        "POST /configuracoes/cozinha.tempo-alvo-minutos/restaurar": ok,
      }) as never,
    );
    await renderEm("/gestao/cozinha-e-bar");
    const abrir = async () =>
      userEvent.click(await screen.findByRole("button", { name: "Alterar Tempo-alvo de preparo" }));
    const fechou = () => waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());

    expect(within(await linha("Tempo-alvo de preparo")).getByText("Definido nesta unidade")).toBeVisible();
    expect(screen.queryByText("estoque.alerta-percentual")).toBeNull();
    await abrir();
    const campo = screen.getByRole("textbox", { name: "Valor (min)" });
    await userEvent.clear(campo);
    await userEvent.type(campo, "200");
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    expect(screen.getByText("Use de 1 a 120.")).toBeVisible();
    await userEvent.clear(campo);
    await userEvent.type(campo, "25");
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    await fechou();
    await abrir();
    await userEvent.click(screen.getByRole("button", { name: "Voltar a seguir a organização" }));
    await fechou();
    await abrir();
    await userEvent.click(await screen.findByRole("button", { name: "Restaurar 10 min, versão 1" }));
    await fechou();

    const corpo = { camada: "unidade", travado: null, vigenteAPartirDe: null, motivo: null };
    expect(enviados(chamadas, "PUT").map(([, c]) => c)).toEqual([
      { ...corpo, valor: "25" },
      { ...corpo, valor: null },
    ]);
    expect(enviados(chamadas, "POST").map(([, c]) => c)).toEqual([
      { camada: "unidade", versao: 1, vigenteAPartirDe: null, motivo: null },
    ]);
  });

  it("a locked option only changes for the whole organization, where the lock can be taken off", async () => {
    const chamadas = stubRede(
      base({ "PUT /configuracoes/cozinha.impressao": () => new Response(null, { status: 204 }) }) as never,
    );
    await renderEm("/gestao/cozinha-e-bar");

    expect(
      within(await linha("Imprimir pedido na praça")).getByText("Travado pela organização", { exact: false }),
    ).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Alterar Imprimir pedido na praça" }));
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Vale para" }), "unidade");
    expect(screen.getByRole("button", { name: "Salvar" })).toBeDisabled();
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Vale para" }), "organizacao");
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Valor" }), "manual");
    await userEvent.click(screen.getByRole("switch", { name: "Travar para as unidades" }));
    await userEvent.click(screen.getByRole("button", { name: "Salvar" }));
    await waitFor(() =>
      expect(enviados(chamadas, "PUT")).toEqual([
        [
          "/configuracoes/cozinha.impressao",
          { camada: "organizacao", valor: "manual", travado: false, vigenteAPartirDe: null, motivo: null },
        ],
      ]),
    );
  });

  it("hides the options from who may only set stations, and the screen from who may not", async () => {
    stubRede(
      base({
        "GET /sessao/permissoes": json({ permissoes: SO_PRACAS }),
        "GET /cozinha/pracas": json([]),
      }) as never,
    );
    const { unmount } = await renderEm("/gestao/cozinha-e-bar");
    expect(await screen.findByText("Nenhuma praça ainda")).toBeVisible();
    expect(screen.queryByRole("heading", { name: "Opções" })).toBeNull();
    unmount();

    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }) }) as never);
    await renderEm("/gestao/cozinha-e-bar");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Cozinha e bar" })).toBeNull();
  });
});
