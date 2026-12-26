import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0333: the kitchen times tab of the reports at the computer, the tablet and the phone, light and dark, with axe and the API answered inside the browser (`CAPTURAS=1` also keeps the pictures in
 * `.scratch/S-11-cozinha/shots/F4-0333/`).
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

type Resumo = components["schemas"]["ResumoDeTempos"];
const minutos = (media: number, p90: number) => ({ medidos: 40, mediaSegundos: media * 60, p90Segundos: p90 * 60 });
const resumo = (pedidos: number, itens: number, media: number, p90: number, noAlvo: number, curta = false): Resumo => ({
  pedidos,
  itens,
  semPronto: 0,
  espera: curta ? null : minutos(media / 5, p90 / 4),
  preparo: minutos(media, p90),
  entrega: minutos(1.5, 3),
  avaliados: pedidos,
  noAlvo: Math.round((pedidos * noAlvo) / 100),
  noAlvoPontosBase: noAlvo * 100,
});
const TEMPOS: components["schemas"]["TemposDaCozinha"] = {
  de: "2026-11-21",
  ate: "2026-11-27",
  unidadeId: "u1",
  alvosMinutos: [15],
  total: { ...resumo(412, 968, 11.5, 21, 82), semPronto: 3 },
  pracas: [
    { pracaId: "cozinha", nome: "Cozinha", tempos: resumo(236, 540, 16, 25, 71) },
    { pracaId: "bar", nome: "Bar", tempos: resumo(176, 428, 4.5, 8, 97) },
  ],
  horas: [
    [18, 38, 8, 95],
    [19, 71, 10, 88],
    [20, 104, 14, 74],
    [21, 98, 17, 66],
    [22, 62, 11, 85],
    [23, 27, 8.5, 93],
    [0, 12, 7, 100],
  ].map(([hora = 0, pedidos = 0, media = 0, noAlvo = 0]) => ({
    hora,
    tempos: resumo(pedidos, pedidos * 2, media, media * 1.6, noAlvo),
  })),
  produtos: [
    { produtoId: "p1", nome: "Picanha na chapa (2 pessoas)", tempos: resumo(48, 52, 24, 32, 31) },
    { produtoId: "p2", nome: "Bolinho de bacalhau (6)", tempos: resumo(90, 118, 15, 21, 64) },
    { produtoId: "p3", nome: "Porção de fritas", tempos: resumo(121, 140, 12, 17, 83) },
    { produtoId: "p4", nome: "Caipirinha de limão", tempos: resumo(98, 160, 5.5, 9, 98) },
    { produtoId: "p5", nome: "Chopp 300ml", tempos: resumo(140, 268, 2.5, 4, 100) },
  ],
};

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["tablet", { width: 820, height: 1180 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`tempos da cozinha, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      await page.setViewportSize(viewport);
      await page.clock.setFixedTime(new Date("2026-11-27T23:30:00-03:00"));
      await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
      await simularApi(page);
      await permitir(page, ["relatorio:ver-caixa", "relatorio:ver-cozinha", "relatorio:exportar"]);
      await page.route(
        (url) => url.pathname === "/relatorios/tempos-da-cozinha",
        (route) => route.fulfill({ json: TEMPOS }),
      );

      await page.goto("/gestao/relatorios");
      await page.getByRole("tab", { name: "Tempos da cozinha" }).click();
      await page.getByText("7 dias", { exact: true }).click();
      await expect(page.getByText("Picanha na chapa (2 pessoas)")).toBeVisible();
      await semAnimacao(page);
      if (process.env["CAPTURAS"]) {
        const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-11-cozinha", "shots", "F4-0333");
        await page.screenshot({ path: join(pasta, `tempos-${aparelho}-${tema}.png`), fullPage: true });
      }

      await semRolagemLateral(page);
      await axe(page);
    });
  }
}
