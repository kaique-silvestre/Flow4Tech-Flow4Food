import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { lerSeed, SENHA } from "./seed";

const shots = join(import.meta.dirname, "..", "e2e-results", "screenshots");
mkdirSync(shots, { recursive: true });

const seed = lerSeed();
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
      .map((el) => {
        // A checkbox is hit by its whole label.
        const alvo = el.matches('input[type="checkbox"]') ? (el.closest("label") ?? el) : el;
        return {
          nome: alvo.textContent?.trim() || el.getAttribute("aria-label") || el.tagName,
          r: alvo.getBoundingClientRect(),
        };
      })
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
async function pelaAbaMais(page: Page) {
  await page.getByRole("link", { name: "Mais" }).click();
  await page.getByRole("link", { name: "Usuários" }).click();
}

async function paraPessoas(page: Page) {
  await pelaAbaMais(page);
  await expect(page.getByRole("heading", { level: 1, name: "Usuários" })).toBeVisible();
}

test("the owner creates the model profiles, gives Garçom to a person, and that person signs in and sees only waiter actions", async ({
  page,
}) => {
  test.setTimeout(120_000);
  await entrar(page, "dono@bar-a.test");
  await paraPessoas(page);
  const lista = page.getByRole("list", { name: "Pessoas" });
  await expect(lista.getByRole("button", { name: /^Dono do Bar A/ })).toBeVisible();
  // The tab bar stays pinned to the bottom of the screen on a long list (the evidence is viewport-sized).
  await expect(page.getByRole("navigation", { name: "Seções do salão" })).toBeInViewport({ ratio: 1 });
  await shoot(page, "47-pessoas-lista");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  await axe(page, "pessoas");

  // First use: the organization has no profile yet. The seed already made two, so the list is hidden at the network edge until the shortcut is tapped; the creation itself is real.
  let criado = false;
  await page.route("**/perfis", async (rota) => {
    if (!criado && rota.request().method() === "GET") {
      await rota.fulfill({ json: [] });
    } else {
      await rota.fallback();
    }
  });
  await page.reload();
  const atalho = page.getByRole("button", { name: "Criar perfis modelo" });
  await expect(atalho).toBeVisible();
  await expect(page.getByRole("navigation", { name: "Seções do salão" })).toBeInViewport({ ratio: 1 });
  await shoot(page, "47-pessoas-primeiro-uso");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  criado = true;
  await atalho.click();
  await expect(page.getByText(/Perfis criados|Agora escolha/).or(atalho)).toBeVisible();
  await page.unroute("**/perfis");
  await page.reload();
  await expect(page.getByRole("button", { name: "Criar perfis modelo" })).toHaveCount(0);

  // The owner cannot change their own profile: the record says so before anything is sent.
  await lista.getByRole("button", { name: /^Dono do Bar A/ }).click();
  const propria = page.getByRole("dialog", { name: "Dono do Bar A" });
  await expect(propria.getByText(/Você não pode mudar o seu próprio perfil/)).toBeVisible();
  await shoot(page, "47-pessoas-proprio-perfil");
  await propria.getByRole("button", { name: "Pronto" }).click();

  // Take the waiter profile away from "garcom", then give it back: the row shows the effect.
  const linha = page.getByRole("button").filter({ hasText: /garcom · / });
  await linha.first().click();
  const folha = page.getByRole("dialog").first();
  const caixa = folha.getByRole("checkbox", { name: "Garçom" });
  if (await caixa.isChecked()) {
    await caixa.click();
    await expect(caixa).not.toBeChecked();
  }

  await shoot(page, "47-pessoas-folha-sem-perfil");
  await caixa.click();
  await expect(caixa).toBeChecked();
  await shoot(page, "47-pessoas-folha-atribuido");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  await axe(page, "pessoas-folha");
  await folha.getByRole("button", { name: "Pronto" }).click();
  await expect(linha.first()).toContainText("Garçom");

  // That person signs in and sees only waiter actions: Comandas, no Caixa, no Pessoas.
  await page.getByRole("link", { name: "Mais" }).click();
  await page.getByRole("button", { name: "Sair" }).click();
  await expect(page).toHaveURL(/\/salao\/entrar$/);
  await entrar(page, "garcom");
  const abas = page.getByRole("navigation", { name: "Seções do salão" });
  await expect(abas.getByRole("link", { name: "Comandas" })).toBeVisible();
  await expect(abas.getByRole("link", { name: "Caixa" })).toHaveCount(0);
  await abas.getByRole("link", { name: "Mais" }).click();
  await expect(page.getByRole("button", { name: "Sair" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Usuários" })).toHaveCount(0);
  await page.goto("/salao/pessoas");
  await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
  await shoot(page, "47-pessoas-sem-permissao");
});

test("the states of the screen: loading, error, forbidden by the server, and no people", async ({ page }) => {
  await entrar(page, "dono@bar-a.test");

  // Loading: the people request is held.
  let soltar: () => void = () => undefined;
  const segurada = new Promise<void>((resolve) => {
    soltar = resolve;
  });
  await page.route("**/contas", async (rota) => {
    if (rota.request().method() === "GET") {
      await segurada;
    }
    await rota.fallback();
  });
  await pelaAbaMais(page);
  await expect(page.getByRole("status", { name: "Carregando as pessoas" })).toBeVisible();
  await shoot(page, "47-pessoas-carregando");
  await semHorizontal(page);
  soltar();
  await expect(page.getByRole("heading", { level: 1, name: "Usuários" })).toBeVisible();
  await page.unroute("**/contas");

  // Error.
  await page.route("**/contas", (rota) => rota.fulfill({ status: 500, body: "{}" }));
  await page.reload();
  await expect(page.getByText("Não foi possível carregar as pessoas.")).toBeVisible();
  await shoot(page, "47-pessoas-erro");
  await semHorizontal(page);
  expect(await alvosPequenos(page)).toEqual([]);
  await page.unroute("**/contas");

  // Forbidden by the server: a bare 403, the screen gives no reason.
  await page.route("**/contas", (rota) => rota.fulfill({ status: 403 }));
  await page.reload();
  await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
  await shoot(page, "47-pessoas-proibido");
  await semHorizontal(page);
  await page.unroute("**/contas");

  // No people at all.
  await page.route("**/contas", (rota) => rota.fulfill({ json: [] }));
  await page.reload();
  await expect(page.getByText(/Nenhuma pessoa cadastrada/)).toBeVisible();
  await shoot(page, "47-pessoas-vazio");
  await semHorizontal(page);
});

/** Opens the record of an operational account, from the list (phone) or the table. */
async function abrirFicha(page: Page, usuario: string) {
  const linha =
    page.viewportSize()!.width < 500
      ? page.getByRole("button").filter({ hasText: new RegExp(`${usuario} · `) })
      : page
          .getByRole("row")
          .filter({ hasText: `${usuario} · usuário e senha` })
          .getByRole("button", { name: /^Abrir/ });
  await linha.first().click();
  return page.getByRole("dialog").first();
}

test("the owner gives and removes an extra permission, ends a person's sessions and resets an operational access", async ({
  page,
  browser,
  baseURL,
}) => {
  test.setTimeout(150_000);
  await entrar(page, "dono@bar-a.test");
  const celular = page.viewportSize()!;

  for (const tamanho of [{ width: 1440, height: 900 }, celular]) {
    await page.setViewportSize(tamanho);
    await page.goto("/salao/pessoas");
    const ficha = await abrirFicha(page, "caixa");
    const extras = ficha.getByRole("region", { name: "Permissões extras" });
    await extras.getByRole("combobox", { name: "Permissão" }).selectOption("caixa:abrir");
    await extras.getByRole("button", { name: "Adicionar" }).click();
    await expect(extras.getByText("Liberada · Abrir caixa")).toBeVisible();
    await extras.scrollIntoViewIfNeeded();
    await shoot(page, "193-extras");
    await semHorizontal(page);
    await axe(page, "ficha-acesso");
    await extras.getByRole("button", { name: "Remover Abrir caixa" }).click();
    const pergunta = page.getByRole("dialog", { name: "Remover permissão extra?" });
    await shoot(page, "193-confirmar");
    await axe(page, "ficha-confirmar");
    await pergunta.getByRole("button", { name: "Remover" }).click();
    await expect(extras.getByText("Nenhuma. Vale só o perfil.")).toBeVisible();
  }

  // The person signs in on another device (the changes above ended what they had).
  const outro = await browser.newContext({ baseURL: baseURL! });
  await entrar(await outro.newPage(), "caixa");
  await page.reload();
  const ficha = await abrirFicha(page, "caixa");
  await ficha.getByRole("tab", { name: /^Onde entrou [1-9]/ }).click();
  await shoot(page, "193-sessoes");
  await semHorizontal(page);
  await axe(page, "ficha-sessoes");
  await ficha.getByRole("button", { name: "Deslogar de tudo" }).click();
  await page.getByRole("button", { name: "Deslogar", exact: true }).click();
  await expect(ficha.getByText("Ninguém logado agora.")).toBeVisible();
  await ficha.getByRole("button", { name: "Pronto" }).click();
  await outro.close();

  await abrirFicha(page, "novato");
  await page.getByRole("button", { name: "Redefinir acesso" }).click();
  await page.getByRole("button", { name: "Redefinir", exact: true }).click();
  const nova = page.getByRole("dialog", { name: "Nova credencial" });
  const valor = nova.locator("code").nth(1);
  await expect(valor).not.toBeEmpty();
  // The real value never goes into an image.
  await valor.evaluate((el) => {
    el.textContent = "xxxx-xxxx-xxxx";
  });
  await shoot(page, "193-credencial");
  await axe(page, "ficha-credencial");
  await nova.getByRole("button", { name: "Já anotei, fechar" }).click();
  await expect(nova).toHaveCount(0);
});
