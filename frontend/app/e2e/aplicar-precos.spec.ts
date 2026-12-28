import { type APIRequestContext, expect, test } from "@playwright/test";
import { lerSeed, SENHA } from "./seed";

/** F4-0359, against the real API: the cost goes up, the product shows up in "Lucro por produto", the owner simulates, applies, and it leaves the list. */
const seed = lerSeed();
test.use({ locale: "pt-BR" });
test.skip(!process.env["E2E_API"] || seed === null, "needs the API running, the seed and E2E_API=1");

/** The owner through the API, for what the story takes for granted: the product, its recipe and the purchases. */
async function comoDono(request: APIRequestContext, baseURL: string) {
  const headers = { "X-F4T-Csrf": "1", Origin: baseURL };
  const login = await request.post("/login", { headers, data: { email: "dono@bar-a.test", senha: SENHA } });
  expect(login.ok()).toBe(true);
  const { accessToken } = (await login.json()) as { accessToken: string };
  return async (metodo: "POST" | "PUT", caminho: string, data: unknown) => {
    const r = await request.fetch(caminho, {
      method: metodo,
      headers: { ...headers, Authorization: `Bearer ${accessToken}` },
      data,
    });
    expect(r.ok(), `${metodo} ${caminho}: ${r.status()} ${await r.text()}`).toBe(true);
    return (await r.json().catch(() => null)) as { id: string };
  };
}

test("the cost goes up, the owner applies the simulated price and the product leaves the list", async ({
  page,
  request,
  baseURL,
}, info) => {
  const chamar = await comoDono(request, baseURL!);
  const marca =
    `${info.project.name === "phone-390x844" ? "A" : "B"}${Date.now().toString(36).slice(-5)}`.toUpperCase();
  const nome = `Moqueca ${marca}`;
  const categoria = await chamar("POST", "/cardapio/categorias", { nome: `Moquecas ${marca}` });
  const produto = await chamar("POST", "/cardapio/produtos", {
    codigo: marca,
    nome,
    precoCentavos: 5000,
    categoriaId: categoria.id,
  });
  const peixe = await chamar("POST", "/estoque/insumos", {
    nome: `Peixe ${marca}`,
    categoria: "Peixes",
    unidadeBase: "g",
  });
  const comprar = (valorTotalCentavos: number) =>
    chamar("POST", `/estoque/insumos/${peixe.id}/entradas`, {
      quantidade: 1000,
      valorTotalCentavos,
      motivo: "Doação",
      chave: crypto.randomUUID(),
    });
  await comprar(5000);
  await chamar("PUT", `/estoque/fichas/produtos/${produto.id}`, {
    rendimento: 1,
    versao: 0,
    itens: [{ insumoId: peixe.id, quantidade: 400 }],
  });

  await page.goto("/salao/entrar");
  await page.getByLabel("Usuário ou e-mail").fill("dono@bar-a.test");
  await page.getByLabel("Senha").fill(SENHA);
  await page.getByRole("button", { name: "Entrar" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Comandas" })).toBeVisible();

  // It costs 20,00 and sells at 50,00: 60% stays, above the 30% of the house.
  await page.goto("/salao/cardapio?aba=lucro");
  await page.getByRole("button", { name: /^No alvo/ }).click();
  await expect(page.getByRole("button", { name: `Abrir ${nome}` })).toBeVisible();

  // The next purchase takes the portion to 40,00: only 20% stays.
  await comprar(15_000);
  await page.reload();
  await expect(page.getByRole("button", { name: `Abrir ${nome}` })).toBeVisible();
  await page.getByRole("button", { name: `Simular preço de ${nome}` }).click();
  // 40,00 / 70% = 57,15, up to the ending ,90.
  await expect(page.getByRole("list", { name: "Preços simulados" })).toContainText("57,90");
  await page.getByRole("button", { name: "Aplicar preços" }).click();
  await expect(page.getByRole("list", { name: "Preços que mudam" })).toContainText(nome);
  await page.getByRole("button", { name: "Aplicar preços" }).click();

  await expect(page.getByText("Pronto: 1 preço mudou no cardápio.")).toBeVisible();
  await expect(page.getByRole("button", { name: `Abrir ${nome}` })).toBeHidden();
  await page.getByRole("button", { name: /^No alvo/ }).click();
  await page.getByRole("button", { name: `Abrir ${nome}` }).click();
  await page.getByRole("button", { name: "Ver histórico" }).click();
  await expect(page.getByText(/pelo simulador/)).toBeVisible();
});
