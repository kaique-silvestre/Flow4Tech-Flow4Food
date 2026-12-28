import { join } from "node:path";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0373: the chat with the assistant, beside the screen on the computer and on the whole screen of the phone, light and dark, with axe. The API is answered inside the browser: no provider is ever called.
 * `CAPTURAS=1` also keeps the pictures in `.scratch/S-12-gestao-avancada/shots/F4-0373/`.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

const ID = "0197e2e0-0000-7000-8000-0000000000c1";
const RESPOSTA =
  "Para fechar o caixa:\n\n1. Abra Caixa e toque em Fechar caixa.\n2. Conte o dinheiro e escreva o valor.\n3. Confira a diferença e confirme.";
const evento = (nome: string, dados: object) => `event: ${nome}\ndata: ${JSON.stringify(dados)}\n\n`;

async function preparar(page: Page, tema: "light" | "dark", viewport: { width: number; height: number }) {
  await page.setViewportSize(viewport);
  await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
  await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
  await simularApi(page);
  await permitir(page, ["comanda:ver", "caixa:ver", "ia:usar"]);
  await page.route(
    (url) => url.pathname === "/funcionalidades",
    (route) => route.fulfill({ json: { ligadas: ["assistente", "comandas", "caixa"] } }),
  );
  await page.route(
    (url) => url.pathname.startsWith("/assistente/"),
    (route) => {
      const pedido = route.request();
      if (pedido.url().endsWith("/situacao")) {
        return route.fulfill({ json: { pronto: true } });
      }

      if (pedido.method() === "POST") {
        return route.fulfill({
          headers: { "Content-Type": "text/event-stream" },
          body:
            evento("inicio", { conversaId: ID, trocaId: "t1" }) +
            evento("texto", { texto: RESPOSTA }) +
            evento("tela", { nome: "Caixa", caminho: "/salao/caixa" }) +
            evento("fim", { estado: "completa", falha: null }),
        });
      }

      return route.fulfill({
        json: [
          { id: ID, titulo: "Como fecho o caixa?", usadaEm: "2026-11-27T21:20:00Z" },
          { id: ID.replace("c1", "c2"), titulo: "Me leve ao DRE", usadaEm: "2026-11-26T14:05:00Z" },
        ],
      });
    },
  );
}

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`conversa com o assistente, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      async function conferir(nome: string) {
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          const raiz = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-12-gestao-avancada", "shots");
          await page.screenshot({ path: join(raiz, "F4-0373", `${nome}-${aparelho}-${tema}.png`) });
        }

        await semRolagemLateral(page);
        await axe(page);
      }

      await preparar(page, tema, viewport);
      if (aparelho === "celular") {
        await page.goto("/salao/mais");
        await page.getByRole("link", { name: "Assistente" }).click();
      } else {
        await page.goto("/salao");
        await page.getByRole("button", { name: "Assistente" }).click();
      }

      const campo = page.getByRole("textbox", { name: "Mensagem para o assistente" });
      await expect(campo).toBeFocused();
      await conferir("comeco");

      await campo.fill("Como fecho o caixa?");
      await campo.press("Enter");
      await expect(page.getByRole("button", { name: "Abrir Caixa" })).toBeVisible();
      await conferir("resposta");

      await page.getByRole("button", { name: "Conversas" }).click();
      await expect(page.getByText("Me leve ao DRE")).toBeVisible();
      await conferir("conversas");
      await page.getByRole("button", { name: "Voltar" }).click();
      await page.getByRole("button", { name: "Abrir Caixa" }).click();
      await expect(page).toHaveURL(/\/salao\/caixa/);
    });
  }
}
