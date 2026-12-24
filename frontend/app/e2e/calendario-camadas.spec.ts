import { mkdirSync } from "node:fs";
import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, type Resposta, responder, semRolagemLateral } from "./capturas";

/**
 * F4-0234: the layers of the system in the calendário (bills due, purchase deliveries) read only, their switches, the reminder notice and the reminder field.
 * Own scaffold of the capture (full page, S-07 folder) over the same helpers as the other capture specs. Visual reference: prototype `screen=calendario`.
 */
test.use({ serviceWorkers: "block" });

type Ocorrencia = components["schemas"]["OcorrenciaDto"];
type Sistema = components["schemas"]["ItemDoSistemaDto"];
type Lembrete = components["schemas"]["LembreteDto"];

const CENTRO = "0197e2e0-0000-7000-8000-0000000000a1";
const GERENCIA = ["comanda:ver", "calendario:ver", "calendario:concluir-tarefa", "calendario:gerenciar"];
const COM_CAMADAS = [...GERENCIA, "conta-pagar:ver", "fornecedor:ver"];

const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

const oc = (id: string, titulo: string, data: string, extra: Partial<Ocorrencia> = {}): Ocorrencia => ({
  itemId: id,
  tipo: "evento",
  titulo,
  descricao: null,
  data,
  diaInteiro: false,
  horaInicio: "09:00",
  horaFim: "10:00",
  cor: "#2563eb",
  unidadeId: CENTRO,
  responsaveis: [],
  recorrente: false,
  dataOriginal: data,
  editada: false,
  concluida: false,
  atrasada: false,
  lembreteMinutos: null,
  visibilidade: "unidade",
  criadoPor: "u-1",
  pedeConfirmacao: false,
  confirmacoes: [],
  ...extra,
});

const OCORRENCIAS: Ocorrencia[] = [
  oc("e1", "Reunião de equipe", "2026-11-27", { lembreteMinutos: 15 }),
  oc("e3", "Treinamento do caixa", "2026-11-27", { horaInicio: "14:00", horaFim: "15:30", cor: "#e11d48" }),
  oc("t1", "Contar o gelo", "2026-11-26", {
    tipo: "tarefa",
    diaInteiro: true,
    horaInicio: null,
    horaFim: null,
    atrasada: true,
    cor: "#64748b",
  }),
];

const conta = (id: string, titulo: string, data: string, situacao: string, valor: number, pago = 0): Sistema => ({
  camada: "pagamentos",
  origem: "conta-pagar",
  origemId: id,
  titulo,
  data,
  horaInicio: null,
  situacao,
  valorCentavos: valor,
  pagoCentavos: pago,
  reagendavel: false,
});
const entrega = (id: string, fornecedor: string, data: string, hora: string): Sistema => ({
  camada: "entregas",
  origem: "compra",
  origemId: id,
  titulo: `Entrega: ${fornecedor} (compra 1${id.slice(-1)})`,
  data,
  horaInicio: hora,
  situacao: "aguardando",
  valorCentavos: null,
  pagoCentavos: null,
  reagendavel: false,
});

const SISTEMA: Sistema[] = [
  conta("cp1", "Aluguel do salão (2/12)", "2026-11-27", "atrasada", 450000),
  conta("cp2", "Energia elétrica", "2026-11-27", "aberta", 98050),
  conta("cp3", "Fornecedor de bebidas", "2026-11-30", "aberta", 320000, 100000),
  conta("cp4", "Internet", "2026-11-10", "paga", 19900, 19900),
  entrega("cm1", "Distribuidora Sul", "2026-11-27", "10:00"),
  entrega("cm2", "Hortifruti Boa Colheita", "2026-11-28", "07:30"),
];

const LEMBRETE: Lembrete = {
  itemId: "e1",
  tipo: "evento",
  titulo: "Reunião de equipe",
  data: "2026-11-27",
  dataOriginal: "2026-11-27",
  diaInteiro: false,
  horaInicio: "09:00",
  minutos: 15,
};

interface Opcoes {
  permissoes?: readonly string[];
  lista?: Resposta;
  sistema?: Resposta;
  lembretes?: Lembrete[];
}

async function abrir(page: Page, { permissoes = COM_CAMADAS, lista, sistema, lembretes = [] }: Opcoes = {}) {
  await permitir(page, permissoes);
  await page.route(
    (url) => url.pathname === "/calendario",
    (route) => {
      if (lista !== undefined) {
        return responder(route, lista);
      }

      const url = new URL(route.request().url());
      const de = url.searchParams.get("de") ?? "";
      const ate = url.searchParams.get("ate") ?? "";
      return route.fulfill({ json: OCORRENCIAS.filter((o) => o.data >= de && o.data <= ate) });
    },
  );
  await page.route(
    (url) => url.pathname === "/calendario/sistema",
    (route) => {
      if (sistema !== undefined) {
        return responder(route, sistema);
      }

      const url = new URL(route.request().url());
      const de = url.searchParams.get("de") ?? "";
      const ate = url.searchParams.get("ate") ?? "";
      const camadas = (url.searchParams.get("camadas") ?? "").split(",");
      return route.fulfill({
        json: SISTEMA.filter((i) => i.data >= de && i.data <= ate && camadas.includes(i.camada)),
      });
    },
  );
  let entregues = false;
  await page.route(
    (url) => url.pathname === "/calendario/lembretes/receber",
    (route) => {
      const resposta = entregues ? [] : lembretes;
      entregues = true;
      return route.fulfill({ json: resposta });
    },
  );
  await page.route(
    (url) => url.pathname === "/unidades",
    (route) => route.fulfill({ json: [{ id: CENTRO, nome: "Unidade Centro" }] }),
  );
  await page.goto("/gestao/calendario");
}

const visao = (page: Page, nome: string) =>
  page.getByRole("tablist", { name: "Visualização" }).getByRole("tab", { name: nome });

const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-07-paridade-minima", "shots", "F4-0234");

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`calendario camadas ${tamanho.width}, ${tema}`, () => {
      test.use({
        viewport: tamanho,
        locale: "pt-BR",
        timezoneId: "America/Sao_Paulo",
        ...(tamanho.width < 1000 ? { hasTouch: true } : { hasTouch: false, isMobile: false }),
      });

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
      });

      // Fixed bars (the phone's bottom bar, a sheet) land mid-page in a full-page capture: phones and sheets are shot as the viewport.
      const fotografar = async (page: Page, nome: string, folha = false, inteira = false) => {
        await semAnimacao(page);
        mkdirSync(pasta, { recursive: true });
        await page.screenshot({
          path: join(pasta, `${nome}-${tema}-${tamanho.width}x${tamanho.height}.png`),
          fullPage: inteira || (!folha && tamanho.width >= 820),
        });
        await semRolagemLateral(page);
        await axe(page);
      };

      test("month with both layers on", async ({ page }) => {
        await abrir(page, { lembretes: [] });
        await visao(page, "Mês").click();
        await expect(
          page
            .getByRole("button", { name: /Pagamento: Aluguel/ })
            .or(page.getByRole("button", { name: /^Sexta-feira, 27 de novembro/ }))
            .first(),
        ).toBeVisible();
        // The three shapes of the day dots (circle: event or task, square: bill, diamond: delivery) are in the grid; on a narrow screen they are what draws the day.
        for (const forma of ["circulo", "quadrado", "losango"]) {
          await expect(page.locator(`.cal-pontos i[data-forma="${forma}"]`).first()).toBeAttached();
          if (tamanho.width < 700) {
            await expect(page.locator(`.cal-pontos i[data-forma="${forma}"]`).first()).toBeVisible();
          }
        }

        await fotografar(page, "camadas-ligadas-mes", false, true);
      });

      test("list with the system items and their situation", async ({ page }) => {
        await abrir(page);
        await visao(page, "Lista").click();
        await expect(page.getByText("Aluguel do salão (2/12)")).toBeVisible();
        await expect(page.locator(".cal-corpo small", { hasText: "Do sistema" }).first()).toBeVisible();
        await fotografar(page, "camadas-ligadas-lista");
      });

      test("a layer switched off leaves the pressed and the off chip apart", async ({ page }) => {
        await abrir(page);
        await visao(page, "Lista").click();
        const camadas = page.getByRole("group", { name: "Camadas do sistema" });
        await camadas.getByRole("button", { name: "Pagamentos" }).click();
        await expect(camadas.getByRole("button", { name: "Pagamentos", pressed: false })).toBeVisible();
        await expect(page.getByText("Aluguel do salão (2/12)")).toHaveCount(0);
        await expect(page.getByText(/Entrega: Distribuidora Sul/)).toBeVisible();
        await fotografar(page, "camada-desligada");
      });

      test("a person without the origin rights sees no layer", async ({ page }) => {
        await abrir(page, { permissoes: GERENCIA });
        await visao(page, "Lista").click();
        await expect(page.getByRole("group", { name: "Camadas do sistema" })).toHaveCount(0);
        await expect(page.getByText("Reunião de equipe").first()).toBeVisible();
        await fotografar(page, "sem-camadas");
      });

      test("opens a bill read only with the way to its screen", async ({ page }) => {
        await abrir(page);
        await visao(page, "Lista").click();
        await page.getByRole("button", { name: /Aluguel do salão/ }).click();
        const folha = page.getByRole("dialog", { name: "Aluguel do salão (2/12)" });
        await expect(folha.getByRole("link", { name: "Abrir contas a pagar" })).toHaveAttribute(
          "href",
          "/gestao/financeiro",
        );
        await expect(folha.getByRole("button", { name: /Editar|Excluir/ })).toHaveCount(0);
        await fotografar(page, "detalhe-pagamento", true);
      });

      test("opens a delivery read only with the way to the purchases", async ({ page }) => {
        await abrir(page);
        await visao(page, "Lista").click();
        await page.getByRole("button", { name: /Entrega: Distribuidora Sul/ }).click();
        const folha = page.getByRole("dialog", { name: /Entrega: Distribuidora Sul/ });
        await expect(folha.getByRole("link", { name: "Abrir compras" })).toHaveAttribute("href", "/gestao/compras");
        await fotografar(page, "detalhe-entrega", true);
      });

      test("surfaces a due reminder", async ({ page }) => {
        await abrir(page, { lembretes: [LEMBRETE] });
        await expect(
          page.getByRole("region", { name: "Lembretes" }).getByText("Lembrete: Reunião de equipe"),
        ).toBeVisible();
        await fotografar(page, "lembrete");
      });

      test("the form asks for the reminder lead", async ({ page }) => {
        await abrir(page);
        await page.getByRole("button", { name: "Novo evento" }).click();
        const folha = page.getByRole("dialog", { name: "Novo evento" });
        await folha.getByRole("combobox", { name: "Lembrete" }).selectOption("60");
        await fotografar(page, "editor-lembrete", true);
      });

      test("empty period with the layers on", async ({ page }) => {
        await abrir(page, { lista: { json: [] }, sistema: { json: [] } });
        await visao(page, "Lista").click();
        await expect(page.getByText("Nada marcado neste período.")).toBeVisible();
        await fotografar(page, "vazio");
      });

      test("loading", async ({ page }) => {
        await abrir(page, { lista: "pendente", sistema: "pendente" });
        await expect(page.getByRole("status", { name: "Carregando o calendário" })).toBeVisible();
        await fotografar(page, "carregando");
      });

      test("the layers fail and the calendar stays", async ({ page }) => {
        await abrir(page, { sistema: { status: 500, json: {} } });
        await expect(page.getByText("Não foi possível carregar pagamentos e entregas.")).toBeVisible();
        await fotografar(page, "erro-camadas");
      });

      test("the calendar fails", async ({ page }) => {
        await abrir(page, { lista: { status: 500, json: {} } });
        await expect(page.getByText("Não foi possível carregar o calendário.")).toBeVisible();
        await fotografar(page, "erro");
      });

      test("keyboard focus is visible on a day, a chip and a row", async ({ page }) => {
        await abrir(page);
        await visao(page, "Mês").click();
        // The layers arrive after the calendar: wait for them, or the first Tab lands on a chip that is about to move.
        await expect(
          page
            .getByRole("button", { name: /Aluguel do salão/ })
            .or(page.getByRole("button", { name: /^Sexta-feira, 27 de novembro, [3-9]/ }))
            .first(),
        ).toBeVisible();
        const dia = page.getByRole("button", { name: /^Sexta-feira, 27 de novembro/ });
        await page.keyboard.press("Shift");
        await dia.focus();
        await expect(dia).toHaveCSS("outline-style", "solid");
        await fotografar(page, "foco-dia", true);
        if (tamanho.width >= 700) {
          await page.keyboard.press("Tab");
          await expect(page.locator(".cal-chip:focus-visible")).toBeVisible();
          await fotografar(page, "foco-chip", true);
        }

        await visao(page, "Lista").click();
        const linha = page.getByRole("button", { name: /Aluguel do salão/ });
        await page.keyboard.press("Shift");
        await linha.focus();
        await expect(linha).toHaveCSS("outline-style", "solid");
        await fotografar(page, "foco-linha", true);
      });
    });
  }
}
