import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { emCadaTela, permitir, type Resposta, responder } from "./capturas";

/**
 * F4-0225: collaborators and the commission rule at /gestao/equipe. The answers of `/equipe/*` below follow openapi.json and stand in for the server only to the extent the screen needs.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=equipe.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Colaborador = components["schemas"]["ColaboradorDto"];
type Comissao = components["schemas"]["ComissaoDto"];

const CENTRO = "0197e2e0-0000-7000-8000-0000000000a1";
const GERENCIA = ["comanda:ver", "perfil:ver", "equipe:ver", "equipe:gerenciar", "comissao:configurar"];
const CONSULTA = ["comanda:ver", "equipe:ver"];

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
const EQUIPE = [
  colab("c1", "Rafael Souza", { usuarioId: "conta-2" }),
  colab("c2", "Carlos Mendes", { comissaoExcecaoPercentual: 6, usuarioId: "conta-3" }),
  colab("c3", "Lívia Teles"),
  colab("c4", "Paula Nunes", { funcao: "caixa", usuarioId: "conta-4" }),
  colab("c5", "Tiago Lima com um nome bem comprido para quebrar a linha", { funcao: "cozinha" }),
  colab("c6", "Diego Alves", { ativo: false }),
];
const REGRA = { percentual: 5, incluirTaxaDeServico: false, abaterDescontos: false, travadaPelaOrganizacao: false };
const COMISSAO: Comissao = {
  vigente: REGRA,
  daOrganizacao: REGRA,
  excecoes: [{ colaboradorId: "c2", nome: "Carlos Mendes", percentual: 6, ativo: true }],
};

interface Opcoes {
  permissoes?: readonly string[];
  lista?: Resposta;
  comissao?: Resposta;
}

async function abrir(
  page: Page,
  { permissoes = GERENCIA, lista = { json: EQUIPE }, comissao = { json: COMISSAO } }: Opcoes = {},
) {
  await permitir(page, permissoes);
  await page.route(
    (url) => url.pathname === "/equipe/colaboradores",
    (route) =>
      route.request().method() === "GET" ? responder(route, lista) : responder(route, { status: 201, json: EQUIPE[0] }),
  );
  await page.route(
    (url) => url.pathname === "/equipe/comissao",
    (route) => responder(route, comissao),
  );
  await page.route(
    (url) => url.pathname === "/unidades",
    (route) =>
      route.fulfill({
        json: [
          { id: CENTRO, nome: "Unidade Centro" },
          { id: "0197e2e0-0000-7000-8000-0000000000a2", nome: "Unidade Praia" },
        ],
      }),
  );
  await page.goto("/gestao/equipe");
}

emCadaTela("equipe", "F4-0225", ({ fotografar }) => {
  test("lists the people of the unit", async ({ page }) => {
    await abrir(page);
    await expect(page.getByText("Rafael Souza").first()).toBeVisible();
    await expect(page.getByText("6% próprio").first()).toBeVisible();
    await fotografar(page, "colaboradores");
  });

  test("opens the register of a person and the form of a new one", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Novo colaborador" }).click();
    await expect(page.getByRole("dialog")).toBeVisible();
    await fotografar(page, "editor");
  });

  test("shows the register with its errors", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Novo colaborador" }).click();
    const janela = page.getByRole("dialog");
    await janela.getByRole("button", { name: "Criar colaborador" }).click();
    await fotografar(page, "editor-erro");
  });

  test("shows the commission rule in layers", async ({ page }) => {
    await abrir(page);
    await page.getByRole("tab", { name: "Regra de comissão" }).click();
    await expect(page.getByText("Percentual próprio")).toBeVisible();
    await fotografar(page, "regra");
  });

  test("shows the rule locked by the organization", async ({ page }) => {
    const travada = { ...REGRA, travadaPelaOrganizacao: true };
    await abrir(page, { comissao: { json: { ...COMISSAO, vigente: travada, daOrganizacao: travada } } });
    await page.getByRole("tab", { name: "Regra de comissão" }).click();
    await expect(page.getByText("Travada pela organização")).toBeVisible();
    await fotografar(page, "regra-travada");
  });

  test("shows the inactive people", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Inativos" }).click();
    await expect(page.getByText("Diego Alves").first()).toBeVisible();
    await fotografar(page, "inativos");
  });

  test("shows the loading state", async ({ page }) => {
    await abrir(page, { lista: "pendente" });
    await expect(
      page.getByLabel("Carregando os colaboradores").or(page.getByText("Carregando os colaboradores")),
    ).toBeVisible();
    await fotografar(page, "carregando");
  });

  test("shows the empty state", async ({ page }) => {
    await abrir(page, { lista: { json: [] } });
    await expect(page.getByText("Nenhum colaborador ainda.")).toBeVisible();
    await fotografar(page, "vazio");
  });

  test("shows the error with a retry", async ({ page }) => {
    await abrir(page, { lista: { status: 500, json: {} } });
    await expect(page.getByText("Não foi possível carregar os colaboradores.")).toBeVisible();
    await fotografar(page, "erro");
  });

  test("shows the read-only view", async ({ page }) => {
    await abrir(page, { permissoes: CONSULTA });
    await expect(page.getByText("Você só consulta a equipe.")).toBeVisible();
    await fotografar(page, "consulta");
  });
});
