import type { components } from "@flow4tech/api-client";
import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

type Lancamento = components["schemas"]["LancamentoDeComissaoDto"];

const UNIDADE = "0197e2e0-0000-7000-8000-0000000000a1";
const RAFAEL = "0197e2e0-0000-7000-8000-0000000000b1";
const LIVIA = "0197e2e0-0000-7000-8000-0000000000b2";
const GERENCIA = [...TODAS_AS_PERMISSOES, "comissao:ver", "comissao:ajustar", "comissao:pagar"];
const PROPRIAS = [...TODAS_AS_PERMISSOES, "comissao:ver-proprias"];

const lan = (id: string, extra: Partial<Lancamento> = {}): Lancamento => ({
  id,
  unidadeId: UNIDADE,
  comandaId: `comanda-${id}`,
  comandaNumero: 12,
  garcomId: RAFAEL,
  garcomNome: "Rafael Souza",
  tipo: "venda",
  totalCentavos: 10000,
  baseCentavos: 10000,
  percentual: 5,
  incluiTaxaDeServico: false,
  abateDescontos: false,
  valorOriginalCentavos: 500,
  valorCentavos: 500,
  revertidoCentavos: 0,
  situacao: "aberta",
  motivo: null,
  contaPagarId: null,
  fechadaEm: "2026-11-20T20:00:00Z",
  pagaEm: null,
  versao: 3,
  ...extra,
});

const lista = (lancamentos: Lancamento[], abertaR = 500) => ({
  lancamentos,
  resumo: [
    {
      garcomId: RAFAEL,
      nome: "Rafael Souza",
      vendas: 2,
      vendidoCentavos: 20000,
      ticketMedioCentavos: 10000,
      abertaCentavos: abertaR,
      pagaCentavos: 700,
    },
    {
      garcomId: LIVIA,
      nome: "Lívia Teles",
      vendas: 1,
      vendidoCentavos: 5000,
      ticketMedioCentavos: 5000,
      abertaCentavos: -150,
      pagaCentavos: 0,
    },
  ],
});

const todos = [
  lan("a", { comandaNumero: 12 }),
  lan("b", { comandaNumero: 13, situacao: "paga", pagaEm: "2026-11-25T12:00:00Z", valorCentavos: 700 }),
  lan("c", {
    comandaNumero: 14,
    garcomId: LIVIA,
    garcomNome: "Lívia Teles",
    tipo: "estorno",
    valorCentavos: -150,
    valorOriginalCentavos: -150,
  }),
];

const base = (extra: Parameters<typeof stubRede>[0] = {}, permissoes = GERENCIA): Parameters<typeof stubRede>[0] => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /unidades": jsonDoContrato("get", "/unidades", 200, [{ id: UNIDADE, nome: "Unidade Centro" }]),
  "GET /equipe/comissoes": jsonDoContrato("get", "/equipe/comissoes", 200, lista(todos)),
  "GET /equipe/comissoes/proprias": jsonDoContrato(
    "get",
    "/equipe/comissoes/proprias",
    200,
    lista([todos[0] as Lancamento]),
  ),
  ...extra,
});

describe("livro de comissões", () => {
  it("lists what is to pay by default, with the net balance and the negative open refund line", async () => {
    stubRede(base());
    await renderEm("/gestao/equipe");
    const tabela = await screen.findByRole("table", { name: "Lançamentos de comissão" });
    expect(within(tabela).getByText("Comanda 12")).toBeVisible();
    expect(within(tabela).queryByText("Comanda 13")).toBeNull();
    expect(within(tabela).getByText("Estorno")).toBeVisible();
    expect(within(tabela).getByText("-R$ 1,50")).toBeVisible();
    expect(within(tabela).getByText(/desconta da próxima comissão/)).toBeVisible();
    const resumo = screen.getByRole("region", { name: "Resumo" });
    expect(within(resumo).getByText("R$ 3,50")).toBeVisible();

    await userEvent.click(screen.getByRole("button", { name: /Pagas/ }));
    expect(within(await screen.findByRole("table")).getByText("Paga em 25/11/2026")).toBeVisible();
  });

  it("pays the balance of a waiter with the due date and says what was created", async () => {
    const chamadas = stubRede(
      base({
        "POST /equipe/comissoes/pagar": jsonDoContrato("post", "/equipe/comissoes/pagar", 201, {
          contaPagarId: "conta-1",
          valorCentavos: 500,
          lancamentos: 1,
        }),
      }),
    );
    await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("button", { name: "Pagar comissão de Rafael Souza" }));
    const janela = await screen.findByRole("dialog", { name: "Pagar comissão de Rafael Souza" });
    const vence = within(janela).getByLabelText("Vencimento") as HTMLInputElement;
    expect(vence.value).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    await userEvent.clear(vence);
    await userEvent.click(within(janela).getByRole("button", { name: /Gerar conta/ }));
    expect(await within(janela).findByText("Informe o vencimento.")).toBeVisible();
    expect(vence).toHaveFocus();

    await userEvent.type(vence, "2026-12-10");
    await userEvent.click(within(janela).getByRole("button", { name: /Gerar conta de R\$.5,00/ }));
    await waitFor(() => expect(chamadas.find((c) => c.path === "/equipe/comissoes/pagar")).toBeDefined());
    expect(chamadas.find((c) => c.path === "/equipe/comissoes/pagar")?.body).toEqual({
      garcomId: RAFAEL,
      venceEm: "2026-12-10",
    });
    expect(
      await screen.findByText(/Conta a pagar de R\$ 5,00 criada para Rafael Souza, vence em 10\/12\/2026/),
    ).toBeVisible();
  });

  it("explains why a negative balance cannot be paid", async () => {
    stubRede(base());
    await renderEm("/gestao/equipe");
    const botao = await screen.findByRole("button", { name: "Pagar comissão de Lívia Teles" });
    expect(botao).toBeDisabled();
    expect(screen.getByText(/Saldo negativo: desconta da próxima comissão/)).toBeVisible();
  });

  it("adjusts with value and reason, and shows the refusal of a limit", async () => {
    const chamadas = stubRede(base({ "PUT /equipe/comissoes/:id": json({}, { status: 403 }) }));
    await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("button", { name: "Ajustar comanda 12 de Rafael Souza" }));
    const janela = await screen.findByRole("dialog", { name: "Ajustar comissão" });
    await userEvent.click(within(janela).getByRole("button", { name: "Ajustar" }));
    expect(await within(janela).findByText("O valor não mudou.")).toBeVisible();
    expect(within(janela).getByText("Informe o motivo, com 3 a 200 letras.")).toBeVisible();

    const valor = within(janela).getByRole("textbox", { name: "Novo valor" });
    await userEvent.clear(valor);
    await userEvent.type(valor, "900");
    await userEvent.type(within(janela).getByRole("textbox", { name: "Motivo" }), "dividiu a mesa");
    await userEvent.click(within(janela).getByRole("button", { name: "Ajustar" }));
    await waitFor(() => expect(chamadas.some((c) => c.method === "PUT")).toBe(true));
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      valorCentavos: 900,
      motivo: "dividiu a mesa",
      versao: 3,
    });
    expect(await within(janela).findByText(/não pode ajustar para este valor/)).toBeVisible();
  });

  it("deletes with a reason", async () => {
    const chamadas = stubRede(base({ "POST /equipe/comissoes/:id/excluir": json(lan("a", { situacao: "excluida" })) }));
    await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("button", { name: "Excluir comanda 12 de Rafael Souza" }));
    const janela = await screen.findByRole("dialog", { name: "Excluir lançamento" });
    await userEvent.type(within(janela).getByRole("textbox", { name: "Motivo" }), "garçom errado");
    await userEvent.click(within(janela).getByRole("button", { name: "Excluir lançamento" }));
    await waitFor(() => expect(chamadas.some((c) => c.path.endsWith("/excluir"))).toBe(true));
    expect(chamadas.find((c) => c.path.endsWith("/excluir"))?.body).toEqual({ motivo: "garçom errado", versao: 3 });
    expect(await screen.findByText("Lançamento da comanda 12 excluído.")).toBeVisible();
  });

  it("a waiter reads only the own route, without names of others, payment or actions", async () => {
    const chamadas = stubRede(base({}, PROPRIAS));
    await renderEm("/gestao/equipe");
    expect(await screen.findByText(/Você vê só as suas comissões/)).toBeVisible();
    expect(chamadas.some((c) => c.path === "/equipe/comissoes")).toBe(false);
    expect(chamadas.some((c) => c.path === "/equipe/comissoes/proprias")).toBe(true);
    expect(screen.queryByRole("button", { name: /Pagar comissão/ })).toBeNull();
    expect(screen.queryByRole("button", { name: /Ajustar/ })).toBeNull();
    expect(screen.queryByRole("combobox", { name: "Colaborador" })).toBeNull();
    expect(screen.getByText("A receber")).toBeVisible();
  });

  it("says it is read-only to who sees all but neither adjusts nor pays", async () => {
    stubRede(base({}, [...TODAS_AS_PERMISSOES, "comissao:ver"]));
    await renderEm("/gestao/equipe");
    expect(await screen.findByText(/Você só consulta as comissões/)).toBeVisible();
    expect(screen.queryByRole("button", { name: /Ajustar/ })).toBeNull();
  });

  it("draws a designed empty state without indicators", async () => {
    stubRede(
      base({
        "GET /equipe/comissoes": jsonDoContrato("get", "/equipe/comissoes", 200, { lancamentos: [], resumo: [] }),
      }),
    );
    await renderEm("/gestao/equipe");
    expect(await screen.findByText("Nenhuma comissão ainda.")).toBeVisible();
    expect(screen.queryByRole("region", { name: "Resumo" })).toBeNull();
  });

  it("shows the failure with a retry", async () => {
    stubRede(base({ "GET /equipe/comissoes": json({}, { status: 500 }) }));
    await renderEm("/gestao/equipe");
    expect(await screen.findByText("Não foi possível carregar as comissões.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeVisible();
  });

  it("says the team is read-only only on the Colaboradores tab, and uses the singular", async () => {
    stubRede(
      base(
        {
          "GET /equipe/colaboradores": jsonDoContrato("get", "/equipe/colaboradores", 200, []),
          "GET /equipe/comissoes": jsonDoContrato(
            "get",
            "/equipe/comissoes",
            200,
            lista([todos[0] as Lancamento], 500),
          ),
        },
        [...TODAS_AS_PERMISSOES, "equipe:ver", "comissao:ver", "comissao:pagar"],
      ),
    );
    await renderEm("/gestao/equipe");
    expect(await screen.findByText("Você só consulta a equipe.")).toBeVisible();
    await userEvent.click(screen.getByRole("tab", { name: "Comissões" }));
    expect(screen.queryByText("Você só consulta a equipe.")).toBeNull();
    expect(await screen.findAllByText("1 lançamento em aberto")).not.toHaveLength(0);
  });
});
