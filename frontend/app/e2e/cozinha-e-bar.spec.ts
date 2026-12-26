import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0324: Cozinha e bar (stations and options) and "Sai em qual praça" in the product window, at the computer, the tablet and the phone, light and dark, with axe. The API is answered inside the browser.
 * `CAPTURAS=1` also keeps the pictures in `.scratch/S-11-cozinha/shots/F4-0324/`.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo" });

const praca = (id: string, nome: string, ordem: number, extra: Partial<components["schemas"]["PracaDto"]> = {}) => ({
  id,
  nome,
  ordem,
  ativa: true,
  naUnidade: true,
  padrao: false,
  ...extra,
});
const PRACAS = [
  praca("cozinha", "Cozinha", 1, { padrao: true }),
  praca("bar", "Bar", 2),
  praca("copa", "Copa", 3, { naUnidade: false }),
  praca("forno", "Forno a lenha", 4, { ativa: false, naUnidade: false }),
];
const CATEGORIA = { id: "cat1", nome: "Bebidas", ativa: true, versao: 1, categoriaPaiId: null };
const PRODUTO = {
  id: "p1",
  categoriaId: "cat1",
  codigo: "CHOPP",
  nome: "Chopp 300ml",
  precoCentavos: 1250,
  moeda: "BRL",
  ativo: true,
  versao: 1,
  indisponivel: false,
  semEstoque: false,
  promocao: null,
  precoDaUnidadeCentavos: null,
  precoEfetivoCentavos: 1250,
};
const opcao = (chave: string, valor: string, extra: Record<string, unknown> = {}) => ({
  chave: `cozinha.${chave}`,
  tipo: "Texto",
  descricao: "",
  camadas: ["sistema", "organizacao", "unidade"],
  exigeVigencia: false,
  padrao: valor,
  valor,
  origem: "sistema",
  travadaPelaOrganizacao: false,
  valorDaOrganizacao: null,
  valorDaUnidade: null,
  ...extra,
});
const OPCOES = [
  opcao("fila-de-preparo", "true", { origem: "unidade", valorDaUnidade: "true" }),
  opcao("tempo-alvo-minutos", "20", { origem: "organizacao", valorDaOrganizacao: "20" }),
  opcao("etapas", "completa"),
  opcao("impressao", "nao", { origem: "organizacao", valorDaOrganizacao: "nao", travadaPelaOrganizacao: true }),
  opcao("confirmacao-impressao-segundos", "60"),
];
const versao = (n: number, valor: string, emVigor: boolean) => ({
  versao: n,
  valor,
  travado: false,
  vigenteAPartirDe: `2026-11-2${n}T15:00:00Z`,
  criadoEm: `2026-11-2${n}T15:00:00Z`,
  criadoPor: null,
  motivo: null,
  restauraVersao: null,
  emVigor,
  agendada: false,
  substituida: !emVigor,
});

async function preparar(page: Page, tema: "light" | "dark", viewport: { width: number; height: number }) {
  await page.setViewportSize(viewport);
  await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
  await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
  await simularApi(page);
  await permitir(page, [
    "comanda:ver",
    "produto:ver",
    "produto:gerenciar",
    "cozinha:configurar-pracas",
    "organizacao:configurar",
  ]);
  await page.route("**/cardapio/categorias", (route) => route.fulfill({ json: [CATEGORIA] }));
  await page.route("**/cardapio/produtos/gestao", (route) => route.fulfill({ json: [PRODUTO] }));
  await page.route(
    (url) => /^\/(cozinha|configuracoes)(\/|$)/.test(url.pathname),
    (route) => {
      const { pathname } = new URL(route.request().url());
      const corpo = pathname.endsWith("/historico")
        ? [versao(2, "20", true), versao(1, "15", false)]
        : pathname.startsWith("/configuracoes")
          ? OPCOES
          : pathname === "/cozinha/pracas"
            ? PRACAS
            : { modo: "herdar", pracaId: null, herdadoModo: "praca", herdadoPracaId: "bar" };
      return route.fulfill({ json: corpo });
    },
  );
}

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["tablet", { width: 820, height: 1180 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`cozinha e bar, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      async function conferir(nome: string) {
        // A sheet fades in: measured half way, its button has too little contrast.
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-11-cozinha", "shots", "F4-0324");
          await page.screenshot({ path: join(pasta, `${nome}-${aparelho}-${tema}.png`) });
        }

        await semRolagemLateral(page);
        await axe(page);
      }

      await preparar(page, tema, viewport);
      await page.goto("/gestao/cozinha-e-bar");
      await expect(page.getByRole("radio", { name: /Padrão Cozinha/ })).toBeChecked();
      await expect(page.getByText("Travado pela organização")).toBeVisible();
      await conferir("pracas-e-opcoes");

      await page.getByRole("button", { name: "Alterar Tempo-alvo de preparo" }).click();
      await expect(page.getByRole("list", { name: "Histórico da opção" })).toBeVisible();
      await conferir("opcao");

      await page.goto("/salao/cardapio");
      await page
        .getByRole("button", { name: /^(Abrir|Editar) / })
        .first()
        .click();
      await expect(page.getByRole("combobox", { name: "Sai em qual praça" })).toContainText("Seguir a categoria (Bar)");
      await conferir("produto");
    });
  }
}
