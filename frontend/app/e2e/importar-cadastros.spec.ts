import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0235: the three register imports (customers, open commissions, open bills) at the phone (390) and the desk (1280): template, error report by line,
 * preview, result, undo and a refused undo. The API is answered inside the browser, so this runs with no backend; the real routes are proved by the backend tests.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR" });

const shots = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-07-paridade-minima", "shots", "F4-0235");
const shotsFichas = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-08-piloto-e-virada", "shots", "F4-0253");
mkdirSync(shots, { recursive: true });
mkdirSync(shotsFichas, { recursive: true });

const TELAS = [
  {
    nome: "clientes",
    colunas: ["nome", "documento", "telefone", "email", "consentimento"],
    erros: [
      { linha: 3, coluna: "consentimento", mensagem: 'O consentimento precisa estar marcado como "sim".' },
      { linha: 3, coluna: "nome", mensagem: "Informe o nome." },
      { linha: 8, coluna: "documento", mensagem: "Documento inválido." },
    ],
    tela: "/gestao/clientes/importar",
    rota: "/clientes/importacao",
    permissao: "cliente:importar",
    titulo: "Importar clientes",
    resultado: "Clientes importados",
    recusa: "cliente-com-fiado",
    textoDaRecusa: /já tem fiado/,
  },
  {
    nome: "comissoes",
    colunas: ["garcom", "origem", "valor", "data"],
    erros: [
      { linha: 3, coluna: "garcom", mensagem: "Informe o nome do garçom (de 2 a 80 letras)." },
      {
        linha: 3,
        coluna: "valor",
        mensagem: "Valor inválido. Use reais maiores que zero com até duas casas, por exemplo 12,50.",
      },
      { linha: 8, coluna: "data", mensagem: "Data inválida. Use dia/mês/ano, por exemplo 20/12/2026." },
    ],
    tela: "/gestao/equipe/importar-comissoes",
    rota: "/equipe/comissoes/importacao",
    permissao: "comissao:importar",
    titulo: "Importar comissões em aberto",
    resultado: "Comissões importadas",
    recusa: "comissao-ja-paga",
    textoDaRecusa: /já foi paga/,
  },
  {
    nome: "contas",
    colunas: ["fornecedor", "documento", "vencimento", "valor", "categoria", "descricao"],
    erros: [
      { linha: 3, coluna: "fornecedor", mensagem: "Informe o fornecedor." },
      { linha: 3, coluna: "vencimento", mensagem: "Vencimento inválido. Use dia/mês/ano, por exemplo 20/12/2026." },
      {
        linha: 8,
        coluna: "valor",
        mensagem: "Valor inválido. Use reais maiores que zero com até duas casas, por exemplo 1250,00.",
      },
    ],
    tela: "/gestao/financeiro/importar",
    rota: "/financeiro/contas-a-pagar/importacao",
    permissao: "conta-pagar:importar",
    titulo: "Importar contas a pagar",
    resultado: "Contas importadas",
    recusa: "conta-com-pagamento",
    textoDaRecusa: /já tem pagamento/,
  },
  {
    nome: "fichas",
    colunas: ["produto", "insumo", "quantidade", "unidade"],
    erros: [
      { linha: 3, coluna: "insumo", mensagem: 'Insumo "Farinha de trigo especial" não encontrado.' },
      {
        linha: 4,
        coluna: "unidade",
        mensagem: 'Unidade incompatível: "Queijo mussarela" é controlado em g; use g ou kg.',
      },
      {
        linha: 5,
        coluna: "quantidade",
        mensagem:
          "A quantidade tem mais casas decimais do que o estoque guarda (3, em g); nada é arredondado. Ajuste o valor ou use uma unidade menor.",
      },
      {
        linha: 9,
        coluna: "quantidade",
        mensagem:
          'Quantidade ambígua: "1.500" pode ser decimal ou milhar. Use a vírgula para os decimais (por exemplo 1,500) ou escreva sem separador.',
      },
    ],
    tela: "/salao/cardapio/importar-fichas",
    rota: "/estoque/fichas/importacao",
    permissao: "cardapio:ficha-importar",
    titulo: "Importar fichas técnicas",
    resultado: "Fichas importadas",
    recusa: "ficha-ja-usada-em-venda",
    textoDaRecusa: /já foi vendido com a ficha nova/,
  },
] as const;

const ID = "0197e2e0-0000-7000-8000-000000000042";
const resumo = { criados: 2, atualizados: 1, semMudanca: 1, totalCentavos: 125000 };

async function simular(page: Page, t: (typeof TELAS)[number], recusarDesfazer: boolean) {
  let modo: "erro" | "ok" = "erro";
  await simularApi(page);
  await page.route(
    (url) => url.pathname === "/sessao/permissoes",
    (route) => route.fulfill({ json: { permissoes: ["comanda:ver", "caixa:ver", t.permissao] } }),
  );
  await page.route(
    (url) => url.pathname.startsWith(t.rota),
    (route) => {
      const caminho = new URL(route.request().url()).pathname.slice(t.rota.length);
      if (caminho === "/modelo") {
        return route.fulfill({
          json: {
            colunas: t.colunas,
            formatos: ["csv", "xlsx"],
            exemploCsv: "nome;documento\nAna;12345678901",
            linhasMaximas: 2000,
            bytesMaximos: 1048576,
          },
        });
      }

      if (caminho === "/previa") {
        return route.fulfill({
          json:
            modo === "erro"
              ? {
                  valida: false,
                  erros: t.erros,
                  itens: [],
                  resumo: { criados: 0, atualizados: 0, semMudanca: 0, totalCentavos: 0 },
                }
              : {
                  valida: true,
                  erros: [],
                  itens: [
                    ...(t.nome === "fichas"
                      ? [
                          { linha: 2, chave: "Pastel de carne (ficha nova, 3 insumos)", acao: "criar" },
                          { linha: 6, chave: "Chopp 300 ml (ficha nova, 1 insumo)", acao: "criar" },
                          {
                            linha: 8,
                            chave:
                              "Coxinha de frango com catupiry (substitui a ficha de 2 insumos por 4; saem: Farinha de trigo tipo 1, Peito de frango desfiado e temperado; mudam de quantidade: Catupiry original 150 g para 120 g, Óleo de soja 0,300 L para 0,250 L)",
                            acao: "atualizar",
                          },
                          {
                            linha: 9,
                            chave: "Pizza de calabresa (substitui a ficha de 3 insumos por 3)",
                            acao: "atualizar",
                          },
                          { linha: 13, chave: "Água (ficha já igual)", acao: "sem-mudanca" },
                          ...Array.from({ length: 24 }, (_, k) => ({
                            linha: 14 + k,
                            chave: `Produto ${k + 1} (ficha nova, 2 insumos)`,
                            acao: "criar",
                          })),
                        ]
                      : [
                          { linha: 2, chave: "Ana Souza", acao: "criar" },
                          { linha: 3, chave: "Bruno Lima", acao: "criar" },
                          { linha: 4, chave: "Carla Dias", acao: "atualizar" },
                          { linha: 5, chave: "Davi Rocha", acao: "sem-mudanca" },
                        ]),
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
          ? route.fulfill({ status: 409, json: { codigo: t.recusa } })
          : route.fulfill({ json: { importacaoId: ID, revertidos: 3 } });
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
  const w = page.viewportSize()?.width ?? 0;
  for (const tema of ["light", "dark"] as const) {
    await page.emulateMedia({ colorScheme: tema });
    await page.screenshot({
      path: join(nome.startsWith("fichas") ? shotsFichas : shots, `${nome}-${tema}-${w}.png`),
      fullPage: true,
    });
  }

  await page.emulateMedia({ colorScheme: "light" });
}

async function semHorizontal(page: Page) {
  const m = await page.evaluate(() => ({
    scroll: document.documentElement.scrollWidth,
    client: document.documentElement.clientWidth,
  }));
  expect(m.scroll).toBeLessThanOrEqual(m.client);
}

async function alvosPequenos(page: Page) {
  return page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>("a, button, input, select, textarea")]
      .filter((el) => el.closest("[aria-hidden=true]") === null && !el.matches("input[type=file]"))
      .map((el) => ({
        nome: el.textContent?.trim() || el.getAttribute("aria-label") || el.tagName,
        r: el.getBoundingClientRect(),
      }))
      .filter(({ r }) => r.width > 0 && (r.width < 44 || r.height < 44))
      .map(({ nome, r }) => `${nome} ${Math.round(r.width)}x${Math.round(r.height)}`),
  );
}

async function axe(page: Page, tela: string) {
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

async function verificar(page: Page, tela: string) {
  await semHorizontal(page);
  await fimLivreDaBarra(page);
  if ((page.viewportSize()?.width ?? 0) < 500) {
    expect(await alvosPequenos(page), `${tela}: touch targets`).toEqual([]);
  }

  await axe(page, tela);
}

/** On the phone the last thing of a long page is not under the tab bar once scrolled to the end (viewport, not full-page capture). */
async function fimLivreDaBarra(page: Page) {
  if ((page.viewportSize()?.width ?? 0) >= 500) {
    return;
  }

  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight));
  await page.evaluate(() => document.querySelector(".app-content")?.scrollTo(0, 1e6));
  const m = await page.evaluate(() => {
    const barra = document.querySelector(".app-tabbar")?.getBoundingClientRect().top ?? innerHeight;
    const itens = [...document.querySelectorAll<HTMLElement>("main a, main button, main p, main li")].filter(
      (el) => el.getBoundingClientRect().height > 0,
    );
    const fim = Math.max(...itens.map((el) => el.getBoundingClientRect().bottom));
    return { barra, fim };
  });
  expect(m.fim, "last content stays above the tab bar").toBeLessThanOrEqual(m.barra + 1);
}

async function enviar(page: Page, nome: string) {
  await page
    .getByLabel("Arquivo da planilha")
    .setInputFiles({ name: nome, mimeType: "text/csv", buffer: Buffer.from("nome;consentimento\nAna;sim\n") });
}

for (const largura of [390, 1280]) {
  for (const t of TELAS) {
    test(`${t.nome} at ${largura}: template, errors by line, preview, result and undo`, async ({ page }) => {
      test.setTimeout(60_000);
      await page.setViewportSize({ width: largura, height: largura === 390 ? 844 : 900 });
      const api = await simular(page, t, false);
      await page.goto(t.tela);
      await expect(page.getByRole("heading", { level: 1, name: t.titulo })).toBeVisible();
      await expect(page.getByRole("list", { name: "Colunas do modelo" })).toBeVisible();
      await shoot(page, `${t.nome}-1-inicio`);
      await verificar(page, `${t.nome} inicio`);

      const [download] = await Promise.all([
        page.waitForEvent("download"),
        page.getByRole("button", { name: "Baixar modelo" }).click(),
      ]);
      expect(download.suggestedFilename()).toMatch(/^modelo-.*\.csv$/);

      await enviar(page, "erro.csv");
      await expect(page.getByText(`${t.erros.length} erros para corrigir`)).toBeVisible();
      await expect(page.getByRole("button", { name: "Confirmar importação" })).toHaveCount(0);
      await shoot(page, `${t.nome}-2-erros`);
      await verificar(page, `${t.nome} erros`);

      api.corrigir();
      await enviar(page, "ok.csv");
      await expect(page.getByText("Pronta")).toBeVisible();
      if (t.nome === "fichas") {
        const aviso = page.getByText(/2 fichas serão substituídas: Coxinha de frango com catupiry, Pizza de calabresa/);
        await expect(aviso).toBeVisible();
        // Directly above the confirm button even with many rows.
        const caixaAviso = (await aviso.boundingBox())?.y ?? 0;
        const caixaBotao = (await page.getByRole("button", { name: "Confirmar importação" }).boundingBox())?.y ?? 0;
        expect(caixaBotao - caixaAviso).toBeLessThan(200);
        await expect(page.getByText("Substitui a ficha", { exact: true })).toHaveCount(2);
      }

      await shoot(page, `${t.nome}-3-previa`);
      await verificar(page, `${t.nome} previa`);

      await page.getByRole("button", { name: "Confirmar importação" }).click();
      await expect(page.getByRole("heading", { level: 1, name: t.resultado })).toBeVisible();
      await shoot(page, `${t.nome}-4-resultado`);
      await verificar(page, `${t.nome} resultado`);

      await page.getByRole("button", { name: "Desfazer esta importação" }).click();
      await expect(page.getByRole("heading", { name: "Desfazer esta importação?" })).toBeVisible();
      await shoot(page, `${t.nome}-5-desfazer`);
      await verificar(page, `${t.nome} desfazer`);
      await page.getByRole("button", { name: "Desfazer importação" }).click();
      await expect(page.getByRole("heading", { level: 1, name: "Importação desfeita" })).toBeVisible();
      await shoot(page, `${t.nome}-6-desfeita`);
      await verificar(page, `${t.nome} desfeita`);
    });

    test(`${t.nome} at ${largura}: a refused undo is said in plain Portuguese`, async ({ page }) => {
      test.setTimeout(60_000);
      await page.setViewportSize({ width: largura, height: largura === 390 ? 844 : 900 });
      const api = await simular(page, t, true);
      api.corrigir();
      await page.goto(t.tela);
      await enviar(page, "ok.csv");
      await page.getByRole("button", { name: "Confirmar importação" }).click();
      await page.getByRole("button", { name: "Desfazer esta importação" }).click();
      await page.getByRole("button", { name: "Desfazer importação" }).click();
      await expect(page.getByRole("alert")).toHaveText(t.textoDaRecusa);
      await shoot(page, `${t.nome}-7-desfazer-recusado`);
      await verificar(page, `${t.nome} recusa`);
    });
  }
}

test("a person without the permission is told so, without a reason", async ({ page }) => {
  await simularApi(page);
  await page.goto("/gestao/clientes/importar");
  await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
  await shoot(page, "proibido");
});
