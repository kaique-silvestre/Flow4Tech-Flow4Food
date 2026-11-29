import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0168 (acceptance criterion 9 of S-05): the promotion the server applied is visible on the comanda item, in words and with what it took off, on the phones, the tablet and the computer,
 * light and dark. The API is answered inside the browser (no backend). It sets its own viewports, so it runs in one project only.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=mobile&c=12 and #m=web&open=3.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

const shots = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-05-gestao-web-e-telas", "shots", "F4-0168");
const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

const item = (id: string, produtoNome: string, extra: Record<string, unknown> = {}) => ({
  id,
  rodadaId: "r1",
  posicao: 1,
  produtoId: "p1",
  produtoNome,
  precoCentavos: 1250,
  quantidade: 2,
  observacao: null,
  estado: "lancado",
  motivoCancelamento: null,
  canceladoPor: null,
  canceladoEm: null,
  opcoes: [],
  totalCentavos: 2500,
  tipo: "normal",
  motivoDoTipo: null,
  valorDeTabelaCentavos: 2500,
  promocaoId: null,
  promocaoNome: null,
  promocaoCentavos: null,
  ...extra,
});
const itens = [
  item("i1", "Chopp 300ml", {
    observacao: "sem colarinho",
    promocaoId: "promo-1",
    promocaoNome: "Happy hour de quinta com um nome bem comprido",
    promocaoCentavos: 500,
  }),
  item("i2", "Batata frita", { posicao: 2, quantidade: 1, totalCentavos: 1250, valorDeTabelaCentavos: 1250 }),
];

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`promoção no item ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho });

      test("shows the promotion in full on its line, without widening the page, axe strict", async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
        const respostas: Record<string, unknown> = {
          "/sessao/permissoes": {
            permissoes: ["comanda:ver", "comanda:lancar-item", "comanda:cancelar-item", "comanda:alterar-item"],
          },
          "/comandas/c7/itens": { itens, consumoCentavos: 3750 },
          "/comandas/c7/conta": {
            consumoCentavos: 3750,
            descontoCentavos: 500,
            taxaServicoCentavos: 325,
            totalCentavos: 3575,
            pagoCentavos: 0,
            saldoCentavos: 3575,
            taxaServicoRemovida: false,
            taxaServicoPercentual: 10,
            versao: 2,
            estado: "aberta",
          },
        };
        await page.route(
          (url) => url.pathname in respostas,
          (route) => route.fulfill({ json: respostas[new URL(route.request().url()).pathname] }),
        );
        await page.goto("/salao/comanda/c7");

        const conta = page.getByRole("list", { name: "Itens da conta" });
        const comPromocao = conta.getByRole("listitem").filter({ hasText: "Chopp 300ml" });
        const aviso = comPromocao.getByText(/Promoção: Happy hour de quinta/);
        await expect(aviso).toBeVisible();
        await expect(aviso).toContainText(/−R\$\s*5,00/);
        await expect(conta.getByRole("listitem").filter({ hasText: "Batata frita" })).not.toContainText("Promoção");
        // Quantity, product name and price sit on the same first baseline, however tall the promotion makes the row.
        for (const linha of await conta.getByRole("listitem").all()) {
          const bases = await linha.evaluate((li) =>
            [".f4-row-qty", ".f4-row-name", ".f4-row-price"].map((seletor) => {
              const trecho = document.createRange();
              const texto = li.querySelector(seletor)?.firstChild as Node;
              trecho.selectNodeContents(texto);
              return trecho.getClientRects()[0]?.bottom ?? Number.NaN;
            }),
          );
          expect(Math.max(...bases) - Math.min(...bases)).toBeLessThanOrEqual(1);
        }
        // The dot goes wherever the amount goes.
        const topos = await aviso.evaluate((e) => {
          const letras: { letra: string; topo: number }[] = [];
          const andar = document.createTreeWalker(e, NodeFilter.SHOW_TEXT);
          for (let no = andar.nextNode(); no; no = andar.nextNode()) {
            const texto = no.textContent ?? "";
            for (let i = 0; i < texto.length; i++) {
              const trecho = document.createRange();
              trecho.setStart(no, i);
              trecho.setEnd(no, i + 1);
              letras.push({ letra: texto.charAt(i), topo: Math.round(trecho.getBoundingClientRect().top) });
            }
          }

          return [letras.find((l) => l.letra === "·")?.topo, letras.at(-1)?.topo];
        });
        expect(topos[0]).toBe(topos[1]);
        // Nothing of the sentence is cut: it wraps instead of ending in an ellipsis.
        expect(await aviso.evaluate((e) => e.scrollWidth - e.clientWidth)).toBeLessThanOrEqual(0);
        expect(await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(
          0,
        );

        await semAnimacao(page);
        mkdirSync(shots, { recursive: true });
        await page.screenshot({ path: join(shots, `comanda-promocao-${tema}-${tamanho.width}x${tamanho.height}.png`) });
        const resultado = await new AxeBuilder({ page })
          .withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"])
          .analyze();
        expect(
          resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`),
        ).toEqual([]);
      });
    });
  }
}
