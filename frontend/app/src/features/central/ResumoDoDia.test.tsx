import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { abas } from "../../shell/abas";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { ROTULOS } from "../usuarios/rotulos";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Resumo = components["schemas"]["ResumoDoDia"];
const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const MARINA = "0197e2e0-0000-7000-8000-0000000000b1";
const RAFAEL = "0197e2e0-0000-7000-8000-0000000000b2";

const comp = (liquido: number, comandas: number, variacao: number | null) => ({
  liquidoCentavos: liquido,
  comandas,
  ticketMedioCentavos: Math.round(liquido / comandas),
  variacaoDoLiquidoPontosBase: variacao,
});

const resumo = (extra: Partial<Resumo> = {}): Resumo => ({
  dia: "2026-12-08",
  unidadeId: UNIDADE,
  geradoEm: "2026-12-09T05:00:00Z",
  vendas: {
    liquidoCentavos: 125000,
    comandas: 25,
    ticketMedioCentavos: 5000,
    semanaAnterior: comp(100000, 20, 2500),
    mediaDeQuatroSemanas: comp(250000, 50, -5000),
  },
  formasDePagamento: [{ metodo: "pix", liquidoCentavos: 80000, pagamentos: 12 }],
  cmv: null,
  caixa: null,
  estoque: null,
  ...extra,
});

const lido = (r: Resumo | null, dias = ["2026-12-08", "2026-12-07"]) =>
  jsonDoContrato("get", "/relatorios/resumo-do-dia", 200, {
    dias,
    resumo: r,
    origem: {
      origem: "novo",
      diasImportados: 0,
      incluiLegado: false,
      completo: true,
      motivo: null,
      motivos: [],
      diasEmConflito: [],
    },
  });

const base = (extra: Parameters<typeof stubRede>[0] = {}, permissoes = ["relatorio:ver-resumo-do-dia"]) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  ...extra,
});

describe("resumo do dia", () => {
  it("compares the sales with the last week and the four-week average in words, and draws no section that is absent", async () => {
    stubRede(base({ "GET /relatorios/resumo-do-dia": lido(resumo()) }));
    await renderEm("/gestao/resumo-do-dia");
    const vendas = await screen.findByRole("region", { name: "Vendas" });
    expect(within(vendas).getByText("R$ 1.250,00")).toBeVisible();
    expect(within(vendas).getByText("25,0% a mais que o mesmo dia da semana passada.")).toBeVisible();
    expect(within(vendas).getByText("50,0% a menos que a média das quatro semanas anteriores.")).toBeVisible();
    expect(screen.getByRole("list", { name: "Formas de pagamento" })).toBeVisible();
    expect(screen.queryByText("Custo e CMV")).toBeNull();
    expect(screen.queryByText("Caixa")).toBeNull();
    expect(screen.queryByText("Estoque crítico")).toBeNull();
  });

  it("shows cost and CMV only when they came, and says when the cost is incomplete", async () => {
    stubRede(
      base({
        "GET /relatorios/resumo-do-dia": lido(
          resumo({
            cmv: {
              custoCentavos: 40000,
              custoCompleto: false,
              cmvPontosBase: null,
              cmvDaSemanaAnteriorPontosBase: null,
            },
          }),
        ),
      }),
    );
    await renderEm("/gestao/resumo-do-dia");
    const cmv = await screen.findByRole("region", { name: "Custo e CMV" });
    expect(within(cmv).getByText("R$ 400,00")).toBeVisible();
    expect(within(cmv).queryByText("CMV")).toBeNull();
    expect(within(cmv).getByText(/Custo incompleto/)).toBeVisible();
  });

  it("shows the CMV and the one of last week when the server sent them", async () => {
    stubRede(
      base({
        "GET /relatorios/resumo-do-dia": lido(
          resumo({
            cmv: {
              custoCentavos: 40000,
              custoCompleto: true,
              cmvPontosBase: 3120,
              cmvDaSemanaAnteriorPontosBase: 2980,
            },
          }),
        ),
      }),
    );
    await renderEm("/gestao/resumo-do-dia");
    const cmv = await screen.findByRole("region", { name: "Custo e CMV" });
    expect(within(cmv).getByText("31,2%")).toBeVisible();
    expect(within(cmv).getByText("29,8%")).toBeVisible();
    expect(within(cmv).queryByText(/Custo incompleto/)).toBeNull();
  });

  it("says an unchanged day as equal, in grammatical Portuguese", async () => {
    stubRede(
      base({
        "GET /relatorios/resumo-do-dia": lido(
          resumo({
            vendas: {
              liquidoCentavos: 100000,
              comandas: 20,
              ticketMedioCentavos: 5000,
              semanaAnterior: comp(100000, 20, 0),
              mediaDeQuatroSemanas: comp(100000, 20, null),
            },
          }),
        ),
      }),
    );
    await renderEm("/gestao/resumo-do-dia");
    expect(await screen.findByText("Igual ao mesmo dia da semana passada.")).toBeVisible();
    expect(screen.getByText("Sem vendas na média das quatro semanas anteriores para comparar.")).toBeVisible();
  });

  it("says cash and critical stock in words, with the link to the stock", async () => {
    stubRede(
      base({
        "GET /relatorios/resumo-do-dia": lido(
          resumo({
            caixa: {
              turnos: 2,
              esperadoCentavos: 50000,
              contadoCentavos: 49000,
              diferencaCentavos: -1000,
              diferencasAAprovar: 1,
            },
            estoque: { total: 3, itens: [{ nome: "Limão", unidadeBase: "kg", disponivel: 0, limite: 8 }] },
          }),
        ),
      }),
    );
    await renderEm("/gestao/resumo-do-dia");
    const caixa = await screen.findByRole("region", { name: "Caixa" });
    expect(within(caixa).getByText("Falta")).toBeVisible();
    expect(within(caixa).getByText("1 diferença de caixa aguarda aprovação.")).toBeVisible();
    const estoque = screen.getByRole("region", { name: "Estoque crítico" });
    expect(within(estoque).getByText("Zerado")).toBeVisible();
    expect(within(estoque).getByText("E mais 2 insumos em alerta.")).toBeVisible();
    expect(within(estoque).getByRole("link", { name: "Abrir estoque" })).toHaveAttribute("href", "/gestao/estoque");
  });

  it("asks for the day chosen, then goes back to the newest with no day in the request", async () => {
    stubRede(base({ "GET /relatorios/resumo-do-dia": lido(resumo()) }));
    const pedidos = () =>
      vi
        .mocked(fetch)
        .mock.calls.map(([entrada]) => new URL((entrada as Request).url))
        .filter((u) => u.pathname === "/relatorios/resumo-do-dia")
        .map((u) => u.searchParams.get("dia"));
    await renderEm("/gestao/resumo-do-dia");
    const seletor = await screen.findByLabelText("Dia do resumo");
    expect(within(seletor).getAllByRole("option")).toHaveLength(2);
    expect(pedidos()).toEqual([null]);
    await userEvent.selectOptions(seletor, "2026-12-07");
    await waitFor(() => expect(pedidos()).toEqual([null, "2026-12-07"]));
    // The selector stays while the other day loads.
    expect(screen.getByLabelText("Dia do resumo")).toBeVisible();
  });

  it("goes back to the newest day from the page of a day without summary", async () => {
    const pedidos = () =>
      vi
        .mocked(fetch)
        .mock.calls.map(([entrada]) => new URL((entrada as Request).url))
        .filter((u) => u.pathname === "/relatorios/resumo-do-dia")
        .map((u) => u.searchParams.get("dia"));
    stubRede(
      base({
        // The day asked has no summary; the newest does.
        "GET /relatorios/resumo-do-dia": () =>
          pedidos().at(-1) ? json({ codigo: "nao-encontrado" }, { status: 404 }) : lido(resumo()),
      }),
    );
    await renderEm("/gestao/resumo-do-dia");
    await userEvent.selectOptions(await screen.findByLabelText("Dia do resumo"), "2026-12-07");
    await userEvent.click(await screen.findByRole("button", { name: "Ver o resumo mais recente" }));
    await waitFor(() => expect(pedidos().at(-1)).toBeNull());
    expect(await screen.findByRole("region", { name: "Vendas" })).toBeVisible();
  });

  it("explains a day with no summary, with the way to the newest", async () => {
    stubRede(base({ "GET /relatorios/resumo-do-dia": json({ codigo: "nao-encontrado" }, { status: 404 }) }));
    await renderEm("/gestao/resumo-do-dia");
    expect(await screen.findByText("Este dia não tem resumo.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Ver o resumo mais recente" })).toBeVisible();
  });

  it("explains that there is no summary yet", async () => {
    stubRede(base({ "GET /relatorios/resumo-do-dia": lido(null, []) }));
    await renderEm("/gestao/resumo-do-dia");
    expect(await screen.findByText("Ainda não há resumo do dia.")).toBeVisible();
  });

  it("says when the summary has no section for the reader", async () => {
    stubRede(
      base({
        "GET /relatorios/resumo-do-dia": lido(resumo({ vendas: null, formasDePagamento: null })),
      }),
    );
    await renderEm("/gestao/resumo-do-dia");
    expect(await screen.findByText("Este resumo não tem nenhuma seção para você.")).toBeVisible();
  });

  it("offers a retry on error and the same words when there is no right", async () => {
    stubRede(base({ "GET /relatorios/resumo-do-dia": json({}, { status: 500 }) }));
    await renderEm("/gestao/resumo-do-dia");
    expect(await screen.findByText("Não foi possível carregar o resumo do dia.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("does not call the server and offers the way out without the right", async () => {
    const chamadas = stubRede(base({}, ["comanda:ver"]));
    await renderEm("/gestao/resumo-do-dia");
    expect(await screen.findByText("Você não tem permissão para ver o resumo do dia.")).toBeVisible();
    expect(screen.getByRole("link", { name: "Voltar ao salão" })).toBeVisible();
    expect(chamadas.some((c) => c.path === "/relatorios/resumo-do-dia")).toBe(false);
  });

  it("shows the link to the recipients only to who may configure", async () => {
    stubRede(base({ "GET /relatorios/resumo-do-dia": lido(resumo()) }));
    const sem = await renderEm("/gestao/resumo-do-dia");
    await screen.findByRole("region", { name: "Vendas" });
    expect(screen.queryByRole("link", { name: "Quem recebe" })).toBeNull();
    sem.unmount();

    stubRede(
      base({ "GET /relatorios/resumo-do-dia": lido(resumo()) }, [
        "relatorio:ver-resumo-do-dia",
        "relatorio:configurar-resumo-do-dia",
      ]),
    );
    await renderEm("/gestao/resumo-do-dia");
    expect(await screen.findByRole("link", { name: "Quem recebe" })).toHaveAttribute(
      "href",
      "/gestao/resumo-do-dia/destinatarios",
    );
  });
});

describe("resumo do dia: wiring", () => {
  it("has human labels for both permissions and a menu entry guarded by the read permission", () => {
    expect(ROTULOS["relatorio:ver-resumo-do-dia"]).toBe("Ver o resumo do dia");
    expect(ROTULOS["relatorio:configurar-resumo-do-dia"]).toBe("Escolher quem recebe o resumo do dia");
    expect(abas.find((a) => a.to === "/gestao/resumo-do-dia")?.permissao).toBe("relatorio:ver-resumo-do-dia");
  });
});

const CONFIGURA = ["relatorio:ver-resumo-do-dia", "relatorio:configurar-resumo-do-dia"];
const dest = (contaId: string, nome: string | null, secoes: string[], porEmail = false) => ({
  contaId,
  nome,
  secoes,
  porEmail,
  atualizadoEm: "2026-12-01T12:00:00Z",
});
const contas = json([
  { id: MARINA, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
  { id: RAFAEL, nome: "Rafael Souza", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
]);
const lista = (destinatarios: ReturnType<typeof dest>[]) =>
  jsonDoContrato("get", "/relatorios/resumo-do-dia/destinatarios", 200, {
    secoes: ["vendas", "formas-de-pagamento", "cmv", "caixa", "estoque-critico"],
    destinatarios,
  });

describe("quem recebe o resumo do dia", () => {
  it("adds a person with the sections and the e-mail choice sent as the server wants them", async () => {
    const chamadas = stubRede(
      base(
        {
          "GET /relatorios/resumo-do-dia/destinatarios": lista([]),
          "GET /contas": contas,
          "PUT /relatorios/resumo-do-dia/destinatarios/:contaId": json({
            contaId: RAFAEL,
            secoes: ["vendas", "caixa"],
            porEmail: true,
            atualizadoEm: "2026-12-09T12:00:00Z",
          }),
        },
        CONFIGURA,
      ),
    );
    await renderEm("/gestao/resumo-do-dia/destinatarios");
    expect(await screen.findByText("Ninguém foi escolhido ainda.")).toBeVisible();
    const salvar = screen.getByRole("button", { name: "Adicionar a quem recebe" });
    expect(salvar).toBeDisabled();
    await userEvent.selectOptions(await screen.findByLabelText("Pessoa"), RAFAEL);
    await userEvent.click(screen.getByRole("checkbox", { name: "Formas de pagamento" }));
    await userEvent.click(screen.getByRole("checkbox", { name: "Custo e CMV" }));
    await userEvent.click(screen.getByRole("checkbox", { name: "Estoque crítico" }));
    await userEvent.click(screen.getByRole("checkbox", { name: "Receber também por e-mail" }));
    await userEvent.click(salvar);
    await waitFor(() => expect(chamadas.find((c) => c.method === "PUT")).toBeDefined());
    const put = chamadas.find((c) => c.method === "PUT");
    expect(put?.path).toBe(`/relatorios/resumo-do-dia/destinatarios/${RAFAEL}`);
    expect(put?.body).toEqual({ secoes: ["vendas", "caixa"], porEmail: true });
    expect(await screen.findByText("Rafael Souza recebe o resumo do dia.")).toBeVisible();
  });

  it("asks before removing and removes only on confirmation", async () => {
    const chamadas = stubRede(
      base(
        {
          "GET /relatorios/resumo-do-dia/destinatarios": lista([dest(MARINA, "Marina Lopes", ["vendas"], true)]),
          "GET /contas": contas,
          "DELETE /relatorios/resumo-do-dia/destinatarios/:contaId": new Response(null, { status: 204 }),
        },
        CONFIGURA,
      ),
    );
    await renderEm("/gestao/resumo-do-dia/destinatarios");
    expect(await screen.findByText("Também por e-mail")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Remover Marina Lopes" }));
    expect(chamadas.some((c) => c.method === "DELETE")).toBe(false);
    await userEvent.click(screen.getByRole("button", { name: "Manter" }));
    expect(screen.queryByRole("button", { name: "Confirmar remoção" })).toBeNull();
    await userEvent.click(screen.getByRole("button", { name: "Remover Marina Lopes" }));
    await userEvent.click(screen.getByRole("button", { name: "Confirmar remoção" }));
    await waitFor(() =>
      expect(chamadas.find((c) => c.method === "DELETE")?.path).toBe(
        `/relatorios/resumo-do-dia/destinatarios/${MARINA}`,
      ),
    );
    expect(await screen.findByText("Marina Lopes não recebe mais o resumo do dia.")).toBeVisible();
  });

  it("loads the choice of someone already in the list to change it", async () => {
    stubRede(
      base(
        {
          "GET /relatorios/resumo-do-dia/destinatarios": lista([dest(MARINA, "Marina Lopes", ["caixa"])]),
          "GET /contas": contas,
        },
        CONFIGURA,
      ),
    );
    await renderEm("/gestao/resumo-do-dia/destinatarios");
    await userEvent.click(await screen.findByRole("button", { name: "Alterar Marina Lopes" }));
    expect(screen.getByRole("checkbox", { name: "Caixa" })).toBeChecked();
    expect(screen.getByRole("checkbox", { name: "Vendas e comparações" })).not.toBeChecked();
    expect(screen.getByRole("button", { name: "Salvar alterações" })).toBeEnabled();
  });

  it("says the refusal in words and keeps the form", async () => {
    stubRede(
      base(
        {
          "GET /relatorios/resumo-do-dia/destinatarios": lista([]),
          "GET /contas": contas,
          "PUT /relatorios/resumo-do-dia/destinatarios/:contaId": json({ codigo: "invalido" }, { status: 400 }),
        },
        CONFIGURA,
      ),
    );
    await renderEm("/gestao/resumo-do-dia/destinatarios");
    await userEvent.selectOptions(await screen.findByLabelText("Pessoa"), MARINA);
    await userEvent.click(screen.getByRole("button", { name: "Adicionar a quem recebe" }));
    expect(await screen.findByText("Alguma das seções escolhidas não existe mais. Atualize a página.")).toBeVisible();
  });

  it("is closed to who cannot configure and does not call the server", async () => {
    const chamadas = stubRede(base({}, ["relatorio:ver-resumo-do-dia"]));
    await renderEm("/gestao/resumo-do-dia/destinatarios");
    expect(await screen.findByText("Você não tem permissão para escolher quem recebe o resumo do dia.")).toBeVisible();
    expect(chamadas.some((c) => c.path.includes("destinatarios"))).toBe(false);
  });

  it("offers a retry when the list fails", async () => {
    stubRede(base({ "GET /relatorios/resumo-do-dia/destinatarios": json({}, { status: 500 }) }, CONFIGURA));
    await renderEm("/gestao/resumo-do-dia/destinatarios");
    expect(await screen.findByText("Não foi possível carregar quem recebe o resumo.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });
});
