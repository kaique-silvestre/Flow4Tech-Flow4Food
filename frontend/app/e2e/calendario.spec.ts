import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { alvosMenoresQue44, emCadaTela, permitir, type Resposta, responder, semRolagemLateral } from "./capturas";

/**
 * F4-0233: the calendário at /gestao/calendario: month, week, day and list, an event with its series, tasks with their situation. The answers of `/calendario*` follow openapi.json
 * and stand in for the server only to the extent the screen needs (the window asked for filters the items, like the real route).
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=calendario.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Ocorrencia = components["schemas"]["OcorrenciaDto"];
type Item = components["schemas"]["ItemDoCalendarioDto"];

const CENTRO = "0197e2e0-0000-7000-8000-0000000000a1";
const CONSULTA = ["comanda:ver", "calendario:ver"];
const MARCA = [...CONSULTA, "calendario:concluir-tarefa"];
const GERENCIA = [...MARCA, "calendario:gerenciar"];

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

const CHOPE = { recorrente: true, cor: "#d97706", unidadeId: null, horaInicio: "07:30", horaFim: "08:00" };
const OCORRENCIAS: Ocorrencia[] = [
  oc("e1", "Reunião de equipe", "2026-11-27", { descricao: "Fechar a escala do fim de ano e o cardápio de dezembro." }),
  oc("e2", "Jantar de confraternização com a equipe da cozinha e do salão", "2026-11-27", {
    horaInicio: "20:00",
    horaFim: "23:00",
    cor: "#16a34a",
  }),
  oc("e3", "Treinamento do caixa", "2026-11-27", { horaInicio: "14:00", horaFim: "15:30", cor: "#e11d48" }),
  oc("e4", "Inventário do estoque seco", "2026-11-27", { horaInicio: "16:00", horaFim: "17:00", cor: "#64748b" }),
  oc("t1", "Contar o gelo", "2026-11-26", {
    tipo: "tarefa",
    diaInteiro: true,
    horaInicio: null,
    horaFim: null,
    responsaveis: ["conta-1"],
    atrasada: true,
    cor: "#64748b",
  }),
  oc("t2", "Limpar a coifa", "2026-11-28", {
    tipo: "tarefa",
    horaInicio: "08:00",
    horaFim: null,
    responsaveis: ["conta-9"],
    cor: "#d97706",
  }),
  oc("t3", "Conferir as validades", "2026-11-24", {
    tipo: "tarefa",
    concluida: true,
    responsaveis: ["conta-1"],
    horaInicio: null,
    horaFim: null,
    diaInteiro: true,
  }),
  oc("s1", "Pedido de chope", "2026-11-24", { ...CHOPE, dataOriginal: "2026-11-24" }),
  oc("s1", "Pedido de chope", "2026-12-01", { ...CHOPE, dataOriginal: "2026-12-01" }),
  oc("s1", "Pedido de chope", "2026-12-08", { ...CHOPE, dataOriginal: "2026-12-08" }),
  oc("e5", "Feriado: Natal", "2026-12-25", { diaInteiro: true, horaInicio: null, horaFim: null, unidadeId: null }),
];

const SERIE: Item = {
  id: "s1",
  tipo: "evento",
  titulo: "Pedido de chope",
  descricao: null,
  data: "2026-11-03",
  diaInteiro: false,
  horaInicio: "07:30",
  horaFim: "08:00",
  cor: "#d97706",
  unidadeId: null,
  daOrganizacao: true,
  recorrencia: { frequencia: "semanal", intervalo: 1 },
  concluida: false,
  responsaveis: [],
  versao: 4,
  lembreteMinutos: null,
  visibilidade: "unidade",
  criadoPor: "u-1",
  pedeConfirmacao: false,
  confirmacoes: [],
};
const simples = (o: Ocorrencia): Item => ({
  ...SERIE,
  id: o.itemId,
  tipo: o.tipo,
  titulo: o.titulo,
  descricao: o.descricao,
  data: o.data,
  recorrencia: null,
  versao: 2,
  responsaveis: o.responsaveis,
});

interface Opcoes {
  permissoes?: readonly string[];
  lista?: Resposta | undefined;
}

async function abrir(page: Page, { permissoes = GERENCIA, lista }: Opcoes = {}, caminho = "/gestao/calendario") {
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
    (url) => url.pathname.startsWith("/calendario/itens/"),
    (route) => {
      const id = new URL(route.request().url()).pathname.split("/").pop();
      const o = OCORRENCIAS.find((x) => x.itemId === id);
      return route.fulfill({ json: id === "s1" ? SERIE : o ? simples(o) : {} });
    },
  );
  await page.route(
    (url) => url.pathname === "/unidades",
    (route) => route.fulfill({ json: [{ id: CENTRO, nome: "Unidade Centro" }] }),
  );
  await page.goto(caminho);
}

const visao = (page: Page, nome: string) =>
  page.getByRole("tablist", { name: "Visualização" }).getByRole("tab", { name: nome });

emCadaTela("calendario", "F4-0233", ({ fotografar }) => {
  test("shows the month with the items of each day", async ({ page }) => {
    await abrir(page);
    await visao(page, "Mês").click();
    await expect(page.getByRole("heading", { name: "Novembro de 2026" })).toBeVisible();
    await expect(page.getByRole("list", { name: "Dias do mês" })).toBeVisible();
    await fotografar(page, "mes");
  });

  test("shows the week", async ({ page }) => {
    await abrir(page);
    await visao(page, "Semana").click();
    await expect(page.getByRole("heading", { name: /22 a 28 de novembro/ })).toBeVisible();
    await fotografar(page, "semana");
  });

  test("shows the day", async ({ page }) => {
    await abrir(page);
    await visao(page, "Dia").click();
    await expect(page.getByRole("heading", { name: /Sexta-feira, 27 de novembro/ }).first()).toBeVisible();
    await fotografar(page, "dia");
  });

  test("shows the list", async ({ page }) => {
    await abrir(page);
    await visao(page, "Lista").click();
    await expect(page.getByText("Contar o gelo").first()).toBeVisible();
    await fotografar(page, "lista");
  });

  test("opens an event and a late task", async ({ page }) => {
    await abrir(page);
    await visao(page, "Lista").click();
    await page.getByRole("button", { name: /Reunião de equipe/ }).click();
    const janela = page.getByRole("dialog", { name: "Reunião de equipe" });
    await expect(janela.getByText("Fechar a escala")).toBeVisible();
    await fotografar(page, "evento");
    await janela.getByRole("button", { name: "Fechar" }).click();
    await page.getByRole("button", { name: /^(?!Concluir).*Contar o gelo/ }).click();
    await expect(page.getByRole("dialog", { name: "Contar o gelo" }).getByText("Atrasada")).toBeVisible();
    await fotografar(page, "tarefa-atrasada");
  });

  test("asks which part of a series to edit", async ({ page }) => {
    await abrir(page);
    await visao(page, "Lista").click();
    await page
      .getByRole("button", { name: /Pedido de chope/ })
      .first()
      .click();
    const detalhe = page.getByRole("dialog", { name: "Pedido de chope" });
    await expect(detalhe.getByText("Toda semana")).toBeVisible();
    await detalhe.getByRole("button", { name: "Editar" }).click();
    const janela = page.getByRole("dialog", { name: "Pedido de chope" });
    await expect(janela.getByRole("radio", { name: /Esta e as seguintes/ })).toBeVisible();
    await fotografar(page, "serie-editar");
    await janela.getByRole("radio", { name: /Todas as ocorrências/ }).check();
    await expect(janela.getByRole("combobox", { name: "Repetir" })).toBeVisible();
    await fotografar(page, "serie-todas");
  });

  test("asks which part of a series to delete", async ({ page }) => {
    await abrir(page);
    await visao(page, "Lista").click();
    await page
      .getByRole("button", { name: /Pedido de chope/ })
      .first()
      .click();
    const janela = page.getByRole("dialog", { name: "Pedido de chope" });
    await expect(janela.getByText("Toda semana")).toBeVisible();
    await janela.getByRole("button", { name: "Excluir" }).click();
    await expect(janela.getByRole("radio", { name: /Só esta ocorrência/ })).toBeChecked();
    await fotografar(page, "serie-excluir");
  });

  test("opens the form of a new event and shows its errors", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Novo evento" }).click();
    const janela = page.getByRole("dialog", { name: "Novo evento" });
    await expect(janela).toBeVisible();
    await fotografar(page, "novo-evento");
    await janela.getByRole("combobox", { name: "Repetir" }).selectOption("semanal");
    await janela.getByRole("button", { name: "Criar evento" }).click();
    await expect(janela.getByText("Dê um título.")).toBeVisible();
    await expect(janela.getByRole("textbox", { name: "Título" })).toBeFocused();
    await expect(janela.getByRole("textbox", { name: "Título" })).toBeInViewport({ ratio: 1 });
    await fotografar(page, "novo-evento-erro");
  });

  test("opens the form of a new task", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Nova tarefa" }).click();
    await expect(page.getByRole("switch", { name: "Eu sou responsável" })).toBeVisible();
    await fotografar(page, "nova-tarefa");
  });

  test("shows the loading state", async ({ page }) => {
    await abrir(page, { lista: "pendente" });
    await expect(page.getByRole("status", { name: "Carregando o calendário" })).toBeVisible();
    await fotografar(page, "carregando");
  });

  test("shows the loading state of the list", async ({ page }) => {
    await abrir(page, { lista: "pendente" });
    await visao(page, "Lista").click();
    await expect(page.getByRole("status", { name: "Carregando o calendário" })).toBeVisible();
    await fotografar(page, "carregando-lista");
  });

  test("shows the empty state", async ({ page }) => {
    await abrir(page, { lista: { json: [] } });
    await visao(page, "Lista").click();
    await expect(page.getByText("Nada marcado neste período.")).toBeVisible();
    await fotografar(page, "vazio");
  });

  test("shows the empty month", async ({ page }) => {
    await abrir(page, { lista: { json: [] } });
    await visao(page, "Mês").click();
    await expect(page.getByText("Nada marcado neste período.")).toBeVisible();
    await fotografar(page, "vazio-mes");
  });

  test("shows the error with a retry", async ({ page }) => {
    await abrir(page, { lista: { status: 500, json: {} } });
    await expect(page.getByText("Não foi possível carregar o calendário.")).toBeVisible();
    await fotografar(page, "erro");
  });

  test("tells an off filter from a pressed one", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Eventos" }).click();
    await expect(page.getByRole("button", { name: "Eventos", pressed: false })).toBeVisible();
    await fotografar(page, "filtro-desligado");
  });

  test("shows the read-only view", async ({ page }) => {
    await abrir(page, { permissoes: CONSULTA });
    await expect(page.getByText("Você só consulta o calendário.")).toBeVisible();
    await expect(page.getByRole("button", { name: "Novo evento" })).toHaveCount(0);
    await visao(page, "Lista").click();
    await expect(page.getByRole("button", { name: /^Concluir/ })).toHaveCount(0);
    await fotografar(page, "consulta");
  });

  test("lets who may tick tasks do it only on their own", async ({ page }) => {
    await abrir(page, { permissoes: MARCA });
    await visao(page, "Lista").click();
    await expect(page.getByRole("button", { name: "Concluir Contar o gelo" })).toBeVisible();
    await expect(page.getByRole("button", { name: "Concluir Limpar a coifa" })).toHaveCount(0);
    await fotografar(page, "marcar-proprias");
  });

  test("reaches the rows and the day with the keyboard, with a visible focus", async ({ page }) => {
    await abrir(page);
    await visao(page, "Lista").click();
    const linha = page.getByRole("button", { name: /Reunião de equipe/ });
    // A key first: a script's focus() after a mouse click is not a keyboard focus, and the ring is for the keyboard.
    await page.keyboard.press("Shift");
    await linha.focus();
    await expect(linha).toBeFocused();
    await expect(linha).toHaveCSS("outline-style", "solid");
    await fotografar(page, "foco-linha");
    await visao(page, "Mês").click();
    const dia = page.getByRole("button", { name: /Sexta-feira, 27 de novembro/ });
    await page.keyboard.press("Shift");
    await dia.focus();
    await expect(dia).toHaveCSS("outline-style", "solid");
    await fotografar(page, "foco-dia");
    await page.keyboard.press("Tab");
    await page.keyboard.press("Tab");
    await fotografar(page, "foco-chip");
  });

  test("keeps every action reachable without scrolling sideways", async ({ page }) => {
    await abrir(page);
    for (const nome of ["Mês", "Semana", "Dia", "Lista"]) {
      await visao(page, nome).click();
      await semRolagemLateral(page);
      const sobras = await page.evaluate(() =>
        [...document.querySelectorAll<HTMLElement>(".cal button, .cal a")]
          .filter((e) => {
            const r = e.getBoundingClientRect();
            return r.width > 0 && (r.right > window.innerWidth + 1 || r.left < -1);
          })
          .map((e) => e.textContent?.trim()),
      );
      expect(sobras).toEqual([]);
    }
  });

  test("draws touch targets of 44 px on the phone", async ({ page }) => {
    await abrir(page);
    await visao(page, "Lista").click();
    expect(await alvosMenoresQue44(page.getByRole("main"))).toEqual([]);
  });
});
