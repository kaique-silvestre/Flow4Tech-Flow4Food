import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Locator, type Page, type Route, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * The scaffold of the capture specs of the management screens (F4-0165): computer 1440x900, tablet 820x1180 and phones 390x844 and 360x740, light and dark, the API answered inside the browser.
 * The specs set their own viewports, so they run in one project only. The clock and the time zone are fixed, so a screenshot says the same on any day.
 * The sizes below 1000 px are touch screens; from 1000 px up the picture is of a mouse computer, without the touch the phone project would pass on (the web density depends on it).
 * In CI they are skipped unless `CAPTURAS=1`; locally: `PW_PORT=4182 pnpm --filter @flow4tech/app e2e promocoes reservas perfis --project=phone-390x844`.
 */
const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

/** CORTE_COMPUTADOR (design-system faixa.ts): from here up the screen is driven by a mouse. */
const toque = (largura: number) => largura < 1000;

/** Friday, 18:30 in São Paulo. */
const AGORA = new Date("2026-11-27T18:30:00-03:00");

/** What a mocked route answers: a response, a request that never gets through ("rede") or one that is never answered ("pendente"). */
export type Resposta = { status?: number; json?: unknown } | "rede" | "pendente";

export function responder(route: Route, resposta: Resposta): Promise<void> {
  if (resposta === "rede") {
    return route.abort("failed");
  }

  if (resposta === "pendente") {
    return new Promise<void>(() => undefined);
  }

  return resposta.json === undefined
    ? route.fulfill({ status: resposta.status ?? 200, body: "" })
    : route.fulfill({ status: resposta.status ?? 200, json: resposta.json });
}

export async function permitir(page: Page, permissoes: readonly string[]) {
  await page.route(
    (url) => url.pathname === "/sessao/permissoes",
    (route) => route.fulfill({ json: { permissoes } }),
  );
}

export async function axe(page: Page) {
  const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
  expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

/** Neither the page nor an open sheet scrolls sideways (a strip that scrolls inside the page, like the matrix, does not count). */
export async function semRolagemLateral(page: Page) {
  const sobras = await page.evaluate(() =>
    [document.documentElement, ...document.querySelectorAll(".f4-sheet")]
      .filter((e) => e.scrollWidth > e.clientWidth + 1)
      .map((e) => `${e.className || e.tagName}: ${e.scrollWidth} > ${e.clientWidth}`),
  );
  expect(sobras).toEqual([]);
}

/**
 * The controls inside `onde` drawn shorter than 44 px (F4-0156 criterion 4, DESIGN.md touch targets). A checkbox is measured by its label.
 * 44 px is the minimum of a touch screen only (ADR-022): at the computer sizes the test that asks is skipped.
 */
export function alvosMenoresQue44(onde: Locator): Promise<string[]> {
  test.skip(
    !toque(onde.page().viewportSize()?.width ?? 0),
    "44 px is the touch minimum; the computer uses the web density",
  );
  return onde.evaluate((raiz) =>
    [...raiz.querySelectorAll<HTMLElement>("a[href], button, input, select, summary")].flatMap((e) => {
      const alvo = e.matches('input[type="checkbox"]') ? (e.closest("label") ?? e) : e;
      const { width, height } = alvo.getBoundingClientRect();
      const nome = (e.getAttribute("aria-label") ?? alvo.textContent ?? "").trim() || e.getAttribute("type");
      return width > 0 && height > 0 && height < 43.5 ? [`${e.tagName} "${nome}" ${Math.round(height)}px`] : [];
    }),
  );
}

/** The element is on screen and above the footer pinned to the bottom of the sheet, not behind it. */
export async function acimaDoRodape(folha: Locator, elemento: Locator) {
  await expect(elemento).toBeInViewport({ ratio: 1 });
  await expect
    .poll(async () => {
      const [caixa, rodape] = await Promise.all([
        elemento.boundingBox(),
        folha.locator(".f4-sheet-footer").boundingBox(),
      ]);
      return (caixa?.y ?? 0) + (caixa?.height ?? 0) - (rodape?.y ?? 0);
    })
    .toBeLessThanOrEqual(1);
}

/** Scrolls the open sheet to its end (long forms). */
export async function fimDaFolha(folha: Locator) {
  await folha.evaluate((e) => e.scrollTo(0, e.scrollHeight));
}

export interface Cena {
  largura: number;
  tema: "light" | "dark";
  /**
   * The picture first, then the sideways scroll and axe: the evidence stays even when a check fails. `defeito` names the check this state is known to fail; it is left out here
   * and asserted by a test of its own, marked `test.fail` with the reason.
   */
  fotografar: (page: Page, nome: string, defeito?: "axe" | "rolagem") => Promise<void>;
}

/** One `describe` per size and theme; the screenshots go to `.scratch/S-05-gestao-web-e-telas/shots/<ticket>/`. */
export function emCadaTela(tela: string, ticket: string, corpo: (cena: Cena) => void) {
  const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-05-gestao-web-e-telas", "shots", ticket);
  for (const tamanho of tamanhos) {
    for (const tema of ["light", "dark"] as const) {
      test.describe(`${tela} ${tamanho.width}, ${tema}`, () => {
        test.use({
          viewport: tamanho,
          locale: "pt-BR",
          timezoneId: "America/Sao_Paulo",
          // Computer: no touch and no mobile viewport, whatever the project says. Below it: touch, so `pointer: coarse` holds.
          ...(toque(tamanho.width) ? { hasTouch: true } : { hasTouch: false, isMobile: false }),
        });

        test.beforeEach(async ({ page }) => {
          test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
          // The CI job of the browser tests runs close to its time limit and these three screens add about 20 minutes: there they run only on demand.
          test.skip(!!process.env["CI"] && !process.env["CAPTURAS"], "capture run: set CAPTURAS=1");
          await page.clock.setFixedTime(AGORA);
          await page.emulateMedia({ colorScheme: tema });
          await simularApi(page);
        });

        corpo({
          largura: tamanho.width,
          tema,
          fotografar: async (page, nome, defeito) => {
            await semAnimacao(page);
            mkdirSync(pasta, { recursive: true });
            await page.screenshot({ path: join(pasta, `${nome}-${tema}-${tamanho.width}x${tamanho.height}.png`) });
            if (defeito !== "rolagem") {
              await semRolagemLateral(page);
            }

            if (defeito !== "axe") {
              await axe(page);
            }
          },
        });
      });
    }
  }
}
