import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { type Chamada, json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";
import { paraProduto } from "../comandas/cardapio";
import { Picker } from "../comandas/Picker";

afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
});

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

/** The picker rows read each product's add-on groups; these tests have none. */
function renderComQuery(ui: React.ReactElement) {
  stubRede({ "GET /cardapio/produtos/:id/grupos-opcao": json([]) });
  return render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      {ui}
    </QueryClientProvider>,
  );
}

const SEM_PRECO = [...TODAS_AS_PERMISSOES, "produto:ver", "produto:gerenciar"];
const GERE = [...SEM_PRECO, "cardapio:preco-alterar"];
const produto = (id: string, nome: string, categoriaId: string, extra: Record<string, unknown> = {}) => ({
  id,
  categoriaId,
  codigo: id.toUpperCase(),
  nome,
  precoCentavos: 1000,
  moeda: "BRL",
  ativo: true,
  versao: 3,
  indisponivel: false,
  acabouNaUnidade: false,
  semEstoque: false,
  promocao: null,
  precoDaUnidadeCentavos: null,
  precoEfetivoCentavos: 1000,
  ...extra,
});
const categoria = (id: string, nome: string, pai: string | null = null) => ({
  id,
  nome,
  ativa: true,
  versao: 1,
  categoriaPaiId: pai,
});

const base = (extra: Record<string, unknown> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes: GERE }),
  "GET /cardapio/categorias": json([
    categoria("bebidas", "Bebidas"),
    categoria("cervejas", "Cervejas", "bebidas"),
    categoria("comidas", "Comidas"),
  ]),
  "GET /cardapio/produtos/gestao": json([
    produto("agua", "Água", "bebidas"),
    produto("chopp", "Chopp", "cervejas", { versao: 5 }),
    produto("pastel", "Pastel", "comidas", { ativo: false }),
  ]),
  ...extra,
});

describe("menu management screen on the phone", () => {
  beforeEach(() => larguraDaJanela(390));

  it("offers no price button to who cannot change prices", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: SEM_PRECO }) }));
    await renderEm("/salao/cardapio");
    expect(await screen.findByRole("button", { name: "Editar Água" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Preço de Água" })).toBeNull();
  });

  it("lists products by category and subcategory, and searches by name or code", async () => {
    stubRede(base());
    await renderEm("/salao/cardapio");

    const titulos = await screen.findAllByRole("heading", { level: 2 });
    expect(titulos.map((t) => t.textContent)).toEqual(["Bebidas", "Cervejas", "Comidas"]);
    expect(within(screen.getByRole("list", { name: "Cervejas" })).getByText("Chopp")).toBeVisible();
    expect(screen.getByText("Inativo")).toBeVisible();

    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar produto" }), "agua");
    expect(screen.getAllByRole("heading", { level: 2 }).map((t) => t.textContent)).toEqual(["Bebidas"]);

    await userEvent.clear(screen.getByRole("searchbox", { name: "Buscar produto" }));
    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar produto" }), "zzz");
    expect(screen.getByText(/Nada com “zzz”/)).toBeVisible();

    await userEvent.click(screen.getByRole("button", { name: "Limpar filtros" }));
    expect(screen.getByRole("searchbox", { name: "Buscar produto" })).toHaveValue("");
    await userEvent.click(screen.getByRole("button", { name: "Inativos 1" }));
    expect(screen.getAllByRole("heading", { level: 2 }).map((t) => t.textContent)).toEqual(["Comidas"]);
    expect(screen.queryByRole("table")).toBeNull();
  });

  it("shows the tab only to who manages products", async () => {
    // The side menu lists it from 500px; the phone reaches it through "Mais".
    larguraDaJanela(1024);
    stubRede(base());
    await renderEm("/salao/cardapio");
    expect(await screen.findByRole("link", { name: "Cardápio" })).toBeVisible();
  });

  it("has no tab for who lacks produto:gerenciar, and the direct route says no without a reason", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }) }));
    await renderEm("/salao/cardapio");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(screen.queryByRole("link", { name: "Cardápio" })).toBeNull();
  });

  it("shows a bare 403 from the server as no permission", async () => {
    stubRede(base({ "GET /cardapio/produtos/gestao": new Response(null, { status: 403 }) }));
    await renderEm("/salao/cardapio");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });

  it("shows an error with a way to retry, and the empty menu", async () => {
    stubRede(base({ "GET /cardapio/produtos/gestao": new Response("{}", { status: 500 }) }));
    const { unmount } = await renderEm("/salao/cardapio");
    expect(await screen.findByText("Não foi possível carregar o cardápio.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
    unmount();

    stubRede(base({ "GET /cardapio/produtos/gestao": json([]) }));
    await renderEm("/salao/cardapio");
    expect(await screen.findByText(/Nenhum produto no cardápio ainda/)).toBeVisible();
  });

  it("shows skeleton rows while loading", async () => {
    stubRede(base({ "GET /cardapio/produtos/gestao": () => new Promise<Response>(() => undefined) }));
    await renderEm("/salao/cardapio");
    expect(await screen.findByRole("status", { name: "Carregando o cardápio" })).toBeVisible();
  });

  it("marks a product as 'acabou' in one tap: sends the whole product with its version, shows the answer, and makes the waiter's grid stale", async () => {
    const chamadas = stubRede(
      base({
        "PUT /cardapio/produtos/:id": (c: Chamada) =>
          json({
            ...produto("agua", "Água", "bebidas", { versao: 4 }),
            indisponivel: (c.body as { indisponivel: boolean }).indisponivel,
          }),
      }),
    );
    const { queryClient } = await renderEm("/salao/cardapio");
    queryClient.setQueryData(["cardapio", "produtos"], []);

    await userEvent.click(await screen.findByRole("switch", { name: "Acabou: Água" }));

    await waitFor(() =>
      expect(screen.getByRole("switch", { name: "Acabou: Água" })).toHaveAttribute("aria-checked", "true"),
    );
    const escrita = chamadas.find((c) => c.method === "PUT");
    expect(escrita?.path).toBe("/cardapio/produtos/agua");
    expect(escrita?.body).toMatchObject({
      codigo: "AGUA",
      precoCentavos: 1000,
      ativo: true,
      indisponivel: true,
      versao: 3,
      promocao: null,
    });
    expect(within(screen.getByRole("list", { name: "Bebidas" })).getAllByText("Acabou")).toHaveLength(2);
    expect(queryClient.getQueryState(["cardapio", "produtos"])?.isInvalidated).toBe(true);
  });

  it("deactivates a product with the active switch", async () => {
    const chamadas = stubRede(
      base({ "PUT /cardapio/produtos/:id": json(produto("agua", "Água", "bebidas", { ativo: false, versao: 4 })) }),
    );
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("switch", { name: "Ativo: Água" }));

    await waitFor(() =>
      expect(screen.getByRole("switch", { name: "Ativo: Água" })).toHaveAttribute("aria-checked", "false"),
    );
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({ ativo: false, indisponivel: false });
  });

  it("holds the switch while the request is in flight", async () => {
    let soltar: (r: Response) => void = () => undefined;
    stubRede(
      base({
        "PUT /cardapio/produtos/:id": () =>
          new Promise<Response>((r) => {
            soltar = r;
          }),
      }),
    );
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("switch", { name: "Acabou: Água" }));
    expect(screen.getByRole("switch", { name: "Acabou: Água" })).toBeDisabled();
    expect(screen.getByRole("switch", { name: "Acabou: Água" })).toHaveAttribute("aria-busy", "true");
    soltar(json(produto("agua", "Água", "bebidas", { indisponivel: true, versao: 4 })));
    await waitFor(() => expect(screen.getByRole("switch", { name: "Acabou: Água" })).toBeEnabled());
  });

  it("shows the generic denied message on a 403 and leaves the switch as it was", async () => {
    stubRede(base({ "PUT /cardapio/produtos/:id": new Response(null, { status: 403 }) }));
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("switch", { name: "Acabou: Água" }));

    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
    expect(screen.getByRole("switch", { name: "Acabou: Água" })).toHaveAttribute("aria-checked", "false");
  });

  it("on a version conflict says the product changed elsewhere and reloads the list", async () => {
    const chamadas = stubRede(
      base({ "PUT /cardapio/produtos/:id": json({ codigo: "versao-desatualizada" }, { status: 409 }) }),
    );
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("switch", { name: "Acabou: Água" }));

    expect(await screen.findByText(/foi alterado em outro aparelho/)).toBeVisible();
    await waitFor(() =>
      expect(chamadas.filter((c) => c.path === "/cardapio/produtos/gestao").length).toBeGreaterThanOrEqual(2),
    );
  });

  it("says there is no connection when the request cannot be made", async () => {
    stubRede(
      base({
        "PUT /cardapio/produtos/:id": () => {
          throw new TypeError("network");
        },
      }),
    );
    await renderEm("/salao/cardapio");
    await userEvent.click(await screen.findByRole("switch", { name: "Acabou: Água" }));
    expect(await screen.findByText("Sem conexão. Tente de novo.")).toBeVisible();
  });

  it("changes the price and sets a promotion in the sheet", async () => {
    const chamadas = stubRede(
      base({
        "PUT /cardapio/produtos/:id": json(
          produto("agua", "Água", "bebidas", { versao: 4, precoCentavos: 1250, precoEfetivoCentavos: 1250 }),
        ),
      }),
    );
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("button", { name: "Preço de Água" }));
    const folha = await screen.findByRole("dialog", { name: "Preço de Água" });
    const normal = within(folha).getByLabelText("Preço normal");
    expect((normal as HTMLInputElement).value).toMatch(/^R\$\s10,00$/);
    await userEvent.clear(normal);
    await userEvent.type(normal, "1250");
    await userEvent.type(within(folha).getByLabelText("Preço promocional"), "900");
    await userEvent.type(within(folha).getByLabelText("Promoção começa"), "101120261000");
    await userEvent.type(within(folha).getByLabelText("Promoção termina"), "101120262200");
    await userEvent.click(within(folha).getByRole("button", { name: "Salvar preço" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    const corpo = chamadas.find((c) => c.method === "PUT")?.body as {
      precoCentavos: number;
      promocao: { precoCentavos: number; inicio: string; fim: string };
    };
    expect(corpo.precoCentavos).toBe(1250);
    expect(corpo.promocao.precoCentavos).toBe(900);
    expect(corpo.promocao.inicio).toBe(new Date("2026-11-10T10:00").toISOString());
    expect(corpo.promocao.fim).toBe(new Date("2026-11-10T22:00").toISOString());
  });

  it("explains a bad promotion before sending anything", async () => {
    const chamadas = stubRede(base());
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("button", { name: "Preço de Água" }));
    const folha = await screen.findByRole("dialog", { name: "Preço de Água" });
    await userEvent.type(within(folha).getByLabelText("Preço promocional"), "1500");
    await userEvent.click(within(folha).getByRole("button", { name: "Salvar preço" }));

    expect(await within(folha).findByText(/precisa ser menor que o preço normal/)).toBeVisible();
    expect(within(folha).getByText("Informe quando a promoção começa.")).toBeVisible();
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);
  });

  it("shows the generic denied message for a price above the limit, keeps the sheet open, no reason", async () => {
    stubRede(base({ "PUT /cardapio/produtos/:id": new Response(null, { status: 403 }) }));
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("button", { name: "Preço de Água" }));
    const folha = await screen.findByRole("dialog", { name: "Preço de Água" });
    const normal = within(folha).getByLabelText("Preço normal");
    await userEvent.clear(normal);
    await userEvent.type(normal, "9900");
    await userEvent.click(within(folha).getByRole("button", { name: "Salvar preço" }));

    expect(await within(folha).findByRole("alert")).toHaveTextContent("Você não tem permissão para isso.");
    expect(screen.getByRole("dialog", { name: "Preço de Água" })).toBeVisible();
  });

  it("on a 409 in the price sheet keeps what was typed and the message, and the next save uses the fresh version", async () => {
    let gestao = 0;
    const chamadas = stubRede(
      base({
        "GET /cardapio/produtos/gestao": () =>
          json([produto("agua", "Água", "bebidas", { versao: gestao++ === 0 ? 3 : 4 })]),
        "PUT /cardapio/produtos/:id": (c: Chamada) =>
          (c.body as { versao: number }).versao === 3
            ? json({ codigo: "versao-desatualizada" }, { status: 409 })
            : json(produto("agua", "Água", "bebidas", { versao: 5, precoCentavos: 1250, precoEfetivoCentavos: 1250 })),
      }),
    );
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("button", { name: "Preço de Água" }));
    const folha = await screen.findByRole("dialog", { name: "Preço de Água" });
    const normal = within(folha).getByLabelText("Preço normal");
    await userEvent.clear(normal);
    await userEvent.type(normal, "1250");
    await userEvent.click(within(folha).getByRole("button", { name: "Salvar preço" }));

    expect(await within(folha).findByRole("alert")).toHaveTextContent(/foi alterado em outro aparelho/);
    expect((within(folha).getByLabelText("Preço normal") as HTMLInputElement).value).toMatch(/^R\$\s12,50$/);

    await userEvent.click(within(folha).getByRole("button", { name: "Salvar preço" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    const escritas = chamadas.filter((c) => c.method === "PUT").map((c) => (c.body as { versao: number }).versao);
    expect(escritas).toEqual([3, 4]);
  });

  it("warns that a unit price rules over the base price and the promotion", async () => {
    stubRede(
      base({
        "GET /cardapio/produtos/gestao": json([
          produto("agua", "Água", "bebidas", { precoDaUnidadeCentavos: 1100, precoEfetivoCentavos: 1100 }),
        ]),
      }),
    );
    await renderEm("/salao/cardapio");
    await userEvent.click(await screen.findByRole("button", { name: "Preço de Água" }));
    expect(await screen.findByText(/Esta unidade tem preço próprio de R\$\s11,00/)).toBeVisible();
  });
});

describe("menu management screen from 500px: indicators, table and product window", () => {
  const varios = Array.from({ length: 12 }, (_, i) =>
    produto(`p${String(i + 1).padStart(2, "0")}`, `Item ${String(i + 1).padStart(2, "0")}`, "comidas", {
      precoCentavos: 2000 - i,
      precoEfetivoCentavos: 2000 - i,
    }),
  );
  const linhas = () =>
    within(screen.getByRole("table", { name: "Produtos" }))
      .getAllByRole("row")
      .slice(1);
  const nomes = () => linhas().map((l) => within(l).getByRole("button", { name: /^Abrir / }).textContent);
  const indicador = (rotulo: string) =>
    within(screen.getByRole("region", { name: "Resumo" })).getByText(rotulo).parentElement as HTMLElement;

  it("shows the indicators and one table with category, price in force and situation", async () => {
    stubRede(
      base({
        "GET /cardapio/produtos/gestao": json([
          produto("agua", "Água", "bebidas", {
            precoEfetivoCentavos: 800,
            promocao: { precoCentavos: 800, inicio: "2020-01-01T00:00:00Z", fim: "2099-01-01T00:00:00Z" },
          }),
          produto("chopp", "Chopp", "cervejas", { indisponivel: true }),
          produto("pastel", "Pastel", "comidas", { ativo: false, indisponivel: true }),
          produto("suco", "Suco", "sumiu", {
            precoDaUnidadeCentavos: 1100,
            precoEfetivoCentavos: 1100,
            promocao: { precoCentavos: 900, inicio: "2020-01-01T00:00:00Z", fim: "2099-01-01T00:00:00Z" },
          }),
        ]),
      }),
    );
    await renderEm("/salao/cardapio");

    expect(await screen.findByRole("table", { name: "Produtos" })).toBeVisible();
    expect(indicador("Produtos ativos")).toHaveTextContent("3");
    expect(indicador("Produtos ativos")).toHaveTextContent("1 inativo");
    expect(indicador("Acabou agora")).toHaveTextContent("1");
    expect(indicador("Em promoção agora")).toHaveTextContent("1");

    const [agua, chopp, pastel, suco] = linhas() as [HTMLElement, HTMLElement, HTMLElement, HTMLElement];
    expect(agua).toHaveTextContent(/R\$\s8,00Preço normal R\$\s10,00 Promoção/);
    expect(agua).toHaveTextContent("Disponível");
    expect(chopp).toHaveTextContent("CervejasBebidas");
    expect(within(chopp).getByRole("button", { name: "Voltou: Chopp" })).toBeVisible();
    expect(pastel).toHaveTextContent("Inativo");
    expect(within(pastel).getByRole("button", { name: "Voltou: Pastel" })).toBeVisible();
    expect(suco).toHaveTextContent("Sem categoria");
    expect(suco).toHaveTextContent("Preço da unidade");
    expect(suco.querySelector("s")).toBeNull();
    expect(screen.queryByRole("switch")).toBeNull();
    expect(screen.queryByRole("link", { name: "Importar por planilha" })).toBeNull();
  });

  it("shows 'Sem estoque' apart from the manual 'acabou', which stays the person's to mark", async () => {
    stubRede(
      base({ "GET /cardapio/produtos/gestao": json([produto("agua", "Água", "bebidas", { semEstoque: true })]) }),
    );
    await renderEm("/salao/cardapio");

    await screen.findByRole("table", { name: "Produtos" });
    const [agua] = linhas() as [HTMLElement];
    expect(agua).toHaveTextContent("Sem estoque");
    expect(within(agua).getByRole("button", { name: "Acabou: Água" })).toBeVisible();
  });

  it("filters by search, status and category, orders, and clears the filters when nothing is left", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: [...GERE, "cardapio:importar"] }) }));
    await renderEm("/salao/cardapio");
    expect(await screen.findByRole("link", { name: "Importar por planilha" })).toBeVisible();
    await waitFor(() => expect(nomes()).toEqual(["Água", "Chopp", "Pastel"]));

    // A category brings its subcategories.
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Categoria" }), "Tudo de Bebidas");
    expect(nomes()).toEqual(["Água", "Chopp"]);
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Categoria" }), "Todas as categorias");

    await userEvent.click(screen.getByRole("button", { name: "Inativos 1" }));
    expect(nomes()).toEqual(["Pastel"]);
    await userEvent.click(screen.getByRole("button", { name: "Todos 3" }));

    await userEvent.type(screen.getByRole("searchbox", { name: "Buscar produto" }), "zzz");
    expect(screen.getByText(/Nada com “zzz”/)).toBeVisible();
    expect(screen.queryByRole("table")).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Limpar filtros" }));
    expect(nomes()).toEqual(["Água", "Chopp", "Pastel"]);

    await userEvent.click(screen.getByRole("button", { name: "Acabou 0" }));
    expect(screen.getByText("Mude a busca ou os filtros.")).toBeVisible();
  });

  it("paginates on the client and goes back to the first page when the question changes", async () => {
    stubRede(base({ "GET /cardapio/produtos/gestao": json(varios) }));
    await renderEm("/salao/cardapio");

    expect(await screen.findByText("Mostrando 1 a 10 de 12")).toBeVisible();
    expect(linhas()).toHaveLength(10);
    await userEvent.click(screen.getByRole("button", { name: "Próxima" }));
    expect(nomes()).toEqual(["Item 11", "Item 12"]);

    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Ordenar" }), "Ordem: preço");
    expect(screen.getByText("Mostrando 1 a 10 de 12")).toBeVisible();
    expect(nomes()[0]).toBe("Item 12");
    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Ordenar" }), "Ordem: código");
    expect(nomes()[0]).toBe("Item 01");

    await userEvent.selectOptions(screen.getByRole("combobox", { name: "Por página" }), "25");
    expect(linhas()).toHaveLength(12);
  });

  it("marks 'acabou' and takes it back from the row, and says a refusal on that row", async () => {
    let recusar = false;
    const chamadas = stubRede(
      base({
        "PUT /cardapio/produtos/:id": (c: Chamada) =>
          recusar
            ? new Response(null, { status: 403 })
            : json(
                produto("agua", "Água", "bebidas", {
                  versao: 4,
                  indisponivel: (c.body as { indisponivel: boolean }).indisponivel,
                }),
              ),
      }),
    );
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("button", { name: "Acabou: Água" }));
    const voltou = await screen.findByRole("button", { name: "Voltou: Água" });
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({ indisponivel: true, versao: 3 });
    expect(screen.queryByRole("dialog")).toBeNull();

    recusar = true;
    await userEvent.click(voltou);
    expect(await within(linhas()[0] as HTMLElement).findByRole("alert")).toHaveTextContent(
      "Você não tem permissão para isso.",
    );
    expect(screen.getByRole("button", { name: "Voltou: Água" })).toBeEnabled();
  });

  it("brings back a product the kitchen marked as run out in this unit, without touching the rest of it", async () => {
    const chamadas = stubRede(
      base({
        "GET /cardapio/produtos/gestao": json([produto("agua", "Água", "bebidas", { acabouNaUnidade: true })]),
        "PUT /cardapio/produtos/:id/acabou": json(produto("agua", "Água", "bebidas")),
      }),
    );
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("button", { name: "Voltou: Água" }));
    expect(await screen.findByRole("button", { name: "Acabou: Água" })).toBeVisible();
    expect(chamadas.filter((c) => c.method === "PUT").map((c) => [c.path, c.body])).toEqual([
      ["/cardapio/produtos/agua/acabou", { acabou: false }],
    ]);
  });

  it("opens the product window from the row, deactivates it there and saves the price with the new version", async () => {
    const chamadas = stubRede(
      base({
        "PUT /cardapio/produtos/:id": (c: Chamada) => {
          const corpo = c.body as { ativo: boolean; precoCentavos: number; versao: number };
          return json(
            produto("agua", "Água", "bebidas", {
              ativo: corpo.ativo,
              precoCentavos: corpo.precoCentavos,
              precoEfetivoCentavos: corpo.precoCentavos,
              versao: corpo.versao + 1,
            }),
          );
        },
      }),
    );
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("button", { name: "Abrir Água" }));
    let janela = await screen.findByRole("dialog", { name: "Água" });
    expect(janela).toHaveAccessibleDescription("Bebidas · cód. AGUA · Disponível");
    expect(janela).toHaveAttribute("data-size", "ficha");
    await userEvent.click(within(janela).getByRole("switch", { name: "Ativo: Água" }));
    await waitFor(() => expect(janela).toHaveAccessibleDescription("Bebidas · cód. AGUA · Inativo"));

    const normal = within(janela).getByLabelText("Preço normal");
    await userEvent.clear(normal);
    await userEvent.type(normal, "1250");
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.filter((c) => c.method === "PUT").map((c) => c.body)).toMatchObject([
      { ativo: false, precoCentavos: 1000, versao: 3 },
      { ativo: false, precoCentavos: 1250, versao: 4 },
    ]);

    // The keyboard opens the same window from the row, and "Fechar" closes it.
    (linhas()[0] as HTMLElement).focus();
    await userEvent.keyboard("{Enter}");
    janela = await screen.findByRole("dialog", { name: "Água" });
    await userEvent.click(within(janela).getByRole("button", { name: "Fechar" }));
    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
  });

  const mudou = (id: string, extra: Record<string, unknown>) => ({
    id,
    em: "2026-12-27T17:30:00Z",
    quem: "Bia",
    tipo: "normal",
    deCentavos: 1000,
    paraCentavos: 1200,
    inicio: null,
    fim: null,
    origem: "cadastro",
    ...extra,
  });
  const abrirHistorico = async () => {
    await renderEm("/salao/cardapio");
    await userEvent.click(await screen.findByRole("button", { name: "Abrir Água" }));
    const janela = await screen.findByRole("dialog", { name: "Água" });
    const secao = within(within(janela).getByRole("region", { name: "Histórico de preços" }));
    await userEvent.click(secao.getByRole("button", { name: "Ver histórico" }));
    return { janela, secao };
  };

  it("shows who changed the price, when and how much, only when asked for", async () => {
    const periodo = { inicio: "2027-01-01T21:00:00Z", fim: "2027-01-02T01:00:00Z" };
    const chamadas = stubRede(
      base({
        "GET /cardapio/produtos/:id/historico-de-precos": json([
          mudou("e", { tipo: "unidade", deCentavos: 1300, paraCentavos: null }),
          mudou("d", { tipo: "unidade", deCentavos: null, paraCentavos: 1300, quem: null }),
          mudou("c", { tipo: "promocao", deCentavos: 800, paraCentavos: 800, ...periodo }),
          mudou("b", { origem: "planilha" }),
        ]),
      }),
    );
    const leituras = () => chamadas.filter((c) => c.path.endsWith("/historico-de-precos")).length;
    await renderEm("/salao/cardapio").then((r) => r.unmount());
    expect(leituras()).toBe(0);

    const { janela, secao } = await abrirHistorico();
    const lista = await secao.findByRole("list", { name: "Mudanças de preço" });
    expect(leituras()).toBe(1);
    const textos = within(lista)
      .getAllByRole("listitem")
      .map((l) => l.textContent?.replace(/\s/g, " "));
    expect(textos[0]).toContain("Preço desta unidade: saiu, era R$ 13,00");
    expect(textos[1]).toContain("Preço desta unidade: passou a R$ 13,00");
    expect(textos[1]).not.toContain("null");
    expect(textos[2]).toContain("Promoção: R$ 8,00, novo período");
    expect(textos[2]).toContain("vale de ");
    expect(textos[3]).toMatch(/Preço normal: de R\$ 10,00 para R\$ 12,00.*Bia · por planilha/);

    await userEvent.click(secao.getByRole("button", { name: "Esconder" }));
    expect(secao.queryByRole("list")).toBeNull();
  });

  it("says when the price never changed", async () => {
    stubRede(base({ "GET /cardapio/produtos/:id/historico-de-precos": json([]) }));
    const vazio = await abrirHistorico();
    expect(await vazio.secao.findByText("O preço ainda não mudou.")).toBeVisible();
  });

  it("says when the history could not be read", async () => {
    stubRede(base({ "GET /cardapio/produtos/:id/historico-de-precos": new Response(null, { status: 500 }) }));
    const { secao } = await abrirHistorico();
    expect(await secao.findByText("Não foi possível carregar o histórico.")).toBeVisible();
  });

  it("says in the window why the switch was refused, with the category path of a subcategory", async () => {
    stubRede(base({ "PUT /cardapio/produtos/:id": new Response(null, { status: 403 }) }));
    await renderEm("/salao/cardapio");

    await userEvent.click(await screen.findByRole("button", { name: "Abrir Chopp" }));
    const janela = await screen.findByRole("dialog", { name: "Chopp" });
    expect(janela).toHaveAccessibleDescription("Bebidas › Cervejas · cód. CHOPP · Disponível");
    await userEvent.click(within(janela).getByRole("switch", { name: "Ativo: Chopp" }));
    expect(await within(janela).findByRole("alert")).toHaveTextContent("Você não tem permissão para isso.");
  });

  it("shows the recipes import link only with cardapio:ficha-importar", async () => {
    stubRede(base());
    const sem = await renderEm("/salao/cardapio");
    await screen.findByRole("table", { name: "Produtos" });
    expect(screen.queryByRole("link", { name: "Importar fichas técnicas" })).toBeNull();
    sem.unmount();

    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: [...GERE, "cardapio:ficha-importar"] }) }));
    await renderEm("/salao/cardapio");
    expect(await screen.findByRole("link", { name: "Importar fichas técnicas" })).toHaveAttribute(
      "href",
      "/salao/cardapio/importar-fichas",
    );
  });

  it("offers the import once, inside the empty state, when there is no product", async () => {
    stubRede(
      base({
        "GET /sessao/permissoes": json({ permissoes: [...GERE, "cardapio:importar"] }),
        "GET /cardapio/produtos/gestao": json([]),
      }),
    );
    await renderEm("/salao/cardapio");

    expect(await screen.findByRole("heading", { name: "Nenhum produto no cardápio ainda" })).toBeVisible();
    expect(screen.getAllByRole("link", { name: "Importar por planilha" })).toHaveLength(1);
    expect(screen.queryByRole("region", { name: "Resumo" })).toBeNull();
  });
});

describe("menu functions (F4-0192)", () => {
  const novos = (chamadas: Chamada[]) => chamadas.filter((c) => c.method === "POST" && c.path === "/cardapio/produtos");

  it("creates a product, and says on the code field that it is taken", async () => {
    let tentativa = 0;
    const chamadas = stubRede(
      base({
        "POST /cardapio/produtos": () =>
          tentativa++ === 0
            ? json({ codigo: "em-uso" }, { status: 409 })
            : json(produto("suco", "Suco", "comidas"), { status: 201 }),
      }),
    );
    await renderEm("/salao/cardapio");
    await userEvent.click(await screen.findByRole("button", { name: "Novo produto" }));
    const janela = await screen.findByRole("dialog", { name: "Novo produto" });

    await userEvent.click(within(janela).getByRole("button", { name: "Criar produto" }));
    expect(within(janela).getByText("Informe o nome do produto.")).toBeVisible();
    expect(novos(chamadas)).toHaveLength(0);

    await userEvent.type(within(janela).getByLabelText("Nome"), "Suco");
    await userEvent.type(within(janela).getByLabelText("Código curto"), "suco");
    await userEvent.selectOptions(within(janela).getByLabelText("Categoria"), "Comidas");
    await userEvent.type(within(janela).getByLabelText("Preço normal"), "900");
    await userEvent.click(within(janela).getByRole("button", { name: "Criar produto" }));
    expect(await within(janela).findByText("Este código já é de outro produto.")).toBeVisible();
    await userEvent.click(within(janela).getByRole("button", { name: "Criar produto" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(novos(chamadas).at(-1)?.body).toEqual({
      nome: "Suco",
      codigo: "suco",
      categoriaId: "comidas",
      precoCentavos: 900,
      ativo: true,
      indisponivel: false,
      promocao: null,
    });
    expect(screen.getByRole("button", { name: "Abrir Suco" })).toBeVisible();
  });

  const abrirAgua = async () => {
    await userEvent.click(await screen.findByRole("button", { name: "Abrir Água" }));
    return screen.findByRole("dialog", { name: "Água" });
  };

  it("changes name and category without touching the price or the promotion", async () => {
    const promocao = { precoCentavos: 800, inicio: "2020-01-01T00:00:30Z", fim: "2099-01-01T00:00:30Z" };
    const chamadas = stubRede(
      base({
        "GET /cardapio/produtos/gestao": json([produto("agua", "Água", "bebidas", { promocao })]),
        "PUT /cardapio/produtos/:id": json(produto("agua", "Água com gás", "comidas", { promocao, versao: 4 })),
      }),
    );
    await renderEm("/salao/cardapio");
    const janela = await abrirAgua();
    const nome = within(janela).getByLabelText("Nome");
    await userEvent.clear(nome);
    await userEvent.type(nome, "Água com gás");
    await userEvent.selectOptions(within(janela).getByLabelText("Categoria"), "Comidas");
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({
      nome: "Água com gás",
      categoriaId: "comidas",
      precoCentavos: 1000,
      promocao,
    });
  });

  it("sets and removes the price of the active unit", async () => {
    const chamadas = stubRede(
      base({
        "PUT /cardapio/produtos/:id/preco-unidade": json(
          produto("agua", "Água", "bebidas", { precoDaUnidadeCentavos: 1100, precoEfetivoCentavos: 1100 }),
        ),
        "DELETE /cardapio/produtos/:id/preco-unidade": json(produto("agua", "Água", "bebidas")),
      }),
    );
    await renderEm("/salao/cardapio");
    const janela = await abrirAgua();
    expect(within(janela).queryByRole("button", { name: "Remover da unidade" })).toBeNull();
    await userEvent.type(within(janela).getByLabelText("Preço nesta unidade"), "1100");
    await userEvent.click(within(janela).getByRole("button", { name: "Definir na unidade" }));

    await userEvent.click(await within(janela).findByRole("button", { name: "Remover da unidade" }));
    await waitFor(() => expect(within(janela).queryByRole("button", { name: "Remover da unidade" })).toBeNull());
    expect(chamadas.filter((c) => c.path.endsWith("/preco-unidade")).map((c) => [c.method, c.body])).toEqual([
      ["PUT", { precoCentavos: 1100 }],
      ["DELETE", undefined],
    ]);
    expect(within(janela).getByLabelText("Preço nesta unidade")).toHaveValue("");
  });

  const grupo = (id: string, nome: string, extra: Record<string, unknown> = {}) => ({
    id,
    nome,
    minimo: 0,
    maximo: 1,
    obrigatorio: false,
    ativo: true,
    versao: 2,
    opcoes: [{ id: `${id}-1`, nome: "Limão", precoCentavos: 0, ativa: true }],
    ...extra,
  });

  const abrirOpcoes = async () => {
    const janela = await abrirAgua();
    await userEvent.click(within(janela).getByRole("tab", { name: "Opções" }));
    return janela;
  };

  it("keeps the options ticked and not saved while the other tab is on screen", async () => {
    stubRede(
      base({
        "GET /cardapio/grupos-opcao": json([grupo("gelo", "Gelo")]),
        "GET /cardapio/produtos/:id/grupos-opcao": json([]),
      }),
    );
    await renderEm("/salao/cardapio");
    const janela = await abrirOpcoes();
    await userEvent.click(await within(janela).findByRole("checkbox", { name: "Gelo" }));

    await userEvent.click(within(janela).getByRole("tab", { name: "Produto" }));
    await userEvent.click(within(janela).getByRole("tab", { name: "Opções" }));

    expect(within(janela).getByRole("checkbox", { name: "Gelo" })).toBeChecked();
  });

  it("links option groups to the product", async () => {
    const chamadas = stubRede(
      base({
        "GET /cardapio/grupos-opcao": json([grupo("gelo", "Gelo"), grupo("fruta", "Fruta")]),
        "GET /cardapio/produtos/:id/grupos-opcao": json([grupo("gelo", "Gelo")]),
        "PUT /cardapio/produtos/:id/grupos-opcao": json([grupo("gelo", "Gelo"), grupo("fruta", "Fruta")]),
      }),
    );
    await renderEm("/salao/cardapio");
    const janela = await abrirOpcoes();

    expect(await within(janela).findByRole("checkbox", { name: "Gelo" })).toBeChecked();
    expect(within(janela).getByRole("button", { name: "Salvar opções do produto" })).toBeDisabled();
    await userEvent.click(within(janela).getByRole("checkbox", { name: "Fruta" }));
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar opções do produto" }));

    expect(await within(janela).findByText("Opções salvas.")).toBeVisible();
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ grupoIds: ["gelo", "fruta"] });
  });

  it("edits a group: refuses a minimum above the maximum, then sends every option with the version", async () => {
    const chamadas = stubRede(
      base({
        "GET /cardapio/grupos-opcao": json([grupo("gelo", "Gelo")]),
        "GET /cardapio/produtos/:id/grupos-opcao": json([]),
        "PUT /cardapio/grupos-opcao/:id": json(grupo("gelo", "Gelo", { versao: 3 })),
      }),
    );
    await renderEm("/salao/cardapio");
    const janela = await abrirOpcoes();
    await userEvent.click(await within(janela).findByRole("button", { name: "Editar grupo Gelo" }));
    const editor = await screen.findByRole("dialog", { name: "Editar grupo de opções" });

    const minimo = within(editor).getByLabelText("Mínimo");
    await userEvent.clear(minimo);
    await userEvent.type(minimo, "2");
    await userEvent.click(within(editor).getByRole("button", { name: "Salvar grupo" }));
    expect(within(editor).getByRole("alert")).toHaveTextContent("O mínimo não pode passar do máximo.");
    await userEvent.clear(minimo);
    await userEvent.type(minimo, "1");

    await userEvent.click(within(editor).getByRole("button", { name: "Adicionar opção" }));
    await userEvent.type(within(editor).getByLabelText("Nome da opção 2"), "Laranja");
    await userEvent.type(within(editor).getByLabelText("Preço adicional da opção 2"), "150");
    await userEvent.click(within(editor).getByRole("checkbox", { name: "Opção 1 ativa" }));
    await userEvent.click(within(editor).getByRole("button", { name: "Salvar grupo" }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: "Editar grupo de opções" })).toBeNull());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      nome: "Gelo",
      minimo: 1,
      maximo: 1,
      ativo: true,
      versao: 2,
      opcoes: [
        { id: "gelo-1", nome: "Limão", precoCentavos: 0, ativa: false },
        { id: null, nome: "Laranja", precoCentavos: 150, ativa: true },
      ],
    });
  });

  it("shows no price control on an existing product to who cannot change prices, and keeps the price on a new one", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: SEM_PRECO }) }));
    await renderEm("/salao/cardapio");
    const janela = await abrirAgua();
    expect(within(janela).getByLabelText("Nome")).toBeVisible();
    expect(within(janela).queryByLabelText("Preço normal")).toBeNull();
    expect(within(janela).queryByLabelText("Preço promocional")).toBeNull();
    expect(within(janela).queryByLabelText("Preço nesta unidade")).toBeNull();
    await userEvent.click(within(janela).getByRole("button", { name: "Cancelar" }));

    await userEvent.click(await screen.findByRole("button", { name: "Novo produto" }));
    const nova = await screen.findByRole("dialog", { name: "Novo produto" });
    expect(within(nova).getByLabelText("Preço normal")).toBeVisible();
  });

  it("reads the product's links again after a group is saved: a reactivated group comes back ticked", async () => {
    let ativo = false;
    stubRede(
      base({
        "GET /cardapio/grupos-opcao": json([grupo("gelo", "Gelo", { ativo: false })]),
        "GET /cardapio/produtos/:id/grupos-opcao": () => json(ativo ? [grupo("gelo", "Gelo")] : []),
        "PUT /cardapio/grupos-opcao/:id": () => {
          ativo = true;
          return json(grupo("gelo", "Gelo", { versao: 3 }));
        },
      }),
    );
    await renderEm("/salao/cardapio");
    const janela = await abrirOpcoes();
    await userEvent.click(await within(janela).findByRole("button", { name: "Editar grupo Gelo" }));
    const editor = await screen.findByRole("dialog", { name: "Editar grupo de opções" });
    await userEvent.click(within(editor).getByRole("switch", { name: "Grupo ativo" }));
    await userEvent.click(within(editor).getByRole("button", { name: "Salvar grupo" }));

    await waitFor(() => expect(within(janela).getByRole("checkbox", { name: "Gelo" })).toBeChecked());
  });

  it("hides the options tab from who cannot read the menu", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "produto:gerenciar"] }) }));
    await renderEm("/salao/cardapio");
    const janela = await abrirAgua();
    expect(within(janela).queryByRole("tab", { name: "Opções" })).toBeNull();
  });

  it("lists the categories in two levels and creates a subcategory", async () => {
    const chamadas = stubRede(
      base({ "POST /cardapio/categorias": json(categoria("sucos", "Sucos", "bebidas"), { status: 201 }) }),
    );
    await renderEm("/salao/cardapio");
    await userEvent.click(await screen.findByRole("tab", { name: "Categorias" }));

    const tabela = await screen.findByRole("table", { name: "Categorias" });
    const linhas = within(tabela).getAllByRole("row").slice(1);
    const celulas = linhas.map((l) => within(l).getAllByRole("cell"));
    expect(celulas.map((c) => c[0]?.textContent)).toEqual(["Bebidas", "Cervejas", "Comidas"]);
    expect(celulas[0]?.[1]).toHaveTextContent("2");

    await userEvent.click(screen.getByRole("button", { name: "Nova subcategoria em Bebidas" }));
    const folha = await screen.findByRole("dialog", { name: "Nova subcategoria" });
    await userEvent.type(within(folha).getByLabelText("Nome"), "Sucos");
    await userEvent.click(within(folha).getByRole("button", { name: "Criar" }));

    await waitFor(() => expect(screen.queryByRole("dialog")).toBeNull());
    expect(chamadas.find((c) => c.method === "POST" && c.path === "/cardapio/categorias")?.body).toEqual({
      nome: "Sucos",
      categoriaPaiId: "bebidas",
    });
    expect(within(tabela).getByText("Sucos")).toBeVisible();
  });

  it.each([
    ["Renomear", "Renomear categoria", "Salvar"],
    ["Desativar", "Desativar Comidas", "Desativar"],
  ])("%s a category after a 409 sends the version read again", async (botao, titulo, confirmar) => {
    let versao = 1;
    const chamadas = stubRede(
      base({
        "GET /cardapio/categorias": () => json([{ ...categoria("comidas", "Comidas"), versao }]),
        "PUT /cardapio/categorias/:id": (c: Chamada) => {
          if (versao === 1) {
            versao = 7;
            return new Response("{}", { status: 409 });
          }

          return json({ ...categoria("comidas", "Comidas"), ...(c.body as object), versao: 8 });
        },
      }),
    );
    await renderEm("/salao/cardapio?aba=categorias");
    await userEvent.click(await screen.findByRole("button", { name: `${botao} Comidas` }));
    const folha = await screen.findByRole("dialog", { name: titulo });
    await userEvent.click(within(folha).getByRole("button", { name: confirmar }));
    await within(folha).findByText(/mudaram em outro aparelho/);
    await waitFor(() => expect(chamadas.filter((c) => c.path === "/cardapio/categorias")).toHaveLength(2));

    await userEvent.click(within(folha).getByRole("button", { name: confirmar }));

    await waitFor(() => expect(screen.queryByRole("dialog", { name: titulo })).toBeNull());
    expect(chamadas.filter((c) => c.method === "PUT").map((c) => (c.body as { versao: number }).versao)).toEqual([
      1, 7,
    ]);
  });

  it("deactivates a category after saying what that does, and activates it again", async () => {
    const chamadas = stubRede(
      base({
        "PUT /cardapio/categorias/:id": (c: Chamada) =>
          json({ ...categoria("comidas", "Comidas"), ...(c.body as object), versao: 2 }),
      }),
    );
    await renderEm("/salao/cardapio?aba=categorias");

    await userEvent.click(await screen.findByRole("button", { name: "Desativar Comidas" }));
    const folha = await screen.findByRole("dialog", { name: "Desativar Comidas" });
    expect(folha).toHaveAccessibleDescription(/continuam na busca/);
    await userEvent.click(within(folha).getByRole("button", { name: "Desativar" }));
    await userEvent.click(await screen.findByRole("button", { name: "Ativar Comidas" }));

    await waitFor(() => expect(screen.getByRole("button", { name: "Desativar Comidas" })).toBeVisible());
    expect(chamadas.filter((c) => c.method === "PUT").map((c) => c.body)).toEqual([
      { nome: "Comidas", ativa: false, versao: 1, categoriaPaiId: null },
      { nome: "Comidas", ativa: true, versao: 2, categoriaPaiId: null },
    ]);
  });
});

describe("waiter's product grid", () => {
  it("does not offer what the stock cannot make", () => {
    expect(paraProduto({ id: "a", semEstoque: true, indisponivel: false }).indisponivel).toBe(true);
  });

  it("reads the effective price, not the base one, and the 'acabou' flag", () => {
    const p = paraProduto({
      id: "a",
      categoriaId: "c",
      codigo: "A",
      nome: "Água",
      precoCentavos: 1000,
      precoEfetivoCentavos: 800,
      indisponivel: true,
    });
    expect(p.precoCentavos).toBe(800);
    expect(p.indisponivel).toBe(true);
  });

  it("shows the effective price in the row", async () => {
    await renderComQuery(
      <Picker
        produtos={[
          paraProduto({
            id: "a",
            categoriaId: "c",
            codigo: "A",
            nome: "Água",
            precoCentavos: 1000,
            precoEfetivoCentavos: 800,
          }),
        ]}
        frequentes={[]}
        categorias={[{ id: "c", nome: "Bebidas" }]}
        quantidades={new Map()}
        onAdicionar={() => undefined}
        onOpcoes={() => undefined}
        carregando={false}
        erro={false}
        onTentarDeNovo={() => undefined}
      />,
    );
    await userEvent.click(screen.getByRole("tab", { name: "Bebidas" }));
    expect(screen.getByText(/R\$\s8,00/)).toBeVisible();
    expect(screen.queryByText(/R\$\s10,00/)).toBeNull();
  });

  const noop = () => undefined;
  const grade = (produtos: { id: string; nome: string; indisponivel?: boolean }[]) => (
    <Picker
      produtos={produtos.map((p) => ({ categoriaId: "c", codigo: p.id.toUpperCase(), precoCentavos: 500, ...p }))}
      frequentes={[]}
      categorias={[{ id: "c", nome: "Bebidas" }]}
      quantidades={new Map()}
      onAdicionar={noop}
      onOpcoes={noop}
      carregando={false}
      erro={false}
      onTentarDeNovo={noop}
    />
  );

  it("marks a product that ran out in words and offers no add for it", async () => {
    await renderComQuery(
      grade([
        { id: "a", nome: "Água" },
        { id: "c", nome: "Chopp", indisponivel: true },
      ]),
    );
    await userEvent.click(screen.getByRole("tab", { name: "Bebidas" }));

    expect(screen.getByRole("button", { name: "Adicionar Água" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Adicionar Chopp" })).toBeNull();
    expect(screen.getByText("Acabou")).toBeVisible();
  });
});
