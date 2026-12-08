import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { type APIRequestContext, expect, type Page, test } from "@playwright/test";
import { lerSeed, SENHA } from "./seed";

const shots = join(import.meta.dirname, "..", "e2e-results", "screenshots");
mkdirSync(shots, { recursive: true });

const seed = lerSeed();
test.use({
  locale: "pt-BR",
  launchOptions: {
    args: ["--no-sandbox", "--lang=pt-BR"],
    ...(process.env["PW_CHROMIUM"] ? { executablePath: process.env["PW_CHROMIUM"] } : {}),
  },
});
test.skip(!process.env["E2E_API"] || seed === null, "needs the API running, the seed and E2E_API=1");

/** Every shot is taken at rest: transitions off, an open sheet fully in place, both themes. */
async function shoot(page: Page, name: string) {
  await page.addStyleTag({
    content: "*, *::before, *::after { transition: none !important; animation: none !important; }",
  });
  const folhas = page.getByRole("dialog");
  for (let i = 0; i < (await folhas.count()); i += 1) {
    await expect(folhas.nth(i)).toHaveCSS("transform", /none|matrix\(1, 0, 0, 1, 0, 0\)/);
  }

  const size = page.viewportSize();
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    await page.screenshot({ path: join(shots, `${name}-${tema}-${size?.width ?? 0}x${size?.height ?? 0}.png`) });
  }

  await page.emulateMedia({ colorScheme: "light" });
}

async function semHorizontal(page: Page) {
  const m = await page.evaluate(() => ({
    scroll: document.documentElement.scrollWidth,
    client: document.documentElement.clientWidth,
  }));
  expect(m.scroll).toBeLessThanOrEqual(m.client);
}

async function alvosPequenos(page: Page) {
  return page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>("a, button, input, select, textarea")]
      .filter((el) => el.closest("[aria-hidden=true]") === null)
      .map((el) => ({
        nome: el.textContent?.trim() || el.getAttribute("aria-label") || el.tagName,
        r: el.getBoundingClientRect(),
      }))
      .filter(({ r }) => r.width > 0 && (r.width < 44 || r.height < 44))
      .map(({ nome, r }) => `${nome} ${Math.round(r.width)}x${Math.round(r.height)}`),
  );
}

async function axe(page: Page, tela: string) {
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    await page.addStyleTag({
      content: "*, *::before, *::after { transition: none !important; animation: none !important; }",
    });
    const r = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(
      r.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`),
      `${tela}/${tema}`,
    ).toEqual([]);
  }

  await page.emulateMedia({ colorScheme: "light" });
}

async function entrar(page: Page, usuario: string) {
  await page.goto("/salao/entrar");
  await page.getByLabel("Usuário ou e-mail").fill(usuario);
  if (!usuario.includes("@")) {
    await page.getByLabel("Código da organização").fill(seed!.organizacaoA);
  }

  await page.getByLabel("Senha").fill(SENHA);
  await page.getByRole("button", { name: "Entrar" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();
}

/** On the phone the screens without a tab are reached through "Mais". */
async function pelasAbas(page: Page, tela: string) {
  await page.getByRole("link", { name: "Mais" }).click();
  await page.getByRole("link", { name: tela }).click();
}

/** By address: it also leaves from an open comanda, which has no tab bar on the phone. */
async function sair(page: Page) {
  await page.goto("/salao/mais");
  await page.getByRole("button", { name: "Sair" }).click();
}

async function paraCardapio(page: Page) {
  await pelasAbas(page, "Cardápio");
  await expect(page.getByRole("heading", { level: 1, name: "Cardápio" })).toBeVisible();
  await expect(page.getByRole("switch", { name: "Acabou: Chopp 300ml" })).toBeVisible();
}

/** A comanda opened from another device by the waiter, so the waiter's grid can be looked at in the browser. */
async function comandaDoGarcom(request: APIRequestContext, baseURL: string, nome: string) {
  const headers = { "X-F4T-Csrf": "1", Origin: baseURL };
  const login = await request.post("/login", {
    headers,
    data: { organizacaoDoLogin: seed!.organizacaoA, usuario: "garcom2", senha: SENHA },
  });
  expect(login.ok()).toBeTruthy();
  const auth = { ...headers, Authorization: `Bearer ${((await login.json()) as { accessToken: string }).accessToken}` };
  const aberta = await request.post("/comandas", {
    headers: auth,
    data: { identificacao: nome, mesaId: null, pessoas: null },
  });
  expect(aberta.ok()).toBeTruthy();
}

test("the owner marks a product as 'acabou' on the phone and the waiter's grid shows it, then everything is put back", async ({
  page,
  request,
  baseURL,
}) => {
  test.setTimeout(120_000);
  const nome = `Cardapio ${Date.now() % 100000}`;
  await comandaDoGarcom(request, baseURL!, nome);

  await entrar(page, "dono@bar-a.test");
  await paraCardapio(page);
  // The tab bar stays pinned to the bottom of the screen on a long list.
  await expect(page.getByRole("navigation", { name: "Seções do salão" })).toBeInViewport({ ratio: 1 });
  await shoot(page, "49-cardapio-lista");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  await axe(page, "cardapio");

  // One tap: 'acabou'.
  const acabou = page.getByRole("switch", { name: "Acabou: Chopp 300ml" });
  await acabou.click();
  await expect(acabou).toHaveAttribute("aria-checked", "true");
  await expect(page.getByRole("list", { name: "Bebidas" }).getByText("Acabou").first()).toBeVisible();
  await shoot(page, "49-cardapio-acabou");

  // The status chips narrow the list too, each with its tally.
  const situacoes = page.getByRole("group", { name: "Situação" });
  await situacoes.getByRole("button", { name: /^Acabou \d+$/ }).click();
  await expect(page.getByRole("switch", { name: "Acabou: Chopp 300ml" })).toBeVisible();
  await expect(page.getByRole("switch", { name: "Acabou: Porção de batata" })).toHaveCount(0);
  await situacoes.getByRole("button", { name: /^Todos \d+$/ }).click();

  // Search narrows the list.
  await page.getByRole("searchbox", { name: "Buscar produto" }).fill("batata");
  await expect(page.getByRole("switch", { name: "Acabou: Porção de batata" })).toBeVisible();
  await expect(page.getByRole("switch", { name: "Acabou: Chopp 300ml" })).toHaveCount(0);
  await shoot(page, "49-cardapio-busca");
  await page.getByRole("searchbox", { name: "Buscar produto" }).fill("zzzz");
  await expect(page.getByText(/Nada com “zzzz”/)).toBeVisible();
  await shoot(page, "49-cardapio-busca-vazia");
  await page.getByRole("searchbox", { name: "Buscar produto" }).fill("");

  try {
    // The waiter signs in: the product that ran out is marked in the grid and cannot be added.
    await sair(page);
    await expect(page).toHaveURL(/\/salao\/entrar$/);
    await entrar(page, "garcom2");
    await page.getByText(nome).first().click();
    await expect(page.getByRole("heading", { level: 2, name: nome })).toBeVisible();
    await page.getByRole("searchbox", { name: "Buscar produto" }).fill("chopp");
    await expect(page.getByText("Chopp 300ml")).toBeVisible();
    await expect(page.getByText("Acabou")).toBeVisible();
    await expect(page.getByRole("button", { name: "Adicionar Chopp 300ml" })).toHaveCount(0);
    await page.getByRole("searchbox", { name: "Buscar produto" }).fill("refri");
    await expect(page.getByRole("button", { name: "Adicionar Refrigerante lata" })).toBeVisible();
    await page.getByRole("searchbox", { name: "Buscar produto" }).fill("chopp");
    await shoot(page, "49-grade-do-garcom-acabou");
    await semHorizontal(page);
    await axe(page, "grade-acabou");
  } finally {
    // Put it back, whatever happened above.
    await sair(page);
    await expect(page).toHaveURL(/\/salao\/entrar$/);
    await entrar(page, "dono@bar-a.test");
    await paraCardapio(page);
    const de_novo = page.getByRole("switch", { name: "Acabou: Chopp 300ml" });
    if ((await de_novo.getAttribute("aria-checked")) === "true") {
      await de_novo.click();
    }

    await expect(de_novo).toHaveAttribute("aria-checked", "false");
  }

  // Deactivate and reactivate: the row says so in words.
  const ativo = page.getByRole("switch", { name: "Ativo: Água sem gás" });
  await ativo.click();
  await expect(ativo).toHaveAttribute("aria-checked", "false");
  const semGas = page.getByRole("listitem").filter({ hasText: "Água sem gás" });
  await expect(semGas.getByText("Inativo", { exact: true })).toBeVisible();
  await shoot(page, "49-cardapio-inativo");
  await ativo.click();
  await expect(ativo).toHaveAttribute("aria-checked", "true");
});

test("the owner changes a price and sets a promotion in the sheet, and the sheet refuses a bad promotion", async ({
  page,
}) => {
  test.setTimeout(120_000);
  await entrar(page, "dono@bar-a.test");
  await paraCardapio(page);

  await page.getByRole("button", { name: "Preço de Refrigerante lata" }).click();
  const folha = page.getByRole("dialog", { name: "Preço de Refrigerante lata" });
  await expect(folha.getByLabel("Preço normal")).toHaveValue(/7,00/);
  await shoot(page, "49-preco-folha");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  await axe(page, "preco-folha");

  // A bad promotion is explained before anything is sent.
  await folha.getByLabel("Preço promocional").fill("900");
  await folha.getByRole("button", { name: "Salvar preço" }).click();
  await expect(folha.getByText(/precisa ser menor que o preço normal/)).toBeVisible();
  await shoot(page, "49-preco-folha-erro");

  // A real promotion, then the price put back.
  await folha.getByLabel("Preço promocional").fill("500");
  await folha.getByLabel("Promoção começa").fill("01/01/2020 10:00");
  await folha.getByLabel("Promoção termina").fill("01/01/2099 10:00");
  await folha.getByRole("button", { name: "Salvar preço" }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  const linha = page.getByRole("listitem").filter({ hasText: "Refrigerante lata" });
  await expect(linha.getByText("Promoção")).toBeVisible();
  await expect(linha).toContainText(/R\$\s5,00/);
  await shoot(page, "49-cardapio-promocao");

  await page.getByRole("button", { name: "Preço de Refrigerante lata" }).click();
  const volta = page.getByRole("dialog", { name: "Preço de Refrigerante lata" });
  await volta.getByLabel("Preço promocional").fill("");
  await volta.getByRole("button", { name: "Salvar preço" }).click();
  await expect(page.getByRole("dialog")).toHaveCount(0);
  await expect(linha.getByText("Promoção")).toHaveCount(0);
  await expect(linha).toContainText(/R\$\s7,00/);
});

test("the states of the screen: loading, error, forbidden by the server, empty, price denied, conflict, no connection", async ({
  page,
}) => {
  test.setTimeout(120_000);
  await entrar(page, "dono@bar-a.test");

  // Loading: the products request is held.
  let soltar: () => void = () => undefined;
  const segurada = new Promise<void>((resolve) => {
    soltar = resolve;
  });
  await page.route("**/cardapio/produtos/gestao", async (rota) => {
    await segurada;
    await rota.fallback();
  });
  await pelasAbas(page, "Cardápio");
  await expect(page.getByRole("status", { name: "Carregando o cardápio" })).toBeVisible();
  await shoot(page, "49-cardapio-carregando");
  await semHorizontal(page);
  soltar();
  await expect(page.getByRole("heading", { level: 1, name: "Cardápio" })).toBeVisible();
  await page.unroute("**/cardapio/produtos/gestao");

  // Error.
  await page.route("**/cardapio/produtos/gestao", (rota) => rota.fulfill({ status: 500, body: "{}" }));
  await page.reload();
  await expect(page.getByText("Não foi possível carregar o cardápio.")).toBeVisible();
  await shoot(page, "49-cardapio-erro");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  await page.unroute("**/cardapio/produtos/gestao");

  // Forbidden by the server: a bare 403, no reason.
  await page.route("**/cardapio/produtos/gestao", (rota) => rota.fulfill({ status: 403 }));
  await page.reload();
  await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
  await shoot(page, "49-cardapio-proibido");
  await semHorizontal(page);
  await page.unroute("**/cardapio/produtos/gestao");

  // Empty menu.
  await page.route("**/cardapio/produtos/gestao", (rota) => rota.fulfill({ json: [] }));
  await page.reload();
  await expect(page.getByText(/Nenhum produto no cardápio ainda/)).toBeVisible();
  await shoot(page, "49-cardapio-vazio");
  await semHorizontal(page);
  await page.unroute("**/cardapio/produtos/gestao");

  // Price above the limit: the server answers a bare 403 and the sheet stays open with the generic message.
  await page.reload();
  await expect(page.getByRole("switch", { name: "Acabou: Chopp 300ml" })).toBeVisible();
  await page.route("**/cardapio/produtos/*", async (rota) => {
    if (rota.request().method() === "PUT") {
      await rota.fulfill({ status: 403 });
    } else {
      await rota.fallback();
    }
  });
  await page.getByRole("button", { name: "Preço de Chopp 300ml" }).click();
  const folha = page.getByRole("dialog", { name: "Preço de Chopp 300ml" });
  await folha.getByLabel("Preço normal").fill("9900");
  await folha.getByRole("button", { name: "Salvar preço" }).click();
  await expect(folha.getByRole("alert")).toHaveText("Você não tem permissão para isso.");
  await shoot(page, "49-preco-negado");
  await semHorizontal(page);
  await folha.getByRole("button", { name: "Cancelar" }).click();

  // A switch refused by the server (403) and one in conflict (409) say so on the row; the switch stays where it was.
  await page.getByRole("switch", { name: "Acabou: Chopp 300ml" }).click();
  await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
  await expect(page.getByRole("switch", { name: "Acabou: Chopp 300ml" })).toHaveAttribute("aria-checked", "false");
  await shoot(page, "49-cardapio-linha-negada");
  await page.unroute("**/cardapio/produtos/*");

  await page.route("**/cardapio/produtos/*", async (rota) => {
    if (rota.request().method() === "PUT") {
      await rota.fulfill({ status: 409, json: { codigo: "versao-desatualizada" } });
    } else {
      await rota.fallback();
    }
  });
  await page.getByRole("switch", { name: "Acabou: Água sem gás" }).click();
  await expect(page.getByText(/foi alterado em outro aparelho/)).toBeVisible();
  await shoot(page, "49-cardapio-conflito");
  await semHorizontal(page);
  await page.unroute("**/cardapio/produtos/*");

  // No connection: the write cannot go out. Start from a clean screen so the shot shows only this message.
  await page.reload();
  await expect(page.getByRole("switch", { name: "Acabou: Refrigerante lata" })).toBeVisible();
  await page.route("**/cardapio/produtos/*", async (rota) => {
    if (rota.request().method() === "PUT") {
      await rota.abort("connectionfailed");
    } else {
      await rota.fallback();
    }
  });
  await page.getByRole("switch", { name: "Acabou: Refrigerante lata" }).click();
  const aviso = page.getByText("Sem conexão. Tente de novo.");
  await expect(aviso).toBeVisible();
  await aviso.evaluate((el) => el.scrollIntoView({ block: "center" }));
  await shoot(page, "49-cardapio-sem-conexao");
  await page.unroute("**/cardapio/produtos/*");
});

test("a person without the right to manage products has no tab and the direct route says no", async ({ page }) => {
  await entrar(page, "garcom2");
  const abas = page.getByRole("navigation", { name: "Seções do salão" });
  await expect(abas.getByRole("link", { name: "Comandas" })).toBeVisible();
  await abas.getByRole("link", { name: "Mais" }).click();
  await expect(page.getByRole("button", { name: "Sair" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Cardápio" })).toHaveCount(0);
  await page.goto("/salao/cardapio");
  await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
  await shoot(page, "49-cardapio-sem-permissao");
});

test.describe("from 500px: table and product window (F4-0183)", () => {
  // A computer inside the phone project (cardapio.spec runs only in the phone projects, and once is enough).
  test.use({ viewport: { width: 1440, height: 900 }, isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

  test("the owner filters the table, marks 'acabou' on a row and edits the product in its window", async ({
    page,
  }, info) => {
    test.skip(info.project.name !== "phone-390x844", "the viewport is set by this test");
    test.setTimeout(120_000);
    await entrar(page, "dono@bar-a.test");
    await page.getByRole("link", { name: "Cardápio" }).click();
    const tabela = page.getByRole("table", { name: "Produtos" });
    await expect(tabela).toBeVisible();
    await expect(page.getByRole("region", { name: "Resumo" })).toContainText("Produtos ativos");
    await expect(page.getByText(/^Mostrando 1 a \d+ de \d+$/)).toBeVisible();
    await shoot(page, "183-cardapio-tabela");
    await semHorizontal(page);
    await axe(page, "cardapio-tabela");

    // Search, then one tap on the row and back.
    await page.getByRole("searchbox", { name: "Buscar produto" }).fill("chopp 300");
    await expect(tabela.getByRole("row")).toHaveCount(2);
    await page.getByRole("button", { name: "Acabou: Chopp 300ml" }).click();
    const voltou = page.getByRole("button", { name: "Voltou: Chopp 300ml" });
    await expect(voltou).toBeVisible();
    await expect(tabela.getByRole("row").nth(1)).toContainText("Acabou");
    await shoot(page, "183-cardapio-tabela-acabou");
    await voltou.click();
    await expect(page.getByRole("button", { name: "Acabou: Chopp 300ml" })).toBeVisible();

    // The window of the product: the switch saves at once, the price saves from its bar.
    await page.getByRole("button", { name: "Abrir Chopp 300ml" }).click();
    const janela = page.getByRole("dialog", { name: "Chopp 300ml" });
    await expect(janela.getByLabel("Preço normal")).toBeVisible();
    await shoot(page, "183-cardapio-janela");
    await semHorizontal(page);
    await axe(page, "cardapio-janela");
    const ativo = janela.getByRole("switch", { name: "Ativo: Chopp 300ml" });
    await ativo.click();
    await expect(ativo).toHaveAttribute("aria-checked", "false");
    await expect(janela).toHaveAccessibleDescription(/Inativo$/);
    await ativo.click();
    await expect(ativo).toHaveAttribute("aria-checked", "true");
    await janela.getByRole("button", { name: "Salvar", exact: true }).click();
    await expect(page.getByRole("dialog")).toHaveCount(0);

    // The keyboard opens the same window from the row, Escape closes it and the focus returns to the row.
    const linha = tabela.getByRole("row").nth(1);
    await linha.focus();
    await page.keyboard.press("Enter");
    await expect(janela).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await expect(linha).toBeFocused();

    // Nothing found, and the way out.
    await page.getByRole("searchbox", { name: "Buscar produto" }).fill("zzzz");
    await expect(page.getByText(/Nada com “zzzz”/)).toBeVisible();
    await shoot(page, "183-cardapio-busca-vazia");
    await page.getByRole("button", { name: "Limpar filtros" }).click();
    await expect(tabela).toBeVisible();

    // The tablet keeps the table inside the page.
    await page.setViewportSize({ width: 820, height: 1180 });
    await expect(tabela).toBeVisible();
    await semHorizontal(page);
    await shoot(page, "183-cardapio-tabela");

    // The import on the same size: the buttons sit in the header and the errors in a table.
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.getByRole("link", { name: "Importar por planilha" }).click();
    await expect(page.getByRole("heading", { level: 1, name: "Importar cardápio" })).toBeVisible();
    await page.getByLabel("Arquivo da planilha").setInputFiles({
      name: "erro.csv",
      mimeType: "text/csv",
      buffer: Buffer.from(
        "tipo;codigo;nome;preco;categoria;grupo;minimo;maximo\ncategoria;;Importados;;;;;\nproduto;E1;Prato;abc;Importados;;;",
        "utf8",
      ),
    });
    await expect(page.getByRole("table", { name: "Erros da planilha" })).toContainText("preco");
    await shoot(page, "183-importar-erros");
    await semHorizontal(page);
    await axe(page, "importar-erros");
    await page.getByRole("navigation", { name: "Você está em" }).getByRole("link", { name: "Cardápio" }).click();
    await expect(tabela).toBeVisible();
  });
});

test("phone: categories and the product window with its options (F4-0192)", async ({ page }) => {
  test.setTimeout(120_000);
  await entrar(page, "dono@bar-a.test");
  await paraCardapio(page);
  await page.getByRole("tab", { name: "Categorias" }).click();
  await expect(page.getByRole("list", { name: "Categorias" })).toBeVisible();
  await shoot(page, "192-categorias-celular");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  await axe(page, "categorias-celular");

  await page.getByRole("tab", { name: "Produtos" }).click();
  await page.getByRole("button", { name: "Editar Chopp 300ml" }).click();
  const janela = page.getByRole("dialog", { name: "Chopp 300ml" });
  await expect(janela.getByLabel("Nome")).toHaveValue("Chopp 300ml");
  await shoot(page, "192-produto-celular");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  await axe(page, "produto-celular");
  await janela.getByRole("tab", { name: "Opções" }).click();
  await expect(janela.getByRole("button", { name: "Salvar opções do produto" })).toBeVisible();
  await janela.getByRole("button", { name: "Novo grupo" }).click();
  const grupo = page.getByRole("dialog", { name: "Novo grupo de opções" });
  await expect(grupo.getByLabel("Nome do grupo")).toBeVisible();
  await shoot(page, "192-grupo-celular");
  await semHorizontal(page);
  await axe(page, "grupo-celular");
});

test.describe("menu functions on the computer (F4-0192)", () => {
  test.use({ viewport: { width: 1440, height: 900 }, isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

  test("category, new product, data, unit price and options against the real API", async ({ page }, info) => {
    test.skip(info.project.name !== "phone-390x844", "the viewport is set by this test");
    test.setTimeout(120_000);
    const n = Date.now() % 100000;
    await entrar(page, "dono@bar-a.test");
    await page.getByRole("link", { name: "Cardápio" }).click();

    // A category and a subcategory inside it.
    await page.getByRole("tab", { name: "Categorias" }).click();
    await expect(page).toHaveURL(/aba=categorias/);
    await page.getByRole("button", { name: "Nova categoria" }).click();
    let folha = page.getByRole("dialog", { name: "Nova categoria" });
    await folha.getByLabel("Nome").fill(`Teste ${n}`);
    await folha.getByRole("button", { name: "Criar" }).click();
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await page.getByRole("button", { name: `Nova subcategoria em Teste ${n}` }).click();
    folha = page.getByRole("dialog", { name: "Nova subcategoria" });
    await folha.getByLabel("Nome").fill(`Sub ${n}`);
    await folha.getByRole("button", { name: "Criar" }).click();
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await page.getByRole("button", { name: `Renomear Sub ${n}` }).click();
    folha = page.getByRole("dialog", { name: "Renomear categoria" });
    await folha.getByLabel("Nome").fill(`Filha ${n}`);
    await folha.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("table", { name: "Categorias" })).toContainText(`Filha ${n}`);
    await shoot(page, "192-categorias");
    await semHorizontal(page);
    await axe(page, "categorias");

    // A new product in it.
    await page.getByRole("tab", { name: "Produtos" }).click();
    await page.getByRole("button", { name: "Novo produto" }).click();
    const novo = page.getByRole("dialog", { name: "Novo produto" });
    await novo.getByLabel("Nome").fill(`Produto ${n}`);
    await novo.getByLabel("Código curto").fill(`E${n}`);
    await novo.getByLabel("Categoria").selectOption({ label: `Filha ${n}` });
    await novo.getByLabel("Preço normal").fill("1000");
    await shoot(page, "192-produto-novo");
    await axe(page, "produto-novo");
    await novo.getByRole("button", { name: "Criar produto" }).click();
    await expect(page.getByRole("dialog")).toHaveCount(0);

    // Data, then the price of this unit.
    await page.getByRole("searchbox", { name: "Buscar produto" }).fill(`E${n}`);
    await page.getByRole("button", { name: `Abrir Produto ${n}` }).click();
    await page.getByRole("dialog").getByLabel("Nome").fill(`Editado ${n}`);
    await page.getByRole("dialog").getByRole("button", { name: "Salvar", exact: true }).click();
    await expect(page.getByRole("dialog")).toHaveCount(0);
    await page.getByRole("button", { name: `Abrir Editado ${n}` }).click();
    const janela = page.getByRole("dialog", { name: `Editado ${n}` });
    await janela.getByLabel("Preço nesta unidade").fill("1100");
    await janela.getByRole("button", { name: "Definir na unidade" }).click();
    await expect(janela.getByText(/Esta unidade tem preço próprio de R\$\s11,00/)).toBeVisible();
    await shoot(page, "192-preco-da-unidade");
    await axe(page, "preco-da-unidade");
    await janela.getByRole("button", { name: "Remover da unidade" }).click();
    await expect(janela.getByText(/Esta unidade tem preço próprio/)).toHaveCount(0);

    // A group of options, created, linked and edited.
    await janela.getByRole("tab", { name: "Opções" }).click();
    await janela.getByRole("button", { name: "Novo grupo" }).click();
    let grupo = page.getByRole("dialog", { name: "Novo grupo de opções" });
    await grupo.getByLabel("Nome do grupo").fill(`Grupo ${n}`);
    await grupo.getByLabel("Nome da opção 1").fill("Bacon");
    await grupo.getByLabel("Preço adicional da opção 1").fill("300");
    await shoot(page, "192-grupo");
    await axe(page, "grupo");
    await grupo.getByRole("button", { name: "Salvar grupo" }).click();
    await expect(janela.getByRole("checkbox", { name: `Grupo ${n}` })).toBeChecked();
    await janela.getByRole("button", { name: "Salvar opções do produto" }).click();
    await expect(janela.getByText("Opções salvas.")).toBeVisible();
    await shoot(page, "192-opcoes");
    await axe(page, "opcoes");
    await janela.getByRole("button", { name: `Editar grupo Grupo ${n}` }).click();
    grupo = page.getByRole("dialog", { name: "Editar grupo de opções" });
    await grupo.getByRole("switch", { name: "Grupo ativo" }).click();
    await grupo.getByRole("button", { name: "Salvar grupo" }).click();
    await expect(janela.getByText(/grupo inativo/).first()).toBeVisible();

    // Leave the menu as the other specs expect it.
    await janela.getByRole("tab", { name: "Produto", exact: true }).click();
    await janela.getByRole("switch", { name: `Ativo: Editado ${n}` }).click();
    await expect(janela.getByRole("switch", { name: `Ativo: Editado ${n}` })).toHaveAttribute("aria-checked", "false");
    await page.keyboard.press("Escape");
    await page.getByRole("tab", { name: "Categorias" }).click();
    await page.getByRole("button", { name: `Desativar Teste ${n}` }).click();
    await page.getByRole("dialog").getByRole("button", { name: "Desativar" }).click();
    await expect(page.getByRole("button", { name: `Ativar Teste ${n}` })).toBeVisible();
  });
});
