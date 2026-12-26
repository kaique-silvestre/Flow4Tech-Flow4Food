import { mkdirSync } from "node:fs";
import { join } from "node:path";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { alvosMenoresQue44, axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0331: the printers of the unit and the printing station, at the computer, the tablet and the phone, light and dark, with axe; and the paper itself, printed by the real browser. The API is answered
 * inside the browser. `CAPTURAS=1` also keeps the pictures in `.scratch/S-11-cozinha/shots/F4-0331/`.
 */
test.use({
  serviceWorkers: "block",
  locale: "pt-BR",
  timezoneId: "America/Sao_Paulo",
  deviceScaleFactor: 2,
  hasTouch: true,
});

const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-11-cozinha", "shots", "F4-0331");
const impressora = (id: string, nome: string, extra: Record<string, unknown> = {}) => ({
  id,
  nome,
  largura: 80,
  ativa: true,
  pracaIds: [] as string[],
  conectada: false,
  ultimaImpressaoEm: null,
  ...extra,
});
const PRACAS = [
  { id: "cozinha", nome: "Cozinha", ordem: 1 },
  { id: "bar", nome: "Bar", ordem: 2 },
];
const IMPRESSORAS = [
  impressora("i1", "Impressora da cozinha", {
    pracaIds: ["cozinha"],
    conectada: true,
    ultimaImpressaoEm: "2026-11-27T21:24:00Z",
  }),
  impressora("i2", "Impressora do bar", { pracaIds: ["bar"], largura: 58 }),
  impressora("i3", "Antiga do balcão", { ativa: false }),
];
const FALHA = {
  trabalhoId: "t9",
  pedidoId: "p9",
  impressoraNome: "Impressora do bar",
  pracaNome: "Bar",
  comandaNumero: 38,
  comandaIdentificacao: "Ana",
  mesa: "4",
  desde: "2026-11-27T21:20:00Z",
};
const grande = (texto: string) => ({ texto, grande: true });
const normal = (texto: string) => ({ texto, grande: false });
const papel = (largura: 58 | 80) => {
  const colunas = largura === 58 ? 32 : 48;
  const risco = normal("-".repeat(colunas));
  return {
    id: "t1",
    tentativa: 1,
    largura,
    colunas,
    linhas: [
      grande("COZINHA"),
      grande("Comanda #42"),
      grande("Mesa 7"),
      normal("Garçom: Marina"),
      normal("Enviado às 18:29 de 27/11"),
      risco,
      ...(largura === 58
        ? [grande("2x Filé à"), grande("  parmegiana"), grande("+ Arroz branco"), grande("* sem cebola")]
        : [grande("2x Filé à parmegiana"), grande("+ Arroz branco"), grande("* sem cebola")]),
      normal("Assento 3"),
      risco,
      grande("1x Bolinho de"),
      grande("  bacalhau"),
      risco,
    ],
  };
};

async function preparar(
  page: Page,
  tema: "light" | "dark",
  viewport: { width: number; height: number },
  mm: 58 | 80 = 80,
) {
  await page.setViewportSize(viewport);
  await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
  await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
  await simularApi(page);
  await permitir(page, ["comanda:ver", "cozinha:ver-fila", "impressora:gerenciar"]);
  // The browser of the test has no printer: the page is told that it was printed.
  await page.addInitScript(() => {
    window.print = () => window.dispatchEvent(new Event("afterprint"));
  });
  let falhas = [FALHA];
  await page.route(
    (url) => /^\/cozinha\/(impress|estacao|pedidos)/.test(url.pathname),
    (route) => {
      const { pathname } = new URL(route.request().url());
      if (pathname.endsWith("/confirmar") || pathname.endsWith("/imprimir")) {
        falhas = pathname.endsWith("/imprimir") ? [] : falhas;
        return route.fulfill({ status: 204, body: "" });
      }

      if (pathname.endsWith("/fluxo")) {
        return route.fulfill({
          contentType: "text/event-stream",
          body: 'event: resync\ndata: {"trabalhos":[{"id":"t1","tentativa":1}]}\n\n',
        });
      }

      return route.fulfill({
        json: pathname.endsWith("/retirar")
          ? papel(mm)
          : pathname.endsWith("/impressoras")
            ? { impressoras: IMPRESSORAS, pracas: PRACAS }
            : {
                modo: "automatica",
                impressoras: IMPRESSORAS.filter((i) => i.ativa),
                falhas,
                pracasSemImpressora: [],
              },
      });
    },
  );
}

async function ligar(page: Page, nome: string) {
  await page.goto("/gestao/cozinha/estacao");
  await page.getByRole("radio", { name: nome }).check();
}

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["tablet", { width: 820, height: 1180 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`impressoras e estação, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      async function conferir(nome: string) {
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          mkdirSync(pasta, { recursive: true });
          await page.screenshot({ path: join(pasta, `${nome}-${aparelho}-${tema}.png`) });
        }

        await semRolagemLateral(page);
        await axe(page);
      }

      await preparar(page, tema, viewport);
      await page.goto("/gestao/cozinha-e-bar");
      await expect(page.getByText("Conectada")).toBeVisible();
      await conferir("impressoras");
      await page.getByRole("button", { name: "Editar Impressora do bar" }).click();
      await expect(page.getByRole("checkbox", { name: "Bar" })).toBeChecked();
      await conferir("impressora");

      await ligar(page, "Impressora da cozinha");
      await conferir("estacao-escolha");
      await page.getByRole("button", { name: "Começar a imprimir" }).click();
      await expect(page.getByText("Pronta para imprimir")).toBeVisible();
      await expect(page.getByText("2x Filé à parmegiana")).toBeVisible();
      await conferir("estacao-imprimindo");
      await page.getByRole("button", { name: /Imprimir de novo a comanda 38/ }).click();
      await expect(page.getByText("1 pedido não saiu no papel")).toBeHidden();
      if (viewport.width < 1000) {
        expect(await alvosMenoresQue44(page.locator(".coz"))).toEqual([]);
      }
    });
  }
}

for (const mm of [80, 58] as const) {
  test(`o papel de ${mm} mm sai sozinho na página, na medida da bobina`, async ({ page }) => {
    test.skip(test.info().project.name !== "phone-390x844", "one project is enough");
    await preparar(page, "dark", { width: 1280, height: 800 }, mm);
    // Held while "printing", so the page can be looked at as the printer gets it.
    await page.addInitScript(() => {
      window.print = () => document.body.setAttribute("data-pediu", "sim");
    });
    await ligar(page, mm === 80 ? "Impressora da cozinha" : "Impressora do bar");
    await page.getByRole("button", { name: "Começar a imprimir" }).click();
    await expect(page.locator("body[data-pediu]")).toBeAttached();

    await page.emulateMedia({ media: "print" });
    const folha = page.locator(".coz-papel");
    await expect(folha).toBeVisible();
    await expect(page.locator(".coz")).toBeHidden();
    // Every line fits the width of the text of the printer: 1.5 mm a column.
    const sobra = await folha.evaluate((e) =>
      [...e.querySelectorAll("p")].filter((p) => p.scrollWidth > e.clientWidth + 1).map((p) => p.textContent),
    );
    expect(sobra).toEqual([]);
    if (process.env["CAPTURAS"]) {
      mkdirSync(pasta, { recursive: true });
      await folha.screenshot({ path: join(pasta, `papel-${mm}mm.png`) });
    }

    // Last: the browser says "printed" after it, and the paper leaves the page.
    const pdf = await page.pdf({ preferCSSPageSize: true, printBackground: true });
    const medida = /\/MediaBox\s*\[\s*0 0 ([\d.]+) ([\d.]+)/.exec(pdf.toString("latin1"));
    expect(Math.round((Number(medida?.[1]) * 25.4) / 72)).toBe(mm);
    // One page only, no longer than its text.
    expect(pdf.toString("latin1").match(/\/Type\s*\/Page\b/g)).toHaveLength(1);
  });
}
