import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, test } from "@playwright/test";
import { cabecalhoDoCelularEmOrdem, semAnimacao, simularApi } from "./api-simulada";
import { alvosMenoresQue44, axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0201: suppliers and immediate purchase at /gestao/compras, computer, tablet and phones, light and dark, the API answered inside the browser. It sets its own viewports, so it runs in one project only.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=compras.
 */
test.use({ serviceWorkers: "block", isMobile: false, deviceScaleFactor: 1 });

const FORNECEDORES: components["schemas"]["FornecedorDto"][] = [
  {
    id: "f1",
    nome: "Distribuidora Alvorada de Alimentos e Bebidas do Interior",
    cnpj: "11222333000181",
    contato: "Rui",
    telefone: "(11) 99999-0000",
    email: "pedidos@alvorada.test",
    ativo: true,
    versao: 1,
    insumoIds: ["i1"],
    rotina: {
      diasDeEntrega: [2, 5],
      horarioLimite: "16:00",
      antecedenciaDias: 1,
      condicaoDePagamento: "Boleto em 28 dias",
      mostraPrecosNoPedido: false,
    },
    proximoPedido: {
      prazoEm: "2026-12-28T19:00:00Z",
      pedirAte: "2026-12-28",
      horarioLimite: "16:00",
      emDias: 1,
      entregaEm: "2026-12-29",
    },
  },
];
const INSUMOS: components["schemas"]["InsumoDto"][] = [
  {
    id: "i1",
    nome: "Farinha de trigo especial para massa de longa fermentação",
    categoria: "Mercearia",
    unidadeBase: "g",
    codigoDeBarras: null,
    controlaEstoque: true,
    ativo: true,
    versao: 1,
    embalagens: [{ nome: "Saco", quantidade: 25000 }],
    custo: null,
    saldo: null,
  },
];
const COMPRAS: components["schemas"]["ListaDeComprasDto"] = {
  compras: [
    {
      id: "c1",
      numero: 128,
      fornecedorId: "f1",
      fornecedor: "Distribuidora Alvorada de Alimentos e Bebidas do Interior",
      tipo: "vista",
      situacao: "recebida",
      quem: "Bruno Costa",
      quando: "2026-12-08T15:00:00Z",
      totalCentavos: 72000,
      itens: [
        {
          insumoId: "i1",
          insumo: "Farinha de trigo especial para massa de longa fermentação",
          unidadeBase: "g",
          quantidade: 2,
          medida: "Saco",
          quantidadeNaBase: 50000,
          valorTotalCentavos: 72000,
          entrouNoEstoque: true,
          linha: 1,
          quantidadeRecebidaNaBase: 50000,
          valorRecebidoCentavos: 72000,
          semPreco: false,
        },
      ],
      previstoPara: null,
      venceEm: null,
      recebidoCentavos: 72000,
      motivoDoFim: null,
      recebimentos: [],
      pedido: null,
      versao: 1,
      enviadoEm: null,
      observacao: null,
    },
  ],
  proxima: null,
};
const TUDO = [
  "comanda:ver",
  "estoque:ver",
  "fornecedor:ver",
  "fornecedor:gerenciar",
  "compra:criar",
  "compra:receber",
  "compra:ver-precos",
  "compra:cancelar",
  "compra:importar-nfe",
  "organizacao:configurar",
];
const AGENDADA: components["schemas"]["CompraDto"] = {
  ...COMPRAS.compras[0]!,
  id: "c2",
  numero: 129,
  tipo: "agendada",
  situacao: "aguardando",
  previstoPara: "2026-12-20T13:00:00Z",
  recebidoCentavos: 0,
  itens: [{ ...COMPRAS.compras[0]!.itens[0]!, quantidadeRecebidaNaBase: 0, valorRecebidoCentavos: 0 }],
};

const NOTA: components["schemas"]["NotaDto"] = {
  chaveDeAcesso: "35261211222333000181550010000482131123456780",
  numero: 48213,
  cnpj: "11222333000181",
  emitente: "Distribuidora Alvorada",
  totalCentavos: 18400,
  venceEm: "2027-01-08",
  fornecedorId: "f1",
  fornecedor: "Distribuidora Alvorada de Alimentos e Bebidas do Interior",
  jaImportadaNaCompra: null,
  itens: [
    {
      linha: 1,
      codigo: "F-1",
      descricao: "FARINHA DE TRIGO ESPECIAL TIPO 1 SACO 25KG",
      unidade: "SC",
      quantidade: 2,
      valorCentavos: 18000,
      insumoId: "i1",
      quantidadeSugerida: 2,
      medida: "Saco",
      casadoPor: "lembrado",
      ignorado: false,
    },
    {
      linha: 2,
      codigo: "P-3",
      descricao: "PALITO DE DENTE CX 500",
      unidade: "CX",
      quantidade: 1,
      valorCentavos: 400,
      insumoId: null,
      quantidadeSugerida: null,
      medida: null,
      casadoPor: null,
      ignorado: false,
    },
  ],
  pendentes: [{ id: "c2", numero: 129, previstoPara: "2026-12-20T13:00:00Z" }],
};

const APEDIR_ITEM: components["schemas"]["ItemAPedirDto"] = {
  insumoId: "i1",
  insumo: "Farinha de trigo especial para massa de longa fermentação",
  unidadeBase: "g",
  disponivel: 12500,
  minimo: 50000,
  duraDias: 1,
  quantidade: 4,
  medida: "Saco",
  quantidadeNaBase: 100000,
  aChegar: [],
};
const APEDIR: components["schemas"]["APedirDto"] = {
  fornecedores: [
    {
      fornecedorId: "f1",
      fornecedor: "Distribuidora Alvorada de Alimentos e Bebidas do Interior",
      proximoPedido: FORNECEDORES[0]!.proximoPedido,
      itens: [
        APEDIR_ITEM,
        {
          ...APEDIR_ITEM,
          insumoId: "i2",
          insumo: "Água com gás",
          unidadeBase: "un",
          disponivel: 0,
          minimo: 24,
          duraDias: 0,
          quantidade: 3,
          medida: "Fardo",
          quantidadeNaBase: 36,
          aChegar: [
            {
              compraId: "c2",
              numero: 129,
              previstoPara: "2026-12-20T13:00:00Z",
              quantidadeNaBase: 12,
              rascunho: false,
            },
          ],
        },
      ],
    },
    {
      fornecedorId: "f2",
      fornecedor: "Hortifruti do Zé",
      proximoPedido: null,
      itens: [
        {
          ...APEDIR_ITEM,
          insumoId: "i3",
          insumo: "Limão",
          minimo: 5000,
          disponivel: 2000,
          quantidade: 8,
          medida: "kg",
          quantidadeNaBase: 8000,
          duraDias: null,
        },
      ],
    },
  ],
  semFornecedor: [
    {
      ...APEDIR_ITEM,
      insumoId: "i4",
      insumo: "Guardanapo",
      unidadeBase: "un",
      disponivel: 40,
      minimo: 100,
      quantidade: 160,
      medida: null,
      quantidadeNaBase: 160,
      duraDias: 6,
    },
  ],
  jaPedidos: [
    {
      ...APEDIR_ITEM,
      insumoId: "i5",
      insumo: "Gelo",
      quantidade: null,
      medida: null,
      quantidadeNaBase: null,
      aChegar: [
        { compraId: "c3", numero: 130, previstoPara: "2099-01-05T13:00:00Z", quantidadeNaBase: 80000, rascunho: false },
      ],
    },
  ],
};
const LONGO = "Distribuidora Alvorada de Alimentos e Bebidas do Interior";
const AUMENTOS: components["schemas"]["AumentosDePrecoDto"] = {
  limitePercentual: 10,
  itens: [
    {
      insumoId: "i1",
      insumo: "Farinha de trigo especial para massa de longa fermentação",
      fornecedorId: "f1",
      fornecedor: LONGO,
      mediaCentavos: 1220,
      ultimoCentavos: 1440,
      por: "kg",
      variacaoPercentual: 18,
      numero: 128,
      quando: "2026-12-08T15:00:00Z",
    },
  ],
};
const RANKING: components["schemas"]["FornecedorNoRankingDto"][] = [
  {
    fornecedorId: "f2",
    fornecedor: "Atacado Sul",
    ultimoCentavos: 1190,
    menorCentavos: 1190,
    por: "kg",
    variacaoPercentual: -2.5,
    compras: 4,
    quando: "2026-12-05T15:00:00Z",
    melhorPreco: true,
  },
  {
    fornecedorId: "f1",
    fornecedor: LONGO,
    ultimoCentavos: 1440,
    menorCentavos: 1180,
    por: "kg",
    variacaoPercentual: 18,
    compras: 6,
    quando: "2026-12-08T15:00:00Z",
    melhorPreco: false,
  },
];
const HISTORICO: components["schemas"]["PrecoPagoDto"][] = [1440, 1220].map((precoCentavos, n) => ({
  numero: 128 - n,
  fornecedorId: "f1",
  fornecedor: LONGO,
  insumoId: "i1",
  insumo: "Farinha de trigo especial para massa de longa fermentação",
  quando: "2026-12-08T15:00:00Z",
  quantidadeNaBase: 50000,
  valorCentavos: precoCentavos * 50,
  precoCentavos,
  por: "kg",
}));

const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`compras ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho, hasTouch: tamanho.width < 1000 });

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        // The browser job runs close to its limit: CI keeps the computer and the small phone in light; the full matrix runs with CAPTURAS=1.
        const amostra = tema === "light" && (tamanho.width === 1440 || tamanho.width === 360);
        test.skip(!!process.env["CI"] && !process.env["CAPTURAS"] && !amostra, "full matrix: set CAPTURAS=1");
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
        await page.route(
          (url) =>
            url.pathname === "/compras" || url.pathname.startsWith("/compras/") || url.pathname === "/estoque/insumos",
          (route) => {
            const caminho = new URL(route.request().url()).pathname;
            // The page itself lives under /gestao; only the API paths are answered here.
            if (caminho === "/compras/nfe/leitura") {
              return route.fulfill({ json: NOTA });
            }

            if (route.request().method() !== "GET") {
              return route.fulfill({ status: 409, json: { codigo: "insumo-inativo" } });
            }

            if (caminho === "/compras/a-pedir") {
              return route.fulfill({ json: APEDIR });
            }
            const dosPrecos: Record<string, unknown> = {
              "/compras/precos": HISTORICO,
              "/compras/precos/aumentos": AUMENTOS,
              "/compras/precos/ranking": RANKING,
            };
            if (caminho in dosPrecos) {
              return route.fulfill({ json: dosPrecos[caminho] });
            }

            if (caminho.endsWith("/fornecedor-preferido")) {
              return route.fulfill({ json: { origem: "varios", fornecedorId: null, fornecedor: null } });
            }

            return route.fulfill({
              json:
                caminho === "/compras"
                  ? { compras: [AGENDADA, ...COMPRAS.compras], proxima: null }
                  : caminho === "/estoque/insumos"
                    ? INSUMOS
                    : FORNECEDORES,
            });
          },
        );
      });

      const foto = async (page: import("@playwright/test").Page, nome: string) => {
        await semAnimacao(page);
        await page.screenshot({
          path: join(
            import.meta.dirname,
            "..",
            "e2e-results",
            "screenshots",
            `compras-${nome}-${tema}-${tamanho.width}.png`,
          ),
        });
        await semRolagemLateral(page);
        await axe(page);
      };

      test("lists, opens a purchase, fills a new one and a supplier, axe strict", async ({ page }) => {
        await permitir(page, TUDO);
        await page.goto("/gestao/compras");
        await expect(page.getByRole("button", { name: /Compra #128/ })).toBeVisible();
        if (tamanho.width < 500) {
          await cabecalhoDoCelularEmOrdem(page, "Compras e fornecedores", ".f4-page-header-actions");
        }
        await foto(page, "lista");

        await page.getByRole("button", { name: /Compra #128/ }).click();
        await expect(page.getByRole("dialog")).toContainText("Farinha");
        await foto(page, "detalhe");
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Importar NF-e" }).click();
        const enviar = page.getByRole("dialog", { name: "Importar NF-e" });
        await enviar
          .getByLabel("Arquivo XML")
          .setInputFiles({ name: "nota.xml", mimeType: "text/xml", buffer: Buffer.from("<nfeProc/>") });
        await foto(page, "nfe-arquivo");
        await enviar.getByRole("button", { name: "Ler nota" }).click();
        const conferir = page.getByRole("dialog", { name: /Conferir nota 48213/ });
        await expect(conferir).toContainText("PALITO");
        await foto(page, "nfe-conferencia");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(conferir)).toEqual([]);
        }
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Nova compra" }).click();
        const nova = page.getByRole("dialog", { name: "Nova compra" });
        await nova.getByLabel("Fornecedor").selectOption("f1");
        await nova.getByLabel("Insumo 1").selectOption("i1");
        await nova.getByLabel("Quantidade 1").fill("2");
        await nova.getByLabel("Valor pago 1").fill("72000");
        await nova.getByRole("button", { name: "Registrar e receber" }).click();
        await expect(nova.getByRole("alert")).toHaveText("Um dos insumos está inativo.");
        await foto(page, "nova");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(nova)).toEqual([]);
        }
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: /Compra #129/ }).click();
        await page.getByRole("button", { name: "Receber" }).click();
        const receber = page.getByRole("dialog", { name: "Receber compra #129" });
        await expect(receber).toContainText("Chegou de");
        await foto(page, "receber");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(receber)).toEqual([]);
        }
        await page.keyboard.press("Escape");

        await page.getByRole("tab", { name: "Preços" }).click();
        await expect(page.getByRole("heading", { name: "1 insumo ficou mais caro" })).toBeVisible();
        await page.getByRole("button", { name: /Comparar fornecedores de Farinha/ }).click();
        await expect(page.getByText("Melhor preço")).toBeVisible();
        await foto(page, "precos");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(page.getByRole("tabpanel"))).toEqual([]);
        }
        await page.getByRole("button", { name: "Mudar limite" }).click();
        await expect(page.getByRole("dialog", { name: "Avisar aumento de preço" })).toBeVisible();
        await foto(page, "precos-limite");
        await page.keyboard.press("Escape");

        await page.getByRole("tab", { name: "A pedir" }).click();
        await expect(page.getByText("4 insumos para pedir.")).toBeVisible();
        await expect(page.getByRole("button", { name: /Criar pedido/ })).toHaveCount(0);
        await foto(page, "a-pedir");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(page.getByRole("tabpanel"))).toEqual([]);
        }
        await page.getByRole("button", { name: "Escolher fornecedor de Guardanapo" }).click();
        await expect(page.getByRole("dialog").getByLabel("Fornecedor preferido")).toBeVisible();
        await foto(page, "a-pedir-fornecedor");
        await page.keyboard.press("Escape");

        await page.getByRole("tab", { name: "Fornecedores" }).click();
        await foto(page, "fornecedores");
        await page.getByRole("button", { name: /Distribuidora Alvorada/ }).click();
        const ficha = page.getByRole("dialog");
        await expect(ficha.getByRole("checkbox", { name: /Farinha/ })).toBeChecked();
        await expect(ficha).toContainText("Pedir até amanhã, 16h para chegar terça, 29/12.");
        await foto(page, "ficha");
        await ficha.getByText("Entrega e pagamento (opcional)").click();
        await expect(ficha.getByRole("checkbox", { name: "ter" })).toBeChecked();
        await foto(page, "ficha-rotina");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(ficha)).toEqual([]);
        }

        await page.goto("/gestao/estoque");
        await page
          .getByRole("button", { name: /Farinha/ })
          .first()
          .click();
        const insumo = page.getByRole("dialog");
        await insumo.getByRole("tab", { name: "Cadastro" }).click();
        await insumo.getByLabel("Fornecedor preferido").scrollIntoViewIfNeeded();
        await foto(page, "fornecedor-preferido");
        if (tamanho.width < 1000) {
          expect(await alvosMenoresQue44(insumo)).toEqual([]);
        }
      });

      // F4-0368: from what is missing to what arrived. The API keeps one order, so each step answers what the one before left.
      test("writes an order from what is missing, sends it, confirms and receives it, axe strict", async ({ page }) => {
        const PEDIDO: components["schemas"]["CompraDto"] = {
          ...AGENDADA,
          id: "c9",
          numero: 131,
          situacao: "rascunho",
          pedido: "rascunho",
          previstoPara: "2026-12-29T15:00:00Z",
          itens: [
            { ...AGENDADA.itens[0]!, quantidade: 4, quantidadeNaBase: 100000, valorTotalCentavos: 144000 },
            {
              ...AGENDADA.itens[0]!,
              linha: 2,
              insumoId: "i2",
              insumo: "Água com gás",
              unidadeBase: "un",
              quantidade: 3,
              medida: "Fardo",
              quantidadeNaBase: 36,
              valorTotalCentavos: 0,
              semPreco: true,
            },
          ],
          totalCentavos: 144000,
        };
        let pedido: typeof PEDIDO | undefined;
        const enviados: [string, unknown][] = [];
        await page.route(
          (url) => /^\/compras(\/pedidos|\/c9\/.*|\/a-pedir)?$/.test(url.pathname),
          (route) => {
            const caminho = new URL(route.request().url()).pathname;
            if (caminho === "/compras/a-pedir") {
              const [alvorada, ze] = APEDIR.fornecedores;
              const aChegar = [
                {
                  compraId: "c9",
                  numero: 131,
                  previstoPara: PEDIDO.previstoPara,
                  quantidadeNaBase: 100000,
                  rascunho: pedido?.situacao === "rascunho",
                },
              ];
              return route.fulfill({
                json: {
                  fornecedores: pedido ? [ze] : [alvorada, ze],
                  semFornecedor: [],
                  jaPedidos:
                    pedido && pedido.situacao !== "recebida"
                      ? [{ ...APEDIR_ITEM, quantidade: null, medida: null, quantidadeNaBase: null, aChegar }]
                      : [],
                },
              });
            }

            if (caminho.endsWith("/pdf")) {
              return route.fulfill({ contentType: "application/pdf", body: "%PDF-1.4" });
            }

            if (route.request().method() === "GET") {
              return route.fulfill({ json: { compras: pedido ? [pedido] : [], proxima: null } });
            }

            enviados.push([caminho, route.request().postDataJSON()]);
            pedido = caminho.endsWith("/envio")
              ? { ...PEDIDO, situacao: "aguardando", pedido: "enviado", enviadoEm: "2026-12-28T15:00:00Z" }
              : caminho.endsWith("/confirmacao")
                ? { ...PEDIDO, situacao: "aguardando", pedido: "confirmado", enviadoEm: "2026-12-28T15:00:00Z" }
                : caminho.endsWith("/recebimentos")
                  ? { ...PEDIDO, situacao: "recebida", pedido: "confirmado", enviadoEm: "2026-12-28T15:00:00Z" }
                  : PEDIDO;
            return route.fulfill({ status: caminho === "/compras/pedidos" ? 201 : 200, json: pedido });
          },
        );
        await page.route(
          (url) => url.pathname === "/estoque/insumos",
          (route) =>
            route.fulfill({
              json: [
                ...INSUMOS,
                {
                  ...INSUMOS[0]!,
                  id: "i2",
                  nome: "Água com gás",
                  unidadeBase: "un",
                  embalagens: [{ nome: "Fardo", quantidade: 12 }],
                },
              ],
            }),
        );
        const alvos = async (onde: import("@playwright/test").Locator) => {
          if (tamanho.width < 1000) {
            expect(await alvosMenoresQue44(onde)).toEqual([]);
          }
        };

        // F4-0369: the touch screens share the file, the computer downloads it.
        const celular = tamanho.width < 1000;
        await page.addInitScript((toque) => {
          const original = window.matchMedia.bind(window);
          window.matchMedia = (consulta) =>
            consulta === "(pointer: coarse)" ? ({ matches: toque } as MediaQueryList) : original(consulta);
          Object.assign(navigator, {
            canShare: () => true,
            share: async (dados: ShareData) => {
              document.documentElement.dataset.compartilhado = dados.files?.[0]?.name ?? "";
            },
          });
        }, celular);

        await permitir(page, [...TUDO, "pedido-compra:criar", "pedido-compra:enviar"]);
        await page.goto("/gestao/compras");
        await page.getByRole("tab", { name: "A pedir" }).click();
        await expect(page.getByText("3 insumos para pedir.")).toBeVisible();
        await foto(page, "pedido-1-a-pedir");
        await alvos(page.getByRole("tabpanel"));

        await page.getByRole("button", { name: /Criar pedido para Distribuidora/ }).click();
        const novo = page.getByRole("dialog", { name: "Novo pedido" });
        await expect(novo.getByLabel("Fornecedor")).toHaveValue("f1");
        await expect(novo.getByLabel(/Entrega prevista/)).toHaveValue("2026-12-29");
        await expect(novo.getByLabel("Quantidade 2")).toHaveValue("3");
        await expect(novo.getByLabel("Medida 2")).toHaveValue("Fardo");
        await foto(page, "pedido-2-novo");
        await novo.getByText("Mais opções").click();
        await foto(page, "pedido-2-mais-opcoes");
        await alvos(novo);
        await novo.getByRole("button", { name: "Salvar rascunho" }).click();

        const folha = page.getByRole("dialog", { name: "Pedido #131" });
        await expect(folha).toContainText("Ainda é um rascunho.");
        await expect(folha.getByRole("button", { name: "Receber" })).toHaveCount(0);
        await foto(page, "pedido-3-rascunho");
        await alvos(folha);
        await folha.getByRole("button", { name: "Fechar" }).click();
        await expect(page.getByRole("region", { name: "Em rascunho" })).toContainText("No rascunho #131: 100 kg");
        await foto(page, "pedido-3-a-pedir");
        await page.getByRole("button", { name: /Abrir rascunho #131/ }).click();

        if (celular) {
          await folha.getByRole("button", { name: "Compartilhar PDF" }).click();
          await expect(page.locator("html")).toHaveAttribute("data-compartilhado", "pedido-131.pdf");
        } else {
          const baixado = page.waitForEvent("download");
          await folha.getByRole("button", { name: "Baixar PDF" }).click();
          expect((await baixado).suggestedFilename()).toBe("pedido-131.pdf");
        }

        await expect(folha).toContainText("O pedido já foi para o fornecedor?");
        expect(enviados.map(([caminho]) => caminho)).toEqual(["/compras/pedidos"]);
        await foto(page, "pedido-3-pdf");
        await alvos(folha);
        await folha.getByRole("button", { name: "Sim, marcar como enviado" }).click();
        await expect(folha).toContainText("O fornecedor já tem o pedido.");
        await foto(page, "pedido-4-enviado");
        await folha.getByRole("button", { name: "Editar" }).click();
        await expect(page.getByRole("dialog", { name: "Editar pedido #131" })).toContainText("ele volta a rascunho");
        await page.getByRole("button", { name: "Cancelar", exact: true }).click();
        await folha.getByRole("button", { name: "Fornecedor confirmou" }).click();
        await expect(folha).toContainText("O fornecedor confirmou.");
        await alvos(folha);

        await folha.getByRole("button", { name: "Receber" }).click();
        const receber = page.getByRole("dialog", { name: "Receber pedido #131" });
        await receber.getByLabel("Valor cobrado de Água com gás").fill("5400");
        await foto(page, "pedido-5-receber");
        await alvos(receber);
        await receber.getByRole("button", { name: "Dar entrada" }).click();
        await expect(receber).toHaveCount(0);
        await page.getByRole("tab", { name: "Compras" }).click();
        await expect(page.getByRole("list", { name: "Compras" })).toContainText("Recebida");

        expect(enviados.map(([caminho]) => caminho)).toEqual([
          "/compras/pedidos",
          "/compras/c9/pedido/envio",
          "/compras/c9/pedido/confirmacao",
          "/compras/c9/recebimentos",
        ]);
        expect(enviados[0]![1]).toMatchObject({
          fornecedorId: "f1",
          venceEm: null,
          itens: [
            { insumoId: "i1", quantidade: 4, medida: "Saco", valorTotalCentavos: null },
            { insumoId: "i2", quantidade: 3, medida: "Fardo", valorTotalCentavos: null },
          ],
        });
        expect(enviados[1]![1]).toEqual({ versao: 1 });
        expect(enviados[3]![1]).toMatchObject({ versao: 1 });
      });
    });
  }
}
