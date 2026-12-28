import { mkdirSync } from "node:fs";
import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, semRolagemLateral } from "./capturas";

/**
 * F4-0356, F4-0358 (the simulator) and F4-0359 (applying its prices): the tab "Lucro por produto" of the menu and the sheet of the target, at the computer, the tablet and the phone, light and dark, with axe. The API is answered inside the browser.
 * `CAPTURAS=1` also keeps the pictures in `.scratch/S-12-gestao-avancada/shots/<ticket>/`.
 */
test.use({ serviceWorkers: "block", locale: "pt-BR", timezoneId: "America/Sao_Paulo", deviceScaleFactor: 2 });

type Produto = components["schemas"]["MargemDoProdutoDto"];
const CASA = { percentual: 30, origem: "casa", categoriaId: null };
const DOS_DRINKS = { percentual: 65, origem: "categoria", categoriaId: "drinks" };
const produto = (
  nome: string,
  categoriaId: string,
  preco: number,
  custo: number | null,
  pesa: [string, number] | null,
  extra: Partial<Produto> = {},
): Produto => {
  const herdado = categoriaId === "drinks" ? DOS_DRINKS : CASA;
  const alvo = extra.alvo ?? herdado;
  const margem = custo === null ? null : Math.round(((preco - custo) / preco) * 1000) / 10;
  return {
    produtoId: nome,
    codigo: nome,
    nome,
    categoriaId,
    situacao: margem === null ? "custo-incompleto" : margem < Number(alvo.percentual) ? "abaixo" : "no-alvo",
    precoCentavos: preco,
    custoCentavos: custo,
    lucroCentavos: custo === null ? null : preco - custo,
    margemPercentual: margem,
    alvo,
    herdado,
    maisPesa: pesa ? { insumoId: pesa[0], nome: pesa[0], custoCentavos: pesa[1] } : null,
    ...extra,
  };
};
const PAINEL: components["schemas"]["PainelDeMargemDto"] = {
  alvoDaCasa: 30,
  produtos: [
    produto("Picanha na chapa", "pratos", 8900, 7120, ["Picanha", 5900]),
    produto("Porção de camarão", "pratos", 6900, 5106, ["Camarão rosa", 4300]),
    produto("Gin tônica", "drinks", 2800, 1260, ["Gin", 890]),
    produto("Chopp 300ml", "bebidas", 1250, 688, ["Barril de chopp 50 L", 688], {
      alvo: { percentual: 60, origem: "produto", categoriaId: null },
    }),
    produto("Caipirinha", "drinks", 2200, 540, ["Cachaça", 260]),
    produto("Batata frita", "pratos", 3200, 980, ["Batata congelada", 640]),
    produto("Água sem gás", "bebidas", 600, null, null),
    produto("Bolinho de bacalhau", "pratos", 4200, null, null, { situacao: "sem-ficha" }),
  ],
  categorias: [
    { id: "bebidas", nome: "Bebidas", categoriaPaiId: null, ativa: true, alvo: CASA, herdado: CASA },
    { id: "drinks", nome: "Drinks", categoriaPaiId: "bebidas", ativa: true, alvo: DOS_DRINKS, herdado: CASA },
    { id: "pratos", nome: "Pratos", categoriaPaiId: null, ativa: true, alvo: CASA, herdado: CASA },
  ],
};
const OPCAO = {
  chave: "estoque.margem-minima",
  tipo: "Inteiro",
  descricao: "",
  camadas: ["sistema", "organizacao", "unidade"],
  exigeVigencia: false,
  padrao: "30",
  valor: "30",
  origem: "sistema",
  travadaPelaOrganizacao: false,
  valorDaOrganizacao: null,
  valorDaUnidade: null,
};

const EFEITO = (qtd: number, antes: [number, number], depois: [number, number], queda: number | null) => ({
  quantidade: qtd,
  antes: resultado(...antes),
  depois: resultado(...depois),
  quedaMaximaPercentual: queda,
});
const resultado = (receita: number, custo: number) => ({
  receitaCentavos: receita,
  custoCentavos: custo,
  lucroCentavos: receita - custo,
  cmvPontosBase: Math.round((custo / receita) * 10_000),
});
const simulado = (nome: string, alvo: number, antes: number, depois: number, custo: number, qtd: number) => ({
  produtoId: nome,
  codigo: nome,
  nome,
  alvoPercentual: alvo,
  precoAntesCentavos: antes,
  precoDepoisCentavos: depois,
  custoCentavos: custo,
  margemAntesPercentual: Math.round((1 - custo / antes) * 1000) / 10,
  margemDepoisPercentual: Math.round((1 - custo / depois) * 1000) / 10,
  quantidade: qtd,
  versao: 1,
  precoDaUnidade: false,
  efeito: qtd === 0 ? null : EFEITO(qtd, [antes * qtd, custo * qtd], [depois * qtd, custo * qtd], 10),
});
/** The prices the server's rule gives for the four products below their target. */
const SIMULACAO: components["schemas"]["SimulacaoDePrecosDto"] = {
  de: "2026-10-29",
  ate: "2026-11-27",
  terminacao: "90",
  terminacaoDaCasa: "90",
  produtos: [
    simulado("Chopp 300ml", 60, 1250, 1790, 688, 940),
    simulado("Gin tônica", 65, 2800, 3690, 1260, 118),
    simulado("Picanha na chapa", 30, 8900, 10_190, 7120, 64),
    simulado("Porção de camarão", 30, 6900, 7390, 5106, 0),
  ],
  total: EFEITO(1122, [2_075_000, 1_251_080], [2_770_180, 1_251_080], 45.7),
  origem: {
    origem: "novo",
    diasImportados: 0,
    incluiLegado: false,
    completo: true,
    motivo: null,
    motivos: [],
    diasEmConflito: [],
  },
};

async function preparar(page: Page, tema: "light" | "dark", viewport: { width: number; height: number }) {
  await page.setViewportSize(viewport);
  await page.clock.setFixedTime(new Date("2026-11-27T18:30:00-03:00"));
  await page.emulateMedia({ colorScheme: tema, reducedMotion: "reduce" });
  await simularApi(page);
  await permitir(page, [
    "comanda:ver",
    "produto:ver",
    "produto:gerenciar",
    "margem:ver",
    "margem:configurar-alvo",
    "margem:simular",
    "cardapio:preco-alterar",
    "organizacao:configurar",
  ]);
  for (const [caminho, json, status = 200] of [
    ["/funcionalidades", { ligadas: ["comandas", "mesas", "caixa", "cardapio", "estoque", "margem"] }],
    ["/cardapio/categorias", []],
    ["/cardapio/produtos/gestao", []],
    ["/cardapio/margem", PAINEL],
    ["/cardapio/margem/simulacao", SIMULACAO],
    ["/configuracoes", [OPCAO]],
    ["/cardapio/margem/precos", { codigo: "limite", recusados: [{ produtoId: "Gin tônica", motivo: "limite" }] }, 403],
  ] as const) {
    await page.route(
      (url) => url.pathname === caminho,
      (route) => route.fulfill({ json, status }),
    );
  }
}

for (const [aparelho, viewport] of [
  ["computador", { width: 1440, height: 900 }],
  ["tablet", { width: 820, height: 1180 }],
  ["celular", { width: 390, height: 844 }],
] as const) {
  for (const tema of ["light", "dark"] as const) {
    test(`lucro por produto, ${aparelho}, ${tema}`, async ({ page }) => {
      test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
      async function conferir(nome: string, ticket = "F4-0356") {
        await semAnimacao(page);
        if (process.env["CAPTURAS"]) {
          const raiz = join(import.meta.dirname, "..", "..", "..");
          const pasta = join(raiz, ".scratch", "S-12-gestao-avancada", "shots", ticket);
          mkdirSync(pasta, { recursive: true });
          await page.screenshot({ path: join(pasta, `${nome}-${aparelho}-${tema}.png`) });
        }

        await semRolagemLateral(page);
        await axe(page);
      }

      await preparar(page, tema, viewport);
      await page.goto("/salao/cardapio?aba=lucro");
      await expect(page.getByRole("heading", { name: "4 produtos dão menos lucro do que deveriam" })).toBeVisible();
      await conferir("lista", "F4-0358");

      await page.getByRole("button", { name: "Simular preço", exact: true }).click();
      await expect(page.getByRole("heading", { name: /a mais de lucro no período/ })).toBeVisible();
      await conferir("simulador", "F4-0358");
      await page.getByRole("button", { name: "Aplicar preços" }).click();
      await expect(page.getByText(/^4 produtos mudam de preço/)).toBeVisible();
      await conferir("aplicar", "F4-0359");
      await page.getByRole("button", { name: "Aplicar preços" }).click();
      await expect(page.getByText("Passa do limite que você pode mudar.")).toBeVisible();
      await conferir("recusado", "F4-0359");
      await page.getByRole("button", { name: "Voltar à simulação" }).click();
      await page.getByText("Mais opções").click();
      await page.getByRole("combobox", { name: "Preço termina em" }).selectOption("99");
      await page.getByRole("combobox", { name: "Quais produtos" }).selectOption("escolher");
      await page.getByRole("checkbox", { name: "Caipirinha" }).check();
      await expect(page.getByRole("list", { name: "Preços simulados" })).toBeVisible();
      await conferir("simulador-opcoes", "F4-0358");
      await page.keyboard.press("Escape");

      await page.getByRole("button", { name: "Mudar alvo de Chopp 300ml" }).click();
      await expect(page.getByRole("textbox", { name: "Margem-alvo (%)" })).toHaveValue("60");
      await expect(page.getByRole("button", { name: "Voltar a seguir o alvo da casa (30%)" })).toBeVisible();
      await conferir("alvo-do-produto");
      await page.getByRole("button", { name: "Cancelar" }).click();

      await page.getByRole("button", { name: "Lucro esperado" }).click();
      await expect(page.getByRole("textbox", { name: "Margem-alvo da casa (%)" })).toHaveValue("30");
      await conferir("alvo-da-casa");
      await page.getByRole("button", { name: "Cancelar" }).click();

      await page.getByRole("button", { name: /Sem custo completo/ }).click();
      await expect(page.getByText("Sem ficha técnica")).toBeVisible();
      await conferir("sem-custo");
    });
  }
}
