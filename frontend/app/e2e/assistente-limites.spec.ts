import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0375: how much the assistant was used in the month and how much it may be, at the computer and the phone, light and dark, with axe. The API is answered inside the browser: no provider is ever called.
 * `CAPTURAS=1` also keeps the pictures in `.scratch/S-12-gestao-avancada/shots/F4-0375/`.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

type Consumo = components["schemas"]["ConsumoDoAssistenteDto"];
type Limites = components["schemas"]["LimitesDoAssistenteDto"];

const CONFIGURACAO: components["schemas"]["ConfiguracaoDoAssistenteDto"] = {
  disponivel: true,
  avisoVersao: 1,
  provedores: [{ id: "anthropic", nome: "Anthropic", aviso: ["As perguntas vão para a Anthropic."] }],
  daOrganizacao: {
    provedor: "anthropic",
    final: "9876",
    modelo: "modelo-a",
    modeloNome: "Modelo A",
    aceitoEm: "2026-11-27T21:00:00Z",
    aceitarDeNovo: false,
  },
  daUnidade: null,
  unidadeSemIa: false,
};
const PESSOAS: Consumo["pessoas"] = [
  { pessoa: "Marina Alves", unidade: "Praia", mensagens: 96, tokens: 3_300_000 },
  { pessoa: "João Pedro", unidade: "Centro", mensagens: 61, tokens: 2_050_000 },
  { pessoa: "Rafaela Souza", unidade: "Praia", mensagens: 23, tokens: 650_000 },
];

async function preparar(page: Page, tema: "light" | "dark", viewport: { width: number; height: number }) {
  let limites: Limites = { mensagensPorDia: 50, tetoMensal: null };
  await page.setViewportSize(viewport);
  await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
  await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
  await simularApi(page);
  await permitir(page, ["comanda:ver", "ia:configurar-chave", "ia:configurar-limites", "ia:ver-consumo"]);
  await page.route(
    (url) => url.pathname === "/funcionalidades",
    (route) => route.fulfill({ json: { ligadas: ["assistente"] } }),
  );
  await page.route(
    (url) => url.pathname.startsWith("/assistente/"),
    (route) => {
      const pedido = route.request();
      if (pedido.method() === "PUT") {
        limites = pedido.postDataJSON() as Limites;
        return route.fulfill({ status: 204, body: "" });
      }

      if (pedido.url().endsWith("/configuracao")) {
        return route.fulfill({ json: CONFIGURACAO });
      }

      if (pedido.url().endsWith("/limites")) {
        return route.fulfill({ json: limites });
      }

      const usado = 6_000_000;
      const teto = limites.tetoMensal == null ? null : Number(limites.tetoMensal);
      const situacao = teto === null || usado < teto * 0.8 ? "livre" : usado >= teto ? "no-teto" : "perto";
      const consumo: Consumo = {
        mes: "2026-11-01",
        mensagens: 180,
        tokens: usado,
        tetoMensal: teto,
        situacao,
        pessoas: PESSOAS,
      };
      return route.fulfill({ json: consumo });
    },
  );
}

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`limites do assistente, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      async function conferir(nome: string) {
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          const pasta = join(import.meta.dirname, "../../../.scratch/S-12-gestao-avancada/shots/F4-0375");
          await page.screenshot({ path: join(pasta, `${nome}-${aparelho}-${tema}.png`), fullPage: true });
        }

        await semRolagemLateral(page);
        await axe(page);
      }

      await preparar(page, tema, viewport);
      await page.goto("/gestao/agenda/assistente");
      await expect(page.getByText("A casa fez 180 perguntas. Não há teto definido.")).toBeVisible();
      await conferir("sem-teto");

      const teto = page.getByRole("combobox", { name: "Teto do mês para a casa" });
      await teto.selectOption("20000000");
      await expect(page.getByText("A casa usou 30% do teto do mês.")).toBeVisible();
      await expect(page.getByText(/^Dá para umas 600 perguntas/)).toBeVisible();
      await conferir("com-teto");

      await teto.selectOption("5000000");
      await expect(page.getByText(/^O assistente parou/)).toBeVisible();
      await conferir("parado");
    });
  }
}
