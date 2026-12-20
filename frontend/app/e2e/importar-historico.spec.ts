import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0254: the summarized sales history of the old system, at the phone (390) and the desk (1280): the import (template, errors by line, preview, result,
 * undo, a refused undo) and the reports that say where a number comes from. The API is answered inside the browser; the real routes are proved by the backend tests.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR" });

const shots = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-08-piloto-e-virada", "shots", "F4-0254");
mkdirSync(shots, { recursive: true });

const ROTA = "/relatorios/historico-legado/importacao";
const ID = "0197e2e0-0000-7000-8000-000000000042";
const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const ZEROS = "00000000-0000-0000-0000-000000000000";
const resumo = { criados: 4, atualizados: 0, semMudanca: 0, totalCentavos: 345_000 };
const NOVO = { origem: "novo", diasImportados: 0, incluiLegado: false, completo: true, motivo: null };
const incompleto = (motivo: string, diasImportados = 3) => ({
  origem: "misto",
  diasImportados,
  incluiLegado: false,
  completo: false,
  motivo,
});

const importacao = (id: string, extra: Record<string, unknown> = {}) => ({
  id,
  criadoEm: "2026-12-10T15:30:00Z",
  criadoPor: "0197e2e0-0000-7000-8000-0000000000b1",
  criadoPorNome: "Marina Lopes",
  unidadeId: UNIDADE,
  unidadeNome: "Centro",
  primeiroDia: "2025-11-01",
  ultimoDia: "2025-11-30",
  dias: 30,
  totalCentavos: 10_345_000,
  desfeita: false,
  desfeitaEm: null,
  ...extra,
});

type Lista = "padrao" | "vazia" | "falha" | "duas-unidades";
const NOMES_LONGOS = [
  "Porção de camarão empanado com molho especial da casa e batata rústica para dividir",
  "Combo executivo almoço de segunda a sexta com suco natural e sobremesa do dia",
  "Chopp artesanal de trigo com laranja e especiarias, edição limitada de verão",
];

async function permissoes(page: Page, lista: string[]) {
  await page.route(
    (url) => url.pathname === "/sessao/permissoes",
    (route) => route.fulfill({ json: { permissoes: ["comanda:ver", "caixa:ver", ...lista] } }),
  );
}

async function simularImportacao(page: Page, recusarDesfazer: boolean, lista: Lista = "padrao", muitosErros = false) {
  let modo: "erro" | "ok" = "erro";
  await simularApi(page);
  await permissoes(page, ["relatorio:ver-vendas", "relatorio:importar-historico"]);
  await page.route(
    (url) => url.pathname.startsWith(ROTA) || url.pathname === "/relatorios/historico-legado/importacoes",
    (route) => {
      const caminho = new URL(route.request().url()).pathname.slice(ROTA.length);
      if (caminho === "s") {
        if (lista === "falha") {
          return route.fulfill({ status: 500, body: "" });
        }

        const itens =
          lista === "vazia"
            ? []
            : lista === "duas-unidades"
              ? [
                  importacao(ID),
                  importacao("0197e2e0-0000-7000-8000-000000000044", {
                    criadoEm: "2026-12-08T09:00:00Z",
                    unidadeId: "0197e2e0-0000-7000-8000-0000000000a2",
                    unidadeNome: "Praia",
                    primeiroDia: "2025-09-01",
                    ultimoDia: "2025-09-15",
                    dias: 15,
                    totalCentavos: 4_820_000,
                  }),
                ]
              : [
                  importacao(ID),
                  importacao("0197e2e0-0000-7000-8000-000000000043", {
                    criadoEm: "2026-12-09T11:00:00Z",
                    primeiroDia: "2025-10-31",
                    ultimoDia: "2025-10-31",
                    dias: 1,
                    totalCentavos: 345_000,
                    desfeita: true,
                    desfeitaEm: "2026-12-09T12:00:00Z",
                  }),
                ];
        return route.fulfill({ json: { importacoes: itens } });
      }

      if (caminho === "/modelo") {
        return route.fulfill({
          json: {
            colunas: ["dia", "tipo", "nome", "quantidade", "valor"],
            formatos: ["csv", "xlsx"],
            exemploCsv: "dia;tipo;nome;quantidade;valor\n15/11/2025;dia;;40;3450,00",
            linhasMaximas: 2000,
            bytesMaximos: 1_048_576,
          },
        });
      }

      if (caminho === "/previa") {
        return route.fulfill({
          json:
            modo === "erro"
              ? {
                  valida: false,
                  erros: muitosErros
                    ? Array.from({ length: 14 }, (_, k) => ({
                        linha: 3 + k,
                        coluna: k % 2 === 0 ? "nome" : "valor",
                        mensagem:
                          k % 2 === 0
                            ? `O nome “${NOMES_LONGOS[k % 3]}” aparece duas vezes neste dia. Deixe só uma linha por produto.`
                            : `A soma dos produtos (R$ ${3000 + k},99, linhas ${3 + k}, ${4 + k}) não fecha com o total do dia (R$ 3.450,00). Nada foi ajustado: corrija a planilha.`,
                      }))
                    : [
                        {
                          linha: 2,
                          coluna: "dia",
                          mensagem:
                            "Este dia já tem vendas no sistema novo. O histórico importado nunca é somado a elas: tire este dia da planilha.",
                        },
                        {
                          linha: 9,
                          coluna: "dia",
                          mensagem:
                            "Este dia já foi importado com outros valores. Desfaça a importação anterior antes de trocar os números.",
                        },
                        {
                          linha: 12,
                          coluna: "valor",
                          mensagem:
                            "A soma dos produtos (R$ 3.449,99, linhas 13, 14) não fecha com o total do dia (R$ 3.450,00). Nada foi ajustado: corrija a planilha.",
                        },
                      ],
                  itens: [],
                  resumo: { criados: 0, atualizados: 0, semMudanca: 0, totalCentavos: 0 },
                }
              : {
                  valida: true,
                  erros: [],
                  itens: [
                    { linha: 2, chave: "15/11/2025", acao: "criar" },
                    { linha: 3, chave: "15/11/2025 · Chopp", acao: "criar" },
                    { linha: 4, chave: "15/11/2025 · Pix", acao: "criar" },
                    { linha: 5, chave: "16/11/2025", acao: "criar" },
                  ],
                  resumo,
                },
        });
      }

      if (caminho === "") {
        return route.fulfill({ status: 201, json: { importacaoId: ID, jaAplicada: false, resumo } });
      }

      if (caminho.endsWith("/desfazer")) {
        return recusarDesfazer
          ? route.fulfill({ status: 409, json: { codigo: "importacao-ja-desfeita" } })
          : route.fulfill({ json: { importacaoId: ID, revertidos: 2 } });
      }

      return route.fulfill({ status: 404, body: "" });
    },
  );
  return {
    corrigir: () => {
      modo = "ok";
    },
  };
}

async function shoot(page: Page, nome: string) {
  await semAnimacao(page);
  // The bottom bar is fixed to the window: in a full-page picture it would be drawn over the middle of the page, so it goes to the end of the flow.
  await page.addStyleTag({ content: 'nav[aria-label="Seções do salão"] { position: static !important; }' });
  const w = page.viewportSize()?.width ?? 0;
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    await page.screenshot({ path: join(shots, `${nome}-${tema}-${w}.png`), fullPage: true });
  }

  await page.emulateMedia({ colorScheme: "light" });
}

async function verificar(page: Page, tela: string) {
  const m = await page.evaluate(() => ({
    scroll: document.documentElement.scrollWidth,
    client: document.documentElement.clientWidth,
  }));
  expect(m.scroll, `${tela}: horizontal scroll`).toBeLessThanOrEqual(m.client);
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    await semAnimacao(page);
    const r = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
    expect(
      r.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(", ")}`),
      `${tela}/${tema}`,
    ).toEqual([]);
  }

  await page.emulateMedia({ colorScheme: "light" });
}

async function enviar(page: Page, nome: string) {
  await page.getByLabel("Arquivo da planilha").setInputFiles({
    name: nome,
    mimeType: "text/csv",
    buffer: Buffer.from("dia;tipo;nome;quantidade;valor\n15/11/2025;dia;;40;3450,00\n"),
  });
}

for (const largura of [390, 1280]) {
  const tela = { width: largura, height: largura === 390 ? 844 : 900 };

  test(`history import at ${largura}: errors by line, preview in reais, result and undo`, async ({ page }) => {
    test.setTimeout(60_000);
    await page.setViewportSize(tela);
    const api = await simularImportacao(page, false);
    await page.goto("/gestao/relatorios/importar-historico");
    await expect(page.getByRole("heading", { level: 1, name: "Importar histórico de vendas" })).toBeVisible();
    await expect(page.getByRole("list", { name: "Importações do histórico" }).getByRole("listitem")).toHaveCount(2);
    await shoot(page, "1-inicio");
    await verificar(page, "inicio");

    const [download] = await Promise.all([
      page.waitForEvent("download"),
      page.getByRole("button", { name: "Baixar modelo" }).click(),
    ]);
    expect(download.suggestedFilename()).toBe("modelo-historico-de-vendas.csv");

    await enviar(page, "erro.csv");
    await expect(page.getByText("3 erros para corrigir")).toBeVisible();
    await expect(page.getByText(/já tem vendas no sistema novo/)).toBeVisible();
    await expect(page.getByText(/outros valores/)).toBeVisible();
    await expect(page.getByRole("button", { name: "Confirmar importação" })).toHaveCount(0);
    await shoot(page, "2-erros");
    await verificar(page, "erros");

    api.corrigir();
    await enviar(page, "ok.csv");
    await expect(page.getByText("Pronta")).toBeVisible();
    await expect(page.getByText(/3\.450,00/)).toBeVisible();
    await shoot(page, "3-previa");
    await verificar(page, "previa");

    await page.getByRole("button", { name: "Confirmar importação" }).click();
    await expect(page.getByRole("heading", { level: 1, name: "Histórico importado" })).toBeVisible();
    await shoot(page, "4-resultado");
    await verificar(page, "resultado");

    await page.getByRole("button", { name: "Desfazer esta importação" }).click();
    await expect(page.getByRole("heading", { name: "Desfazer esta importação?" })).toBeVisible();
    await shoot(page, "5-desfazer");
    await verificar(page, "desfazer");
    await page.getByRole("button", { name: "Desfazer importação" }).click();
    await expect(page.getByRole("heading", { level: 1, name: "Importação desfeita" })).toBeVisible();
    await shoot(page, "6-desfeita");
  });

  test(`history import at ${largura}: a refused undo is said in plain Portuguese`, async ({ page }) => {
    test.setTimeout(60_000);
    await page.setViewportSize(tela);
    const api = await simularImportacao(page, true);
    api.corrigir();
    await page.goto("/gestao/relatorios/importar-historico");
    await enviar(page, "ok.csv");
    await page.getByRole("button", { name: "Confirmar importação" }).click();
    await page.getByRole("button", { name: "Desfazer esta importação" }).click();
    await page.getByRole("button", { name: "Desfazer importação" }).click();
    await expect(page.getByRole("heading", { level: 1, name: "Importação desfeita" })).toBeVisible();
    await expect(page.getByText("Esta importação já tinha sido desfeita antes.").first()).toBeVisible();
    await expect(page.getByRole("button", { name: "Desfazer importação" })).toHaveCount(0);
    await shoot(page, "7-desfazer-recusado");
    await verificar(page, "recusa");
  });

  test(`reports at ${largura} say where the numbers come from`, async ({ page }) => {
    test.setTimeout(60_000);
    await page.setViewportSize(tela);
    await simularApi(page);
    await permissoes(page, ["relatorio:ver-vendas", "relatorio:ver-caixa", "relatorio:importar-historico"]);
    const periodo = { de: "2026-11-01", ate: "2026-11-30", unidadeId: UNIDADE };
    const produto = (produtoId: string, produtoNome: string, origem: string) => ({
      produtoId,
      produtoNome,
      quantidade: 10,
      receitaCentavos: 10_000,
      participacaoPontosBase: 2500,
      origem,
      quantidadeLegado: origem === "novo" ? 0 : 10,
      receitaLegadoCentavos: origem === "novo" ? 0 : 10_000,
    });
    await page.route(
      (u) => u.pathname === "/relatorios/vendas-por-produto",
      (route) =>
        route.fulfill({
          json: {
            ...periodo,
            ordem: "quantidade",
            totalDeProdutos: 4,
            quantidade: 40,
            receitaCentavos: 40_000,
            origem: { origem: "misto", diasImportados: 3, incluiLegado: true, completo: true, motivo: null },
            anterior: {
              de: "2026-10-01",
              ate: "2026-10-31",
              quantidade: 0,
              receitaCentavos: 0,
              variacaoDaQuantidadePontosBase: null,
              variacaoDaReceitaPontosBase: null,
              origem: NOVO,
            },
            produtos: [
              produto("0197e2e0-0000-7000-8000-0000000000c1", "Chope 300ml", "misto"),
              produto(ZEROS, "Porção antiga", "legado"),
              produto(ZEROS, "Combo da casa", "legado"),
              produto(ZEROS, "Suco de laranja", "legado"),
            ],
          },
        }),
    );
    await page.route(
      (u) => u.pathname === "/relatorios/fechamento-de-caixa",
      (route) =>
        route.fulfill({
          json: {
            ...periodo,
            esperadoCentavos: 0,
            contadoCentavos: 0,
            diferencaCentavos: 0,
            porOperador: [],
            turnos: [],
            origem: incompleto("legado-sem-dados"),
          },
        }),
    );
    await page.route(
      (u) => u.pathname === "/relatorios/historico-de-comandas",
      (route) => route.fulfill({ json: { total: 0, comandas: [], origem: NOVO } }),
    );
    await page.route(
      (u) => u.pathname === "/relatorios/vendas-do-dia",
      (route) =>
        route.fulfill({
          json: {
            dia: "2025-11-15",
            unidadeId: UNIDADE,
            fechado: true,
            totais: {
              aplicadoCentavos: 345_000,
              estornadoCentavos: 0,
              liquidoCentavos: 345_000,
              gorjetaCentavos: 0,
              pagamentos: 0,
              estornos: 0,
              comandasFechadas: 0,
              comandasCanceladas: 0,
              ticketMedioCentavos: null,
            },
            porMetodo: [],
            porOperador: [],
            origem: incompleto("sem-comandas", 1),
            legado: {
              totalCentavos: 345_000,
              comandas: null,
              porProduto: [
                { nome: "Chopp", referenciaId: null, metodo: null, quantidade: 100, valorCentavos: 345_000 },
              ],
              porMetodo: [{ nome: "Pix", referenciaId: null, metodo: "pix", quantidade: 0, valorCentavos: 345_000 }],
              porGarcom: [],
            },
          },
        }),
    );

    await page.goto("/gestao/relatorios?dia=2025-11-15");
    await expect(page.getByText("Dia importado do sistema antigo")).toBeVisible();
    await expect(page.getByText("Número incompleto: há dias do sistema antigo")).toBeVisible();
    await shoot(page, "8-vendas-dia-importado");
    await verificar(page, "vendas do dia importado");

    await page.getByRole("tab", { name: "Produtos" }).click();
    // The answer is of November: the filter says so too, not "Hoje".
    await page.getByRole("button", { name: "Mês atual" }).click();
    await expect(page.getByText("Inclui dias do sistema antigo")).toBeVisible();
    await expect(page.getByText("Combo da casa")).toBeVisible();
    await shoot(page, "9-produtos");
    await verificar(page, "produtos");

    await page.getByRole("tab", { name: "Caixa" }).click();
    await expect(page.getByText(/não traz este dado/)).toBeVisible();
    await shoot(page, "10-caixa-sem-dado");
    await verificar(page, "caixa");
  });

  test(`history import at ${largura}: the list of past imports in its states`, async ({ page }) => {
    test.setTimeout(90_000);
    await page.setViewportSize(tela);
    for (const [lista, nome] of [
      ["vazia", "11-lista-vazia"],
      ["falha", "12-lista-falha"],
    ] as const) {
      await simularImportacao(page, false, lista);
      await page.goto("/gestao/relatorios/importar-historico");
      await expect(page.getByRole("heading", { level: 1, name: "Importar histórico de vendas" })).toBeVisible();
      await expect(
        lista === "vazia"
          ? page.getByText("Nenhum histórico foi importado ainda.")
          : page.getByText("Não foi possível carregar as importações anteriores."),
      ).toBeVisible();
      await shoot(page, nome);
      await verificar(page, nome);
      await page.unrouteAll({ behavior: "ignoreErrors" });
    }

    await simularImportacao(page, false, "duas-unidades");
    await page.goto("/gestao/relatorios/importar-historico");
    const itens = page.getByRole("list", { name: "Importações do histórico" }).getByRole("listitem");
    await expect(itens).toHaveCount(2);
    await expect(itens.nth(0)).toContainText("Unidade Centro");
    await expect(itens.nth(1)).toContainText("Unidade Praia");
    await shoot(page, "13-duas-unidades");
    await verificar(page, "duas unidades");

    await itens
      .nth(1)
      .getByRole("button", { name: /Desfazer a importação/ })
      .click();
    await expect(page.getByRole("heading", { name: "Desfazer esta importação?" })).toBeVisible();
    await expect(page.getByText(/unidade Praia/)).toBeVisible();
    await shoot(page, "14-desfazer-da-lista");
    await verificar(page, "desfazer da lista");
  });

  test(`history import at ${largura}: many errors with long names`, async ({ page }) => {
    test.setTimeout(60_000);
    await page.setViewportSize(tela);
    await simularImportacao(page, false, "padrao", true);
    await page.goto("/gestao/relatorios/importar-historico");
    await enviar(page, "erros.csv");
    await expect(page.getByText("14 erros para corrigir")).toBeVisible();
    await shoot(page, "15-muitos-erros");
    await verificar(page, "muitos erros");
  });

  test(`reports at ${largura}: a day with its own sales and an imported total counts only the new sales`, async ({
    page,
  }) => {
    test.setTimeout(60_000);
    await page.setViewportSize(tela);
    await simularApi(page);
    await permissoes(page, ["relatorio:ver-vendas"]);
    await page.route(
      (u) => u.pathname === "/relatorios/historico-de-comandas",
      (route) => route.fulfill({ json: { total: 0, comandas: [], origem: NOVO } }),
    );
    await page.route(
      (u) => u.pathname === "/relatorios/vendas-do-dia",
      (route) =>
        route.fulfill({
          json: {
            dia: "2025-11-15",
            unidadeId: UNIDADE,
            fechado: true,
            totais: {
              aplicadoCentavos: 12_000,
              estornadoCentavos: 0,
              liquidoCentavos: 12_000,
              gorjetaCentavos: 0,
              pagamentos: 2,
              estornos: 0,
              comandasFechadas: 2,
              comandasCanceladas: 0,
              ticketMedioCentavos: 6000,
            },
            porMetodo: [
              {
                metodo: "pix",
                pagamentos: 2,
                estornos: 0,
                aplicadoCentavos: 12_000,
                estornadoCentavos: 0,
                gorjetaCentavos: 0,
                liquidoCentavos: 12_000,
              },
            ],
            porOperador: [],
            origem: {
              origem: "novo",
              diasImportados: 1,
              incluiLegado: false,
              completo: false,
              motivo: "dia-em-conflito",
              motivos: ["dia-em-conflito"],
              diasEmConflito: ["2025-11-15"],
            },
            legado: null,
          },
        }),
    );
    await page.goto("/gestao/relatorios?dia=2025-11-15");
    await expect(page.getByText(/Só as vendas do sistema novo aparecem aqui/)).toBeVisible();
    await shoot(page, "16-dia-em-conflito");
    await verificar(page, "dia em conflito");
  });
}
