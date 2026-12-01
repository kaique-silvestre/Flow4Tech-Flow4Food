import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { type APIRequestContext, expect, type Locator, type Page, test } from "@playwright/test";
import { lerSeed, SENHA } from "./seed";

const shots = join(import.meta.dirname, "..", "e2e-results", "screenshots");
mkdirSync(shots, { recursive: true });

const seed = lerSeed();
test.skip(!process.env["E2E_API"] || seed === null, "needs the API running, the seed and E2E_API=1");

async function shoot(page: Page, name: string) {
  // Every shot is taken at rest: transitions off, and an open sheet fully in place (never halfway through its slide).
  await page.addStyleTag({
    content: "*, *::before, *::after { transition: none !important; animation: none !important; }",
  });
  const folhas = page.getByRole("dialog");
  for (let i = 0; i < (await folhas.count()); i += 1) {
    await expect(folhas.nth(i)).toHaveCSS("transform", /none|matrix\(1, 0, 0, 1, 0, 0\)/);
  }

  const size = page.viewportSize();
  await page.screenshot({ path: join(shots, `${name}-${size?.width ?? 0}x${size?.height ?? 0}.png`) });
}

async function shootNosTemas(page: Page, name: string) {
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    await shoot(page, `${name}-${tema}`);
  }

  await page.emulateMedia({ colorScheme: "light" });
}

async function semViolacoes(page: Page, tela: string) {
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    const r = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(
      r.violations.map((v) => ({ regra: v.id, alvos: v.nodes.map((n) => n.target.join(" ")) })),
      `${tela}/${tema}`,
    ).toEqual([]);
  }

  await page.emulateMedia({ colorScheme: "light" });
}

/** Every control of this part of the screen is at least 44x44 (touch). */
async function alvosPequenos(raiz: Locator) {
  return raiz.evaluate((no) =>
    [...no.querySelectorAll<HTMLElement>("a, button, input, select, textarea")]
      .map((el) => ({
        nome: el.textContent?.trim() || el.getAttribute("aria-label") || el.tagName,
        r: el.getBoundingClientRect(),
      }))
      .filter(({ r }) => r.width > 0 && (r.width < 44 || r.height < 44))
      .map(({ nome, r }) => `${nome} ${Math.round(r.width)}x${Math.round(r.height)}`),
  );
}

/**
 * `vite preview` does not proxy "/clientes?busca=..." (the proxy pattern of vite.config.ts ends in "(/|$)", and the address it sees carries the query), so the search is handed to the API here.
 * Production (Caddy, Vercel) matches the path alone.
 */
async function levarBuscaAApi(page: Page) {
  await page.route(
    (url) => url.pathname === "/clientes" && url.search !== "",
    async (rota) => {
      const url = new URL(rota.request().url());
      const api = process.env["API_URL"] ?? "http://127.0.0.1:8080";
      await rota.fulfill({ response: await rota.fetch({ url: `${api}${url.pathname}${url.search}` }) });
    },
  );
}

/** A customer with the consent in force, made straight through the API. */
async function cliente(request: APIRequestContext, baseURL: string, nome: string) {
  const headers = { "X-F4T-Csrf": "1", Origin: baseURL };
  const login = await request.post("/login", { headers, data: { email: "dono@bar-a.test", senha: SENHA } });
  expect(login.ok()).toBeTruthy();
  const auth = { ...headers, Authorization: `Bearer ${((await login.json()) as { accessToken: string }).accessToken}` };
  const criado = await request.post("/clientes", {
    headers: auth,
    data: {
      nome,
      telefone: null,
      email: null,
      documento: null,
      consentimento: { concedido: true, finalidade: "atendimento", versaoDoTexto: "1" },
      confirmarDuplicidade: true,
    },
  });
  expect(criado.status()).toBe(201);
}

async function semHorizontal(page: Page) {
  const m = await page.evaluate(() => ({
    scroll: document.documentElement.scrollWidth,
    client: document.documentElement.clientWidth,
  }));
  expect(m.scroll).toBeLessThanOrEqual(m.client);
}

async function entrarComoDono(page: Page) {
  await page.goto("/salao/entrar");
  await page.getByLabel("Usuário ou e-mail").fill("dono@bar-a.test");
  await page.getByLabel("Senha").fill(SENHA);
  await page.getByRole("button", { name: "Entrar" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();
}

/** The waiter's side, straight through the API (another device): a comanda with 2 chopps (R$ 25,00; with the 10% fee R$ 27,50). */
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
  const comanda = (await aberta.json()) as { id: string; versao: number };
  const produtos = (await (await request.get("/cardapio/produtos", { headers: auth })).json()) as {
    id: string;
    codigo: string;
  }[];
  const chopp = produtos.find((p) => p.codigo === "CHOPP")!;
  const rodada = await request.post(`/comandas/${comanda.id}/rodadas`, {
    headers: auth,
    data: { rodadaId: crypto.randomUUID(), versao: comanda.versao, itens: [{ produtoId: chopp.id, quantidade: 2 }] },
  });
  expect(rodada.status()).toBe(201);
  return { id: comanda.id, versao: ((await rodada.json()) as { comandaVersao: number }).comandaVersao, auth };
}

async function abrirDaLista(page: Page, nome: string) {
  await page.getByRole("link", { name: new RegExp(nome) }).click();
  await expect(page.getByRole("heading", { level: 2, name: nome })).toBeVisible();
}

async function abrirMenu(page: Page, acao: string) {
  await page.getByRole("button", { name: "Mais" }).click();
  await page.getByRole("list", { name: "Ações da comanda" }).getByRole("button", { name: acao, exact: true }).click();
}

test("edit the item and the comanda, read the history, hit a conflict and cancel it, in both themes", async ({
  page,
  request,
  baseURL,
}) => {
  const nome = `Edição ${Date.now() % 100000}`;
  await comandaDoGarcom(request, baseURL!, nome);
  await entrarComoDono(page);
  await abrirDaLista(page, nome);
  await expect(page.getByRole("group", { name: "Total da conta" })).toContainText("27,50");

  // The item: one more chopp and a note. The edit goes through the queue and the bill follows.
  // On the phone "Alterar" shows after a tap on the name of the line (F4-0180).
  await page.getByRole("button", { name: "Ações de Chopp 300ml" }).click();
  await page.getByRole("button", { name: "Alterar Chopp 300ml" }).click();
  const folhaItem = page.getByRole("dialog", { name: "Alterar item" });
  await folhaItem.getByRole("button", { name: "Aumentar Chopp 300ml" }).click();
  await folhaItem.getByLabel("Observação").fill("sem espuma");
  await shootNosTemas(page, "edicao-item");
  await folhaItem.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("group", { name: "Total da conta" })).toContainText("41,25");
  await expect(page.getByText("sem espuma")).toBeVisible();

  // The name changes in the title itself; then the head count and the note.
  await abrirMenu(page, "Renomear comanda");
  const renomear = page.getByRole("form", { name: "Renomear comanda" });
  await renomear.getByLabel("Nome da comanda").fill(`${nome} 2`);
  await semHorizontal(page);
  expect(await alvosPequenos(renomear)).toEqual([]);
  await shootNosTemas(page, "edicao-nome");
  await semViolacoes(page, "edicao-nome");
  await renomear.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 2, name: `${nome} 2` })).toBeVisible();
  await abrirMenu(page, "Pessoas e observação");
  await page.getByLabel("Número de pessoas").fill("4");
  await page.getByLabel("Observação da comanda").fill("aniversário");
  await page.getByRole("dialog", { name: "Pessoas e observação" }).getByRole("button", { name: "Salvar" }).click();

  // The menu and the history.
  await page.getByRole("button", { name: "Mais" }).click();
  const acoes = page.getByRole("list", { name: "Ações da comanda" });
  await expect(acoes.getByRole("button")).toHaveCount(11);
  expect(await alvosPequenos(acoes)).toEqual([]);
  await shootNosTemas(page, "edicao-menu");
  await semViolacoes(page, "edicao-menu");
  await acoes.getByRole("button", { name: "Histórico", exact: true }).click();
  const historico = page.getByRole("list", { name: "Linha do tempo da comanda" });
  await expect(historico.getByRole("listitem").filter({ hasText: "Comanda aberta" })).toBeVisible();
  await expect(historico.getByRole("listitem").filter({ hasText: "Item alterado" })).toBeVisible();
  await expect(historico.getByRole("listitem").filter({ hasText: "Comanda renomeada" })).toBeVisible();
  await expect(historico.getByRole("listitem").filter({ hasText: "Dados alterados" })).toBeVisible();
  await semHorizontal(page);
  await shootNosTemas(page, "edicao-historico");
  await semViolacoes(page, "edicao-historico");
  await page.getByRole("dialog", { name: "Histórico" }).getByRole("button", { name: "Fechar" }).click();

  // Cancel: reason, then an explicit confirmation.
  await abrirMenu(page, "Cancelar comanda");
  const cancelar = page.getByRole("dialog", { name: "Cancelar comanda" });
  await cancelar.getByRole("radio", { name: "Erro de lançamento" }).check();
  expect(await alvosPequenos(cancelar)).toEqual([]);
  await shootNosTemas(page, "edicao-cancelar-motivo");
  await semViolacoes(page, "edicao-cancelar-motivo");
  await cancelar.getByRole("button", { name: "Continuar" }).click();
  const confirmar = page.getByRole("dialog", { name: /Cancelar a comanda/ });
  await shootNosTemas(page, "edicao-cancelar-confirmar");
  await confirmar.getByRole("button", { name: "Cancelar comanda" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();
  await expect(page.getByRole("link", { name: new RegExp(`${nome} 2`) })).toHaveCount(0);
});

test("a stale version on cancel is told and refreshes the bill", async ({ page, request, baseURL }) => {
  const nome = `Conflito ${Date.now() % 100000}`;
  const comanda = await comandaDoGarcom(request, baseURL!, nome);
  await entrarComoDono(page);
  await abrirDaLista(page, nome);
  await expect(page.getByRole("group", { name: "Total da conta" })).toContainText("27,50");

  // The waiter (another device) renames the comanda: the owner's screen still holds the old version.
  const renomeada = await request.post(`/comandas/${comanda.id}/renomear`, {
    headers: comanda.auth,
    data: { versao: comanda.versao, identificacao: `${nome} b` },
  });
  expect(renomeada.ok()).toBeTruthy();

  await abrirMenu(page, "Cancelar comanda");
  const cancelar = page.getByRole("dialog", { name: "Cancelar comanda" });
  await cancelar.getByRole("radio", { name: "Cliente desistiu" }).check();
  await cancelar.getByRole("button", { name: "Continuar" }).click();
  await page
    .getByRole("dialog", { name: /Cancelar a comanda/ })
    .getByRole("button", { name: "Cancelar comanda" })
    .click();
  await expect(page.getByText(/foi alterada em outro aparelho/)).toBeVisible();
  await shootNosTemas(page, "edicao-conflito");

  await page
    .getByRole("dialog", { name: /Cancelar a comanda/ })
    .getByRole("button", { name: "Cancelar comanda" })
    .click();
  await expect(page.getByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();
});

test("link a customer to the comanda and take it off, on the phone", async ({ page, request, baseURL }) => {
  const sufixo = Date.now() % 100000;
  const nome = `Cliente ${sufixo}`;
  await cliente(request, baseURL!, `Maria ${sufixo}`);
  await comandaDoGarcom(request, baseURL!, nome);
  await levarBuscaAApi(page);
  await entrarComoDono(page);
  await abrirDaLista(page, nome);

  await page.getByRole("button", { name: "+ Cliente" }).click();
  const folha = page.getByRole("dialog", { name: "Vincular cliente" });
  await folha.getByLabel("Buscar cliente").fill(`Maria ${sufixo}`);
  const achado = folha.getByRole("button", { name: new RegExp(`Maria ${sufixo}`) });
  await expect(folha.getByRole("list", { name: "Clientes encontrados" }).getByRole("listitem")).toHaveCount(1);
  await semHorizontal(page);
  expect(await alvosPequenos(folha)).toEqual([]);
  await shootNosTemas(page, "cliente-busca");
  await semViolacoes(page, "cliente-busca");
  await achado.click();
  await expect(page.getByText(/Cliente vinculado à comanda #\d+\./)).toBeVisible();
  const tirar = page.getByRole("button", { name: `Tirar Maria ${sufixo} da comanda` });
  await expect(tirar).toBeVisible();
  const alvo = await tirar.boundingBox();
  expect(Math.min(alvo?.width ?? 0, alvo?.height ?? 0)).toBeGreaterThanOrEqual(44);
  await semHorizontal(page);
  await shootNosTemas(page, "cliente-vinculado");
  await semViolacoes(page, "cliente-vinculado");

  // The next write carries the version the link answered: no conflict.
  await tirar.click();
  await expect(page.getByText(/Cliente desvinculado da comanda #\d+\./)).toBeVisible();
  await expect(page.getByRole("button", { name: "+ Cliente" })).toBeVisible();
});

test.describe("the same actions inside the window of the computer", () => {
  test.use({ viewport: { width: 1440, height: 900 }, isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

  test("floating menu, name in the title, customer, history and the cancel boxes", async ({
    page,
    request,
    baseURL,
  }) => {
    test.skip(test.info().project.name !== "phone-390x844", "sets its own viewport: one project is enough");
    const sufixo = Date.now() % 100000;
    const nome = `Janela ${sufixo}`;
    await cliente(request, baseURL!, `Bruna ${sufixo}`);
    await comandaDoGarcom(request, baseURL!, nome);
    await levarBuscaAApi(page);
    await entrarComoDono(page);
    await abrirDaLista(page, nome);
    const janela = page.getByRole("dialog", { name: "Comanda aberta" });

    // The menu floats over the window; Escape closes the menu only.
    const mais = janela.getByRole("button", { name: "Mais" });
    await mais.click();
    const acoes = janela.getByRole("list", { name: "Ações da comanda" });
    await expect(acoes.getByRole("button")).toHaveCount(11);
    await expect(acoes.getByRole("button").last()).toBeInViewport();
    await shootNosTemas(page, "janela-menu");
    await semViolacoes(page, "janela-menu");
    await page.keyboard.press("Escape");
    await expect(acoes).toHaveCount(0);
    await expect(mais).toBeFocused();

    // Cancel an item: a box under the bill.
    await janela.getByRole("button", { name: "Cancelar Chopp 300ml" }).click();
    const item = janela.getByRole("group", { name: "Cancelar item" });
    await expect(item.getByLabel("Motivo (obrigatório, fica no registro)")).toBeFocused();
    await expect(item.getByRole("button", { name: "Confirmar cancelamento" })).toBeInViewport();
    await shootNosTemas(page, "janela-cancelar-item");
    await semViolacoes(page, "janela-cancelar-item");
    await page.keyboard.press("Escape");
    await expect(item).toHaveCount(0);
    await expect(janela).toBeVisible();

    // Customer: a box on top of the bill, then a chip in the header.
    await janela.getByRole("button", { name: "+ Cliente" }).click();
    const caixa = janela.getByRole("region", { name: "Vincular cliente" });
    await caixa.getByLabel("Buscar cliente").fill(`Bruna ${sufixo}`);
    await expect(caixa.getByRole("list", { name: "Clientes encontrados" }).getByRole("listitem")).toHaveCount(1);
    await shootNosTemas(page, "janela-cliente-busca");
    await semViolacoes(page, "janela-cliente-busca");
    await caixa.getByRole("button", { name: new RegExp(`Bruna ${sufixo}`) }).click();
    await expect(janela.getByRole("button", { name: `Tirar Bruna ${sufixo} da comanda` })).toBeVisible();

    // The name in the title, from the pencil.
    await janela.getByRole("button", { name: "Renomear comanda" }).click();
    const renomear = janela.getByRole("form", { name: "Renomear comanda" });
    await expect(renomear.getByLabel("Nome da comanda")).toBeFocused();
    await shootNosTemas(page, "janela-nome");
    await semViolacoes(page, "janela-nome");
    await renomear.getByLabel("Nome da comanda").fill(`${nome} 2`);
    await renomear.getByLabel("Nome da comanda").press("Enter");
    await expect(janela.getByRole("heading", { level: 2, name: `${nome} 2` })).toBeVisible();

    // The history opens under the bill and comes into view.
    await janela.getByRole("button", { name: "Histórico", exact: true }).click();
    const historico = janela.getByRole("region", { name: "Histórico da comanda" });
    await expect(historico.getByRole("listitem").filter({ hasText: "Comanda renomeada" })).toBeVisible();
    await semHorizontal(page);
    await shootNosTemas(page, "janela-historico");
    await semViolacoes(page, "janela-historico");
    await janela.getByRole("button", { name: "Histórico", exact: true }).click();
    await expect(historico).toHaveCount(0);

    // The whole comanda: a box on top of the bill, two steps.
    await janela.getByRole("button", { name: "Cancelar comanda" }).click();
    const cancelar = janela.getByRole("group", { name: "Cancelar comanda" });
    await cancelar.getByLabel("Motivo do cancelamento").selectOption({ label: "Erro de lançamento" });
    await shootNosTemas(page, "janela-cancelar-comanda");
    await semViolacoes(page, "janela-cancelar-comanda");
    await cancelar.getByRole("button", { name: "Continuar" }).click();
    const confirmar = janela.getByRole("group", { name: /^Cancelar a comanda #\d+\?$/ });
    await expect(confirmar.getByRole("button", { name: "Voltar" })).toBeFocused();
    await shootNosTemas(page, "janela-cancelar-confirmar");
    await confirmar.getByRole("button", { name: "Cancelar comanda" }).click();
    await expect(page.getByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();
    await expect(page.getByRole("link", { name: new RegExp(`${nome} 2`) })).toHaveCount(0);
  });
});
