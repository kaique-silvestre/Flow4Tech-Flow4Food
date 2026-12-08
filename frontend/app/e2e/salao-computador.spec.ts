import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0137, F4-0180: on the computer (1440x900) the open comanda is a 1120x780 window over the list, and the keyboard works on the comandas screen and in the window.
 * The API is answered inside the browser, so this runs with no backend. Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&open=3.
 */
test.use({ serviceWorkers: "block" });

const shots = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-05-gestao-web-e-telas", "shots", "F4-0137");

const computador = (page: Page) => page.viewportSize()?.width === 1440;

/** The F4-0137 captures are committed and approved: they are only rewritten on purpose (`CAPTURAS=1`). */
async function shoot(page: Page, name: string) {
  if (!process.env["CAPTURAS"]) {
    return;
  }

  mkdirSync(shots, { recursive: true });
  await page.screenshot({ path: join(shots, `${name}-1440x900.png`) });
}

async function axe(page: Page) {
  const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
  expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

const larguraDe = async (page: Page, seletor: string) =>
  Math.round((await page.locator(seletor).first().boundingBox())?.width ?? 0);

for (const tema of ["light", "dark"] as const) {
  test.describe(`salão on the computer, ${tema}`, () => {
    test.beforeEach(async ({ page }) => {
      test.skip(!computador(page), "computer project only");
      await page.emulateMedia({ colorScheme: tema });
      await simularApi(page);
    });

    test("shows the comanda in a 1120x780 window over the list, two columns, axe strict", async ({ page }) => {
      await page.goto("/salao/comanda/c7");

      const janela = page.getByRole("dialog", { name: "Comanda aberta" });
      await expect(janela.getByRole("heading", { level: 2, name: "Ana" })).toBeVisible();
      await expect(janela.getByRole("button", { name: "Adicionar Chopp 300ml" })).toBeVisible();
      await semAnimacao(page);
      expect(await larguraDe(page, ".app-lateral")).toBe(264);
      const caixa = await janela.boundingBox();
      expect(caixa && [caixa.x, caixa.y, caixa.width, caixa.height].map(Math.round)).toEqual([160, 60, 1120, 780]);
      // The bill on the left, the menu in a column of at most 400 px on the right.
      const [itens, cardapio] = await Promise.all([
        janela.getByRole("list", { name: "Itens da conta" }).boundingBox(),
        janela.getByRole("region", { name: "Cardápio" }).boundingBox(),
      ]);
      expect(itens && cardapio && itens.x + itens.width <= cardapio.x).toBe(true);
      expect(cardapio && cardapio.width <= 400).toBe(true);
      // The list stays on the page, behind the window.
      await expect(page.locator(".comandas")).toBeVisible();
      expect(
        await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth),
      ).toBe(true);
      await shoot(page, `computador-comanda-${tema}`);
      await axe(page);
    });

    test("the window owns the keyboard; Esc closes it, then N opens the new-comanda sheet, Ctrl+K opens the global search and [ folds the menu", async ({
      page,
    }) => {
      await page.goto("/salao/comanda/c7");
      const janela = page.getByRole("dialog", { name: "Comanda aberta" });
      await expect(janela.getByLabel("Buscar produto")).toBeFocused();
      await semAnimacao(page);
      await janela.getByRole("heading", { name: "Ana" }).click();
      await page.keyboard.press("n");
      await expect(page.getByRole("dialog", { name: "Nova comanda" })).toHaveCount(0);

      await page.keyboard.press("Escape");
      await expect(page).toHaveURL(/\/salao$/);
      await expect(page.getByRole("dialog")).toHaveCount(0);

      await page.keyboard.press("n");
      const folha = page.getByRole("dialog", { name: "Nova comanda" });
      await expect(folha).toBeVisible();
      await expect(folha.getByRole("textbox", { name: "Número ou nome" })).toBeFocused();
      await expect(folha.getByRole("group", { name: "Teclado numérico" })).toHaveCount(0);
      await semAnimacao(page);
      const caixa = await folha.boundingBox();
      expect(Math.round(caixa?.width ?? 0)).toBe(540);
      expect(Math.round(caixa?.y ?? 0)).toBe(Math.round(900 * 0.13));
      expect(Math.round((caixa?.x ?? 0) + (caixa?.width ?? 0) / 2)).toBe(720);
      await shoot(page, `computador-atalho-n-${tema}`);
      await page.keyboard.press("Escape");
      await expect(folha).toHaveCount(0);

      await page.keyboard.press("Control+k");
      const busca = page.getByRole("dialog", { name: "Busca" });
      const termo = busca.getByRole("combobox", { name: "Buscar tela ou comanda" });
      await expect(termo).toBeFocused();
      await page.keyboard.type("n[");
      await expect(termo).toHaveValue("n[");
      await expect(page.getByRole("dialog")).toHaveCount(1);
      await termo.fill("ana");
      await expect(busca.getByRole("option", { name: /Ana #7/ })).toBeVisible();
      await semAnimacao(page);
      await shoot(page, `computador-busca-${tema}`);
      await axe(page);
      await page.keyboard.press("Escape");
      await expect(busca).toHaveCount(0);

      await page.keyboard.press("Control+k");
      await termo.fill("ana");
      await expect(busca.getByRole("option", { name: /Ana #7/ })).toBeVisible();
      await page.keyboard.press("Enter");
      await expect(page).toHaveURL(/\/salao\/comanda\/c7$/);
      const aberta = page.getByRole("dialog", { name: "Comanda aberta" });
      await expect(aberta.getByLabel("Buscar produto")).toBeFocused();
      await page.keyboard.press("Escape");
      await expect(page.getByRole("dialog")).toHaveCount(0);

      await page.keyboard.press("[");
      await expect(page.locator(".app-shell")).toHaveAttribute("data-menu", "trilho");
      expect(await larguraDe(page, ".app-lateral")).toBe(72);
      await shoot(page, `computador-menu-trilho-${tema}`);
      await page.keyboard.press("[");
      await expect(page.locator(".app-shell")).toHaveAttribute("data-menu", "completo");
    });

    test("types '3 chopp' + Enter in the product search, the round holds 3, and Enter on the empty field sends it", async ({
      page,
    }) => {
      const enviadas: unknown[] = [];
      await page.route(
        (url) => url.pathname === "/comandas/c7/rodadas",
        (route) => {
          const corpo = route.request().postDataJSON() as { rodadaId: string };
          enviadas.push(corpo);
          return route.fulfill({
            status: 201,
            json: { id: corpo.rodadaId, comandaId: "c7", comandaVersao: 3, itens: [] },
          });
        },
      );
      await page.goto("/salao/comanda/c7");
      const janela = page.getByRole("dialog", { name: "Comanda aberta" });
      const campo = janela.getByLabel("Buscar produto");
      await campo.fill("3 chopp");
      await expect(janela.getByText("Enter adiciona 3× Chopp 300ml. Setas escolhem outro.")).toBeVisible();
      await campo.press("Enter");

      await expect(janela.getByRole("group", { name: "Chopp 300ml" })).toBeVisible();
      await expect(janela.getByRole("region", { name: "Rodada não enviada" })).toContainText("3 itens não enviados");
      await expect(campo).toHaveValue("");
      await expect(page.getByText("Sem sinal")).toHaveCount(0);
      await semAnimacao(page);
      await shoot(page, `computador-lancamento-rapido-${tema}`);
      await axe(page);

      await campo.press("Enter");
      await expect(page.getByRole("status").filter({ hasText: "Rodada enviada" })).toBeVisible();
      await expect(page.getByRole("dialog", { name: "Enviar rodada" })).toHaveCount(0);
      expect(enviadas).toHaveLength(1);
    });

    test("keeps Tab inside the window with a visible ring, and gives the focus back to the card that opened it", async ({
      page,
    }) => {
      await page.goto("/salao");
      const cartao = page.getByRole("list", { name: "Comandas abertas" }).getByRole("link", { name: /Ana/ });
      await cartao.focus();
      await page.keyboard.press("Enter");
      const janela = page.getByRole("dialog", { name: "Comanda aberta" });
      await expect(janela.getByLabel("Buscar produto")).toBeFocused();
      await semAnimacao(page);

      const fora: number[] = [];
      for (let i = 0; i < 20; i += 1) {
        await page.keyboard.press("Tab");
        if (!(await page.evaluate(() => document.activeElement?.closest(".comanda-janela") !== null))) {
          fora.push(i);
        }
        if (i === 8) {
          const anel = await page.evaluate(() => {
            const estilo = getComputedStyle(document.activeElement as Element);
            return { estilo: estilo.outlineStyle, largura: Number.parseFloat(estilo.outlineWidth) };
          });
          expect(anel.estilo).not.toBe("none");
          expect(anel.largura).toBeGreaterThanOrEqual(2);
          await shoot(page, `computador-foco-tab-${tema}`);
        }
      }
      expect(fora).toEqual([]);

      await janela.getByRole("button", { name: "Fechar", exact: true }).click();
      await expect(janela).toHaveCount(0);
      await expect(cartao).toBeFocused();
    });
  });
}

test.describe("salão on the computer, the phone has no shortcut (control)", () => {
  test("N does nothing on the phone", async ({ page }) => {
    test.skip(page.viewportSize()?.width !== 390, "390 control only");
    await simularApi(page);
    await page.goto("/salao");
    await expect(page.getByRole("list", { name: "Comandas abertas" })).toBeVisible();

    await page.keyboard.press("n");
    await page.keyboard.press("Control+k");

    await expect(page.getByRole("dialog")).toHaveCount(0);
    await expect(page.getByLabel("Buscar comanda")).not.toBeFocused();
  });
});

test.describe("short touch window", () => {
  test.use({ viewport: { width: 1000, height: 700 }, hasTouch: true, isMobile: true });

  test("cash with change keeps the typed amount and the whole pad in view", async ({ page }) => {
    await simularApi(page);
    const responder = (caminho: string, json: unknown) =>
      page.route(
        (url) => url.pathname === caminho,
        (rota) => rota.fulfill({ json }),
      );
    await responder("/sessao/permissoes", {
      permissoes: [
        "comanda:ver",
        "comanda:fechar",
        "comanda:receber-pagamento",
        "caixa:ver",
        "pagamento:ver",
        "pagamento:registrar-gorjeta",
      ],
    });
    await responder("/pagamentos/metodos", [{ id: "m1", nome: "Dinheiro", dinheiro: true, ativo: true, ordem: 1 }]);
    await responder("/caixa/turnos/atual", { id: "t1" });
    await page.goto("/salao");
    await page.getByText("Ana").first().click();
    await page.getByRole("button", { name: "Fechar conta" }).click();
    const folha = page.getByRole("dialog", { name: "Fechar conta" });
    await folha.getByRole("button", { name: "Dinheiro", exact: true }).click();
    const teclado = folha.getByRole("group", { name: "Teclado numérico" });
    for (const digito of "5000") {
      await teclado.getByRole("button", { name: digito, exact: true }).click();
    }

    await expect(folha.locator(".fechar-troco-valor")).toContainText("22,50");
    await expect(folha.getByRole("button", { name: /^Dinheiro: / })).toBeInViewport({ ratio: 1 });
    await expect(teclado).toBeInViewport({ ratio: 1 });
  });
});
