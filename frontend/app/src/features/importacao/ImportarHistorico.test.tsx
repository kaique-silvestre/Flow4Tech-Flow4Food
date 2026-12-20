import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const TELA = "/gestao/relatorios/importar-historico";
const ROTA = "/relatorios/historico-legado/importacao";
const ID = "0197e2e0-0000-7000-8000-000000000042";

const modelo = {
  colunas: ["dia", "tipo", "nome", "quantidade", "valor"],
  formatos: ["csv", "xlsx"],
  exemploCsv: "dia;tipo;nome;quantidade;valor\n15/11/2025;dia;;40;3450,00",
  linhasMaximas: 2000,
  bytesMaximos: 1048576,
};
const resumo = { criados: 4, atualizados: 0, semMudanca: 0, totalCentavos: 345000 };
const valida = {
  valida: true,
  erros: [],
  itens: [
    { linha: 2, chave: "15/11/2025", acao: "criar" },
    { linha: 3, chave: "15/11/2025 · Chopp", acao: "criar" },
    { linha: 4, chave: "15/11/2025 · Pix", acao: "criar" },
    { linha: 5, chave: "16/11/2025", acao: "criar" },
  ],
  resumo,
};
const base = (extra: Record<string, ReturnType<typeof json>> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "relatorio:importar-historico"] }),
  [`GET ${ROTA}/modelo`]: json(modelo),
  "GET /relatorios/historico-legado/importacoes": json({ importacoes: [] }),
  ...extra,
});

async function escolher() {
  const entrada = await screen.findByLabelText("Arquivo da planilha");
  await userEvent.upload(entrada, new File(["dia;tipo"], "historico.csv", { type: "text/csv" }));
}

describe("summarized history import", () => {
  it("is forbidden without the permission", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }) }));
    await renderEm(TELA);
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeInTheDocument();
  });

  it("explains the three views of one total and what the history does not reach", async () => {
    stubRede(base());
    await renderEm(TELA);
    expect(await screen.findByText(/três visões do mesmo total/)).toBeInTheDocument();
    expect(screen.getByRole("heading", { level: 1, name: "Importar histórico de vendas" })).toBeInTheDocument();
    expect(screen.getByText(/não entra no painel, no pico de vendas/)).toBeInTheDocument();
  });

  it("previews days, lines and the total in reais, then applies and shows the result", async () => {
    const chamadas = stubRede(
      base({
        [`POST ${ROTA}/previa`]: json(valida),
        [`POST ${ROTA}`]: json({ importacaoId: ID, jaAplicada: false, resumo }, { status: 201 }),
      }),
    );
    await renderEm(TELA);
    await escolher();
    expect(await screen.findByText("Pronta")).toBeInTheDocument();
    const contagens = within(screen.getByRole("list", { name: "O que a planilha faz" })).getAllByRole("listitem");
    expect(contagens.map((l) => l.textContent)).toEqual([
      "Dias novos2",
      "Linhas novas4",
      "Linhas que já estavam importadas0",
      expect.stringMatching(/Vendas dos dias novos.*3\.450,00/),
    ]);
    expect(screen.queryByText("Atualizados")).toBeNull();
    expect(chamadas.some((x) => x.path === ROTA)).toBe(false);
    await userEvent.click(screen.getByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByRole("heading", { level: 1, name: "Histórico importado" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ver os relatórios" })).toHaveAttribute("href", "/gestao/relatorios");
  });

  it("reads each error by line and column, with what to do", async () => {
    stubRede(
      base({
        [`POST ${ROTA}/previa`]: json({
          valida: false,
          erros: [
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
          ],
          itens: [],
          resumo: { criados: 0, atualizados: 0, semMudanca: 0, totalCentavos: 0 },
        }),
      }),
    );
    await renderEm(TELA);
    await escolher();
    expect(await screen.findByText("2 erros para corrigir")).toBeInTheDocument();
    const linhas = within(screen.getByRole("table", { name: "Erros da planilha" })).getAllByRole("row");
    expect(linhas[1]?.textContent).toMatch(/^2dia.*já tem vendas no sistema novo.*tire este dia da planilha/);
    expect(linhas[2]?.textContent).toMatch(/^9dia.*outros valores.*Desfaça a importação anterior/);
    expect(screen.queryByRole("button", { name: "Confirmar importação" })).toBeNull();
  });

  it.each([
    ["importacao-id-reutilizado", /já foi usado com outro arquivo/],
    ["arquivo-com-formula", /fórmula/],
    ["linhas-demais", /linhas demais/],
  ])("answers the code %s with a sentence that says what to do", async (codigo, texto) => {
    stubRede(base({ [`POST ${ROTA}/previa`]: json({ codigo }, { status: 400 }) }));
    await renderEm(TELA);
    await escolher();
    expect(await screen.findByText(texto)).toBeInTheDocument();
  });

  it("explains a refused undo and keeps the import standing", async () => {
    stubRede(
      base({
        [`POST ${ROTA}/previa`]: json(valida),
        [`POST ${ROTA}`]: json({ importacaoId: ID, jaAplicada: false, resumo }, { status: 201 }),
        [`POST ${ROTA}/${ID}/desfazer`]: json({ codigo: "importacao-nao-encontrada" }, { status: 404 }),
      }),
    );
    await renderEm(TELA);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    await userEvent.click(await screen.findByRole("button", { name: "Desfazer esta importação" }));
    expect(screen.getByText(/Saem dos relatórios/)).toBeInTheDocument();
    expect(screen.getByText(/2 dias, de 15\/11\/2025 a 16\/11\/2025/)).toBeInTheDocument();
    expect(screen.getByText(/a qualquer momento/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Desfazer importação" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(/Não encontramos esta importação/);
  });

  const importacao = (extra: Record<string, unknown> = {}) => ({
    id: ID,
    criadoEm: "2026-12-10T15:30:00Z",
    criadoPor: "0197e2e0-0000-7000-8000-0000000000b1",
    criadoPorNome: "Marina Lopes",
    unidadeId: "0197e2e0-0000-7000-8000-0000000000a1",
    unidadeNome: "Centro",
    primeiroDia: "2025-11-01",
    ultimoDia: "2025-11-30",
    dias: 30,
    totalCentavos: 10_345_000,
    desfeita: false,
    desfeitaEm: null,
    ...extra,
  });

  it("says nothing was imported yet when the list is empty", async () => {
    stubRede(base());
    await renderEm(TELA);
    expect(await screen.findByText("Nenhum histórico foi importado ainda.")).toBeInTheDocument();
  });

  it("lists past imports, any of them with its undo, and says which days leave the reports", async () => {
    const outro = "0197e2e0-0000-7000-8000-000000000043";
    const chamadas = stubRede(
      base({
        "GET /relatorios/historico-legado/importacoes": json({
          importacoes: [
            importacao(),
            importacao({
              id: outro,
              desfeita: true,
              desfeitaEm: "2026-12-11T10:00:00Z",
              dias: 1,
              primeiroDia: "2025-10-31",
              ultimoDia: "2025-10-31",
            }),
          ],
        }),
        [`POST ${ROTA}/${ID}/desfazer`]: json({ importacaoId: ID, revertidos: 30 }),
      }),
    );
    await renderEm(TELA);
    const lista = await screen.findByRole("list", { name: "Importações do histórico" });
    const itens = within(lista).getAllByRole("listitem");
    expect(itens).toHaveLength(2);
    expect(itens[0]).toHaveTextContent(/Marina Lopes/);
    expect(itens[0]).toHaveTextContent(/30 dias, de 01\/11\/2025 a 30\/11\/2025/);
    expect(itens[0]).toHaveTextContent(/103\.450,00/);
    expect(itens[0]).toHaveTextContent(/Unidade Centro/);
    expect(itens[1]).toHaveTextContent(/Desfeita em/);
    expect(within(itens[1] as HTMLElement).queryByRole("button", { name: /Desfazer/ })).toBeNull();

    await userEvent.click(within(itens[0] as HTMLElement).getByRole("button", { name: /Desfazer a importação/ }));
    expect(screen.getByText(/Saem dos relatórios/)).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Confirmar o desfazer" })).toHaveTextContent(
      /unidade Centro.*mesmo que você esteja em outra unidade/,
    );
    expect(chamadas.some((c) => c.path.endsWith("/desfazer"))).toBe(false);
    await userEvent.click(screen.getByRole("button", { name: "Desfazer importação" }));
    expect(await screen.findByText("Importação desfeita")).toBeInTheDocument();
    expect(chamadas.some((c) => c.method === "POST" && c.path === `${ROTA}/${ID}/desfazer`)).toBe(true);
  });

  it("keeps the import standing when the undo is refused, and says why", async () => {
    stubRede(
      base({
        "GET /relatorios/historico-legado/importacoes": json({ importacoes: [importacao()] }),
        [`POST ${ROTA}/${ID}/desfazer`]: json({ codigo: "importacao-nao-encontrada" }, { status: 404 }),
      }),
    );
    await renderEm(TELA);
    await userEvent.click(await screen.findByRole("button", { name: /Desfazer a importação/ }));
    await userEvent.click(screen.getByRole("button", { name: "Desfazer importação" }));
    expect(await screen.findByRole("alert")).toHaveTextContent(/Não encontramos esta importação/);
  });

  it("reads the list again after a refused undo, and shows an import already undone as undone", async () => {
    const chamadas = stubRede(
      base({
        "GET /relatorios/historico-legado/importacoes": json({ importacoes: [importacao()] }),
        [`POST ${ROTA}/${ID}/desfazer`]: json({ codigo: "importacao-ja-desfeita" }, { status: 409 }),
      }),
    );
    await renderEm(TELA);
    await userEvent.click(await screen.findByRole("button", { name: /Desfazer a importação/ }));
    const antes = chamadas.filter((c) => c.method === "GET" && c.path.endsWith("/importacoes")).length;
    await userEvent.click(screen.getByRole("button", { name: "Desfazer importação" }));
    expect(await screen.findByText(/já tinha sido desfeita antes/)).toBeInTheDocument();
    await vi.waitFor(() =>
      expect(chamadas.filter((c) => c.method === "GET" && c.path.endsWith("/importacoes")).length).toBeGreaterThan(
        antes,
      ),
    );
  });

  it("refreshes the dashboard and the day summary too, after an import or an undo", async () => {
    const { QueryClient } = await import("@tanstack/react-query");
    const { atualizarNumeros } = await import("./importacao");
    const cliente = new QueryClient();
    const espiao = vi.spyOn(cliente, "invalidateQueries");
    await atualizarNumeros(cliente, "relatorios");
    const chaves = espiao.mock.calls.map((c) => JSON.stringify(c[0]?.queryKey));
    expect(chaves).toEqual(expect.arrayContaining(['["relatorios"]', '["dashboard"]', '["resumo-do-dia"]']));
  });

  it("keeps the first screen short: three plain rules, the long ones behind a closed Ver regras", async () => {
    stubRede(base());
    await renderEm(TELA);
    const antes = (await screen.findByText("Antes de montar a planilha")).closest("details") as HTMLElement;
    const regras = within(antes).getByText("Ver regras da planilha").closest("details");
    expect(regras).not.toHaveAttribute("open");
    const curtas = within(antes)
      .getAllByRole("listitem")
      .filter((li) => !regras?.contains(li) && !li.closest("[aria-label='Colunas do modelo']"));
    expect(curtas).toHaveLength(3);
    expect(antes).toHaveTextContent(/forma de pagamento/);
  });

  it("says the list failed, with a retry, without blocking a new import", async () => {
    stubRede(base({ "GET /relatorios/historico-legado/importacoes": new Response(null, { status: 500 }) }));
    await renderEm(TELA);
    expect(await screen.findByText("Não foi possível carregar as importações anteriores.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Escolher arquivo" })).toBeEnabled();
  });
});
