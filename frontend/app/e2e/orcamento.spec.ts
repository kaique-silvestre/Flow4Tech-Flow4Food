import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { alvosMenoresQue44, axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0370: the budget tab of Financeiro at the computer, the tablet and the phone, light and dark, with axe and the API answered inside the browser (`CAPTURAS=1` also keeps the pictures in
 * `.scratch/S-12-gestao-avancada/shots/F4-0370/`).
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

type Mes = components["schemas"]["OrcamentoDoMesDto"];
const linhas: [string, number | null, number][] = [
  ["Pessoal", 1800000, 1240000],
  ["Aluguel", 650000, 650000],
  ["Energia", 180000, 157300],
  ["Água e gás", 90000, 41200],
  ["Marketing", 60000, 78400],
  ["Manutenção", null, 35000],
  ["Contabilidade", null, 62000],
  ["Software e sistemas", null, 0],
];
const categorias = linhas.map(([categoria, orcado, gasto], i) => {
  const percentual = orcado === null ? null : Math.floor((gasto * 100) / orcado);
  return {
    categoriaId: `k${i}`,
    categoria,
    grupo: "outras",
    ativa: true,
    orcadoCentavos: orcado,
    gastoCentavos: gasto,
    faltaCentavos: orcado === null ? null : orcado - gasto,
    percentual,
    faixa: percentual === null || percentual < 80 ? 0 : percentual < 100 ? 80 : 100,
  };
});
const MES: Mes = {
  mes: "2026-11-01",
  orcadoCentavos: 2780000,
  gastoCentavos: 2263900,
  gastoComOrcamentoCentavos: 2166900,
  faltaCentavos: 613100,
  copiaveisDoMesAnterior: 2,
  categorias,
};

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["tablet", { width: 820, height: 1180 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`orçamento, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      const foto = async (nome: string, fullPage: boolean) => {
        if (process.env["CAPTURAS"]) {
          const pasta = join(
            import.meta.dirname,
            "..",
            "..",
            "..",
            ".scratch",
            "S-12-gestao-avancada",
            "shots",
            "F4-0370",
          );
          await page.screenshot({ path: join(pasta, `${nome}-${aparelho}-${tema}.png`), fullPage });
        }
      };
      await page.setViewportSize(viewport);
      await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
      await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
      await simularApi(page);
      await permitir(page, [
        "conta-pagar:ver",
        "financeiro:ver",
        "conta-receber:ver",
        "orcamento:ver",
        "orcamento:gerenciar",
      ]);
      await page.route(
        (url) => url.pathname === "/funcionalidades",
        (route) => route.fulfill({ json: { ligadas: ["financeiro", "orcamento"] } }),
      );
      await page.route(
        (url) => url.pathname === "/financeiro/categorias",
        (route) => route.fulfill({ json: [] }),
      );
      await page.route(
        (url) => url.pathname === "/financeiro/orcamento",
        (route) => route.fulfill({ json: MES }),
      );

      await page.goto("/gestao/financeiro");
      await page.getByRole("tab", { name: "Orçamento" }).click();
      await expect(page.getByText("1 categoria passou do orçamento: Marketing.")).toBeVisible();
      await semAnimacao(page);
      await foto("orcamento", true);
      await semRolagemLateral(page);
      await axe(page);

      await page.getByRole("button", { name: "Mudar orçamento" }).click();
      const janela = page.getByRole("dialog");
      await expect(janela.getByLabel("Pessoal")).toHaveValue(/18\.000,00/);
      await semAnimacao(page);
      await foto("definir", false);
      await semRolagemLateral(page);
      await axe(page);
      if (aparelho !== "computador") {
        expect(await alvosMenoresQue44(janela)).toEqual([]);
      }
    });
  }
}
