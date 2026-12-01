import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { cabecalhoDoCelularEmOrdem, semAnimacao, simularApi } from "./api-simulada";
import {
  acimaDoRodape,
  alvosMenoresQue44,
  axe,
  emCadaTela,
  fimDaFolha,
  permitir,
  type Resposta,
  responder,
  semRolagemLateral,
} from "./capturas";

/**
 * F4-0154 captured by F4-0165: reservations at /gestao/reservas, and the reserved table on the table map and in "Nova comanda" (criterion C8). The answers below follow openapi.json.
 * No prototype screen exists (authorial design over DESIGN.md).
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Reserva = components["schemas"]["ReservaDto"];

const TUDO = [
  "comanda:ver",
  "comanda:abrir",
  "comanda:lancar-item",
  "produto:ver",
  "mesa:ver",
  "perfil:ver",
  "organizacao:configurar",
  "cliente:ver",
  "promocao:ver",
  "reserva:ver",
  "reserva:gerenciar",
  "reserva:chegou",
];

const mesa = (id: string, identificacao: string, status: string): components["schemas"]["MesaDto"] => ({
  id,
  unidadeId: "u1",
  identificacao,
  capacidade: 4,
  ativa: true,
  status,
  areaId: "a1",
});
const MESAS = [mesa("m1", "12", "reservada"), mesa("m2", "7", "livre"), mesa("m3", "3", "livre")];
const noMapa = (
  m: components["schemas"]["MesaDto"],
  reservadaPara: string | null,
): components["schemas"]["MesaNoMapaDto"] => ({
  id: m.id,
  identificacao: m.identificacao,
  capacidade: m.capacidade,
  areaId: "a1",
  status: m.status,
  comandasAbertas: 0,
  abertaDesde: null,
  reservadaPara,
});
const MAPA: components["schemas"]["MapaDeMesasDto"] = {
  areas: [
    { id: "a1", nome: "Salão", mesas: MESAS.map((m) => noMapa(m, m.id === "m1" ? "2026-11-27T22:00:00Z" : null)) },
  ],
  semArea: [],
};

const reserva = (id: string, nome: string, horario: string, extra: Partial<Reserva> = {}): Reserva => ({
  id,
  mesaId: null,
  nome,
  telefone: null,
  pessoas: 2,
  horario,
  diaOperacional: "2026-11-27",
  observacao: null,
  estado: "reservada",
  comandaId: null,
  ...extra,
});
// Times in UTC; the screen reads them in São Paulo (-03:00).
const souza = reserva("v1", "Família Souza", "2026-11-27T22:00:00Z", {
  mesaId: "m1",
  telefone: "(31) 99871-2204",
  pessoas: 6,
  observacao: "Aniversário: vão trazer o bolo. Cadeira de criança.",
});
const RESERVAS: Reserva[] = [
  souza,
  reserva("v2", "Carlos Andrade", "2026-11-28T00:30:00Z", { mesaId: "m2", pessoas: 1 }),
  reserva("v3", "Maria Aparecida dos Santos Albuquerque de Vasconcelos Figueiredo", "2026-11-28T03:30:00Z", {
    telefone: "+55 31 99118-3345",
    pessoas: 12,
    observacao: "Chegam depois do show; querem a área de fora se não chover e uma mesa encostada na outra.",
  }),
  reserva("v4", "Bruna Lima", "2026-11-27T21:00:00Z", { mesaId: "m3", estado: "chegou", comandaId: "c7" }),
  reserva("v5", "João Pedro", "2026-11-27T23:00:00Z", { estado: "cancelada", telefone: "31 3333-4444" }),
  reserva("v6", "Rafaela Nunes", "2026-11-27T20:00:00Z", { estado: "nao-compareceu", pessoas: 4 }),
];

interface Opcoes {
  permissoes?: readonly string[];
  reservas?: Reserva[];
  leitura?: Resposta;
  mesas?: components["schemas"]["MesaDto"][];
}

/** `estado.leitura` replaces the answer of the list and `estado.escrita` the answer of a write; without them the mock behaves like the server. */
async function simular(page: Page, { permissoes = TUDO, reservas = RESERVAS, leitura, mesas = MESAS }: Opcoes = {}) {
  const estado: { reservas: Reserva[]; leitura: Resposta | undefined; escrita: Resposta | undefined } = {
    reservas: structuredClone(reservas),
    leitura,
    escrita: undefined,
  };
  await permitir(page, permissoes);
  await page.route(
    (url) => url.pathname === "/mesas",
    (route) => route.fulfill({ json: mesas }),
  );
  await page.route(
    (url) => url.pathname === "/mesas/mapa",
    (route) => route.fulfill({ json: MAPA }),
  );
  await page.route(
    (url) => url.pathname === "/reservas" || url.pathname.startsWith("/reservas/"),
    (route) => {
      const url = new URL(route.request().url());
      if (route.request().method() === "GET") {
        const dia = url.searchParams.get("dia") ?? "2026-11-27";
        return responder(route, estado.leitura ?? { json: estado.reservas.filter((r) => r.diaOperacional === dia) });
      }

      if (estado.escrita !== undefined) {
        return responder(route, estado.escrita);
      }

      const [, , id, acao] = url.pathname.split("/");
      if (id === undefined) {
        const corpo = route.request().postDataJSON() as components["schemas"]["CriarReservaRequest"];
        const nova = reserva("v9", corpo.nome ?? "", corpo.horario ?? "", {
          ...(corpo as Partial<Reserva>),
          diaOperacional: (corpo.horario ?? "").slice(0, 10),
        });
        estado.reservas.push(nova);
        return responder(route, { status: 201, json: nova });
      }

      const novoEstado = acao === "chegou" ? "chegou" : acao === "cancelar" ? "cancelada" : "nao-compareceu";
      estado.reservas = estado.reservas.map((r) =>
        r.id === id ? { ...r, estado: novoEstado, comandaId: acao === "chegou" ? "c7" : null } : r,
      );
      const atual = estado.reservas.find((r) => r.id === id) as Reserva;
      const chegada: components["schemas"]["ChegouDaReservaDto"] = { reserva: atual, comandaId: "c7", repetida: false };
      return responder(route, { json: acao === "chegou" ? chegada : atual });
    },
  );
  return estado;
}

async function abrir(page: Page, opcoes: Opcoes = {}, caminho = "/gestao/reservas") {
  const estado = await simular(page, opcoes);
  await page.goto(caminho);
  return estado;
}

/** The list of the day: the group of waiting cards on the phone, one table from the tablet up (waiting first). */
const aguardando = (page: Page) =>
  (page.viewportSize()?.width ?? 0) < 500
    ? page.getByRole("list", { name: "Aguardando" })
    : page.getByRole("table", { name: "Reservas" });
const erro = (codigo: string, status = 409): Resposta => ({ status, json: { codigo } });

// Outside the capture matrix, which the CI job skips: this runs wherever the browser tests run.
test.describe("the header of reservations on the phone", () => {
  test.use({ viewport: { width: 390, height: 844 }, isMobile: true, hasTouch: true });

  test("is tabbed in the order it is read: unit line, theme, then the button of the screen", async ({ page }) => {
    test.skip(test.info().project.name !== "phone-390x844", "sets its own viewport: one project is enough");
    await simularApi(page);
    // Two units, so the unit line is a control.
    await page.route(
      (url) => url.pathname === "/unidades",
      (route) =>
        route.fulfill({
          json: [
            { id: "0197e2e0-0000-7000-8000-0000000000a1", nome: "Unidade Centro" },
            { id: "0197e2e0-0000-7000-8000-0000000000a2", nome: "Unidade Praia" },
          ],
        }),
    );
    await abrir(page);
    await expect(page.getByRole("button", { name: /trocar unidade/ })).toBeVisible();
    await cabecalhoDoCelularEmOrdem(page, "Reservas", ".f4-page-header-actions");

    for (const nome of [/trocar unidade/, /tema/, /^Nova reserva$/]) {
      await page.keyboard.press("Tab");
      await expect(page.getByRole("button", { name: nome })).toBeFocused();
    }
  });
});

// The widths between the phone and a wide tablet, where the table is squeezed. Outside the capture matrix, like the header above.
test.describe("the actions of reservations between the phone and a wide tablet", () => {
  test.use({ viewport: { width: 768, height: 1024 }, isMobile: false, hasTouch: true });

  // 740 and 760 sit on each side of the change from the cards to the table.
  for (const largura of [500, 600, 700, 740, 760, 768, 790, 999]) {
    test(`keeps every action legible and in reach at ${largura}px`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewport: one project is enough");
      await page.setViewportSize({ width: largura, height: 1024 });
      await simularApi(page);
      await abrir(page);
      await expect(page.getByRole("button", { name: "Chegou, Família Souza" })).toBeVisible();

      const defeitos = await page.locator(".reservas").evaluate((tela) => {
        const botoes = [...tela.querySelectorAll<HTMLElement>(".reservas-acoes > *")];
        const caixas = botoes.map((b) => ({ nome: b.getAttribute("aria-label"), r: b.getBoundingClientRect(), b }));
        const borda = tela.getBoundingClientRect().right;
        return [
          // A label wider than its button prints over the neighbour.
          ...caixas.filter(({ b }) => b.scrollWidth > b.clientWidth + 1).map(({ nome }) => `cortado: ${nome}`),
          ...caixas.filter(({ r }) => r.right > borda + 1).map(({ nome }) => `fora da tela: ${nome}`),
          ...caixas.flatMap((a, i) =>
            caixas
              .slice(i + 1)
              .filter(
                (c) =>
                  a.r.left < c.r.right - 1 &&
                  c.r.left < a.r.right - 1 &&
                  a.r.top < c.r.bottom - 1 &&
                  c.r.top < a.r.bottom - 1,
              )
              .map((c) => `sobrepostos: ${a.nome} e ${c.nome}`),
          ),
          ...[...tela.querySelectorAll(".f4-table-scroll")]
            .filter((e) => e.scrollWidth > e.clientWidth + 1)
            .map((e) => `tabela rola: ${e.scrollWidth} > ${e.clientWidth}`),
        ];
      });
      expect(defeitos).toEqual([]);
      await semRolagemLateral(page);
    });
  }
});

emCadaTela("reservas", "F4-0154", ({ largura, fotografar }) => {
  test("lists the day, waiting first, each state in a word", async ({ page }) => {
    await abrir(page);
    const celular = largura < 500;
    // Six bookings; on the table the first row is the heading.
    await expect(aguardando(page).getByRole(celular ? "listitem" : "row")).toHaveCount(celular ? 3 : 7);
    for (const palavra of ["Aguardando", "Chegou", "Cancelada", "Não compareceu"]) {
      await expect(
        page.getByRole("main").locator(".f4-badge").getByText(palavra, { exact: true }).first(),
      ).toBeVisible();
    }

    // The indicators and the filter are of the tablet and the computer.
    await expect(page.getByRole("region", { name: "Resumo do dia" })).toHaveCount(celular ? 0 : 1);

    if (largura >= 500) {
      await expect(page.getByRole("link", { name: "Reservas", exact: true })).toBeVisible();
    }

    await fotografar(page, "lista");
    const ultima = celular
      ? page.getByRole("list", { name: "Encerradas" }).getByRole("listitem").last()
      : aguardando(page).getByRole("row").last();
    await ultima.scrollIntoViewIfNeeded();
    await fotografar(page, "lista-fim");

    if (!celular) {
      await page.getByRole("button", { name: /^Canceladas/ }).click();
      await expect(aguardando(page).getByRole("row")).toHaveCount(2);
      await fotografar(page, "filtro-canceladas");
    }
  });

  test("shows hover and keyboard focus on the list", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Chegou, Família Souza" }).hover();
    await fotografar(page, "hover");
    await page.mouse.move(0, 0);
    await page.getByRole("button", { name: "Nova reserva" }).focus();
    await page.keyboard.press("Tab");
    await fotografar(page, "foco");
  });

  test("shows another day, with and without bookings", async ({ page }) => {
    await abrir(
      page,
      {
        reservas: [reserva("v7", "Turma da faculdade", "2026-12-04T23:00:00Z", { diaOperacional: "2026-12-04" })],
      },
      "/gestao/reservas?dia=2026-12-04",
    );
    await expect(aguardando(page)).toBeVisible();
    await fotografar(page, "outro-dia");
    await page.getByLabel("Outro dia").fill("2026-12-05");
    await expect(page.getByText("Nenhuma reserva neste dia.")).toBeVisible();
    await fotografar(page, "outro-dia-vazio");
  });

  test("shows the empty day to who manages", async ({ page }) => {
    await abrir(page, { reservas: [] });
    await expect(page.getByText(/Use Nova reserva para marcar a primeira/)).toBeVisible();
    await fotografar(page, "vazio");
  });

  test("is read only without the rights to manage and to receive", async ({ page }) => {
    await abrir(page, { permissoes: ["reserva:ver"] });
    await expect(aguardando(page)).toBeVisible();
    await expect(page.getByRole("button", { name: /^(Nova reserva|Chegou,|Cancelar|Não compareceu)/ })).toHaveCount(0);
    await fotografar(page, "so-leitura");
  });

  test("shows the skeleton while the list does not answer, with and without connection", async ({ page, context }) => {
    await abrir(page, { leitura: "pendente" });
    await expect(page.getByRole("status", { name: "Carregando as reservas" })).toBeVisible();
    await fotografar(page, "carregando");
    await context.setOffline(true);
    await expect(page.getByText("As reservas aparecem quando a conexão voltar.")).toBeVisible();
    await expect(page.getByRole("status", { name: "Carregando as reservas" })).toHaveCount(0);
    await fotografar(page, "sem-conexao");
  });

  test("keeps the list on screen when the connection drops", async ({ page, context }) => {
    await abrir(page);
    await expect(aguardando(page)).toBeVisible();
    await context.setOffline(true);
    // The banner of the app is the only thing that speaks of the connection.
    await expect(page.getByText(/Sem conexão/)).toHaveCount(1);
    await expect(aguardando(page)).toBeVisible();
    await fotografar(page, "sem-conexao-com-lista");
  });

  test("offers to try again when the list fails", async ({ page }) => {
    const estado = await abrir(page, { leitura: { status: 500 } });
    await expect(page.getByRole("button", { name: "Tentar novamente" })).toBeVisible({ timeout: 20_000 });
    await fotografar(page, "erro");
    estado.leitura = undefined;
    await page.getByRole("button", { name: "Tentar novamente" }).click();
    await expect(aguardando(page)).toBeVisible();
  });

  test("says there is no permission without the right to see", async ({ page }) => {
    await abrir(page, { permissoes: ["comanda:ver"] });
    await expect(page.getByText("Você não tem permissão para ver as reservas.")).toBeVisible();
    await fotografar(page, "sem-permissao");
  });

  test("says there is no permission on a 403 of the list", async ({ page }) => {
    await abrir(page, { leitura: { status: 403 } });
    await expect(page.getByText("Você não tem permissão para ver as reservas.")).toBeVisible({ timeout: 20_000 });
    await fotografar(page, "sem-permissao-403");
  });

  const novaReserva = async (page: Page) => {
    await page.getByRole("button", { name: "Nova reserva" }).click();
    const folha = page.getByRole("dialog", { name: "Nova reserva" });
    await expect(folha.getByLabel("Mesa (opcional)")).toBeAttached();
    return folha;
  };
  const preencher = async (page: Page) => {
    const folha = await novaReserva(page);
    await folha.getByLabel("Nome", { exact: true }).fill("Paula Ribeiro");
    await folha.getByLabel("Telefone (opcional)").fill("31 98888-1234");
    await folha.getByLabel("Pessoas").fill("4");
    await folha.getByLabel("Horário").fill("21:00");
    await folha.getByLabel("Mesa (opcional)").selectOption("m2");
    await folha.getByLabel("Observação (opcional)").fill("Perto da janela");
    return folha;
  };

  test("validates and creates a booking", async ({ page }) => {
    await abrir(page);
    const folha = await novaReserva(page);
    await fotografar(page, "nova");
    await folha.getByLabel("Telefone (opcional)").fill("abc");
    await folha.getByLabel("Pessoas").fill("0");
    await folha.getByRole("button", { name: "Reservar" }).click();
    await expect(folha.getByText("Informe o nome.")).toBeAttached();
    await folha.evaluate((e) => e.scrollTo(0, 0));
    await fotografar(page, "nova-invalida");
    await fimDaFolha(folha);
    await fotografar(page, "nova-invalida-fim");

    await folha.getByLabel("Nome", { exact: true }).fill("Paula Ribeiro");
    await folha.getByLabel("Telefone (opcional)").fill("");
    await folha.getByLabel("Pessoas").fill("4");
    await folha.getByLabel("Horário").fill("12:00");
    await folha.getByRole("button", { name: "Reservar" }).click();
    await expect(folha.getByText("Escolha um horário que ainda não passou.")).toBeAttached();
    await folha.getByText("Escolha um horário que ainda não passou.").scrollIntoViewIfNeeded();
    await fotografar(page, "nova-horario-passado");

    await folha.getByLabel("Horário").fill("21:00");
    await fimDaFolha(folha);
    await fotografar(page, "nova-preenchida");
    await folha.getByRole("button", { name: "Reservar" }).click();
    await expect(page.getByText("Reserva de Paula Ribeiro feita para 27/11 às 21:00.")).toBeVisible();
    await expect(folha).toBeHidden();
    await fotografar(page, "criada-aviso");
  });

  test("offers no table field when the unit has no tables", async ({ page }) => {
    await abrir(page, { mesas: [] });
    await page.getByRole("button", { name: "Nova reserva" }).click();
    const folha = page.getByRole("dialog", { name: "Nova reserva" });
    await expect(folha.getByLabel("Mesa (opcional)")).toHaveCount(0);
    await fotografar(page, "nova-sem-mesas");
  });

  for (const [nome, resposta, texto] of [
    ["criar-enviando", "pendente", undefined],
    ["criar-sobreposta", erro("sobreposta"), /Mesa 7 já tem reserva a menos de 2 horas das 21:00/],
    ["criar-fora-do-horario", erro("fora-do-horario"), /A unidade está fechada nesse horário/],
    ["criar-mesas-desligadas", erro("mesas-desligadas"), /Reserve sem mesa/],
    ["criar-404", erro("nao-encontrada", 404), /Essa mesa não existe mais/],
    ["criar-400", erro("invalido", 400), /O horário não pode estar no passado/],
    ["criar-403", { status: 403 }, /Você não tem permissão para isso/],
    ["criar-erro", { status: 500 }, /Não foi possível salvar/],
    ["criar-sem-conexao", "rede", /para não reservar duas vezes/],
  ] as const) {
    test(`keeps the sheet and says why: ${nome}`, async ({ page }) => {
      const estado = await abrir(page);
      estado.escrita = resposta;
      const folha = await preencher(page);
      await folha.getByRole("button", { name: "Reservar" }).click();
      if (texto === undefined) {
        await expect(folha).toHaveAttribute("aria-busy", "true");
        await fimDaFolha(folha);
      } else {
        // Whether the footer covers it is the defect test below.
        await expect(folha.locator(".f4-notice").filter({ hasText: texto })).toBeVisible();
        await expect(folha.getByLabel("Nome", { exact: true })).toHaveValue("Paula Ribeiro");
      }

      await fotografar(page, nome);
    });
  }

  test("opens the comanda when the guest arrives", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Chegou, Família Souza" }).click();
    await expect(page).toHaveURL(/\/salao\/comanda\/c7$/);
    await expect(page.getByText("Chopp 300ml").first()).toBeVisible();
    await fotografar(page, "chegou-comanda");
  });

  test("says the comanda was opened to who cannot see comandas", async ({ page }) => {
    await abrir(page, { permissoes: ["reserva:ver", "reserva:chegou", "comanda:abrir"] });
    await page.getByRole("button", { name: "Chegou, Família Souza" }).click();
    await expect(page.getByText("Comanda aberta para Família Souza.")).toBeVisible();
    await fotografar(page, "chegou-aviso");
  });

  test("shows the arrival in flight", async ({ page }) => {
    const estado = await abrir(page);
    estado.escrita = "pendente";
    const botao = page.getByRole("button", { name: "Chegou, Família Souza" });
    await botao.click();
    await expect(botao).toBeDisabled();
    await fotografar(page, "chegou-enviando");
  });

  for (const [nome, resposta, texto] of [
    ["chegou-fora-do-horario", erro("fora-do-horario"), /A reserva continua aguardando/],
    ["chegou-mesas-desligadas", erro("mesas-desligadas"), /Cancele e reserve de novo, sem mesa/],
    ["chegou-mesa-indisponivel", erro("mesa-indisponivel"), /não está mais disponível/],
    ["chegou-estado-invalido", erro("estado-invalido"), /já foi encerrada em outro aparelho/],
    ["chegou-404", erro("nao-encontrada", 404), /Esta reserva não existe mais/],
    ["chegou-403", { status: 403 }, /Você não tem permissão para isso/],
    ["chegou-erro", { status: 500 }, /Não foi possível salvar/],
    ["chegou-sem-conexao", "rede", /Tente de novo quando o sinal voltar/],
  ] as const) {
    test(`says why the guest could not be received: ${nome}`, async ({ page }) => {
      const estado = await abrir(page);
      estado.escrita = resposta;
      await page.getByRole("button", { name: "Chegou, Família Souza" }).click();
      const aviso = page.getByRole("alert").filter({ hasText: texto });
      await expect(aviso).toBeVisible();
      await aviso.scrollIntoViewIfNeeded();
      await fotografar(page, nome);
    });
  }

  test("asks before receiving a guest long before the booked time", async ({ page }) => {
    const estado = await abrir(page);
    const botao = page.getByRole("button", { name: "Chegou, Carlos Andrade" });
    await botao.click();
    const confirmacao = page.getByRole("dialog", { name: "Chegada antes da hora" });
    await expect(confirmacao).toBeVisible();
    await fotografar(page, "confirmar-chegada");
    estado.escrita = erro("fora-do-horario");
    await confirmacao.getByRole("button", { name: "Abrir comanda agora" }).click();
    await acimaDoRodape(confirmacao, confirmacao.getByRole("alert"));
    await fotografar(page, "confirmar-chegada-recusada");
    await page.keyboard.press("Escape");
    await expect(confirmacao).toBeHidden();
    await expect(botao).toBeFocused();
  });

  for (const [prefixo, linha, titulo, confirmar, feito] of [
    [
      "cancelar",
      "Cancelar reserva de Família Souza",
      "Cancelar reserva",
      "Cancelar reserva",
      "Reserva de Família Souza cancelada.",
    ],
    [
      "nao-compareceu",
      "Não compareceu, Família Souza",
      "Não compareceu",
      "Marcar não compareceu",
      "Reserva de Família Souza marcada como não compareceu.",
    ],
  ] as const) {
    test(`confirms the move "${prefixo}", in flight and done`, async ({ page }) => {
      const estado = await abrir(page);
      const botao = page.getByRole("button", { name: linha });
      await botao.click();
      const confirmacao = page.getByRole("dialog", { name: titulo });
      await expect(confirmacao).toBeVisible();
      await fotografar(page, `confirmar-${prefixo}`);
      await confirmacao.getByRole("button", { name: "Voltar" }).click();
      await expect(botao).toBeFocused();

      await botao.click();
      estado.escrita = "pendente";
      await confirmacao.getByRole("button", { name: confirmar }).click();
      await expect(confirmacao).toHaveAttribute("aria-busy", "true");
      // At 360 the footer of "Marcar não compareceu" is wider than the sheet while sending: asserted by the defect test below.
      const estoura = largura === 360 && prefixo === "nao-compareceu";
      await fotografar(page, `${prefixo}-enviando`, estoura ? "rolagem" : undefined);

      await page.reload();
      estado.escrita = undefined;
      await page.getByRole("button", { name: linha }).click();
      await confirmacao.getByRole("button", { name: confirmar }).click();
      await expect(page.getByText(feito)).toBeVisible();
      await expect(confirmacao).toBeHidden();
      await fotografar(page, `${prefixo}-aviso`);
    });

    for (const [nome, resposta, texto] of [
      [`${prefixo}-403`, { status: 403 }, "Você não tem permissão para isso."],
      [`${prefixo}-sem-conexao`, "rede", "Sem conexão. Tente de novo quando o sinal voltar."],
    ] as const) {
      test(`keeps the confirmation and says why: ${nome}`, async ({ page }) => {
        const estado = await abrir(page);
        estado.escrita = resposta;
        await page.getByRole("button", { name: linha }).click();
        const confirmacao = page.getByRole("dialog", { name: titulo });
        await confirmacao.getByRole("button", { name: confirmar }).click();
        await acimaDoRodape(confirmacao, confirmacao.getByRole("alert").filter({ hasText: texto }));
        await fotografar(page, nome);
      });
    }

    test(`closes the confirmation of a booking already closed: ${prefixo}`, async ({ page }) => {
      const estado = await abrir(page);
      estado.escrita = erro("estado-invalido");
      await page.getByRole("button", { name: linha }).click();
      const confirmacao = page.getByRole("dialog", { name: titulo });
      await confirmacao.getByRole("button", { name: confirmar }).click();
      await expect(confirmacao).toBeHidden();
      await expect(page.getByRole("alert").filter({ hasText: "já foi encerrada em outro aparelho" })).toBeVisible();
      await fotografar(page, `${prefixo}-ja-encerrada`);
    });
  }

  test("returns the focus to Nova reserva after Escape", async ({ page }) => {
    await abrir(page);
    const botao = page.getByRole("button", { name: "Nova reserva" });
    await botao.focus();
    await page.keyboard.press("Enter");
    const folha = page.getByRole("dialog", { name: "Nova reserva" });
    await expect(folha).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(folha).toBeHidden();
    await expect(botao).toBeFocused();
  });

  /** Where a chosen table shows itself: the side panel from the computer up, a sheet below it. */
  const detalhe = (page: Page) =>
    largura >= 1000
      ? page.getByRole("complementary", { name: "Detalhe da mesa" })
      : page.getByRole("dialog", { name: "Mesa 12" });

  test("shows the reserved table on the map and what it holds", async ({ page }) => {
    await abrir(page, {}, "/salao/mesas");
    const cartao = page.getByRole("button", {
      name: "Mesa 12, 4 lugares, reservada, 19:00 · Família Souza. Ver reserva",
    });
    await expect(cartao).toBeVisible();
    await expect(page.getByRole("link", { name: "Ver reservas" })).toBeVisible();
    await fotografar(page, "mapa-reservada");
    await cartao.click();
    await expect(detalhe(page).getByRole("button", { name: "Abrir comanda sem a reserva" })).toBeVisible();
    await expect(detalhe(page).getByText("Família Souza", { exact: true })).toBeVisible();
    await expect(detalhe(page).getByText(/marque Chegou em Reservas/)).toHaveCount(1);
    await fotografar(page, "mapa-folha-reservada");
    await detalhe(page).getByRole("button", { name: "Ver reservas" }).click();
    await expect(page).toHaveURL(/\/gestao\/reservas$/);
  });

  for (const [nome, permissoes] of [
    ["mapa-folha-sem-ver-reservas", ["mesa:ver", "comanda:ver", "comanda:abrir"]],
    ["mapa-folha-sem-abrir", ["mesa:ver", "reserva:ver"]],
  ] as const) {
    test(`shows the reserved table with fewer rights: ${nome}`, async ({ page }) => {
      await abrir(page, { permissoes }, "/salao/mesas");
      await page.getByRole("button", { name: /^Mesa 12, .*reservada/ }).click();
      await expect(detalhe(page).getByText(/marque Chegou em Reservas/)).toBeVisible();
      await fotografar(page, nome);
    });
  }

  test("asks before a new comanda on a reserved table", async ({ page }) => {
    await abrir(page, {}, "/salao");
    await page.getByRole("button", { name: "Nova comanda" }).first().click();
    const folha = page.getByRole("dialog", { name: "Nova comanda" });
    const campo = folha.getByLabel("Mesa ou nome");
    if (await campo.isVisible()) {
      await campo.fill("12");
    } else {
      await folha.getByRole("button", { name: "1", exact: true }).click();
      await folha.getByRole("button", { name: "2", exact: true }).click();
    }

    await folha.getByRole("button", { name: "OK" }).click();
    await expect(page.getByRole("dialog", { name: "Mesa 12 está reservada" })).toBeVisible();
    await fotografar(page, "nova-comanda-mesa-reservada");
  });

  test("brings the refusal of a booking above the pinned footer", async ({ page }) => {
    const estado = await abrir(page);
    estado.escrita = erro("sobreposta");
    const folha = await preencher(page);
    await folha.getByRole("button", { name: "Reservar" }).click();
    const aviso = folha.locator(".f4-notice").filter({ hasText: "Horário em conflito" });
    await expect(aviso).toBeVisible();
    await acimaDoRodape(folha, aviso);
  });

  test("takes who pressed Reservar at the end of the form to what is missing", async ({ page }) => {
    await abrir(page);
    const folha = await novaReserva(page);
    await fimDaFolha(folha);
    await folha.getByRole("button", { name: "Reservar" }).click();
    await expect(folha.getByLabel("Nome", { exact: true })).toBeFocused();
    await acimaDoRodape(folha, folha.getByText("Informe o nome."));
    await fotografar(page, "nova-invalida-sem-rolar");
  });

  test("fits the footer in the sheet while a no-show is being sent", async ({ page }) => {
    const estado = await abrir(page);
    estado.escrita = "pendente";
    await page.getByRole("button", { name: "Não compareceu, Família Souza" }).click();
    const confirmacao = page.getByRole("dialog", { name: "Não compareceu" });
    await confirmacao.getByRole("button", { name: "Marcar não compareceu" }).click();
    await expect(confirmacao).toHaveAttribute("aria-busy", "true");
    await semAnimacao(page);
    await semRolagemLateral(page);
    await fotografar(page, "nao-compareceu-rodape");
  });

  test("brings the refusal of an arrival under a row into view", async ({ page }) => {
    const estado = await abrir(page);
    estado.escrita = erro("fora-do-horario");
    const botao = page.getByRole("button", { name: /^Chegou, / }).first();
    // The row sits at the bottom edge of the screen, where its refusal would be born out of view.
    await botao.evaluate((e) => e.scrollIntoView({ block: "end" }));
    await botao.click();
    const aviso = page.getByRole("alert").filter({ hasText: "fora do horário de funcionamento" });
    await expect(aviso).toBeInViewport({ ratio: 1 });
    await fotografar(page, "chegou-recusada-no-fim");
  });

  test("names the tables of the map with what they show", async ({ page }) => {
    await abrir(page, {}, "/salao/mesas");
    await expect(page.getByRole("button", { name: /^Mesa 12, .*reservada/ })).toBeVisible();
    await semAnimacao(page);
    await axe(page);
  });

  test("keeps the controls of the screen and of the sheet at 44 px", async ({ page }) => {
    await abrir(page);
    await expect(aguardando(page)).toBeVisible();
    await semAnimacao(page);
    expect(await alvosMenoresQue44(page.getByRole("main"))).toEqual([]);
    const folha = await novaReserva(page);
    expect(await alvosMenoresQue44(folha)).toEqual([]);
  });
});
