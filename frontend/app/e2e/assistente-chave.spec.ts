import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0372, F4-0378: the AI key of the house and its three providers, at the computer and the phone, light and dark, with axe. The API is answered inside the browser: no provider is ever called.
 * `CAPTURAS=1` also keeps the pictures in `.scratch/S-12-gestao-avancada/shots/F4-0378/`.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

type Configuracao = components["schemas"]["ConfiguracaoDoAssistenteDto"];
const provedor = (id: string, nome: string) => ({
  id,
  nome,
  aviso: [
    `Para responder, o assistente envia à ${nome} a pergunta e os dados da casa usados na resposta, como vendas, estoque e contas.`,
    "Ele só usa o que a pessoa que pergunta já pode ver. O sistema não envia nome, telefone nem documento de clientes.",
    `A ${nome} trata esses dados pelas regras dela e cobra o uso direto na conta dona da chave.`,
  ],
});
const VAZIA: Configuracao = {
  disponivel: true,
  avisoVersao: 1,
  provedores: [provedor("anthropic", "Anthropic"), provedor("openai", "OpenAI"), provedor("google", "Google")],
  daOrganizacao: null,
  daUnidade: null,
  unidadeSemIa: false,
};
const CHAVE = {
  provedor: "anthropic",
  final: "9876",
  modelo: "modelo-a",
  modeloNome: "Modelo A",
  aceitoEm: "2026-11-27T21:00:00Z",
  aceitarDeNovo: false,
};

async function preparar(page: Page, tema: "light" | "dark", viewport: { width: number; height: number }) {
  let atual = VAZIA;
  await page.setViewportSize(viewport);
  await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
  await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
  await simularApi(page);
  await permitir(page, ["comanda:ver", "organizacao:configurar", "ia:configurar-chave"]);
  await page.route(
    (url) => url.pathname === "/funcionalidades",
    (route) => route.fulfill({ json: { ligadas: ["assistente"] } }),
  );
  await page.route(
    (url) => url.pathname.startsWith("/assistente/"),
    (route) => {
      const pedido = route.request();
      if (pedido.method() === "GET") {
        return route.fulfill({ json: atual });
      }

      if (pedido.method() === "POST") {
        return route.fulfill({ json: { modelos: [{ id: "modelo-a", nome: "Modelo A" }] } });
      }

      atual = { ...VAZIA, daOrganizacao: CHAVE };
      return route.fulfill({ status: 204, body: "" });
    },
  );
}

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`chave do assistente, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      async function conferir(nome: string) {
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          const pasta = join(
            import.meta.dirname,
            "..",
            "..",
            "..",
            ".scratch",
            "S-12-gestao-avancada",
            "shots",
            "F4-0378",
          );
          await page.screenshot({ path: join(pasta, `${nome}-${aparelho}-${tema}.png`) });
        }

        await semRolagemLateral(page);
        await axe(page);
      }

      await preparar(page, tema, viewport);
      await page.goto("/gestao/agenda/assistente");
      await expect(page.getByRole("button", { name: "Cadastrar chave" })).toBeVisible();
      await conferir("desligado");

      await page.getByRole("button", { name: "Cadastrar chave" }).click();
      await page.getByLabel("Chave da Anthropic").fill("chave-inventada-do-teste-9876");
      await page.getByRole("button", { name: "Testar chave" }).click();
      await page.getByRole("combobox", { name: "Modelo" }).selectOption("modelo-a");
      await page.getByRole("checkbox", { name: /Li e aceito/ }).check();
      await conferir("cadastrar");

      await page.getByRole("button", { name: "Salvar" }).click();
      await expect(page.getByText("termina em 9876")).toBeVisible();
      await page.getByText(/^Só em /).click();
      await conferir("ligado");
    });
  }
}
