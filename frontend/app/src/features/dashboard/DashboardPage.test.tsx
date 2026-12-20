import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { abas } from "../../shell/abas";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Painel = components["schemas"]["DashboardDto"];

const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const GARCOM = "0197e2e0-0000-7000-8000-0000000000b1";
const PERFIL = "0197e2e0-0000-7000-8000-0000000000c1";
const OUTRO_PERFIL = "0197e2e0-0000-7000-8000-0000000000c2";

const painel = (extra: Partial<Painel> = {}): Painel => ({
  hoje: "2026-12-09",
  unidadeId: UNIDADE,
  widgets: [],
  origem: {
    origem: "novo",
    diasImportados: 0,
    incluiLegado: false,
    completo: true,
    motivo: null,
    motivos: [],
    diasEmConflito: [],
  },
  placar: null,
  saudeDoDia: null,
  comandas: null,
  porHora: null,
  mapaDeCalor: null,
  formasDePagamento: null,
  garcons: null,
  topProdutos: null,
  estoqueEmAtencao: null,
  comprasAgendadas: null,
  cortesiasEPerdas: null,
  comissoes: null,
  historicoDiario: null,
  resumoAnual: null,
  pendencias: [],
  ...extra,
});

const base = (
  extra: Parameters<typeof stubRede>[0] = {},
  permissoes = ["dashboard:ver"],
): Parameters<typeof stubRede>[0] => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /contas": json([]),
  ...extra,
});

const resposta = (p: Painel) => jsonDoContrato("get", "/relatorios/dashboard", 200, p);

describe("dashboard", () => {
  it("draws only the sections that came, with the figures of the server and no zero for what is absent", async () => {
    stubRede(
      base({
        "GET /relatorios/dashboard": resposta(
          painel({
            widgets: ["placar"],
            placar: { hojeCentavos: 112000, ontemCentavos: 100000, mesCentavos: 900000, mesAnteriorCentavos: 1500000 },
          }),
        ),
      }),
    );
    await renderEm("/gestao/dashboard");
    const placar = await screen.findByRole("region", { name: "Faturamento" });
    expect(within(placar).getByText("R$ 1.120,00")).toBeVisible();
    expect(within(placar).getByText("+12% sobre ontem")).toBeVisible();
    expect(screen.queryByText("Saúde do dia")).toBeNull();
    expect(screen.queryByText("Comandas abertas")).toBeNull();
    expect(screen.queryByText("Estoque em atenção")).toBeNull();
  });

  it("leaves the cost, the CMV and the profit out when the server did not send them, and shows them when it did", async () => {
    const semCustos = painel({
      widgets: ["saude-do-dia"],
      // The server leaves the cost fields out of the body (not null) without relatorio:ver-custos.
      saudeDoDia: { liquidoCentavos: 50000, comandasFechadas: 10, ticketMedioCentavos: 5000 } as Painel["saudeDoDia"],
    });
    stubRede(base({ "GET /relatorios/dashboard": resposta(semCustos) }));
    const primeira = await renderEm("/gestao/dashboard");
    const cartao = await screen.findByRole("region", { name: "Saúde do dia" });
    expect(within(cartao).getByText("Ticket médio")).toBeVisible();
    expect(within(cartao).queryByText("Custo")).toBeNull();
    expect(within(cartao).queryByText("CMV")).toBeNull();
    expect(within(cartao).queryByText("Lucro estimado")).toBeNull();
    primeira.unmount();

    stubRede(
      base({
        "GET /relatorios/dashboard": resposta(
          painel({
            widgets: ["saude-do-dia"],
            saudeDoDia: {
              liquidoCentavos: 50000,
              comandasFechadas: 10,
              ticketMedioCentavos: 5000,
              custoCentavos: 15000,
              cmvPontosBase: 3000,
              lucroEstimadoCentavos: 35000,
              custoCompleto: true,
            },
          }),
        ),
      }),
    );
    await renderEm("/gestao/dashboard");
    const comCustos = await screen.findByRole("region", { name: "Saúde do dia" });
    expect(within(comCustos).getByText("30%")).toBeVisible();
    expect(within(comCustos).getByText("R$ 350,00")).toBeVisible();
  });

  it("lists the to-do items with their words and a link to the route the server gave, singular and plural", async () => {
    stubRede(
      base({
        "GET /relatorios/dashboard": resposta(
          painel({
            widgets: ["placar"],
            placar: { hojeCentavos: 0, ontemCentavos: 0, mesCentavos: 0, mesAnteriorCentavos: 0 },
            pendencias: [
              { tipo: "comissoes-a-pagar", quantidade: 2, valorCentavos: 25000, rota: "/gestao/equipe", desde: null },
              { tipo: "contas-atrasadas", quantidade: 1, valorCentavos: 8000, rota: "/gestao/financeiro", desde: null },
              { tipo: "estoque-baixo", quantidade: 3, valorCentavos: null, rota: "https://mau.example/x", desde: null },
            ],
          }),
        ),
      }),
    );
    await renderEm("/gestao/dashboard");
    const lista = await screen.findByRole("region", { name: "A fazer" });
    expect(within(lista).getByText("3 itens pedindo atenção")).toBeVisible();
    expect(within(lista).getByText("conta atrasada")).toBeVisible();
    expect(within(lista).getByText("comissões a pagar")).toBeVisible();
    expect(within(lista).getByRole("link", { name: "Ver contas" })).toHaveAttribute("href", "/gestao/financeiro");
    expect(within(lista).getByRole("link", { name: "Ver comissões" })).toHaveAttribute("href", "/gestao/equipe");
    // A route that is not a path of this app is not linked.
    expect(within(lista).queryByRole("link", { name: "Ver estoque" })).toBeNull();
    const itens = within(lista).getAllByRole("listitem");
    expect(within(itens[0] as HTMLElement).getByText("Urgente")).toBeVisible();
  });

  it("says everything is in order when there are widgets and nothing to do", async () => {
    stubRede(
      base({
        "GET /relatorios/dashboard": resposta(
          painel({
            widgets: ["placar"],
            placar: { hojeCentavos: 100, ontemCentavos: 0, mesCentavos: 100, mesAnteriorCentavos: 0 },
          }),
        ),
      }),
    );
    await renderEm("/gestao/dashboard");
    expect(await screen.findByText("Nada pendente para o seu perfil agora.")).toBeVisible();
  });

  it("shows one empty state, not a contradicting summary, when no widget is on and nothing is pending", async () => {
    stubRede(base({ "GET /relatorios/dashboard": resposta(painel()) }));
    await renderEm("/gestao/dashboard");
    expect(await screen.findByText("Nada para mostrar por aqui.")).toBeVisible();
    expect(screen.queryByText("Tudo em dia")).toBeNull();
    expect(screen.queryByRole("link", { name: "Configurar widgets" })).toBeNull();
  });

  it("offers the configuration only to who may configure", async () => {
    stubRede(base({ "GET /relatorios/dashboard": resposta(painel()) }, ["dashboard:ver", "dashboard:configurar"]));
    await renderEm("/gestao/dashboard");
    const links = await screen.findAllByRole("link", { name: "Configurar widgets" });
    expect(links[0]).toHaveAttribute("href", "/gestao/dashboard/configurar");
  });

  it("names the waiter and the open comandas, and links to the comandas", async () => {
    stubRede(
      base({
        "GET /contas": json([
          { id: GARCOM, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
        ]),
        "GET /relatorios/dashboard": resposta(
          painel({
            widgets: ["comandas-abertas"],
            comandas: {
              abertas: 2,
              fechadasHoje: 1,
              maisAntigas: [
                { comandaId: "c1", numero: 12, garcomId: GARCOM, abertaEm: "2026-12-09T20:00:00Z", minutosAberta: 72 },
              ],
            },
          }),
        ),
      }),
    );
    await renderEm("/gestao/dashboard");
    const lista = await screen.findByRole("list", { name: "Comandas abertas há mais tempo" });
    await waitFor(() => expect(within(lista).getByText("Marina Lopes")).toBeVisible());
    expect(within(lista).getByText("há 1h 12min")).toBeVisible();
    expect(screen.getByText("2 abertas agora · 1 fechada hoje")).toBeVisible();
  });

  it("says there is no permission without saying why", async () => {
    const chamadas = stubRede(base({}, ["comanda:ver"]));
    await renderEm("/gestao/dashboard");
    expect(await screen.findByText("Você não tem permissão para ver o dashboard.")).toBeVisible();
    expect(chamadas.some((c) => c.path === "/relatorios/dashboard")).toBe(false);
  });

  it("offers a retry when the load fails", async () => {
    let tentativas = 0;
    stubRede(
      base({
        "GET /relatorios/dashboard": () => {
          tentativas += 1;
          return tentativas === 1
            ? json({}, { status: 500 })
            : resposta(
                painel({
                  widgets: ["placar"],
                  placar: { hojeCentavos: 100, ontemCentavos: 0, mesCentavos: 100, mesAnteriorCentavos: 0 },
                }),
              );
        },
      }),
    );
    await renderEm("/gestao/dashboard");
    await userEvent.click(await screen.findByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByRole("region", { name: "Faturamento" })).toBeVisible();
  });

  it("has a menu entry gated by dashboard:ver", () => {
    const aba = abas.find((a) => a.to === "/gestao/dashboard");
    expect(aba?.permissao).toBe("dashboard:ver");
  });
});

const config = (porPerfil: components["schemas"]["ConfiguracaoDeWidgets"][] = []) => ({
  catalogo: [
    { id: "placar", permissao: "relatorio:ver-vendas" },
    { id: "saude-do-dia", permissao: "relatorio:ver-vendas" },
    { id: "estoque-atencao", permissao: "estoque:ver" },
  ],
  porPerfil,
});
const perfis = jsonDoContrato("get", "/perfis", 200, [
  {
    id: PERFIL,
    nome: "Gerente",
    modelo: null,
    acompanhaModelo: false,
    regras: [],
    ativo: true,
    bloqueado: false,
    modeloChave: null,
  },
  {
    id: OUTRO_PERFIL,
    nome: "Caixa",
    modelo: null,
    acompanhaModelo: false,
    regras: [],
    ativo: true,
    bloqueado: false,
    modeloChave: null,
  },
]);

describe("configurar o dashboard", () => {
  const gerente = ["dashboard:ver", "dashboard:configurar"];

  it("starts a profile with no choice with every widget on, and saves the narrowed choice", async () => {
    const chamadas = stubRede(
      base(
        {
          "GET /relatorios/dashboard/widgets": jsonDoContrato("get", "/relatorios/dashboard/widgets", 200, config()),
          "GET /perfis": perfis,
          "PUT /relatorios/dashboard/widgets/:perfilId": jsonDoContrato(
            "put",
            "/relatorios/dashboard/widgets/{perfilId}",
            200,
            {
              perfilId: PERFIL,
              widgets: ["placar", "saude-do-dia"],
              atualizadoEm: "2026-12-09T12:00:00Z",
            },
          ),
        },
        gerente,
      ),
    );
    await renderEm("/gestao/dashboard/configurar");
    const estoque = await screen.findByRole("checkbox", { name: "Estoque em atenção" });
    expect(estoque).toBeChecked();
    const salvar = screen.getByRole("button", { name: "Salvar escolha" });
    expect(salvar).toBeDisabled();
    expect(screen.getByText(/Salvar: nada mudou ainda/)).toBeVisible();
    expect(screen.getByRole("button", { name: "Voltar ao padrão" })).toBeDisabled();

    await userEvent.click(estoque);
    expect(salvar).toBeEnabled();
    await userEvent.click(salvar);
    await waitFor(() => expect(chamadas.find((c) => c.method === "PUT")).toBeDefined());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({ widgets: ["placar", "saude-do-dia"] });
    expect(chamadas.find((c) => c.method === "PUT")?.path).toBe(`/relatorios/dashboard/widgets/${PERFIL}`);
    expect(await screen.findByText("Escolha salva para o perfil Gerente.")).toBeVisible();
  });

  it("restores the default of a profile that has its own choice", async () => {
    const chamadas = stubRede(
      base(
        {
          "GET /relatorios/dashboard/widgets": jsonDoContrato(
            "get",
            "/relatorios/dashboard/widgets",
            200,
            config([{ perfilId: PERFIL, widgets: ["placar"], atualizadoEm: "2026-12-01T12:00:00Z" }]),
          ),
          "GET /perfis": perfis,
          "DELETE /relatorios/dashboard/widgets/:perfilId": new Response(null, { status: 204 }),
        },
        gerente,
      ),
    );
    await renderEm("/gestao/dashboard/configurar");
    expect(await screen.findByRole("checkbox", { name: "Estoque em atenção" })).not.toBeChecked();
    expect(screen.getByRole("checkbox", { name: "Faturamento" })).toBeChecked();
    await userEvent.click(screen.getByRole("button", { name: "Voltar ao padrão" }));
    await waitFor(() => expect(chamadas.find((c) => c.method === "DELETE")).toBeDefined());
    expect(await screen.findByText(/voltou ao padrão/)).toBeVisible();
  });

  it("shows one message when the server refuses", async () => {
    stubRede(
      base(
        {
          "GET /relatorios/dashboard/widgets": jsonDoContrato("get", "/relatorios/dashboard/widgets", 200, config()),
          "GET /perfis": perfis,
          "PUT /relatorios/dashboard/widgets/:perfilId": json({ codigo: "invalido" }, { status: 400 }),
        },
        gerente,
      ),
    );
    await renderEm("/gestao/dashboard/configurar");
    await userEvent.click(await screen.findByRole("checkbox", { name: "Estoque em atenção" }));
    await userEvent.click(screen.getByRole("button", { name: "Salvar escolha" }));
    expect(await screen.findByText("Algum dos widgets escolhidos não existe mais. Atualize a página.")).toBeVisible();
    expect(screen.getAllByRole("alert")).toHaveLength(1);
  });

  it("is closed to who may not configure", async () => {
    const chamadas = stubRede(base({}, ["dashboard:ver"]));
    await renderEm("/gestao/dashboard/configurar");
    expect(await screen.findByText("Você não tem permissão para configurar o dashboard.")).toBeVisible();
    expect(chamadas.some((c) => c.path.startsWith("/relatorios/dashboard/widgets"))).toBe(false);
  });
});

describe("dashboard with every section", () => {
  it("draws each section with the figures and the words of the server, and keeps the blocks it has no data for out", async () => {
    stubRede(
      base({
        "GET /contas": json([
          { id: GARCOM, nome: "Marina Lopes", usuario: null, dono: false, ativa: true, unidadeIds: [], perfilIds: [] },
        ]),
        "GET /relatorios/dashboard": resposta(
          painel({
            widgets: ["placar"],
            placar: { hojeCentavos: 50000, ontemCentavos: 0, mesCentavos: 700000, mesAnteriorCentavos: 700000 },
            saudeDoDia: {
              liquidoCentavos: 50000,
              comandasFechadas: 4,
              ticketMedioCentavos: 12500,
              custoCentavos: 15000,
              cmvPontosBase: 3000,
              lucroEstimadoCentavos: 35000,
              custoCompleto: false,
            },
            comandas: { abertas: 0, fechadasHoje: 0, maisAntigas: [] },
            porHora: [
              { hora: 12, comandas: 2, totalCentavos: 20000 },
              { hora: 13, comandas: 2, totalCentavos: 30000 },
            ],
            mapaDeCalor: [
              { diaDaSemana: 5, hora: 20, comandas: 6, totalCentavos: 90000 },
              { diaDaSemana: 6, hora: 21, comandas: 2, totalCentavos: 30000 },
            ],
            formasDePagamento: [
              {
                metodo: "pix",
                pagamentos: 3,
                estornos: 1,
                aplicadoCentavos: 40000,
                estornadoCentavos: 5000,
                gorjetaCentavos: 2000,
                liquidoCentavos: 35000,
              },
            ],
            garcons: {
              doDia: [{ garcomId: GARCOM, comandas: 3, totalCentavos: 30000 }],
              topDoMes: [{ garcomId: GARCOM, comandas: 40, totalCentavos: 400000 }],
            },
            topProdutos: [
              { produtoId: "p1", nome: "Chopp 300 ml", quantidade: 30, receitaCentavos: 24000, cmvPontosBase: 2500 },
              { produtoId: "p2", nome: "Porção de fritas", quantidade: 5, receitaCentavos: 10000, cmvPontosBase: null },
            ],
            estoqueEmAtencao: {
              total: 3,
              itens: [{ insumoId: "i1", nome: "Limão", unidadeBase: "kg", disponivel: 0, limite: 4 }],
            },
            comprasAgendadas: {
              total: 2,
              proximas: [
                { compraId: "k1", numero: 7, fornecedorId: "f1", previstoPara: "2026-12-12T12:00:00Z" },
                { compraId: "k2", numero: 8, fornecedorId: "f1", previstoPara: null },
              ],
            },
            cortesiasEPerdas: {
              cortesias: 2,
              valorDeTabelaDasCortesiasCentavos: 4000,
              perdas: 1,
              valorDasPerdasCentavos: null,
            },
            comissoes: { abertaCentavos: 12345, garcons: 2 },
            historicoDiario: [
              { dia: "2026-12-08", liquidoCentavos: 80000 },
              { dia: "2026-12-09", liquidoCentavos: 50000 },
            ],
            resumoAnual: [
              { mes: 11, liquidoCentavos: 1500000 },
              { mes: 12, liquidoCentavos: 700000 },
            ],
          }),
        ),
      }),
    );
    await renderEm("/gestao/dashboard");

    expect(await screen.findByRole("region", { name: "Faturamento" })).toBeVisible();
    for (const titulo of [
      "Saúde do dia",
      "Comandas abertas",
      "Faturamento por hora",
      "Mapa de calor",
      "Formas de pagamento",
      "Garçons",
      "Mais vendidos hoje",
      "Estoque em atenção",
      "Compras agendadas",
      "Cortesias e perdas do mês",
      "Comissões em aberto",
      "Últimos dias",
      "Resumo do ano",
    ]) {
      expect(await screen.findByRole("region", { name: titulo })).toBeVisible();
    }

    expect(within(screen.getByRole("region", { name: "Mais vendidos hoje" })).getByText("Chopp 300 ml")).toBeVisible();
    expect(within(screen.getByRole("region", { name: "Estoque em atenção" })).getByText("Limão")).toBeVisible();
    expect(within(screen.getByRole("region", { name: "Comissões em aberto" })).getByText("R$ 123,45")).toBeVisible();
    await waitFor(() =>
      expect(
        within(screen.getByRole("region", { name: "Garçons" })).getAllByText("Marina Lopes").length,
      ).toBeGreaterThan(0),
    );
  });
});
