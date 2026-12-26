import type { components } from "@flow4tech/api-client";
import { expect, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/** F4-0311: the new layers of the calendar and the organization's switches (layers and kinds of notice), with axe. The API is answered inside the browser. */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

type Configuracao = components["schemas"]["ConfiguracaoDoCalendarioDto"];

const PERMISSOES = [
  "comanda:ver",
  "calendario:ver",
  "calendario:ver-recebiveis",
  "calendario:ver-promocoes",
  "calendario:ver-caixa",
  "calendario:ver-assinatura",
  "calendario:configurar-camadas",
  "calendario:configurar-notificacoes",
];

const CONFIGURACAO: Configuracao = {
  camadas: ["pagamentos", "entregas", "recebiveis", "promocoes", "caixa", "assinatura", "avisos"].map((camada) => ({
    camada,
    mostrar: true,
  })),
  avisos: [
    { tipo: "conta-pagar-atrasada", area: "financeiro", mostrar: false },
    { tipo: "arquivamento-proximo", area: "dados", mostrar: false },
    { tipo: "calendario-lembrete", area: "calendario", mostrar: true },
  ],
};

for (const tema of ["light", "dark"] as const) {
  test(`the new layers and their switches, ${tema}`, async ({ page }) => {
    await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
    await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
    await simularApi(page);
    await permitir(page, PERMISSOES);
    await page.route(
      (url) => url.pathname.startsWith("/calendario"),
      (route) => {
        const { pathname } = new URL(route.request().url());
        // The page itself is at /gestao/calendario; only the API paths start with /calendario.
        return route.fulfill({ json: pathname.startsWith("/calendario/configuracao") ? CONFIGURACAO : [] });
      },
    );
    await page.goto("/gestao/calendario");

    const camadas = page.getByRole("group", { name: "Camadas do sistema" });
    for (const nome of ["Recebíveis", "Promoções", "Caixa", "Assinatura", "Avisos"]) {
      await expect(camadas.getByRole("button", { name: nome })).toBeVisible();
    }

    await semRolagemLateral(page);
    await axe(page);

    await page.getByRole("button", { name: "Camadas e avisos" }).click();
    const folha = page.getByRole("dialog", { name: "Camadas e avisos no calendário" });
    await expect(folha.getByRole("switch", { name: "Lembrete do calendário" })).toBeChecked();
    // The sheet fades in: measured half way, its button has too little contrast.
    await semAnimacao(page);
    await semRolagemLateral(page);
    await axe(page);
  });
}
