import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { cabecalhoDoCelularEmOrdem, semAnimacao } from "./api-simulada";
import {
  acimaDoRodape,
  alvosMenoresQue44,
  emCadaTela,
  fimDaFolha,
  permitir,
  type Resposta,
  responder,
} from "./capturas";

/**
 * F4-0152 captured by F4-0165: promotions and combos at /gestao/promocoes. The answers of `/promocoes` below follow openapi.json and stand in for the server only to the extent the screen needs.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=promocoes.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Regra = components["schemas"]["PromocaoRegraDto"];
type Produto = components["schemas"]["ProdutoDto"];

const GERENCIA = [
  "comanda:ver",
  "comanda:abrir",
  "produto:ver",
  "produto:gerenciar",
  "perfil:ver",
  "organizacao:configurar",
  "cliente:ver",
  "reserva:ver",
  "promocao:ver",
  "promocao:gerenciar",
];
const CONSULTA = ["comanda:ver", "produto:ver", "promocao:ver"];

const produto = (id: string, nome: string, precoCentavos: number): Produto => ({
  id,
  categoriaId: "cat1",
  codigo: id.toUpperCase(),
  nome,
  precoCentavos,
  moeda: "BRL",
  ativo: true,
  versao: 1,
  indisponivel: false,
  acabouNaUnidade: false,
  semEstoque: false,
  promocao: null,
  precoDaUnidadeCentavos: null,
  precoEfetivoCentavos: precoCentavos,
});
const PRODUTOS = [
  produto("p1", "Chopp 300ml", 1250),
  produto("p2", "Chopp 500ml", 1800),
  produto("p3", "Caipirinha de limão", 2200),
  produto("p4", "Porção de batata frita com cheddar e bacon", 3900),
  produto("p5", "Feijoada completa", 5400),
  produto("p6", "Água sem gás", 600),
];

const regra = (id: string, nome: string, extra: Partial<Regra>): Regra => ({
  id,
  unidadeId: null,
  todasAsUnidades: true,
  nome,
  tipo: "percentual",
  percentual: 20,
  valorCentavos: null,
  ativo: true,
  validoDe: null,
  validoAte: null,
  diasDaSemana: [0, 1, 2, 3, 4, 5, 6],
  horaInicio: null,
  horaFim: null,
  versao: 3,
  produtos: [{ produtoId: "p1", quantidade: 1 }],
  criadoPor: "conta-1",
  criadoEm: "2026-11-01T15:00:00Z",
  atualizadoPor: "conta-1",
  atualizadoEm: "2026-11-20T15:00:00Z",
  ...extra,
});

/** One rule in each situation on Friday 18:30, and two that dispute the 300ml chopp. */
const REGRAS: Regra[] = [
  regra("r1", "Happy hour do chopp", {
    diasDaSemana: [1, 2, 3, 4, 5],
    horaInicio: "17:00",
    horaFim: "20:00",
    produtos: [
      { produtoId: "p1", quantidade: 1 },
      { produtoId: "p2", quantidade: 1 },
    ],
  }),
  regra("r2", "Combo porção e dois chopps", {
    tipo: "combo",
    percentual: null,
    valorCentavos: 5490,
    unidadeId: "u1",
    todasAsUnidades: false,
    produtos: [
      { produtoId: "p4", quantidade: 1 },
      { produtoId: "p1", quantidade: 2 },
    ],
  }),
  regra("r3", "Terça da caipirinha", {
    tipo: "valor",
    percentual: null,
    valorCentavos: 500,
    diasDaSemana: [2],
    produtos: [{ produtoId: "p3", quantidade: 1 }],
  }),
  regra("r4", "Virada do ano com nome comprido para conferir como a linha quebra no celular", {
    percentual: 12.5,
    validoDe: "2026-12-31T21:00:00.000Z",
    validoAte: "2027-01-01T05:00:00.000Z",
    horaInicio: "18:00",
    horaFim: "02:00",
    produtos: [
      { produtoId: "p3", quantidade: 1 },
      { produtoId: "p4", quantidade: 1 },
      { produtoId: "p5", quantidade: 1 },
      { produtoId: "p6", quantidade: 1 },
    ],
  }),
  regra("r5", "Feijoada de sábado", {
    ativo: false,
    diasDaSemana: [6],
    produtos: [{ produtoId: "p5", quantidade: 1 }],
  }),
  regra("r6", "Festa de outubro", {
    percentual: 15,
    validoDe: "2026-10-01T03:00:00.000Z",
    validoAte: "2026-11-01T03:00:00.000Z",
    produtos: [{ produtoId: "p6", quantidade: 1 }],
  }),
];

interface Opcoes {
  permissoes?: readonly string[];
  regras?: Regra[];
  leitura?: Resposta;
  produtos?: Resposta;
}

/** `estado.leitura` replaces the answer of the list and `estado.escrita` the answer of a write; without them the mock behaves like the server. */
async function abrir(
  page: Page,
  { permissoes = GERENCIA, regras = REGRAS, leitura, produtos = { json: PRODUTOS } }: Opcoes = {},
) {
  const estado: { regras: Regra[]; leitura: Resposta | undefined; escrita: Resposta | undefined } = {
    regras: structuredClone(regras),
    leitura,
    escrita: undefined,
  };
  await permitir(page, permissoes);
  await page.route(
    (url) => url.pathname === "/cardapio/produtos",
    (route) => responder(route, produtos),
  );
  await page.route(
    (url) => url.pathname === "/promocoes" || url.pathname.startsWith("/promocoes/"),
    (route) => {
      const metodo = route.request().method();
      if (metodo === "GET") {
        return responder(route, estado.leitura ?? { json: estado.regras });
      }

      if (estado.escrita !== undefined) {
        return responder(route, estado.escrita);
      }

      const corpo = route.request().postDataJSON() as components["schemas"]["CriarPromocaoRequest"] & {
        versao: number;
      };
      if (metodo === "POST") {
        const nova = regra("r9", corpo.nome ?? "", { ...(corpo as unknown as Partial<Regra>), versao: 1 });
        estado.regras.push(nova);
        return responder(route, { status: 201, json: nova });
      }

      const id = new URL(route.request().url()).pathname.split("/")[2];
      estado.regras = estado.regras.map((r) =>
        r.id === id ? { ...r, ...(corpo as unknown as Partial<Regra>), versao: Number(r.versao) + 1 } : r,
      );
      return responder(route, { json: estado.regras.find((r) => r.id === id) });
    },
  );
  await page.goto("/gestao/promocoes");
  return estado;
}

/** The rules: a table where it fits (the computer), one card per rule on the phone, the tablet and any narrower box. */
const lista = (page: Page) =>
  page.getByRole("table", { name: "Promoções e combos" }).or(page.getByRole("list", { name: "Promoções e combos" }));
const regrasNaTela = (page: Page) => lista(page).locator("tbody tr, :scope > li");

emCadaTela("promocoes", "F4-0152", ({ largura, fotografar }) => {
  test("lists every situation, warns of the conflict and filters", async ({ page }) => {
    await abrir(page);
    await expect(regrasNaTela(page)).toHaveCount(6);
    // The phone has no indicators: there the chips of the situation carry the counts.
    await expect(page.getByRole("region", { name: "Resumo" })).toHaveCount(largura < 500 ? 0 : 1);
    const situacao = (nome: string, quantas: number) =>
      page.getByRole("button", { name: largura < 500 ? `${nome} ${quantas}` : nome, exact: true });
    for (const selo of ["Ativa agora", "Fora da janela", "Agendada", "Desativada", "Encerrada", "Conflito"]) {
      await expect(lista(page).getByText(selo, { exact: true }).first()).toBeVisible();
    }

    if (largura >= 500) {
      await expect(page.getByRole("link", { name: "Promoções" })).toBeVisible();
    } else {
      await cabecalhoDoCelularEmOrdem(page, "Promoções", ".f4-page-header-text p");
    }

    await fotografar(page, "lista");
    await regrasNaTela(page).last().scrollIntoViewIfNeeded();
    await fotografar(page, "lista-fim");

    await page.getByRole("button", { name: "Combos 1" }).click();
    await expect(regrasNaTela(page)).toHaveCount(1);
    await fotografar(page, "filtro-combos");

    await situacao("Agendadas", 1).click();
    await expect(page.getByText("Nada por aqui com esse filtro.")).toBeVisible();
    await fotografar(page, "filtro-sem-resultado");
    await page.getByRole("button", { name: "Limpar filtros" }).click();
    await expect(regrasNaTela(page)).toHaveCount(6);
  });

  test("fits the table in its card, with the actions in sight, on the computer", async ({ page }) => {
    test.skip(largura < 1280, "below the full computer width the rules are cards");
    await abrir(page);
    await expect(page.getByRole("table", { name: "Promoções e combos" })).toBeVisible();
    const sobra = await page
      .locator(".promo .f4-table-scroll")
      .evaluate((e) => ({ largura: e.clientWidth, conteudo: e.scrollWidth }));
    expect(sobra.conteudo).toBeLessThanOrEqual(sobra.largura);
    for (const botao of await page.getByRole("button", { name: /^(Editar|Ativar|Desativar) / }).all()) {
      await botao.scrollIntoViewIfNeeded();
      await expect(botao).toBeInViewport({ ratio: 1 });
    }
  });

  test("shows hover and keyboard focus on the list", async ({ page }) => {
    await abrir(page);
    await expect(lista(page)).toBeVisible();
    await page.getByRole("button", { name: "Editar Happy hour do chopp" }).hover();
    await fotografar(page, "hover");
    await page.mouse.move(0, 0);
    await page.getByRole("button", { name: "Novo combo" }).focus();
    await page.keyboard.press("Tab");
    await expect(page.getByRole("button", { name: "Nova promoção" })).toBeFocused();
    await fotografar(page, "foco");
  });

  test("is read only without the right to manage", async ({ page }) => {
    await abrir(page, { permissoes: CONSULTA });
    await expect(page.getByText("Você só consulta as promoções e os combos.")).toBeVisible();
    await expect(page.getByRole("button", { name: /^(Nova|Novo|Editar|Ativar|Desativar)/ })).toHaveCount(0);
    await fotografar(page, "so-leitura");
  });

  test("shows the skeleton while the list does not answer, then says there is no connection", async ({
    page,
    context,
  }) => {
    await abrir(page, { leitura: "pendente" });
    await expect(page.getByRole("status", { name: "Carregando as promoções" })).toBeVisible();
    await fotografar(page, "carregando");
    await context.setOffline(true);
    await expect(page.getByText("As promoções aparecem quando a conexão voltar.")).toBeVisible();
    await expect(page.getByText("Sem conexão", { exact: true })).toHaveCount(1);
    await fotografar(page, "sem-conexao");
  });

  test("keeps the list on screen when the connection drops", async ({ page, context }) => {
    await abrir(page);
    await expect(lista(page)).toBeVisible();
    await context.setOffline(true);
    await expect(page.getByText(/A lista pode estar desatualizada\./)).toBeVisible();
    await expect(page.getByText("Sem conexão", { exact: true })).toHaveCount(1);
    await fotografar(page, "sem-conexao-com-lista");
  });

  test("shows the empty unit to who manages", async ({ page }) => {
    await abrir(page, { regras: [] });
    await expect(page.getByText(/Nenhuma promoção ou combo ainda/)).toBeVisible();
    await fotografar(page, "vazio");
  });

  test("shows the empty unit to who only reads", async ({ page }) => {
    await abrir(page, { regras: [], permissoes: CONSULTA });
    await expect(page.getByText(/Nenhuma promoção ou combo ainda/)).toBeVisible();
    await fotografar(page, "vazio-so-leitura");
  });

  test("offers to try again when the list fails", async ({ page }) => {
    const estado = await abrir(page, { leitura: { status: 500 } });
    await expect(page.getByRole("button", { name: "Tentar novamente" })).toBeVisible({ timeout: 20_000 });
    await fotografar(page, "erro");
    estado.leitura = undefined;
    await page.getByRole("button", { name: "Tentar novamente" }).click();
    await expect(lista(page)).toBeVisible();
  });

  test("says there is no permission without the right to see", async ({ page }) => {
    await abrir(page, { permissoes: ["comanda:ver"] });
    await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
    await fotografar(page, "sem-permissao");
  });

  test("says there is no permission on a 403 of the list", async ({ page }) => {
    await abrir(page, { leitura: { status: 403 } });
    await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible({ timeout: 20_000 });
    await fotografar(page, "sem-permissao-403");
  });

  test("turns a rule off, with the request in flight and the confirmation", async ({ page }) => {
    const estado = await abrir(page);
    const desativar = page.getByRole("button", { name: "Desativar Happy hour do chopp" });
    estado.escrita = "pendente";
    await desativar.click();
    await expect(desativar).toBeDisabled();
    await fotografar(page, "desativando");

    await page.reload();
    estado.escrita = undefined;
    await page.getByRole("button", { name: "Desativar Happy hour do chopp" }).click();
    await expect(page.getByText("“Happy hour do chopp” desativada.")).toBeVisible();
    await fotografar(page, "desativada-aviso");
  });

  for (const [nome, resposta, texto] of [
    [
      "ativar-conflito",
      { status: 409, json: { codigo: "versao-desatualizada", versaoAtual: 9 } },
      "Esta regra foi alterada em outro aparelho. A lista foi atualizada; tente de novo.",
    ],
    ["ativar-403", { status: 403 }, "Você não tem permissão para isso."],
    [
      "ativar-404",
      { status: 404, json: { codigo: "nao-encontrada" } },
      "Esta regra não está mais disponível nesta unidade.",
    ],
    ["ativar-erro", { status: 500 }, "Não foi possível salvar. Tente de novo."],
    ["ativar-sem-conexao", "rede", "Sem conexão. Tente de novo."],
  ] as const) {
    test(`shows the refusal of the switch: ${nome}`, async ({ page }) => {
      const estado = await abrir(page);
      estado.escrita = resposta;
      await page.getByRole("button", { name: "Ativar Feijoada de sábado" }).click();
      const aviso = page.getByRole("alert").filter({ hasText: texto });
      await expect(aviso).toBeVisible();
      await aviso.scrollIntoViewIfNeeded();
      await fotografar(page, nome);
    });
  }

  test("warns that the list could not be read again after a conflict", async ({ page }) => {
    const estado = await abrir(page);
    await expect(lista(page)).toBeVisible();
    estado.escrita = { status: 409, json: { codigo: "versao-desatualizada", versaoAtual: 9 } };
    estado.leitura = { status: 500 };
    await page.getByRole("button", { name: "Ativar Feijoada de sábado" }).click();
    const aviso = page.getByText(/não deu para atualizar a lista/);
    await expect(aviso).toBeVisible({ timeout: 20_000 });
    await aviso.scrollIntoViewIfNeeded();
    await fotografar(page, "ativar-conflito-sem-lista");
  });

  test("validates and creates a discount", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Nova promoção" }).click();
    const folha = page.getByRole("dialog", { name: "Nova promoção" });
    await expect(folha.getByRole("checkbox", { name: /Chopp 300ml/ })).toBeAttached();
    await fotografar(page, "nova-promocao");

    await folha.getByRole("button", { name: "Seg a sex" }).click();
    for (const dia of ["seg", "ter", "qua", "qui", "sex"]) {
      await folha.getByRole("checkbox", { name: dia, exact: true }).uncheck();
    }

    await folha.getByRole("button", { name: "Criar promoção" }).click();
    await acimaDoRodape(folha, folha.getByRole("alert").filter({ hasText: "Corrija os campos marcados." }));
    await fotografar(page, "nova-promocao-invalida-fim");
    await folha.evaluate((e) => e.scrollTo(0, 0));
    await expect(folha.getByText("Dê um nome à regra.")).toBeVisible();
    await fotografar(page, "nova-promocao-invalida");

    await folha.getByLabel("Nome", { exact: true }).fill("Madrugada do chopp");
    await expect(folha.getByText("Dê um nome à regra.")).toHaveCount(0);
    await folha.getByLabel("Percentual (%)").fill("15");
    await folha.getByRole("button", { name: "Todos os dias" }).click();
    await folha.getByRole("radio", { name: "Só em um horário" }).check();
    await folha.getByLabel("Das", { exact: true }).fill("19:00");
    await folha.getByLabel("Às", { exact: true }).fill("02:00");
    await expect(folha.getByText("Termina no dia seguinte.")).toBeVisible();
    await folha.getByRole("checkbox", { name: /Chopp 300ml/ }).check();
    await folha.getByRole("checkbox", { name: /Chopp 500ml/ }).check();
    await expect(folha.getByText("2 produtos marcados")).toBeAttached();
    await folha.getByText("Termina no dia seguinte.").scrollIntoViewIfNeeded();
    await fotografar(page, "nova-promocao-horario");
    await folha.getByRole("switch", { name: "Ligada" }).scrollIntoViewIfNeeded();
    await fotografar(page, "nova-promocao-onde-e-produtos");
    await fimDaFolha(folha);
    await expect(folha.getByText(/Conflito com “Happy hour do chopp”/)).toBeVisible();
    await fotografar(page, "nova-promocao-conflito-entre-regras");

    await folha.getByRole("button", { name: "Criar promoção" }).click();
    await expect(page.getByText("“Madrugada do chopp” criada.")).toBeVisible();
    await expect(folha).toBeHidden();
    await fotografar(page, "criada-aviso");
  });

  test("schedules a one-off amount off, with the date errors", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Nova promoção" }).click();
    const folha = page.getByRole("dialog", { name: "Nova promoção" });
    await folha.getByLabel("Nome", { exact: true }).fill("Estreia do drink");
    await folha.getByLabel("Tipo de desconto").selectOption({ label: "Valor fixo (R$)" });
    await folha.getByLabel("Desconto por unidade").fill("500");
    await folha.getByRole("radio", { name: "Pontual" }).check();
    await fotografar(page, "nova-pontual-valor");
    await folha.getByRole("button", { name: "Criar promoção" }).click();
    await expect(folha.getByText("Informe o dia.")).toBeAttached();
    await folha.getByText("Informe o dia.").scrollIntoViewIfNeeded();
    await fotografar(page, "nova-pontual-sem-dia");
    await folha.getByRole("radio", { name: "De uma data até outra" }).check();
    await folha.getByLabel("De", { exact: true }).fill("2026-12-10");
    await folha.getByLabel("Até", { exact: true }).fill("2026-12-08");
    await folha.getByRole("radio", { name: "Só em um horário" }).check();
    await folha.getByRole("button", { name: "Criar promoção" }).click();
    await expect(folha.getByText("A data final vem antes da inicial.")).toBeAttached();
    await folha.getByText("A data final vem antes da inicial.").scrollIntoViewIfNeeded();
    await fotografar(page, "nova-pontual-datas-invertidas");
  });

  test("validates and previews a combo", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Novo combo" }).click();
    const folha = page.getByRole("dialog", { name: "Novo combo" });
    await folha.getByLabel("Nome", { exact: true }).fill("Combo happy");
    await folha.getByLabel("Quantidade de Chopp 500ml").fill("1");
    await folha.getByRole("button", { name: "Criar combo" }).click();
    await expect(folha.getByText("O combo precisa de 2 unidades ou mais.")).toBeAttached();
    await fimDaFolha(folha);
    await fotografar(page, "novo-combo-invalido");
    await folha.evaluate((e) => e.scrollTo(0, 0));
    await fotografar(page, "novo-combo");
    await folha.getByLabel("Preço do combo").fill("4990");
    await folha.getByLabel("Quantidade de Chopp 500ml").fill("2");
    await folha.getByLabel("Quantidade de Porção de batata frita com cheddar e bacon").fill("1");
    await fimDaFolha(folha);
    await expect(folha.getByText(/^Combo por/)).toHaveText(/R\$\s49,90 \(soma dos itens R\$\s75,00, economiza/);
    await fotografar(page, "novo-combo-preenchido");
  });

  test("shows the search of the products with no result", async ({ page }) => {
    await abrir(page);
    await page.getByRole("button", { name: "Nova promoção" }).click();
    const folha = page.getByRole("dialog", { name: "Nova promoção" });
    await folha.getByRole("searchbox", { name: "Buscar produto" }).fill("xyz");
    await expect(folha.getByText("Nada com “xyz”.")).toBeAttached();
    await fimDaFolha(folha);
    await fotografar(page, "produtos-sem-resultado");
  });

  for (const [nome, opcoes, texto] of [
    ["produtos-sem-permissao", { permissoes: ["comanda:ver", "promocao:ver", "promocao:gerenciar"] }, /não vê/],
    ["produtos-vazio", { produtos: { json: [] } }, "Nenhum produto no cardápio."],
    ["produtos-erro", { produtos: { status: 500 } }, "Não foi possível carregar o cardápio."],
  ] as const) {
    test(`shows the product list state: ${nome}`, async ({ page }) => {
      await abrir(page, opcoes);
      await page.getByRole("button", { name: "Nova promoção" }).click();
      const folha = page.getByRole("dialog", { name: "Nova promoção" });
      await expect(folha.getByText(texto)).toBeAttached({ timeout: 20_000 });
      await fimDaFolha(folha);
      await fotografar(page, nome);
    });
  }

  test("shows the skeleton of the products", async ({ page }) => {
    await abrir(page, { produtos: "pendente" });
    await page.getByRole("button", { name: "Nova promoção" }).click();
    const folha = page.getByRole("dialog", { name: "Nova promoção" });
    await expect(folha.getByRole("status", { name: "Carregando o cardápio" })).toBeAttached();
    await fimDaFolha(folha);
    await fotografar(page, "produtos-carregando");
  });

  const preencher = async (page: Page) => {
    await page.getByRole("button", { name: "Nova promoção" }).click();
    const folha = page.getByRole("dialog", { name: "Nova promoção" });
    await folha.getByLabel("Nome", { exact: true }).fill("Água em dobro");
    await folha.getByLabel("Percentual (%)").fill("50");
    await folha.getByRole("checkbox", { name: /Água sem gás/ }).check();
    return folha;
  };

  for (const [nome, resposta, texto] of [
    ["criar-enviando", "pendente", undefined],
    ["criar-400", { status: 400, json: { codigo: "invalido" } }, "O servidor não aceitou a regra. Confira os campos."],
    [
      "criar-produto-invalido",
      { status: 400, json: { codigo: "produto-invalido" } },
      "Um dos produtos não existe mais no cardápio. Escolha de novo.",
    ],
    ["criar-403", { status: 403 }, "Você não tem permissão para isso."],
    ["criar-erro", { status: 500 }, "Não foi possível salvar. Tente de novo."],
    ["criar-sem-conexao", "rede", "Sem conexão. Tente de novo."],
  ] as const) {
    test(`keeps the sheet and says why: ${nome}`, async ({ page }) => {
      const estado = await abrir(page);
      estado.escrita = resposta;
      const folha = await preencher(page);
      await folha.getByRole("button", { name: "Criar promoção" }).click();
      if (texto === undefined) {
        await expect(folha).toHaveAttribute("aria-busy", "true");
      } else {
        await acimaDoRodape(folha, folha.getByRole("alert").filter({ hasText: texto }));
      }

      await fotografar(page, nome);
    });
  }

  const editar = async (page: Page, nome: string) => {
    await page.getByRole("button", { name: `Editar ${nome}` }).click();
    return page.getByRole("dialog", { name: /^Editar/ });
  };
  const daOutraPessoa = REGRAS.map((r) =>
    r.id === "r1" ? { ...r, percentual: 30, horaFim: "21:00", ativo: false, versao: 4 } : r,
  );

  test("edits a rule with the type and the products locked, and saves", async ({ page }) => {
    await abrir(page);
    const folha = await editar(page, "Happy hour do chopp");
    await expect(folha.getByLabel("Nome", { exact: true })).toHaveValue("Happy hour do chopp");
    await fotografar(page, "editar");
    await fimDaFolha(folha);
    await expect(folha.getByText(/Tipo e produtos não mudam depois de criados/)).toBeVisible();
    await fotografar(page, "editar-fim");
    await folha.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByText("“Happy hour do chopp” salva.")).toBeVisible();
    await fotografar(page, "salva-aviso");
  });

  test("keeps what was typed on a version conflict and loads the current one", async ({ page }) => {
    const estado = await abrir(page);
    const folha = await editar(page, "Happy hour do chopp");
    await folha.getByLabel("Percentual (%)").fill("25");
    estado.escrita = { status: 409, json: { codigo: "versao-desatualizada", versaoAtual: 4 } };
    estado.leitura = { json: daOutraPessoa };
    await folha.getByRole("button", { name: "Salvar" }).click();
    const aviso = folha.getByText(/alterada em outro aparelho\. Agora: 30%/);
    await expect(aviso).toBeAttached();
    await expect(folha.getByLabel("Percentual (%)")).toHaveValue("25");
    await aviso.scrollIntoViewIfNeeded();
    await fotografar(page, "editar-conflito");
    await folha.getByRole("button", { name: "Carregar a versão atual" }).click();
    await expect(folha.getByLabel("Percentual (%)")).toHaveValue("30");
    await fotografar(page, "editar-versao-atual");
  });

  for (const [nome, escrita, leitura, texto] of [
    [
      "editar-conflito-sem-leitura",
      { status: 409, json: { codigo: "versao-desatualizada", versaoAtual: 4 } },
      { status: 500 },
      /não deu para ler como ela está agora/,
    ],
    ["editar-403", { status: 403 }, undefined, "Você não tem permissão para isso."],
    ["editar-sem-conexao", "rede", undefined, "Sem conexão. Tente de novo."],
  ] as const) {
    test(`keeps the edit open and says why: ${nome}`, async ({ page }) => {
      const estado = await abrir(page);
      const folha = await editar(page, "Happy hour do chopp");
      estado.escrita = escrita;
      estado.leitura = leitura;
      await folha.getByRole("button", { name: "Salvar" }).click();
      await acimaDoRodape(folha, folha.getByRole("alert").filter({ hasText: texto }));
      await fotografar(page, nome);
    });
  }

  for (const [nome, escrita, leitura, texto] of [
    [
      "editar-sumiu-404",
      { status: 404, json: { codigo: "nao-encontrada" } },
      undefined,
      "Esta regra não está mais disponível nesta unidade.",
    ],
    [
      "editar-sumiu-apos-conflito",
      { status: 409, json: { codigo: "versao-desatualizada", versaoAtual: 4 } },
      { json: REGRAS.slice(1) },
      "Esta regra não está mais disponível nesta unidade.",
    ],
  ] as const) {
    test(`closes the edit of a rule that is gone: ${nome}`, async ({ page }) => {
      const estado = await abrir(page);
      const folha = await editar(page, "Happy hour do chopp");
      estado.escrita = escrita;
      estado.leitura = leitura;
      await folha.getByRole("button", { name: "Salvar" }).click();
      await expect(folha).toBeHidden();
      await expect(page.getByRole("alert").filter({ hasText: texto })).toBeVisible();
      await fotografar(page, nome);
    });
  }

  test("brings the conflict warning into view after saving from the end of the form", async ({ page }) => {
    const estado = await abrir(page);
    const folha = await editar(page, "Happy hour do chopp");
    estado.escrita = { status: 409, json: { codigo: "versao-desatualizada", versaoAtual: 4 } };
    estado.leitura = { json: daOutraPessoa };
    await fimDaFolha(folha);
    await folha.getByRole("button", { name: "Salvar" }).click();
    const aviso = folha.getByText(/alterada em outro aparelho\. Agora: 30%/);
    await expect(aviso).toBeInViewport({ ratio: 1 });
    await fotografar(page, "editar-conflito-do-fim");
  });

  test("returns the focus to who opened the sheet", async ({ page }) => {
    await abrir(page);
    const botao = page.getByRole("button", { name: "Nova promoção" });
    await botao.focus();
    await page.keyboard.press("Enter");
    const folha = page.getByRole("dialog", { name: "Nova promoção" });
    await expect(folha).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(folha).toBeHidden();
    await expect(botao).toBeFocused();
  });

  test("keeps the controls of the screen and of the editor at 44 px", async ({ page }) => {
    await abrir(page);
    await expect(lista(page)).toBeVisible();
    await semAnimacao(page);
    expect(await alvosMenoresQue44(page.getByRole("main"))).toEqual([]);
    for (const [botao, produtos] of [
      ["Novo combo", "Quantidade de Chopp 300ml"],
      ["Nova promoção", /Chopp 300ml/],
    ] as const) {
      await page.getByRole("button", { name: botao }).click();
      const folha = page.getByRole("dialog", { name: botao });
      await expect(folha.getByLabel(produtos)).toBeAttached();
      await folha.getByRole("radio", { name: "Só em um horário" }).check();
      // A radio, like a checkbox, is pressed on its whole label; the shared helper only knows the checkbox, so the labels are measured here.
      expect((await alvosMenoresQue44(folha)).filter((alvo) => !alvo.startsWith('INPUT "radio"'))).toEqual([]);
      const rotulos = await folha
        .locator("label.f4-choice")
        .evaluateAll((es) => es.map((e) => Math.round(e.getBoundingClientRect().height)));
      expect(rotulos.filter((altura) => altura < 44)).toEqual([]);
      await page.keyboard.press("Escape");
      await expect(folha).toBeHidden();
    }
  });
});
