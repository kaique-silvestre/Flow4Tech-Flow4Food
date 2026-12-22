import { mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { simularApi } from "./api-simulada";

/**
 * The screens of the Control Tower in the browser (F4-0289): each one rendered from the production build with the API answered in the page,
 * scanned by axe STRICT (WCAG 2.1 A/AA) in light and dark, and shot to `e2e-results/screenshots` (the CI keeps them as an artifact).
 * `AXE_REPORT_ONLY=1` turns the scan into a report while a screen is being fixed.
 */
const resultados = join(import.meta.dirname, "..", "e2e-results");
const saidaAxe = join(resultados, "axe");
const saidaTelas = join(resultados, "screenshots");
mkdirSync(saidaAxe, { recursive: true });
mkdirSync(saidaTelas, { recursive: true });
const estrito = !process.env["AXE_REPORT_ONLY"];

async function varrerEFotografar(page: Page, tela: string) {
  await page.addStyleTag({
    content: "*, *::before, *::after { transition: none !important; animation: none !important; }",
  });
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    const resumo = resultado.violations.map((v) => ({
      regra: v.id,
      impacto: v.impact,
      ajuda: v.help,
      elementos: v.nodes.map((n) => n.target.join(" ")),
    }));
    writeFileSync(join(saidaAxe, `${tela}-${tema}.json`), JSON.stringify(resumo, null, 2));
    await page.screenshot({ path: join(saidaTelas, `${tela}-${tema}.png`), fullPage: true });
    if (estrito) {
      expect(resumo, `${tela}/${tema}`).toEqual([]);
    }
  }
}

let semResposta: string[] = [];

test.beforeEach(async ({ page }) => {
  semResposta = await simularApi(page);
});

test.afterEach(() => {
  expect(semResposta, "rotas sem resposta simulada").toEqual([]);
});

test("cockpit", async ({ page }) => {
  await page.goto("/control/visao-geral");
  await expect(page.getByRole("heading", { level: 1, name: "Visão geral" })).toBeVisible();
  await expect(page.getByText("Cantina do Zé").first()).toBeVisible();
  await varrerEFotografar(page, "cockpit");
});

test("cobrança", async ({ page }) => {
  await page.goto("/control/cobranca");
  await expect(page.getByRole("heading", { level: 1, name: "Cobrança" })).toBeVisible();
  await expect(page.getByText("PIX-E2E-7")).toBeVisible();
  await varrerEFotografar(page, "cobranca");
});

test("funcionalidades", async ({ page }) => {
  await page.goto("/control/funcionalidades");
  await expect(page.getByRole("heading", { level: 1, name: "Funcionalidades" })).toBeVisible();
  await expect(page.getByText("Compras").first()).toBeVisible();
  await varrerEFotografar(page, "funcionalidades");
});

test("assinatura da organização", async ({ page }) => {
  await page.goto("/control/organizacoes/o1");
  await page.getByRole("tab", { name: "Assinatura" }).click();
  await expect(page.getByRole("list", { name: "Estados da assinatura" })).toBeVisible();
  await varrerEFotografar(page, "assinatura");
});

test("impersonação", async ({ page }) => {
  await page.goto("/control/organizacoes/o1");
  const botao = page.getByRole("button", { name: "Impersonar" });
  await expect(botao).toBeEnabled();
  await botao.click();
  const janela = page.getByRole("dialog", { name: "Impersonar em Cantina do Zé" });
  await expect(janela.getByRole("option", { name: "Lia" })).toBeAttached();
  await varrerEFotografar(page, "impersonacao");
});
