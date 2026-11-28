import { mkdirSync } from "node:fs";
import { join } from "node:path";
import AxeBuilder from "@axe-core/playwright";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";

/**
 * F4-0148: clientes at /gestao/clientes on the computer (1440x900), the tablet (820x1180) and the phone (390x844), light and dark. The API is answered inside the browser (no backend); the answers of
 * `/clientes` below stand in for the server only to the extent the screen needs (masking, the duplicate warning, the consent). It sets its own viewports, so it runs in one project only.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=clientes.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

const shots = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-05-gestao-web-e-telas", "shots", "F4-0148");
const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
] as const;

const TUDO = [
  "comanda:ver",
  "cliente:ver",
  "cliente:cadastrar",
  "cliente:editar",
  "cliente:ver-dados-pessoais",
  "cliente:anonimizar",
  "cliente:vincular",
];

const maria = {
  id: "k1",
  nome: "Dona Maria",
  telefone: "31998712204",
  email: "maria.souza@email.com",
  documento: "41287069015",
  dadosMascarados: false,
  consentimento: {
    concedido: true,
    quando: "2026-11-20T12:00:00Z",
    finalidade: "atendimento",
    versaoDoTexto: "1",
    registradoPor: "conta-1",
    revogadoEm: null as string | null,
  },
  estado: "ativo",
  criadoEm: "2026-11-20T12:00:00Z",
};
const rodrigo = {
  ...maria,
  id: "k2",
  nome: "Rodrigo Menezes",
  telefone: "31991183345",
  email: null,
  documento: null,
  consentimento: { ...maria.consentimento, revogadoEm: "2026-11-25T12:00:00Z" },
};
const mascarado = <T extends typeof maria | typeof rodrigo>(c: T) => ({
  ...c,
  telefone: "***-**04",
  email: c.email ? "m***@***" : null,
  documento: c.documento ? "***-**15" : null,
  dadosMascarados: true,
});

async function simularClientes(page: Page, { permissoes = TUDO, mascarar = false, falhar = false } = {}) {
  const lista = [maria, rodrigo].map((c) => (mascarar ? mascarado(c) : c));
  await page.route(
    (url) => url.pathname === "/sessao/permissoes",
    (route) => route.fulfill({ json: { permissoes } }),
  );
  await page.route(
    (url) => url.pathname === "/clientes" || url.pathname.startsWith("/clientes/"),
    (route) => {
      const url = new URL(route.request().url());
      if (falhar) {
        return route.fulfill({ status: 500, body: "" });
      }

      if (route.request().method() === "POST" && url.pathname === "/clientes") {
        return route.fulfill({ status: 409, json: { codigo: "possivel-duplicidade", candidatos: [lista[0]] } });
      }

      if (url.pathname !== "/clientes") {
        const um = lista.find((c) => url.pathname === `/clientes/${c.id}`);
        return um ? route.fulfill({ json: um }) : route.fulfill({ status: 404, json: { codigo: "nao-encontrado" } });
      }

      const busca = url.searchParams.get("busca")?.toLowerCase();
      return route.fulfill({ json: lista.filter((c) => !busca || c.nome.toLowerCase().includes(busca)) });
    },
  );
}

async function axe(page: Page) {
  const resultado = await new AxeBuilder({ page }).withTags(["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"]).analyze();
  expect(resultado.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(" ")).join(" | ")}`)).toEqual([]);
}

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`clientes ${tamanho.width}, ${tema}`, () => {
      test.use({ viewport: tamanho });

      const shoot = async (page: Page, nome: string) => {
        mkdirSync(shots, { recursive: true });
        await page.screenshot({ path: join(shots, `${nome}-${tema}-${tamanho.width}x${tamanho.height}.png`) });
      };

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
      });

      test("lists, searches, opens a record and warns of a duplicate, axe strict", async ({ page }) => {
        await simularClientes(page);
        await page.goto("/gestao/clientes");
        await expect(page.getByRole("link", { name: /Dona Maria/ })).toBeVisible();
        await semAnimacao(page);
        await shoot(page, "lista");
        await axe(page);

        await page.getByRole("searchbox", { name: "Buscar cliente" }).fill("xyz");
        await expect(page.getByText("Nada com “xyz”. Tente o nome ou o telefone.")).toBeVisible();
        await shoot(page, "busca-vazia");
        await page.getByRole("button", { name: "Limpar busca" }).click();

        await page.getByRole("link", { name: /Dona Maria/ }).click();
        const ficha = page.getByRole("dialog", { name: "Dona Maria" });
        await expect(ficha.getByRole("list", { name: "Comandas abertas" })).toBeVisible();
        await shoot(page, "ficha");
        await axe(page);
        await ficha.getByRole("button", { name: "Anonimizar cliente" }).click();
        await ficha.getByRole("button", { name: "Confirmar anonimização" }).scrollIntoViewIfNeeded();
        await shoot(page, "confirmar-anonimizacao");
        await axe(page);
        await page.keyboard.press("Escape");

        await page.getByRole("button", { name: "Novo cliente" }).click();
        const novo = page.getByRole("dialog", { name: "Novo cliente" });
        await novo.getByLabel("Nome", { exact: true }).fill("Maria Souza");
        await novo.getByLabel("Telefone (opcional)").fill("31998712204");
        await novo.getByRole("switch", { name: "O cliente autorizou o uso dos dados" }).click();
        await shoot(page, "novo");
        await novo.getByRole("button", { name: "Cadastrar cliente" }).click();
        await expect(novo.getByRole("list", { name: "Cadastros parecidos" })).toBeVisible();
        await novo.getByRole("button", { name: "Abrir cadastro de Dona Maria" }).scrollIntoViewIfNeeded();
        await shoot(page, "duplicidade");
        await axe(page);
      });

      test("shows masked data without the permission, axe strict", async ({ page }) => {
        await simularClientes(page, { permissoes: ["comanda:ver", "cliente:ver"], mascarar: true });
        await page.goto("/gestao/clientes");
        await expect(page.getByText("Dados pessoais mascarados para o seu perfil.")).toBeVisible();
        await semAnimacao(page);
        await shoot(page, "mascarado-lista");
        await axe(page);

        await page.getByRole("link", { name: /Dona Maria/ }).click();
        await expect(page.getByRole("dialog", { name: "Dona Maria" }).getByText("***-**04")).toBeVisible();
        await shoot(page, "mascarado-ficha");
        await axe(page);
      });

      test("offers to try again when the list fails", async ({ page }) => {
        await simularClientes(page, { falhar: true });
        await page.goto("/gestao/clientes");
        await expect(page.getByRole("button", { name: "Tentar novamente" })).toBeVisible({ timeout: 20_000 });
        await semAnimacao(page);
        await shoot(page, "erro");
        await axe(page);
      });
    });
  }
}
