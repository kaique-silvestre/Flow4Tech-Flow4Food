import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES, tokenDe } from "../../test-utils";

afterEach(() => vi.unstubAllGlobals());

const PERMISSOES = [...TODAS_AS_PERMISSOES, "perfil:ver", "permissao:atribuir", "usuario:redefinir-acesso"];
const SEGREDO = "tmp-7Kq-93xZ-valor";
const pessoa = (id: string, nome: string, extra: Record<string, unknown> = {}) => ({
  id,
  nome,
  usuario: nome.toLowerCase(),
  dono: false,
  ativa: true,
  unidadeIds: [],
  perfilIds: [],
  ...extra,
});
const regra = (efeito: string, permissao: string) => ({
  efeito,
  permissao,
  unidadeDaRegraId: null,
  maxPercentual: null,
  maxValorCentavos: null,
  tetoDiarioCentavos: null,
});
const sessao = (id: string, contaId: string, atual = false) => ({
  id,
  contaId,
  unidadeAtivaId: null,
  criadaEm: "2026-12-07T12:00:00Z",
  ultimaAtividadeEm: "2026-12-07T13:00:00Z",
  expiraEm: "2026-12-20T12:00:00Z",
  ip: null,
  agente: "Mozilla/5.0 (Linux; Android 15) Chrome/140.0",
  atual,
});
const direitos = (overrides: unknown[] = []) => json({ perfis: [], overrides });

/** The signed-in person is "eu": the owner unless the test says otherwise. */
const rede = (extra: Parameters<typeof stubRede>[0] = {}, dono = true): Parameters<typeof stubRede>[0] => ({
  "POST /refresh": json(sessaoJson({ accessToken: tokenDe("eu") })),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes: PERMISSOES }),
  "GET /unidades": json([]),
  "GET /perfis": json([]),
  "GET /contas": json([
    pessoa("eu", "Marina", { dono, usuario: null }),
    pessoa("p1", "Ana"),
    pessoa("p2", "Zeca", { usuario: null }),
  ]),
  "GET /contas/:id/perfis": direitos(),
  "GET /perfis/matriz": json({ permissoes: ["caixa:abrir", "comanda:desconto"], perfis: [] }),
  "GET /sessoes/todas": json([sessao("s1", "p1"), sessao("s2", "p1"), sessao("s0", "eu", true)]),
  ...extra,
});

async function ficha(nome: string) {
  await renderEm("/salao/pessoas");
  await userEvent.click(await screen.findByRole("button", { name: `Abrir ${nome}` }));
  return within(await screen.findByRole("dialog", { name: nome }));
}

describe("reset of access", () => {
  it("confirms first, shows the temporary credential once and forgets it on close", async () => {
    const log = vi.spyOn(console, "log");
    const chamadas = stubRede(
      rede({
        "POST /contas/:id/redefinir-acesso": () => json({ credencial: SEGREDO, expiraEm: "2026-12-11T12:00:00Z" }),
      }),
    );
    const f = await ficha("Ana");

    await userEvent.click(await f.findByRole("button", { name: "Redefinir acesso" }));
    const confirmar = within(await screen.findByRole("dialog", { name: "Redefinir acesso de Ana?" }));
    expect(chamadas.some((c) => c.path.endsWith("redefinir-acesso"))).toBe(false);
    await userEvent.click(confirmar.getByRole("button", { name: "Redefinir" }));

    const nova = within(await screen.findByRole("dialog", { name: "Nova credencial" }));
    expect(nova.getByText(SEGREDO)).toBeVisible();
    await userEvent.keyboard("{Escape}");
    expect(screen.getByText(SEGREDO)).toBeVisible();
    await userEvent.click(nova.getByRole("button", { name: "Já anotei, fechar" }));

    await waitFor(() => expect(screen.queryByText(SEGREDO)).toBeNull());
    expect(JSON.stringify({ ...localStorage, ...sessionStorage })).not.toContain(SEGREDO);
    expect(JSON.stringify(log.mock.calls)).not.toContain(SEGREDO);
    log.mockRestore();
  });

  it("is not offered for an account with e-mail", async () => {
    stubRede(rede());
    const comEmail = await ficha("Zeca");
    expect(comEmail.queryByRole("button", { name: "Redefinir acesso" })).toBeNull();
  });

  it("is absent, with the sessions, for who is not the owner and has no such permission", async () => {
    const chamadas = stubRede(
      rede(
        {
          "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "perfil:ver", "permissao:atribuir"] }),
        },
        false,
      ),
    );
    const f = await ficha("Ana");
    await f.findByRole("region", { name: "Permissões extras" });
    expect(f.queryByRole("button", { name: "Redefinir acesso" })).toBeNull();
    expect(f.queryByRole("tab", { name: /Onde entrou/ })).toBeNull();
    expect(chamadas.some((c) => c.path === "/sessoes/todas")).toBe(false);
  });

  it("opens the record, without the profiles, for who only may reset", async () => {
    stubRede(
      rede(
        {
          "GET /sessao/permissoes": json({
            permissoes: [...TODAS_AS_PERMISSOES, "perfil:ver", "usuario:redefinir-acesso"],
          }),
        },
        false,
      ),
    );
    const f = await ficha("Ana");
    expect(f.getByRole("button", { name: "Redefinir acesso" })).toBeVisible();
    expect(f.queryByRole("region", { name: "Permissões extras" })).toBeNull();
    expect(f.queryByRole("region", { name: "Perfil" })).toBeNull();
  });

  it("says the refusal without a reason", async () => {
    stubRede(rede({ "POST /contas/:id/redefinir-acesso": new Response(null, { status: 403 }) }));
    const f = await ficha("Ana");
    await userEvent.click(await f.findByRole("button", { name: "Redefinir acesso" }));
    await userEvent.click(await screen.findByRole("button", { name: "Redefinir" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Você não tem permissão para isso.");
  });
});

describe("sessions", () => {
  it("lists only the person's sessions and ends one after confirming", async () => {
    const chamadas = stubRede(rede({ "POST /sessoes/:id/revogar": new Response(null, { status: 204 }) }));
    const f = await ficha("Ana");
    await userEvent.click(await f.findByRole("tab", { name: "Onde entrou 2" }));
    const botoes = f.getAllByRole("button", { name: /^Encerrar sessão/ });
    expect(botoes).toHaveLength(2);
    expect(f.getAllByText("Chrome no Android")).toHaveLength(2);

    await userEvent.click(botoes[0] as HTMLElement);
    const confirmar = within(await screen.findByRole("dialog", { name: "Encerrar esta sessão?" }));
    await userEvent.click(confirmar.getByRole("button", { name: "Encerrar" }));

    await waitFor(() => expect(chamadas.some((c) => c.path === "/sessoes/s1/revogar")).toBe(true));
    expect(chamadas.some((c) => c.path === "/sessoes/s2/revogar")).toBe(false);
  });

  it("signs the person out of everything, one session at a time, and says what failed", async () => {
    const chamadas = stubRede(
      rede({
        "POST /sessoes/s1/revogar": new Response(null, { status: 204 }),
        "POST /sessoes/s2/revogar": new Response("{}", { status: 500 }),
      }),
    );
    const f = await ficha("Ana");
    await userEvent.click(await f.findByRole("button", { name: "Deslogar de tudo" }));
    await userEvent.click(await screen.findByRole("button", { name: "Deslogar" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Não foi possível encerrar 1 de 2 sessões.");
    expect(chamadas.filter((c) => c.path.endsWith("/revogar"))).toHaveLength(2);
  });

  it("reads the sessions again when the connection drops in the middle of signing out", async () => {
    const chamadas = stubRede(
      rede({
        "POST /sessoes/s1/revogar": new Response(null, { status: 204 }),
        "POST /sessoes/s2/revogar": () => {
          throw new TypeError("rede");
        },
      }),
    );
    const f = await ficha("Ana");
    await userEvent.click(await f.findByRole("button", { name: "Deslogar de tudo" }));
    const lidas = () => chamadas.filter((c) => c.path === "/sessoes/todas").length;
    const antes = lidas();
    await userEvent.click(await screen.findByRole("button", { name: "Deslogar" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Sem conexão. Tente de novo.");
    expect(lidas()).toBeGreaterThan(antes);
  });

  it("never offers to end the session in use", async () => {
    stubRede(rede());
    const f = await ficha("Marina");
    await userEvent.click(await f.findByRole("tab", { name: "Onde entrou 1" }));
    expect(f.getByText("Esta sessão")).toBeVisible();
    expect(f.queryByRole("button", { name: /Encerrar|Deslogar/ })).toBeNull();
    expect(f.queryByRole("button", { name: "Redefinir acesso" })).toBeNull();
  });
});

describe("extra permissions", () => {
  it("adds one keeping the others, and removes only after confirming", async () => {
    let atuais = [regra("deny", "comanda:desconto")];
    const chamadas = stubRede(
      rede({
        "GET /contas/:id/perfis": () => json({ perfis: [], overrides: atuais }),
        "PUT /contas/:id/overrides": (c) => {
          atuais = (c.body as { regras: typeof atuais }).regras;
          return new Response(null, { status: 204 });
        },
      }),
    );
    const f = await ficha("Ana");
    const extras = within(await f.findByRole("region", { name: "Permissões extras" }));
    expect(await extras.findByText("Bloqueada · Aplicar desconto")).toBeVisible();

    await extras.findByRole("option", { name: "Abrir caixa" });
    await userEvent.selectOptions(extras.getByRole("combobox", { name: "Permissão" }), "caixa:abrir");
    await userEvent.click(extras.getByRole("button", { name: "Adicionar" }));
    expect(await extras.findByText("Liberada · Abrir caixa")).toBeVisible();
    expect(chamadas.filter((c) => c.method === "PUT").at(-1)?.body).toEqual({
      regras: [regra("deny", "comanda:desconto"), regra("allow", "caixa:abrir")],
    });

    await userEvent.click(extras.getByRole("button", { name: "Remover Aplicar desconto" }));
    expect(chamadas.filter((c) => c.method === "PUT")).toHaveLength(1);
    await userEvent.click(await screen.findByRole("button", { name: "Remover" }));
    await waitFor(() => expect(atuais).toEqual([regra("allow", "caixa:abrir")]));
  });

  const adicionar = async (permissao: string, nome: string) => {
    const f = await ficha("Ana");
    const extras = within(await f.findByRole("region", { name: "Permissões extras" }));
    await extras.findByRole("option", { name: nome });
    await userEvent.selectOptions(extras.getByRole("combobox", { name: "Permissão" }), permissao);
    await userEvent.click(extras.getByRole("button", { name: "Adicionar" }));
    return extras;
  };

  it.each([
    ["replaces a block", [regra("deny", "caixa:abrir")], "caixa:abrir", "Abrir caixa"],
    ["replaces a limit", [{ ...regra("allow", "caixa:abrir"), maxValorCentavos: 500 }], "caixa:abrir", "Abrir caixa"],
    ["gives a permission that takes a limit", [], "comanda:desconto", "Aplicar desconto"],
  ])("asks before a grant that %s", async (_caso, atuais, permissao, nome) => {
    const chamadas = stubRede(
      rede({
        "GET /contas/:id/perfis": direitos(atuais),
        "PUT /contas/:id/overrides": new Response(null, { status: 204 }),
      }),
    );
    await adicionar(permissao, nome);

    const pergunta = within(await screen.findByRole("dialog", { name: `Liberar "${nome}"?` }));
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);
    await userEvent.click(pergunta.getByRole("button", { name: "Liberar" }));
    await waitFor(() => expect(chamadas.some((c) => c.method === "PUT")).toBe(true));
  });

  it("lists the limits of a rule", async () => {
    stubRede(
      rede({
        "GET /contas/:id/perfis": direitos([
          { ...regra("allow", "comanda:desconto"), maxPercentual: 7.5, tetoDiarioCentavos: 10000 },
        ]),
      }),
    );
    const f = await ficha("Ana");
    expect(await f.findByText(/até 7,5% · teto de R\$\s100,00 por dia/)).toBeVisible();
  });

  it("says the catalog did not load, with a way to retry", async () => {
    stubRede(rede({ "GET /perfis/matriz": new Response("{}", { status: 500 }) }));
    const f = await ficha("Ana");
    expect(await f.findByText("Não foi possível carregar as permissões.")).toBeVisible();
    expect(f.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("does not offer to block the owner", async () => {
    stubRede(
      rede({ "GET /contas": json([pessoa("eu", "Marina", { dono: true }), pessoa("p9", "Rui", { dono: true })]) }),
    );
    const f = await ficha("Rui");
    const tipo = await f.findByRole("combobox", { name: "Tipo" });
    expect(within(tipo).queryByRole("option", { name: "Bloquear" })).toBeNull();
  });
});
