import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0374: asking about the data of the house and choosing what the AI may see. Beside the screen on the computer and on the whole screen of the phone, light and dark, with axe. The API is answered inside the browser: no provider is ever called.
 * `CAPTURAS=1` also keeps the pictures in `.scratch/S-12-gestao-avancada/shots/F4-0374/`.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

const ID = "0197e2e0-0000-7000-8000-0000000000c1";
const RESPOSTA =
  "Ontem, quinta-feira, a casa vendeu R$ 4.820,00 em 63 comandas. O ticket médio foi R$ 76,51.\n\nFoi 12% a mais que na quarta-feira.";
const evento = (nome: string, dados: object) => `event: ${nome}\ndata: ${JSON.stringify(dados)}\n\n`;

const LIGADO: components["schemas"]["ConfiguracaoDoAssistenteDto"] = {
  disponivel: true,
  avisoVersao: 1,
  provedores: [{ id: "anthropic", nome: "Anthropic", aviso: [] }],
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

async function preparar(page: Page, tema: "light" | "dark", viewport: { width: number; height: number }) {
  let financeiro = true;
  await page.setViewportSize(viewport);
  await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
  await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
  await simularApi(page);
  await permitir(page, [
    "comanda:ver",
    "relatorio:ver-vendas",
    "organizacao:configurar",
    "ia:usar",
    "ia:configurar-chave",
    "ia:configurar-dados",
  ]);
  await page.route(
    (url) => url.pathname === "/funcionalidades",
    (route) => route.fulfill({ json: { ligadas: ["assistente", "comandas", "relatorios"] } }),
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
            evento("tela", { nome: "Relatórios", caminho: "/gestao/relatorios" }) +
            evento("fim", { estado: "completa", falha: null }),
        });
      }

      if (pedido.method() === "PUT") {
        financeiro = false;
        return route.fulfill({ status: 204, body: "" });
      }

      if (pedido.url().endsWith("/dados")) {
        const ligadas = ["vendas", "cozinha", "estoque", "caixa"].map((id) => ({ id, ligada: true }));
        return route.fulfill({ json: [...ligadas, { id: "financeiro", ligada: financeiro }] });
      }

      if (pedido.url().endsWith("/acoes")) {
        return route.fulfill({ json: { ligada: false, daUnidade: false } });
      }

      return route.fulfill({ json: pedido.url().endsWith("/configuracao") ? LIGADO : [] });
    },
  );
}

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`dados para o assistente, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      async function conferir(nome: string) {
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          const raiz = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-12-gestao-avancada", "shots");
          await page.screenshot({ path: join(raiz, "F4-0374", `${nome}-${aparelho}-${tema}.png`) });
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

      await page.getByRole("button", { name: "Quanto vendi ontem?" }).click();
      await expect(page.getByRole("button", { name: "Abrir Relatórios" })).toBeVisible();
      await conferir("resposta");

      await page.goto("/gestao/agenda/assistente");
      const contas = page.getByRole("switch", { name: "Contas, DRE e resultado de eventos" });
      await expect(contas).toBeChecked();
      await contas.click();
      await expect(contas).not.toBeChecked();
      await contas.scrollIntoViewIfNeeded();
      await conferir("escolher");
    });
  }
}
