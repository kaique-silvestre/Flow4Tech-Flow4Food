import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { ROTULOS } from "../src/features/usuarios/rotulos";
import { semAnimacao } from "./api-simulada";
import { alvosMenoresQue44, emCadaTela, permitir, type Resposta, responder, semRolagemLateral } from "./capturas";

/**
 * F4-0156 captured by F4-0165: the profile x permission matrix at /gestao/perfis and its shortcut on Pessoas. The answers of `/perfis` below follow openapi.json.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=perfis and &view=matriz.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Matriz = components["schemas"]["MatrizDto"];
type Coluna = components["schemas"]["ColunaDaMatrizDto"];
type Regra = components["schemas"]["RegraDto"];

const GERE = [
  "comanda:ver",
  "produto:ver",
  "organizacao:configurar",
  "cliente:ver",
  "reserva:ver",
  "promocao:ver",
  "perfil:ver",
  "perfil:gerir",
  "permissao:atribuir",
];
const CONSULTA = ["comanda:ver", "perfil:ver"];

/** The catalog the server sends, plus one permission the screen has no words for. */
const CATALOGO = [...Object.keys(ROTULOS), "estoque:ajustar"];

const regra = (permissao: string, extra: Partial<Regra> = {}): Regra => ({
  efeito: "allow",
  permissao,
  unidadeDaRegraId: null,
  maxPercentual: null,
  maxValorCentavos: null,
  tetoDiarioCentavos: null,
  ...extra,
});
const padrao = (chave: string, permissoes: readonly string[]): Coluna => ({
  chave,
  nome: chave,
  id: null,
  editavel: false,
  modelo: null,
  acompanhaModelo: false,
  ativo: true,
  bloqueado: false,
  regras: permissoes.map((p) => regra(p)),
});
const personalizado = (id: string, nome: string, regras: Regra[], modelo: string | null = null): Coluna => ({
  chave: id,
  nome,
  id,
  editavel: true,
  modelo,
  acompanhaModelo: false,
  ativo: true,
  bloqueado: false,
  regras,
});

const dono = padrao("dono", CATALOGO);
const conta = padrao("conta", [
  "organizacao:ver-unidades",
  "organizacao:trocar-unidade",
  "sessao:trocar-senha",
  "sessao:ver-proprias",
  "sessao:revogar-propria",
  "conta:gerir-google",
]);
const garcom = personalizado(
  "p0",
  "Garçom",
  [
    regra("comanda:ver"),
    regra("comanda:abrir"),
    regra("comanda:lancar-item"),
    regra("comanda:desconto", { maxPercentual: 5 }),
    regra("produto:ver"),
    regra("mesa:ver"),
  ],
  "garcom",
);
const turno = personalizado("p1", "Gerente de turno", [
  regra("comanda:ver"),
  regra("comanda:abrir"),
  regra("comanda:desconto", { maxPercentual: 15, maxValorCentavos: 5000, tetoDiarioCentavos: 20000 }),
  regra("comanda:cortesia", { maxValorCentavos: 3000 }),
  regra("comanda:fechar", { unidadeDaRegraId: "u1" }),
  regra("caixa:sangria", { efeito: "deny" }),
  regra("caixa:suprimento", { maxValorCentavos: 15000 }),
  regra("produto:ver"),
]);
const daCasa: Coluna = {
  ...personalizado("p2", "Garçom da casa com nome comprido", [regra("comanda:cancelar-item")], "p0"),
  acompanhaModelo: true,
};
const recepcao = personalizado("p3", "Recepção", []);
const PERFIS = [conta, dono, turno, garcom, daCasa, recepcao];
const CONTAS: components["schemas"]["ContaDaListaDto"][] = [
  {
    id: "conta-1",
    nome: "Marina Alves",
    usuario: null,
    dono: true,
    ativa: true,
    unidadeIds: ["u1"],
    perfilIds: [],
    ultimoAcessoEm: null,
    ultimoDispositivo: null,
    ultimoIp: null,
  },
  {
    id: "conta-2",
    nome: "Rafael Costa",
    usuario: "rafael",
    dono: false,
    ativa: true,
    unidadeIds: ["u1"],
    perfilIds: ["p1"],
    ultimoAcessoEm: null,
    ultimoDispositivo: null,
    ultimoIp: null,
  },
];

interface Opcoes {
  permissoes?: readonly string[];
  perfis?: Coluna[];
  leitura?: Resposta;
}

/** `estado.leitura` replaces the answer of the matrix and `estado.escrita` the answer of the save; without them the mock behaves like the server. */
async function abrir(page: Page, { permissoes = GERE, perfis = PERFIS, leitura }: Opcoes = {}, busca = "") {
  const estado: { matriz: Matriz; leitura: Resposta | undefined; escrita: Resposta | undefined } = {
    matriz: { permissoes: CATALOGO, perfis: structuredClone(perfis) },
    leitura,
    escrita: undefined,
  };
  await permitir(page, permissoes);
  // How many people use each profile comes from the accounts.
  await page.route(
    (url) => url.pathname === "/contas",
    (route) => route.fulfill({ json: CONTAS }),
  );
  await page.route(
    (url) => url.pathname.startsWith("/perfis/"),
    (route) => {
      if (route.request().method() === "GET") {
        return responder(route, estado.leitura ?? { json: estado.matriz });
      }

      if (estado.escrita !== undefined) {
        return responder(route, estado.escrita);
      }

      const id = new URL(route.request().url()).pathname.split("/")[2];
      const { regras } = route.request().postDataJSON() as components["schemas"]["SubstituirRegrasRequest"];
      estado.matriz.perfis = estado.matriz.perfis.map((p) => (p.id === id ? { ...p, regras: regras ?? [] } : p));
      return responder(route, { status: 204 });
    },
  );
  await page.goto(`/gestao/perfis${busca}`);
  return estado;
}

const grupo = (page: Page, nome: string) =>
  page.locator("details.perfis-grupo").filter({ has: page.locator("summary", { hasText: new RegExp(`^${nome} ·`) }) });
const abrirGrupo = async (page: Page, nome: string) => {
  await grupo(page, nome).locator("summary").click();
  await expect(grupo(page, nome).getByRole("checkbox").first()).toBeVisible();
};
const caixinha = (page: Page, permissao: string) => page.getByRole("checkbox", { name: new RegExp(`${permissao}$`) });
const item = (page: Page, permissao: string) => page.locator(".perfis-item").filter({ has: caixinha(page, permissao) });
/** Puts the element near the top of the screen, clear of the sticky save bar and the tab bar. */
const aoTopo = (page: Page, permissao: string) =>
  item(page, permissao).evaluate((e) => e.scrollIntoView({ block: "start" }));
const barra = (page: Page) => page.getByRole("region", { name: "Alterações pendentes" });

emCadaTela("perfis", "F4-0156", ({ largura, fotografar }) => {
  test("opens the first editable profile with the areas closed", async ({ page }) => {
    await abrir(page);
    await expect(page.getByRole("heading", { name: "Gerente de turno" })).toBeVisible();
    await expect(page.getByRole("link", { name: "Perfis e permissões" })).toHaveCount(largura >= 500 ? 1 : 0);
    await fotografar(page, "por-perfil");
    await page.locator("details.perfis-grupo").last().scrollIntoViewIfNeeded();
    await fotografar(page, "por-perfil-fim");
  });

  test("puts the list of profiles beside the detail on the computer", async ({ page }) => {
    test.skip(largura < 1000, "on a narrow screen the profiles stay above the detail (prototype)");
    await abrir(page);
    const lista = page.getByRole("group", { name: "Perfis" });
    const detalhe = page.getByRole("region", { name: "Gerente de turno" });
    await expect(detalhe.getByRole("searchbox", { name: "Buscar permissão" })).toBeVisible();
    const [daLista, doDetalhe] = await Promise.all([lista.boundingBox(), detalhe.boundingBox()]);
    expect((daLista?.x ?? 0) + (daLista?.width ?? 0)).toBeLessThan(doDetalhe?.x ?? 0);
    expect(Math.abs((daLista?.y ?? 0) - (doDetalhe?.y ?? 0))).toBeLessThanOrEqual(1);
    // One profile per line, and the list stays in view under the top bar while the permissions scroll.
    const esquerdas = await lista.getByRole("button").evaluateAll((bs) => bs.map((b) => b.getBoundingClientRect().x));
    expect(new Set(esquerdas).size).toBe(1);
    await abrirGrupo(page, "Comandas");
    await grupo(page, "Comandas").getByRole("checkbox").last().scrollIntoViewIfNeeded();
    const conta = lista.getByRole("button", { name: /^Conta/ });
    await expect(conta).toBeInViewport({ ratio: 1 });
    await conta.click({ trial: true });
  });

  test("shows limits, blocks and rules of one unit of an editable profile", async ({ page }) => {
    await abrir(page);
    await abrirGrupo(page, "Comandas");
    await aoTopo(page, "comanda:desconto");
    await expect(item(page, "comanda:desconto").getByLabel("Percentual máximo")).toHaveValue("15");
    await fotografar(page, "grupo-limites");
    await aoTopo(page, "comanda:fechar");
    await expect(item(page, "comanda:fechar").getByText("Tem regra por unidade")).toBeVisible();
    await fotografar(page, "grupo-regra-por-unidade");
    await abrirGrupo(page, "Caixa");
    await aoTopo(page, "caixa:sangria");
    await expect(item(page, "caixa:sangria").getByText("Bloqueada")).toBeVisible();
    await fotografar(page, "grupo-bloqueada");
  });

  test("shows hover and keyboard focus", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Recepção" }).hover();
    await fotografar(page, "hover");
    await page.mouse.move(0, 0);
    await abrirGrupo(page, "Comandas");
    await grupo(page, "Comandas").locator("summary").focus();
    await page.keyboard.press("Tab");
    await expect(grupo(page, "Comandas").getByRole("checkbox").first()).toBeFocused();
    await fotografar(page, "foco");
  });

  test("shows the built-in profiles as read only", async ({ page }) => {
    await abrir(page, {}, "?perfil=dono");
    await expect(page.getByText("Perfil padrão: não é editável.")).toBeVisible();
    await abrirGrupo(page, "Comandas");
    await expect(caixinha(page, "comanda:desconto")).toBeDisabled();
    await fotografar(page, "padrao");
    await page.getByRole("button", { name: /^Conta/ }).click();
    await page.getByRole("button", { name: "Só as concedidas" }).click();
    await expect(caixinha(page, "sessao:trocar-senha")).toBeDisabled();
    await fotografar(page, "padrao-conta");
  });

  test("is only a consultation without the right to manage", async ({ page }) => {
    await abrir(page, { permissoes: CONSULTA });
    await expect(page.getByText("Você só consulta os perfis.")).toBeVisible();
    await abrirGrupo(page, "Comandas");
    await expect(caixinha(page, "comanda:desconto")).toBeDisabled();
    await fotografar(page, "so-consulta");
    await aoTopo(page, "comanda:desconto");
    await expect(item(page, "comanda:desconto").getByText(/até 15% · até R\$\s50,00 por vez/)).toBeVisible();
    await fotografar(page, "so-consulta-limites");
  });

  test("locks what a following profile takes from the model", async ({ page }) => {
    await abrir(page, {}, "?perfil=p2");
    await expect(page.getByText(/Acompanha o perfil Garçom:/)).toBeVisible();
    await fotografar(page, "acompanha-modelo");
    await abrirGrupo(page, "Comandas");
    await aoTopo(page, "comanda:abrir");
    await expect(caixinha(page, "comanda:abrir")).toBeDisabled();
    await fotografar(page, "acompanha-modelo-herdadas");
  });

  test("filters the granted ones and says when there is none", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Só as concedidas" }).click();
    await expect(caixinha(page, "comanda:desconto")).toBeVisible();
    await fotografar(page, "so-concedidas");
    await page.getByRole("button", { name: "Recepção" }).click();
    await page.getByRole("button", { name: "Só as concedidas" }).click();
    await expect(page.getByText("Este perfil não concede nenhuma permissão.")).toBeVisible();
    await fotografar(page, "sem-concedidas");
  });

  test("searches the permissions", async ({ page }) => {
    await abrir(page);
    const campo = page.getByRole("searchbox", { name: "Buscar permissão" });
    await campo.fill("caixa");
    await expect(caixinha(page, "caixa:sangria")).toBeVisible();
    await fotografar(page, "busca");
    await campo.fill("estoque");
    await expect(caixinha(page, "estoque:ajustar")).toBeVisible();
    await fotografar(page, "busca-sem-nome");
    await campo.fill("xyz");
    await expect(page.getByText("Nenhuma permissão com “xyz”.")).toBeVisible();
    await fotografar(page, "busca-sem-resultado");
  });

  test("compares the profiles in the matrix", async ({ page }) => {
    await abrir(page, {}, "?view=matriz");
    const tabela = page.getByRole("table", { name: "Permissões por perfil" });
    await expect(tabela).toBeVisible();
    await fotografar(page, "matriz");
    const regiao = page.getByRole("region", { name: "Matriz comparativa" });
    await regiao.scrollIntoViewIfNeeded();
    await fotografar(page, "matriz-tabela");
    await regiao.evaluate((e) => e.scrollTo(e.scrollWidth, 0));
    await fotografar(page, "matriz-direita");
    await regiao.evaluate((e) => e.scrollTo(0, e.scrollHeight / 3));
    await fotografar(page, "matriz-rolada");
    await regiao.focus();
    await fotografar(page, "matriz-foco");

    await page.getByRole("searchbox", { name: "Buscar permissão" }).fill("sangria");
    await expect(tabela.getByRole("row", { name: /Sangria/ })).toBeVisible();
    await fotografar(page, "matriz-busca");
    await page.getByRole("searchbox", { name: "Buscar permissão" }).fill("xyz");
    await expect(page.getByText("Nenhuma permissão com “xyz”.")).toBeVisible();
    await fotografar(page, "matriz-sem-resultado");
  });

  test("shows the skeleton while the matrix does not answer", async ({ page }) => {
    await abrir(page, { leitura: "pendente" });
    await expect(page.getByRole("status", { name: "Carregando os perfis" })).toBeVisible();
    await fotografar(page, "carregando");
  });

  test("offers to try again when the load fails", async ({ page }) => {
    const estado = await abrir(page, { leitura: { status: 500 } });
    await expect(page.getByRole("button", { name: "Tentar novamente" })).toBeVisible({ timeout: 20_000 });
    await fotografar(page, "erro");
    estado.leitura = undefined;
    await page.getByRole("button", { name: "Tentar novamente" }).click();
    await expect(page.getByRole("heading", { name: "Gerente de turno" })).toBeVisible();
  });

  test("says there is no permission without the right to see", async ({ page }) => {
    await abrir(page, { permissoes: ["comanda:ver"] });
    await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
    await fotografar(page, "sem-permissao");
  });

  test("says there is no permission on a 403 of the matrix", async ({ page }) => {
    await abrir(page, { leitura: { status: 403 } });
    await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible({ timeout: 20_000 });
    await fotografar(page, "sem-permissao-403");
  });

  for (const [nome, permissoes] of [
    ["so-padrao-gestor", GERE],
    ["so-padrao-consulta", CONSULTA],
  ] as const) {
    test(`says there is no profile to edit: ${nome}`, async ({ page }) => {
      await abrir(page, { permissoes, perfis: [conta, dono] });
      await expect(page.getByText(/Ainda não há perfis para editar/)).toBeVisible();
      await expect(page.getByRole("link", { name: "Criar perfis modelo em Usuários" })).toHaveCount(
        nome === "so-padrao-gestor" ? 1 : 0,
      );
      await fotografar(page, nome);
    });
  }

  /** Two changes in the editable profile: one permission ticked and one limit retyped. */
  const alterarDuas = async (page: Page) => {
    await abrirGrupo(page, "Comandas");
    await caixinha(page, "comanda:brinde").check();
    await item(page, "comanda:desconto").getByLabel("Percentual máximo").fill("20");
    await expect(barra(page).getByText("2 alterações")).toBeVisible();
    await aoTopo(page, "comanda:brinde");
  };

  test("keeps the changes in a bar, refuses a percent out of range and discards", async ({ page }) => {
    await abrir(page);
    await alterarDuas(page);
    await fotografar(page, "alteracoes");
    await item(page, "comanda:desconto").getByLabel("Percentual máximo").fill("150");
    await expect(barra(page).getByRole("button", { name: "Salvar" })).toBeDisabled();
    await aoTopo(page, "comanda:desconto");
    await expect(page.getByText("Use um número de 0 a 100.")).toBeVisible();
    await fotografar(page, "percentual-invalido");
    await barra(page).getByRole("button", { name: "Descartar" }).click();
    await expect(barra(page)).toHaveCount(0);
    await fotografar(page, "descartadas");
  });

  test("saves, in flight and done", async ({ page }) => {
    const estado = await abrir(page);
    await alterarDuas(page);
    estado.escrita = "pendente";
    await barra(page).getByRole("button", { name: "Salvar" }).click();
    await expect(barra(page).getByRole("button", { name: "Salvar" })).toBeDisabled();
    await fotografar(page, "salvando");

    await page.reload();
    estado.escrita = undefined;
    await alterarDuas(page);
    await barra(page).getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByText("Perfil salvo. Quem usa este perfil precisa entrar de novo.")).toBeAttached();
    await expect(barra(page)).toHaveCount(0);
    await fotografar(page, "salvo-onde-estava");
    await page.getByRole("heading", { name: "Gerente de turno" }).scrollIntoViewIfNeeded();
    await fotografar(page, "salvo-aviso");
  });

  for (const [nome, resposta, texto] of [
    [
      "salvar-400",
      { status: 400, json: { codigo: "invalido" } },
      "O servidor recusou estas regras. Confira os limites.",
    ],
    ["salvar-403", { status: 403 }, "Você não tem permissão para isso."],
    [
      "salvar-404",
      { status: 404, json: { codigo: "nao-encontrado" } },
      "Este perfil não existe mais. Atualize a tela.",
    ],
    [
      "salvar-409",
      { status: 409, json: { codigo: "perfil-de-fabrica" } },
      "Perfil padrão: não é editável. Atualize a tela.",
    ],
    ["salvar-erro", { status: 500 }, "Não foi possível salvar. Tente de novo."],
    ["salvar-sem-conexao", "rede", "Sem conexão. Tente de novo."],
  ] as const) {
    test(`keeps the changes and says why: ${nome}`, async ({ page }) => {
      const estado = await abrir(page);
      estado.escrita = resposta;
      await alterarDuas(page);
      await barra(page).getByRole("button", { name: "Salvar" }).click();
      await expect(barra(page).getByRole("alert").filter({ hasText: texto })).toBeInViewport({ ratio: 1 });
      await expect(barra(page).getByText("2 alterações")).toBeVisible();
      await fotografar(page, nome);
    });
  }

  test("reaches the screen from Pessoas", async ({ page }) => {
    const perfis: components["schemas"]["PerfilDto"][] = [
      {
        id: "p1",
        nome: "Gerente de turno",
        modelo: null,
        acompanhaModelo: false,
        regras: turno.regras,
        ativo: true,
        bloqueado: false,
        modeloChave: null,
      },
    ];
    await permitir(page, GERE);
    for (const [caminho, json] of [
      ["/contas", CONTAS],
      ["/perfis", perfis],
      ["/unidades", [{ id: "u1", nome: "Unidade Centro" }]],
    ] as const) {
      await page.route(
        (url) => url.pathname === caminho,
        (route) => route.fulfill({ json }),
      );
    }

    await page.goto("/salao/pessoas");
    // The phone has no menu item for the profiles, so the people screen links to them; above it the side menu does.
    const atalho = page
      .getByRole(largura < 500 ? "main" : "navigation")
      .getByRole("link", { name: "Perfis e permissões" });
    await expect(atalho).toBeVisible();
    await expect(page.getByRole(largura < 500 ? "list" : "table", { name: "Pessoas" })).toBeVisible();
    await fotografar(page, "atalho-em-pessoas");
  });

  test("confirms the save where the person saved", async ({ page }) => {
    await abrir(page);
    await alterarDuas(page);
    await barra(page).getByRole("button", { name: "Salvar" }).click();
    const aviso = page.getByText("Perfil salvo. Quem usa este perfil precisa entrar de novo.");
    await expect(barra(page)).toHaveCount(0);
    await expect(aviso).toBeInViewport({ ratio: 1 });
    await semAnimacao(page);
    await fotografar(page, "salvo-onde-salvou");
  });

  test("shows every column of the matrix beside the fixed permission column", async ({ page }) => {
    await abrir(page, {}, "?view=matriz");
    const regiao = page.getByRole("region", { name: "Matriz comparativa" });
    await expect(regiao).toBeVisible();
    await semAnimacao(page);
    const sobra = await regiao.evaluate((e) => {
      const colunas = [...e.querySelectorAll("thead th")].map((th) => th.getBoundingClientRect().width);
      const [fixa = 0, ...perfis] = colunas;
      return Math.floor(e.clientWidth - fixa - Math.max(...perfis));
    });
    expect(sobra).toBeGreaterThanOrEqual(0);
  });

  test("keeps the controls of the profile view at 44 px", async ({ page }) => {
    await abrir(page);
    await alterarDuas(page);
    await semAnimacao(page);
    expect(await alvosMenoresQue44(page.getByRole("main"))).toEqual([]);
  });

  test("scrolls the matrix inside its region, not the page", async ({ page }) => {
    await abrir(page, {}, "?view=matriz");
    await expect(page.getByRole("table", { name: "Permissões por perfil" })).toBeVisible();
    await semAnimacao(page);
    await semRolagemLateral(page);
  });

  test("shows every permission code of the matrix whole", async ({ page }) => {
    await abrir(page, {}, "?view=matriz");
    const regiao = page.getByRole("region", { name: "Matriz comparativa" });
    await expect(regiao).toBeVisible();
    await semAnimacao(page);
    const cortados = await regiao
      .locator("tbody code")
      .evaluateAll((codigos) => codigos.filter((c) => c.scrollWidth > c.clientWidth).map((c) => c.textContent));
    expect(cortados).toEqual([]);
  });

  test("keeps the profile names on top of the matrix as 44 px targets", async ({ page }) => {
    await abrir(page, {}, "?view=matriz");
    const regiao = page.getByRole("region", { name: "Matriz comparativa" });
    await expect(regiao).toBeVisible();
    await semAnimacao(page);
    expect(await alvosMenoresQue44(regiao)).toEqual([]);
  });
});
