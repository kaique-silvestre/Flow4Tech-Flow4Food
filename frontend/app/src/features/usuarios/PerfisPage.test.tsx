import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";
import type { Coluna, Regra } from "./matriz";

afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
});

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

const SEM_PERMISSAO = "Você não tem permissão para isso.";
const GERE = [...TODAS_AS_PERMISSOES, "perfil:ver", "perfil:gerir"];

const regra = (permissao: string, extra: Partial<Regra> = {}): Regra => ({
  efeito: "allow",
  permissao,
  unidadeDaRegraId: null,
  maxPercentual: null,
  maxValorCentavos: null,
  tetoDiarioCentavos: null,
  ...extra,
});

// Names chosen so that nothing can depend on the factory or model names: what locks a column is `editavel`.
const padrao: Coluna = {
  chave: "raiz",
  nome: "raiz",
  id: null,
  editavel: false,
  modelo: null,
  acompanhaModelo: false,
  ativo: true,
  bloqueado: false,
  regras: [regra("caixa:sangria"), regra("comanda:desconto"), regra("comanda:ver")],
};
const turno: Coluna = {
  chave: "t1",
  nome: "Turno",
  id: "t1",
  editavel: true,
  modelo: null,
  acompanhaModelo: false,
  ativo: true,
  bloqueado: false,
  regras: [
    regra("comanda:ver", { unidadeDaRegraId: "u1" }),
    regra("comanda:desconto", { maxPercentual: 10, maxValorCentavos: 15000 }),
  ],
};
const CATALOGO = ["caixa:sangria", "comanda:desconto", "comanda:ver"];
const matriz = (perfis: Coluna[] = [padrao, turno]) =>
  jsonDoContrato("get", "/perfis/matriz", 200, { permissoes: CATALOGO, perfis });

const base = (extra: Record<string, Parameters<typeof stubRede>[0][string]> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes: GERE }),
  "GET /perfis/matriz": matriz(),
  "GET /contas": json([]),
  ...extra,
});

describe("profile matrix: states", () => {
  it("says no permission without asking the matrix to who lacks perfil:ver", async () => {
    const chamadas = stubRede(base({ "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }) }));
    await renderEm("/gestao/perfis");

    expect(await screen.findByText(SEM_PERMISSAO)).toBeVisible();
    expect(chamadas.some((c) => c.path === "/perfis/matriz")).toBe(false);
  });

  it("shows a bare 403 of the server as no permission, with no reason", async () => {
    stubRede(base({ "GET /perfis/matriz": new Response(null, { status: 403 }) }));
    await renderEm("/gestao/perfis");

    expect(await screen.findByText(SEM_PERMISSAO)).toBeVisible();
  });

  it("shows a skeleton while loading", async () => {
    stubRede(base({ "GET /perfis/matriz": () => new Promise<Response>(() => undefined) }));
    await renderEm("/gestao/perfis");

    expect(await screen.findByRole("status", { name: "Carregando os perfis" })).toBeVisible();
  });

  it("offers to try again when the load fails", async () => {
    let falha = true;
    stubRede(base({ "GET /perfis/matriz": () => (falha ? new Response("{}", { status: 500 }) : matriz()) }));
    await renderEm("/gestao/perfis");

    expect(await screen.findByText("Não foi possível carregar os perfis.")).toBeVisible();
    falha = false;
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByRole("button", { name: /^Turno/ })).toBeVisible();
  });

  it("says there is nothing to edit and points to the models when only read-only profiles exist", async () => {
    stubRede(base({ "GET /perfis/matriz": matriz([padrao]) }));
    await renderEm("/gestao/perfis");

    expect(await screen.findByText(/Ainda não há perfis para editar/)).toBeVisible();
    expect(screen.getByRole("link", { name: "Criar perfis modelo em Usuários" })).toHaveAttribute(
      "href",
      "/salao/pessoas",
    );
  });
});

const linhaDa = (tabela: HTMLElement, nome: RegExp) => within(tabela).getByRole("row", { name: nome });

describe("profile matrix: comparison view", () => {
  it("has a row per permission and a column per profile, told by symbol and words", async () => {
    stubRede(base());
    await renderEm("/gestao/perfis?view=matriz");

    const tabela = await screen.findByRole("table", { name: "Permissões por perfil" });
    expect(within(tabela).getByRole("columnheader", { name: "Raiz" })).toBeVisible();
    expect(within(tabela).getByRole("columnheader", { name: "Turno" })).toBeVisible();
    const celulas = (nome: RegExp) =>
      within(linhaDa(tabela, nome))
        .getAllByRole("cell")
        .map((c) => c.textContent);
    expect(celulas(/Aplicar desconto/)).toEqual(["●concedida", "◐restrita"]);
    expect(celulas(/Sangria/)).toEqual(["●concedida", "–não concede"]);
    expect(screen.queryByRole("checkbox")).toBeNull();
  });

  it("filters the rows by the search", async () => {
    stubRede(base());
    await renderEm("/gestao/perfis?view=matriz");

    await userEvent.type(await screen.findByRole("searchbox", { name: "Buscar permissão" }), "sangria");
    expect(screen.getByRole("row", { name: /Sangria/ })).toBeVisible();
    expect(screen.queryByRole("row", { name: /Aplicar desconto/ })).toBeNull();

    await userEvent.type(screen.getByRole("searchbox"), "zzz");
    expect(screen.getByText(/Nenhuma permissão com/)).toBeVisible();
  });

  it("opens the editing of a profile from its column", async () => {
    stubRede(base());
    const { router } = await renderEm("/gestao/perfis?view=matriz");

    await userEvent.click(await screen.findByRole("link", { name: "Turno" }));
    expect(await screen.findByRole("heading", { name: "Turno" })).toBeVisible();
    expect(router.state.location.search).toEqual({ perfil: "t1" });
  });

  it("switches views, keeping it in the address", async () => {
    stubRede(base());
    const { router } = await renderEm("/gestao/perfis");

    await userEvent.click(await screen.findByRole("button", { name: "Matriz comparativa" }));
    expect(await screen.findByRole("table")).toBeVisible();
    expect(router.state.location.search).toEqual({ view: "matriz" });
    await userEvent.click(screen.getByRole("button", { name: "Por perfil" }));
    expect(await screen.findByRole("heading", { name: "Turno" })).toBeVisible();
  });
});

/** The heading of an area: its name and, apart, how many of its permissions the profile holds. */
const cabecalhoDoGrupo = (nome: RegExp) =>
  screen.findByText((_, e) => e?.tagName === "SUMMARY" && nome.test(e.textContent ?? ""));

async function abrirGrupo(nome: RegExp) {
  await userEvent.click(await cabecalhoDoGrupo(nome));
}

const caixa = (nome: string) => screen.getByRole("checkbox", { name: new RegExp(`^${nome}`) });
const limites = (nome: string) => within(screen.getByRole("group", { name: `Limites de ${nome}` }));
const barra = () => within(screen.getByRole("region", { name: "Alterações pendentes" }));

describe("profile matrix: the profiles", () => {
  const conta = (id: string, perfilIds: string[]) => ({
    id,
    nome: id,
    usuario: id,
    dono: false,
    ativa: true,
    unidadeIds: [],
    perfilIds,
  });

  it("says how many people use each profile and how much it allows", async () => {
    stubRede(base({ "GET /contas": json([conta("a", ["t1"]), conta("b", [])]) }));
    await renderEm("/gestao/perfis");

    const lista = within(await screen.findByRole("group", { name: "Perfis" }));
    await vi.waitFor(() =>
      expect(lista.getByRole("button", { name: /^Turno/ })).toHaveAccessibleName(/1 pessoa · 2 permissões/),
    );
    expect(lista.getByRole("button", { name: /^Turno/ })).toHaveAttribute("aria-pressed", "true");
    // A built-in profile has nobody assigned from here: only what it allows.
    expect(lista.getByRole("button", { name: /^Raiz/ })).toHaveAccessibleName(/^Raiz\s*3 permissões$/);
    expect(screen.getByRole("region", { name: "Turno" })).toHaveTextContent(
      "2 de 3 permissões · 1 pessoa usa este perfil",
    );
  });

  it("leaves the number of people out when it cannot read them", async () => {
    stubRede(base({ "GET /contas": new Response("{}", { status: 500 }) }));
    await renderEm("/gestao/perfis");

    expect(await screen.findByRole("button", { name: /^Turno/ })).toHaveAccessibleName(/^Turno\s*2 permissões/);
    expect(screen.queryByText(/usam este perfil|usa este perfil/)).toBeNull();
  });
});

describe("profile matrix: editing a profile", () => {
  it("keeps the search of the permissions inside the detail of the profile, beside the list of profiles", async () => {
    stubRede(base());
    await renderEm("/gestao/perfis");

    const detalhe = await screen.findByRole("region", { name: "Turno" });
    const busca = within(detalhe).getByRole("searchbox", { name: "Buscar permissão" });
    expect(within(detalhe).queryByRole("group", { name: "Perfis" })).toBeNull();

    await userEvent.type(busca, "sangria");
    await userEvent.click(screen.getByRole("button", { name: /^Raiz/ }));
    // What was typed stays when the profile changes.
    const outro = screen.getByRole("region", { name: "Raiz" });
    expect(within(outro).getByRole("searchbox", { name: "Buscar permissão" })).toHaveValue("sangria");
  });

  it("opens on the first editable profile, by area with how many are granted", async () => {
    stubRede(base());
    await renderEm("/gestao/perfis");

    expect(await screen.findByRole("heading", { name: "Turno" })).toBeVisible();
    expect(await cabecalhoDoGrupo(/^Comandas · 2 de 2$/)).toBeVisible();
    expect(await cabecalhoDoGrupo(/^Caixa · 0 de 1$/)).toBeVisible();
    await abrirGrupo(/Comandas/);
    expect(caixa("Ver comandas")).toBeChecked();
    expect(caixa("Ver comandas")).toHaveAccessibleName(/comanda:ver/);
    expect(screen.getByText("Tem regra por unidade")).toBeVisible();
    // Granted in one unit only: a limit typed here would widen it to every unit, so no field.
    expect(screen.queryByRole("group", { name: "Limites de Ver comandas" })).toBeNull();
    expect(limites("Aplicar desconto").getByLabelText("Percentual máximo")).toHaveValue("10");
    const valor = limites("Aplicar desconto").getByLabelText<HTMLInputElement>("Valor máximo por vez");
    expect(valor.value.replace(/\s/g, " ")).toBe("R$ 150,00");
    expect(screen.queryByRole("region", { name: "Alterações pendentes" })).toBeNull();
  });

  it("saves the whole rule list with the change, keeping what was not touched", async () => {
    let salvas: Regra[] | null = null;
    const chamadas = stubRede(
      base({
        "GET /perfis/matriz": () => matriz([padrao, salvas ? { ...turno, regras: salvas } : turno]),
        "PUT /perfis/t1/regras": (c) => {
          salvas = (c.body as { regras: Regra[] }).regras;
          return new Response(null, { status: 204 });
        },
      }),
    );
    await renderEm("/gestao/perfis");

    await abrirGrupo(/Caixa/);
    await userEvent.click(caixa("Sangria"));
    await userEvent.type(limites("Sangria").getByLabelText("Valor máximo por vez"), "5000");
    expect(barra().getByText("1 alteração")).toBeVisible();
    await userEvent.click(barra().getByRole("button", { name: "Salvar" }));

    const aviso = await screen.findByText(/Perfil salvo/);
    expect(aviso).toBeVisible();
    // It takes the place of the save bar, after the permissions, where the person pressed Salvar.
    expect(caixa("Sangria").compareDocumentPosition(aviso)).toBe(Node.DOCUMENT_POSITION_FOLLOWING);
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      regras: [...turno.regras, regra("caixa:sangria", { maxValorCentavos: 5000 })],
    });
    expect(screen.queryByRole("region", { name: "Alterações pendentes" })).toBeNull();
    expect(caixa("Sangria")).toBeChecked();
  });

  it("discards the changes, and keeps them when only the view or the profile changes", async () => {
    stubRede(base());
    await renderEm("/gestao/perfis");

    await abrirGrupo(/Caixa/);
    await userEvent.click(caixa("Sangria"));
    await userEvent.click(screen.getByRole("button", { name: /^Raiz/ }));
    expect(screen.queryByRole("region", { name: "Alterações pendentes" })).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: /^Turno/ }));
    expect(barra().getByText("1 alteração")).toBeVisible();

    await userEvent.click(barra().getByRole("button", { name: "Descartar" }));
    await abrirGrupo(/Caixa/);
    expect(caixa("Sangria")).not.toBeChecked();
  });

  it("stays held when the person leaves the profile and comes back while it is saving", async () => {
    stubRede(base({ "PUT /perfis/t1/regras": () => new Promise<Response>(() => undefined) }));
    await renderEm("/gestao/perfis");

    await abrirGrupo(/Caixa/);
    await userEvent.click(caixa("Sangria"));
    await userEvent.click(barra().getByRole("button", { name: "Salvar" }));
    await userEvent.click(screen.getByRole("button", { name: /^Raiz/ }));
    await userEvent.click(screen.getByRole("button", { name: /^Turno/ }));

    expect(barra().getByRole("button", { name: "Salvar" })).toBeDisabled();
    await abrirGrupo(/Caixa/);
    expect(caixa("Sangria")).toBeDisabled();
  });

  it("does not send a percent out of range", async () => {
    const chamadas = stubRede(base());
    await renderEm("/gestao/perfis");

    await abrirGrupo(/Comandas/);
    const campo = limites("Aplicar desconto").getByLabelText("Percentual máximo");
    await userEvent.clear(campo);
    await userEvent.type(campo, "150");

    expect(campo).toHaveAccessibleDescription(/Use um número de 0 a 100/);
    expect(barra().getByRole("button", { name: "Salvar" })).toBeDisabled();
    expect(barra().getByText(/Corrija o limite em destaque\./)).toBeVisible();
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);
  });

  it("holds every control while saving", async () => {
    stubRede(base({ "PUT /perfis/t1/regras": () => new Promise<Response>(() => undefined) }));
    await renderEm("/gestao/perfis");

    await abrirGrupo(/Caixa/);
    await userEvent.click(caixa("Sangria"));
    await userEvent.click(barra().getByRole("button", { name: "Salvar" }));

    expect(barra().getByRole("button", { name: "Salvar" })).toHaveAttribute("aria-busy", "true");
    expect(barra().getByRole("button", { name: "Descartar" })).toBeDisabled();
    expect(caixa("Sangria")).toBeDisabled();
  });

  it.each([
    [403, "O servidor recusou. Você não muda as permissões do perfil que usa nem dá mais do que tem."],
    [404, "Este perfil não existe mais. Atualize a tela."],
    [409, "Perfil padrão ou bloqueado: as regras não se editam. Atualize a tela."],
    [400, "O servidor recusou estas regras. Confira os limites."],
    [500, "Não foi possível salvar. Tente de novo."],
  ])("words a refusal %i and keeps the change to try again", async (status, texto) => {
    stubRede(
      base({
        "PUT /perfis/t1/regras":
          status === 409 ? json({ codigo: "perfil-de-fabrica" }, { status }) : new Response(null, { status }),
      }),
    );
    await renderEm("/gestao/perfis");

    await abrirGrupo(/Caixa/);
    await userEvent.click(caixa("Sangria"));
    await userEvent.click(barra().getByRole("button", { name: "Salvar" }));

    expect(await barra().findByRole("alert")).toHaveTextContent(texto);
    expect(caixa("Sangria")).toBeChecked();
    expect(barra().getByRole("button", { name: "Salvar" })).toBeEnabled();
  });

  it("says there is no connection when the save does not leave the device", async () => {
    stubRede(
      base({
        "PUT /perfis/t1/regras": () => {
          throw new TypeError("offline");
        },
      }),
    );
    await renderEm("/gestao/perfis");

    await abrirGrupo(/Caixa/);
    await userEvent.click(caixa("Sangria"));
    await userEvent.click(barra().getByRole("button", { name: "Salvar" }));

    expect(await barra().findByRole("alert")).toHaveTextContent("Sem conexão. Tente de novo.");
  });
});

describe("profile matrix: what is locked", () => {
  it("shows a profile the server marks as not editable without any way to change it", async () => {
    stubRede(base());
    await renderEm("/gestao/perfis?perfil=raiz");

    expect(await screen.findByText("Perfil padrão: não é editável.")).toBeVisible();
    await abrirGrupo(/Comandas/);
    expect(caixa("Aplicar desconto")).toBeChecked();
    for (const c of screen.getAllByRole("checkbox")) {
      expect(c).toBeDisabled();
    }
  });

  it("is only a consultation for who cannot manage profiles, with the limits in words", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "perfil:ver"] }) }));
    await renderEm("/gestao/perfis");

    expect(await screen.findByText("Você só consulta os perfis.")).toBeVisible();
    await abrirGrupo(/Comandas/);
    expect(caixa("Aplicar desconto")).toBeDisabled();
    expect(screen.getByText("até 10% · até R$ 150,00 por vez")).toBeVisible();
    expect(screen.queryByLabelText("Percentual máximo")).toBeNull();
  });

  it("locks what comes from the profile it follows and leaves the rest editable", async () => {
    const segue: Coluna = {
      ...turno,
      chave: "s1",
      id: "s1",
      nome: "Noite",
      modelo: "t1",
      acompanhaModelo: true,
      regras: [],
    };
    stubRede(base({ "GET /perfis/matriz": matriz([padrao, turno, segue]) }));
    await renderEm("/gestao/perfis?perfil=s1");

    expect(await screen.findByText(/Acompanha o perfil Turno/)).toBeVisible();
    await abrirGrupo(/Comandas/);
    expect(caixa("Aplicar desconto")).toBeChecked();
    expect(caixa("Aplicar desconto")).toBeDisabled();
    expect(screen.getAllByText("Vem do perfil Turno")).toHaveLength(2);
    await abrirGrupo(/Caixa/);
    expect(caixa("Sangria")).toBeEnabled();
  });

  it("marks a blocked permission with words", async () => {
    const bloqueado: Coluna = { ...turno, regras: [regra("caixa:sangria", { efeito: "deny" })] };
    stubRede(base({ "GET /perfis/matriz": matriz([bloqueado]) }));
    await renderEm("/gestao/perfis");

    await abrirGrupo(/Caixa/);
    expect(caixa("Sangria")).not.toBeChecked();
    expect(screen.getByText("Bloqueada")).toBeVisible();
    await userEvent.click(caixa("Sangria"));
    expect(screen.queryByText("Bloqueada")).toBeNull();
  });

  it("filters to the granted ones, opening their areas", async () => {
    stubRede(base());
    await renderEm("/gestao/perfis");

    await userEvent.click(await screen.findByRole("button", { name: "Só as concedidas" }));
    expect(caixa("Aplicar desconto")).toBeVisible();
    expect(screen.queryByRole("checkbox", { name: /Sangria/ })).toBeNull();
  });
});

describe("profile matrix: how to get there", () => {
  it("has a tab on the computer (the jsdom width) for who may see profiles", async () => {
    stubRede(base());
    await renderEm("/gestao/perfis");

    expect(await screen.findByRole("link", { name: "Perfis e permissões" })).toHaveAttribute("href", "/gestao/perfis");
  });

  it("is linked from the people screen on the phone, where the bar has no place for it", async () => {
    larguraDaJanela(390);
    stubRede(base({ "GET /perfis": json([]), "GET /unidades": json([]) }));
    await renderEm("/salao/pessoas");

    const tela = within(await screen.findByRole("main"));
    expect(await tela.findByRole("link", { name: "Perfis e permissões" })).toHaveAttribute("href", "/gestao/perfis");
  });

  it("is reached by the side menu from the people screen on the computer, with no second link", async () => {
    stubRede(base({ "GET /perfis": json([]), "GET /unidades": json([]) }));
    await renderEm("/salao/pessoas");

    const tela = await screen.findByRole("main");
    await within(tela).findByText("Nenhuma pessoa cadastrada");
    expect(screen.getAllByRole("link", { name: "Perfis e permissões" })).toHaveLength(1);
    expect(within(tela).queryByRole("link", { name: "Perfis e permissões" })).toBeNull();
  });
});
