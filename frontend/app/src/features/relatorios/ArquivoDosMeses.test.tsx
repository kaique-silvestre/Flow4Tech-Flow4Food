import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede } from "../../test-utils";
import { mesesDoIntervalo } from "./dadosDoArquivo";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Mes = components["schemas"]["MesArquivadoResponse"];

const mes = (quando: string, situacao: string, extra: Partial<Mes> = {}): Mes => ({
  mes: quando,
  situacao,
  pedidaEm: null,
  restauradaEm: null,
  expiraEm: null,
  ...extra,
});
const lista = (...itens: Mes[]) => jsonDoContrato("get", "/dados/arquivos", 200, { itens });
const RESTAURAR = "dados:restaurar-arquivo";
const base = (permissoes: string[], rotas: Parameters<typeof stubRede>[0] = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /comandas": json([]),
  "GET /contas": json([]),
  ...rotas,
});

describe("archived months tab", () => {
  it("says the state of each month in words and offers the request only where it may be asked", async () => {
    stubRede(
      base([RESTAURAR], {
        "GET /dados/arquivos": lista(
          mes("2024-04", "pedida", { pedidaEm: "2026-12-20T12:00:00Z" }),
          mes("2024-03", "restaurada", { expiraEm: "2027-01-25T12:00:00Z" }),
          mes("2024-02", "falhou"),
          mes("2024-01", "arquivado"),
        ),
      }),
    );
    await renderEm("/gestao/relatorios");

    const linhas = within(await screen.findByRole("list", { name: "Meses arquivados" })).getAllByRole("listitem");
    expect(linhas[0]).toHaveTextContent(/Abril de 2024.*Pedido em 20\/12\/2026/);
    expect(linhas[1]).toHaveTextContent(/Março de 2024.*Restaurado até 25\/01\/2027/);
    expect(linhas[2]).toHaveTextContent(/Fevereiro de 2024.*Recusado.*Nada foi alterado/);
    expect(linhas[3]).toHaveTextContent(/Janeiro de 2024.*Arquivado/);
    expect(
      screen.getAllByRole("button", { name: /Pedir restauração/ }).map((b) => b.getAttribute("aria-label")),
    ).toEqual(["Pedir restauração de Fevereiro de 2024", "Pedir restauração de Janeiro de 2024"]);
  });

  it("asks for the month and shows the new state", async () => {
    let pedida = false;
    const chamadas = stubRede(
      base([RESTAURAR], {
        "GET /dados/arquivos": () => lista(mes("2024-01", pedida ? "pedida" : "arquivado")),
        "POST /dados/arquivos/restauracoes": () => {
          pedida = true;
          return jsonDoContrato("post", "/dados/arquivos/restauracoes", 202, {
            pedidos: [{ mes: "2024-01", resultado: "pedida" }],
          });
        },
      }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("button", { name: "Pedir restauração de Janeiro de 2024" }));

    expect(await screen.findByText(/Você recebe um aviso/)).toBeVisible();
    await waitFor(() => expect(screen.queryByRole("button", { name: /Pedir restauração/ })).toBeNull());
    expect(chamadas.find((c) => c.method === "POST" && c.path.startsWith("/dados"))?.body).toEqual({
      meses: ["2024-01"],
    });
  });

  it("says a refused request and keeps the button", async () => {
    stubRede(
      base([RESTAURAR], {
        "GET /dados/arquivos": lista(mes("2024-01", "arquivado")),
        "POST /dados/arquivos/restauracoes": json({ codigo: "mes-nao-arquivado" }, { status: 409 }),
      }),
    );
    await renderEm("/gestao/relatorios");
    await userEvent.click(await screen.findByRole("button", { name: /Pedir restauração/ }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Este mês não está mais arquivado.");
    expect(screen.getByRole("button", { name: /Pedir restauração/ })).toBeEnabled();
  });

  it("has loading, empty, error with retry and refusal", async () => {
    stubRede(base([RESTAURAR], { "GET /dados/arquivos": () => new Promise<Response>(() => {}) }));
    const primeira = await renderEm("/gestao/relatorios");
    expect(await screen.findByRole("status", { name: "Carregando os meses arquivados" })).toBeInTheDocument();
    primeira.unmount();

    stubRede(base([RESTAURAR], { "GET /dados/arquivos": lista() }));
    const segunda = await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Nenhum mês arquivado.")).toBeVisible();
    segunda.unmount();

    stubRede(base([RESTAURAR], { "GET /dados/arquivos": json({}, { status: 500 }) }));
    const terceira = await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Não foi possível carregar os meses arquivados.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
    terceira.unmount();

    stubRede(base([RESTAURAR], { "GET /dados/arquivos": json({}, { status: 403 }) }));
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Você não tem permissão para restaurar meses arquivados.")).toBeVisible();
  });

  it("does not exist, nor ask anything, without the permission", async () => {
    const chamadas = stubRede(base(["comanda:ver"]));
    await renderEm("/gestao/relatorios");
    expect(await screen.findByText("Você não tem permissão para ver os relatórios.")).toBeVisible();
    expect(chamadas.some((c) => c.path.startsWith("/dados"))).toBe(false);
  });
});

describe("report of an archived period", () => {
  const vendasZeradas = jsonDoContrato("get", "/relatorios/vendas-do-dia", 200, {
    dia: "2024-01-15",
    unidadeId: "u1",
    fechado: true,
    totais: {
      aplicadoCentavos: 0,
      estornadoCentavos: 0,
      liquidoCentavos: 0,
      gorjetaCentavos: 0,
      pagamentos: 0,
      estornos: 0,
      comandasFechadas: 0,
      comandasCanceladas: 0,
      ticketMedioCentavos: null,
    },
    porMetodo: [],
    porOperador: [],
    origem: {
      origem: "novo",
      diasImportados: 0,
      incluiLegado: false,
      completo: true,
      motivo: null,
      motivos: [],
      diasEmConflito: [],
    },
    legado: null,
  });
  const rotas = {
    "GET /relatorios/vendas-do-dia": vendasZeradas,
    "GET /relatorios/historico-de-comandas": json({ comandas: [], total: 0 }),
    "GET /dados/arquivos": lista(mes("2024-01", "arquivado")),
  };

  it("offers the same request on the day of an archived month", async () => {
    stubRede(base(["relatorio:ver-vendas", RESTAURAR], rotas));
    await renderEm("/gestao/relatorios?dia=2024-01-15");
    expect(await screen.findByText(/O detalhe de Janeiro de 2024 está arquivado/)).toBeVisible();
    expect(screen.getByRole("button", { name: "Pedir restauração" })).toBeVisible();
  });

  it("offers nothing to who may not restore", async () => {
    const chamadas = stubRede(base(["relatorio:ver-vendas"], rotas));
    await renderEm("/gestao/relatorios?dia=2024-01-15");
    await screen.findByText("Nenhuma venda neste dia.");
    expect(screen.queryByText(/arquivado/)).toBeNull();
    expect(chamadas.some((c) => c.path.startsWith("/dados"))).toBe(false);
  });
});

it("lists the months a period touches", () => {
  expect(mesesDoIntervalo("2023-11-30", "2024-02-01")).toEqual(["2023-11", "2023-12", "2024-01", "2024-02"]);
});
