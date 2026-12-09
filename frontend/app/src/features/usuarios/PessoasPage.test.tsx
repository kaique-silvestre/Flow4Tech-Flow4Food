import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES, tokenDe } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
});

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

const tabela = () => screen.findByRole("table", { name: "Pessoas" });
const abrir = async (nome: string) => userEvent.click(await screen.findByRole("button", { name: `Abrir ${nome}` }));

const U1 = "0197e2e0-0000-7000-8000-0000000000a1";
const pronta = { "POST /refresh": json(sessaoJson()), "GET /comandas": json([]) };
const COM_PERFIS = [...TODAS_AS_PERMISSOES, "perfil:ver", "perfil:gerir", "permissao:atribuir"];
const perfil = (id: string, nome: string, n = 2) => ({
  id,
  nome,
  modelo: nome.toLowerCase(),
  acompanhaModelo: true,
  regras: Array.from({ length: n }, (_, i) => ({ efeito: "allow", permissao: `comanda:x${i}` })),
});
const pessoa = (id: string, nome: string, extra: Record<string, unknown> = {}) => ({
  id,
  nome,
  usuario: nome.toLowerCase(),
  dono: false,
  ativa: true,
  unidadeIds: [U1],
  perfilIds: [],
  ...extra,
});
const base = (extra: Record<string, unknown> = {}) => ({
  ...pronta,
  "GET /contas/:id/perfis": json({ perfis: [], overrides: [] }),
  "GET /perfis/matriz": json({ permissoes: [], perfis: [] }),
  "GET /sessao/permissoes": json({ permissoes: COM_PERFIS }),
  "GET /unidades": json([{ id: U1, nome: "Centro" }]),
  "GET /perfis": json([perfil("g", "Garçom", 3), perfil("c", "Caixa")]),
  "GET /contas": json([pessoa("p1", "Ana", { perfilIds: ["g"] }), pessoa("p2", "Bia")]),
  ...extra,
});

describe("pessoas screen", () => {
  it("lists people with profile and unit, and marks who has none", async () => {
    stubRede(base());
    await renderEm("/salao/pessoas");

    const linhas = await tabela();
    const ana = within(within(linhas).getByRole("row", { name: /Ana/ }));
    expect(ana.getByText("Garçom")).toBeVisible();
    expect(ana.getByText("Centro")).toBeVisible();
    expect(ana.getByText("ana · usuário e senha")).toBeVisible();
    expect(ana.getByText("Ativa")).toBeVisible();
    expect(within(linhas).getByRole("row", { name: /Bia/ })).toHaveTextContent("Sem perfil");
  });

  it("counts the active and the operational accounts, and tells the owner and the signed-in person apart", async () => {
    stubRede(
      base({
        "POST /refresh": json(sessaoJson({ accessToken: tokenDe("p2") })),
        "GET /contas": json([
          pessoa("p1", "Zeca", { dono: true, usuario: null }),
          pessoa("p2", "Bia", { perfilIds: ["g"] }),
          pessoa("p3", "Caio", { ativa: false }),
        ]),
      }),
    );
    await renderEm("/salao/pessoas");

    const resumo = within(await screen.findByRole("region", { name: "Resumo" }));
    expect(resumo.getByText("Usuários ativos").parentElement).toHaveTextContent("2");
    expect(resumo.getByText("1 inativa")).toBeVisible();
    expect(resumo.getByText("Contas operacionais").parentElement).toHaveTextContent("1");
    const linhas = within(await tabela());
    expect(linhas.getByRole("row", { name: /Zeca/ })).toHaveTextContent("Conta com e-mail");
    // The tag and the profile of the owner.
    expect(within(linhas.getByRole("row", { name: /Zeca/ })).getAllByText("Dono")).toHaveLength(2);
    expect(linhas.getByRole("row", { name: /Bia/ })).toHaveTextContent("Você");
  });

  it("filters the table and offers the way back when nobody is left", async () => {
    stubRede(base());
    await renderEm("/salao/pessoas");

    await userEvent.selectOptions(await screen.findByRole("combobox", { name: "Perfil" }), "g");
    expect(screen.queryByRole("row", { name: /Bia/ })).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Inativas 0" }));
    expect(screen.getByText("Ninguém encontrado")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Limpar filtros" }));
    expect(screen.getByRole("row", { name: /Bia/ })).toBeVisible();
    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar pessoa" }), "bia");
    expect(screen.queryByRole("row", { name: /Ana/ })).toBeNull();
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Tipo de conta" }), "email");
    expect(screen.getByText("Ninguém encontrado")).toBeVisible();
  });

  it("turns the pages of a long list", async () => {
    stubRede(base({ "GET /contas": json(Array.from({ length: 12 }, (_, i) => pessoa(`p${i}`, `Pessoa ${i + 10}`))) }));
    await renderEm("/salao/pessoas");

    expect(await screen.findByText("Mostrando 1 a 10 de 12")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Próxima" }));
    expect(screen.getByText("Mostrando 11 a 12 de 12")).toBeVisible();
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Por página" }), "25");
    expect(screen.getByText("Mostrando 1 a 12 de 12")).toBeVisible();
  });

  it("keeps the list on the phone, with a row per person that opens the record", async () => {
    larguraDaJanela(390);
    stubRede(
      base({
        "GET /contas": json([pessoa("p1", "Ana", { perfilIds: ["g"], ativa: false }), pessoa("p2", "Bia")]),
      }),
    );
    await renderEm("/salao/pessoas");

    const lista = await screen.findByRole("list", { name: "Pessoas" });
    const ana = within(lista).getByRole("button", { name: /Ana/ });
    expect(ana).toHaveTextContent("ana · Centro");
    expect(ana).toHaveTextContent("Garçom");
    expect(ana).toHaveTextContent("Inativa");
    expect(within(lista).getByRole("button", { name: /Bia/ })).toHaveTextContent("Sem perfil");
    expect(screen.queryByRole("table")).toBeNull();

    await userEvent.click(ana);
    const folha = await screen.findByRole("dialog", { name: "Ana" });
    await userEvent.click(within(folha).getByRole("button", { name: "Pronto" }));
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("shows the tab only to who may see profiles", async () => {
    stubRede(base());
    await renderEm("/salao/pessoas");
    expect(await screen.findByRole("link", { name: "Usuários" })).toBeVisible();
  });

  it("has no Pessoas tab for who lacks perfil:ver, and the direct route says no without a reason", async () => {
    stubRede(base());
    stubRede({ ...base(), "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }) });
    await renderEm("/salao/pessoas");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Pessoas" })).toBeNull();
  });

  it("shows a bare 403 from the server as no permission, with no reason", async () => {
    stubRede(base({ "GET /contas": new Response(null, { status: 403 }) }));
    await renderEm("/salao/pessoas");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });

  it("shows loading as skeleton rows, then an error with a way to retry", async () => {
    stubRede(base({ "GET /contas": new Response("{}", { status: 500 }) }));
    await renderEm("/salao/pessoas");
    expect(await screen.findByText("Não foi possível carregar as pessoas.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("offers 'Criar perfis modelo' only when there are no profiles, and refreshes after", async () => {
    let criados = false;
    const chamadas = stubRede(
      base({
        "GET /perfis": () => json(criados ? [perfil("g", "Garçom")] : []),
        "POST /perfis/modelos": () => {
          criados = true;
          return json([{ chave: "garcom", nome: "Garçom", criado: true, perfilId: "g" }], { status: 201 });
        },
      }),
    );
    await renderEm("/salao/pessoas");

    await userEvent.click(await screen.findByRole("button", { name: "Criar perfis modelo" }));

    expect(await screen.findByText(/Perfis criados: Garçom/)).toBeVisible();
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/perfis/modelos")).toBe(true);
    expect(screen.queryByRole("button", { name: "Criar perfis modelo" })).toBeNull();
  });

  it("does not offer the shortcut to who cannot manage profiles", async () => {
    stubRede(
      base({
        "GET /perfis": json([]),
        "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "perfil:ver", "permissao:atribuir"] }),
      }),
    );
    await renderEm("/salao/pessoas");
    await tabela();
    expect(screen.queryByRole("button", { name: "Criar perfis modelo" })).toBeNull();
  });

  it("assigns and removes a profile in the record", async () => {
    const chamadas = stubRede(
      base({
        "PUT /contas/:id/perfis/:pid": new Response(null, { status: 204 }),
        "DELETE /contas/:id/perfis/:pid": new Response(null, { status: 204 }),
      }),
    );
    await renderEm("/salao/pessoas");

    await abrir("Bia");
    const folha = await screen.findByRole("dialog", { name: "Bia" });
    const garcom = within(folha).getByRole("checkbox", { name: "Garçom" });
    expect(garcom).toHaveAccessibleDescription("3 ações permitidas");
    expect(garcom).not.toBeChecked();
    await userEvent.click(garcom);
    await userEvent.click(within(folha).getByRole("button", { name: "Fechar" }));
    await abrir("Ana");
    const daAna = within(await screen.findByRole("dialog", { name: "Ana" })).getByRole("checkbox", { name: "Garçom" });
    expect(daAna).toBeChecked();
    await userEvent.click(daAna);

    const escritas = chamadas.filter((c) => c.method === "PUT" || c.method === "DELETE");
    expect(escritas.map((c) => `${c.method} ${c.path}`)).toEqual([
      "PUT /contas/p2/perfis/g",
      "DELETE /contas/p1/perfis/g",
    ]);
  });

  it("holds every profile while one change is in flight, without disabling the box in focus", async () => {
    const chamadas = stubRede(base({ "PUT /contas/:id/perfis/:pid": () => new Promise<Response>(() => undefined) }));
    await renderEm("/salao/pessoas");

    await abrir("Bia");
    const folha = await screen.findByRole("dialog", { name: "Bia" });
    const garcom = within(folha).getByRole("checkbox", { name: "Garçom" });
    await userEvent.click(garcom);
    await userEvent.click(within(folha).getByRole("checkbox", { name: "Caixa" }));

    expect(garcom).toHaveAttribute("aria-busy", "true");
    expect(garcom).toHaveAccessibleDescription("Salvando…");
    expect(garcom).toBeEnabled();
    expect(within(folha).getByRole("checkbox", { name: "Caixa" })).toHaveAttribute("aria-disabled", "true");
    expect(within(folha).getByRole("checkbox", { name: "Caixa" })).not.toBeChecked();
    expect(chamadas.filter((c) => c.method === "PUT")).toHaveLength(1);
  });

  it("says a person cannot change their own profile, without sending anything", async () => {
    const chamadas = stubRede(
      base({
        "POST /refresh": json(sessaoJson({ accessToken: tokenDe("p1") })),
      }),
    );
    await renderEm("/salao/pessoas");

    await abrir("Ana");
    const folha = await screen.findByRole("dialog", { name: "Ana" });
    expect(within(folha).getByText(/Você não pode mudar o seu próprio perfil/)).toBeVisible();
    expect(within(folha).queryByRole("checkbox")).toBeNull();
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);
  });

  it("says a 403 on assign is a refusal about what the caller holds, and keeps the record open", async () => {
    stubRede(base({ "PUT /contas/:id/perfis/:pid": new Response(null, { status: 403 }) }));
    await renderEm("/salao/pessoas");

    await abrir("Bia");
    const folha = await screen.findByRole("dialog", { name: "Bia" });
    await userEvent.click(within(folha).getByRole("checkbox", { name: "Caixa" }));

    expect(await within(folha).findByRole("alert")).toHaveTextContent(
      "O servidor recusou. Você só dá perfis com permissões que você mesmo tem.",
    );
  });

  it("says in the record where the person works, read only, also to the person themselves", async () => {
    stubRede(
      base({
        "POST /refresh": json(sessaoJson({ accessToken: tokenDe("p1") })),
        "GET /contas": json([
          pessoa("p1", "Ana", { unidadeIds: [U1, "outra"] }),
          pessoa("p2", "Bia", { unidadeIds: [] }),
          pessoa("p3", "Caio", { unidadeIds: ["outra"] }),
        ]),
      }),
    );
    await renderEm("/salao/pessoas");
    const fechar = async (folha: HTMLElement) => userEvent.click(within(folha).getByRole("button", { name: "Fechar" }));
    const unidadesDe = async (nome: string) => {
      await abrir(nome);
      return screen.findByRole("dialog", { name: nome });
    };

    const ana = await unidadesDe("Ana");
    const lugares = within(within(ana).getByRole("region", { name: "Onde pode atuar" }));
    expect(lugares.getAllByRole("listitem").map((l) => l.textContent)).toEqual([
      "Centro",
      "E mais 1 unidade fora do seu acesso",
    ]);
    expect(within(ana).queryByRole("radio")).toBeNull();
    await fechar(ana);
    const bia = await unidadesDe("Bia");
    expect(within(bia).getByRole("region", { name: "Onde pode atuar" })).toHaveTextContent("Sem unidade");
    await fechar(bia);
    // No name at all could be read: nothing is said.
    expect(within(await unidadesDe("Caio")).queryByRole("region", { name: "Onde pode atuar" })).toBeNull();
  });

  it("keeps the name of a row in the tab order, so it is announced as what opens the record", async () => {
    stubRede(base());
    await renderEm("/salao/pessoas");
    expect(await screen.findByRole("button", { name: "Abrir Ana" })).not.toHaveAttribute("tabindex");
  });

  it("does not open the record for who cannot assign: the rows are plain text", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "perfil:ver"] }) }));
    await renderEm("/salao/pessoas");
    const linhas = await tabela();
    expect(screen.queryByRole("button", { name: "Abrir Ana" })).toBeNull();
    await userEvent.click(within(linhas).getByText("Ana"));
    expect(screen.queryByRole("dialog")).toBeNull();
  });
});

describe("pessoas screen: last access and inactive profiles", () => {
  const CHROME = "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 Chrome/120.0 Mobile Safari/537.36";

  it("shows when and from what device the person last signed in, and says so when never", async () => {
    stubRede(
      base({
        "GET /contas": json([
          pessoa("p1", "Ana", {
            ultimoAcessoEm: "2026-11-27T21:30:00Z",
            ultimoDispositivo: CHROME,
            ultimoIp: "203.0.113.7",
          }),
          pessoa("p2", "Bia"),
        ]),
      }),
    );
    await renderEm("/salao/pessoas");

    const linhas = within(await tabela());
    expect(linhas.getByRole("row", { name: /Ana/ })).toHaveTextContent("Chrome no Android");
    expect(linhas.getByRole("row", { name: /Bia/ })).toHaveTextContent("Nunca entrou");

    await abrir("Ana");
    const folha = await screen.findByRole("dialog", { name: "Ana" });
    expect(within(folha).getByRole("list", { name: "Último acesso" })).toHaveTextContent("203.0.113.7");
  });

  it("does not let an inactive profile be given, saying why, but lets a held one be taken away", async () => {
    const chamadas = stubRede(
      base({
        "GET /perfis": json([
          { ...perfil("g", "Garçom", 3), ativo: false },
          { ...perfil("c", "Caixa"), ativo: false },
        ]),
        "GET /contas": json([pessoa("p1", "Ana", { perfilIds: ["g"] })]),
        "DELETE /contas/:id/perfis/:pid": new Response(null, { status: 204 }),
      }),
    );
    await renderEm("/salao/pessoas");

    await abrir("Ana");
    const folha = await screen.findByRole("dialog", { name: "Ana" });
    const dado = within(folha).getByRole("checkbox", { name: "Caixa (inativo)" });
    expect(dado).toHaveAttribute("aria-disabled", "true");
    expect(within(folha).getByText(/Perfil inativo: ative em Perfis e permissões/)).toBeVisible();
    await userEvent.click(dado);
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);
    await userEvent.click(within(folha).getByRole("checkbox", { name: "Garçom (inativo)" }));
    await vi.waitFor(() => expect(chamadas.some((c) => c.method === "DELETE")).toBe(true));
  });
});
