import type { components } from "@flow4tech/api-client";
import { expect, test } from "@playwright/test";
import { alvosMenoresQue44, emCadaTela, permitir } from "./capturas";

/** F4-0364: the ranking of events in /gestao/relatorios. The answers follow openapi.json. */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Ranking = components["schemas"]["RankingDeEventos"];

const linha = (nome: string | null, eventos: number, naMesmaHora: number, vendas: number, resultado: number) => ({
  nome,
  eventos,
  naMesmaHora,
  vendasCentavos: vendas * eventos,
  custoDoVendidoCentavos: 0,
  custosCentavos: 80000 * eventos,
  resultadoCentavos: resultado * eventos,
  vendasMediaCentavos: vendas,
  resultadoMedioCentavos: resultado,
});
const evento = (
  titulo: string,
  dia: string,
  atracao: string | null,
  naMesmaHora: boolean,
  vendas: number,
  resultado: number,
) => ({
  itemId: `${titulo}-${dia}`,
  dia,
  titulo,
  tipo: null,
  atracao,
  naMesmaHora,
  vendasCentavos: vendas,
  custoDoVendidoCentavos: 0,
  custosCentavos: 80000,
  resultadoCentavos: resultado,
  faltaCusto: false,
});
const RANKING: Ranking = {
  de: "2026-08-30",
  ate: "2026-11-27",
  porAtracao: [
    linha("Grupo Raiz do Samba", 5, 0, 702000, 268000),
    linha("Banda Lua", 3, 1, 540000, 121000),
    linha(null, 2, 1, 310000, -18000),
  ],
  porTipo: [linha("Música ao vivo", 8, 1, 641000, 212000), linha("Jogo", 2, 1, 310000, -18000)],
  eventos: [
    evento("Pagode de sexta", "2026-11-20", "Grupo Raiz do Samba", false, 780000, 324000),
    evento("Pagode de sexta", "2026-11-13", "Banda Lua", true, 540000, 121000),
    evento("Jogo do Brasil", "2026-11-13", null, true, 540000, -18000),
  ],
  provisorios: 1,
  semVendas: 0,
};

emCadaTela("ranking de eventos", "F4-0364", ({ fotografar }) => {
  test("answers who to call again, with the tables behind", async ({ page }) => {
    await permitir(page, ["relatorio:ver-vendas", "relatorio:exportar", "evento:ver-resultado"]);
    for (const [caminho, corpo] of [
      ["/funcionalidades", { ligadas: ["relatorios", "resultado-de-evento"] }],
      ["/relatorios/eventos", RANKING],
    ] as const) {
      await page.route(
        (url) => url.pathname === caminho,
        (route) => route.fulfill({ json: corpo }),
      );
    }

    await page.goto("/gestao/relatorios?aba=eventos");
    await expect(
      page.getByText("Grupo Raiz do Samba é a atração que mais deixa: R$ 2.680,00 por evento."),
    ).toBeVisible();
    await fotografar(page, "ranking");
    await page.getByRole("heading", { name: "Evento a evento" }).scrollIntoViewIfNeeded();
    await fotografar(page, "ranking-eventos");
    expect(await alvosMenoresQue44(page.getByRole("tabpanel", { name: "Eventos" }))).toEqual([]);
  });
});
