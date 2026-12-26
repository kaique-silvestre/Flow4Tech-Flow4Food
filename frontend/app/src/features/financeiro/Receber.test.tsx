import type { components } from "@flow4tech/api-client";
import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const grupo: components["schemas"]["RepasseAgrupadoDto"] = {
  operadora: "Stone",
  previstoEm: "2026-12-30",
  quantidade: 2,
  brutoCentavos: 10000,
  taxaCentavos: 250,
  liquidoCentavos: 9750,
};
const item = (id: string): components["schemas"]["ContaAReceberDto"] => ({
  id,
  origem: "repasse",
  pagamentoId: null,
  operadora: "Stone",
  metodo: "Crédito",
  brutoCentavos: 5000,
  abatidoCentavos: 0,
  taxaBp: 250,
  taxaFixaCentavos: 0,
  taxaCentavos: 125,
  liquidoCentavos: 4875,
  prazoDias: 30,
  prazoUtil: false,
  previstoEm: "2026-12-30",
  situacao: "aberta",
  criadaEm: "2026-12-01T10:00:00Z",
});
const caixa: components["schemas"]["ContaFinanceiraDto"] = {
  id: "f1",
  nome: "Banco",
  tipo: "banco",
  ativa: true,
  daOrganizacao: false,
  saldoInicialCentavos: 0,
  saldoInicialEm: "2026-01-01",
  saldoCentavos: 0,
};
const metodo: components["schemas"]["MetodoDePagamentoDto"] = {
  id: "m1",
  chave: "credito",
  nome: "Crédito",
  dinheiro: false,
  ativo: true,
  ordem: 1,
  operadora: "Stone",
  taxaBp: 250,
  taxaFixaCentavos: 0,
  prazoDias: 30,
  prazoUtil: false,
  geraRepasse: true,
};

function rede(permissoes: string[]) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, ...permissoes] }),
    "GET /financeiro/categorias": jsonDoContrato("get", "/financeiro/categorias", 200, [
      { id: "k1", nome: "Taxas", ativo: true, tipo: "despesa", grupo: "outras" },
    ]),
    "GET /financeiro/contas-a-pagar": jsonDoContrato("get", "/financeiro/contas-a-pagar", 200, {
      contas: [],
      totais: { quantidade: 0, valorCentavos: 0, pagoCentavos: 0, saldoCentavos: 0, atrasadoCentavos: 0 },
    }),
    "GET /financeiro/contas-financeiras": jsonDoContrato("get", "/financeiro/contas-financeiras", 200, [caixa]),
    "GET /financeiro/contas-a-receber/repasses": jsonDoContrato("get", "/financeiro/contas-a-receber/repasses", 200, [
      grupo,
    ]),
    "GET /financeiro/contas-a-receber": jsonDoContrato("get", "/financeiro/contas-a-receber", 200, [
      item("r1"),
      item("r2"),
    ]),
    "GET /financeiro/contas-a-receber/todas": jsonDoContrato("get", "/financeiro/contas-a-receber/todas", 200, {
      itens: [
        {
          origem: "avulsa",
          id: "a1",
          descricao: "Aluguel do salão",
          venceEm: "2026-12-01",
          valorCentavos: 50000,
          recebidoCentavos: 10000,
          saldoCentavos: 40000,
          situacao: "atrasada",
          diasDeAtraso: 23,
          clienteId: null,
          clienteNome: null,
        },
      ],
      totais: [{ situacao: "atrasada", quantidade: 1, valorCentavos: 50000, saldoCentavos: 40000 }],
      itensCortados: false,
    }),
    "POST /financeiro/contas-a-receber/avulsas/a1/recebimentos": json({}, { status: 201 }),
    "POST /financeiro/contas-a-receber/avulsas/a1/cancelamento": json({}, { status: 200 }),
    "POST /financeiro/contas-a-receber/baixas": json({}, { status: 201 }),
    "GET /pagamentos/metodos": jsonDoContrato("get", "/pagamentos/metodos", 200, [metodo]),
    "PUT /pagamentos/metodos/m1/repasse": jsonDoContrato("put", "/pagamentos/metodos/{metodoId}/repasse", 200, metodo),
  });
}

describe("A receber", () => {
  it("opens on the tab the notice names and leaves it", async () => {
    rede(["conta-pagar:ver", "conta-receber:ver"]);
    const { unmount } = await renderEm("/gestao/financeiro?aba=receber");
    expect(await screen.findByRole("tab", { name: "A receber", selected: true })).toBeVisible();
    await userEvent.click(screen.getByRole("tab", { name: "Contas a pagar" }));
    expect(await screen.findByRole("tab", { name: "Contas a pagar", selected: true })).toBeVisible();
    unmount();
  });

  it("groups by operator and date and settles with the difference as an adjustment", async () => {
    const chamadas = rede(["conta-pagar:ver", "conta-receber:ver", "conta-receber:baixar", "conta-financeira:ver"]);
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("tab", { name: "A receber" }));
    const lista = within(await screen.findByRole("list", { name: "Repasses a receber" }));
    expect(lista.getByText("Stone")).toBeTruthy();
    expect(lista.getByText("30/12/2026")).toBeTruthy();

    await pessoa.click(lista.getByRole("button", { name: /Dar baixa em Stone/ }));
    const janela = within(await screen.findByRole("dialog", { name: /Baixa do repasse: Stone/ }));
    const valor = janela.getByLabelText("Valor recebido");
    await pessoa.clear(valor);
    await pessoa.type(valor, "9700");
    await pessoa.click(janela.getByRole("button", { name: "Dar baixa" }));
    expect(await janela.findByText(/Escolha a categoria do ajuste/)).toBeTruthy();

    await pessoa.selectOptions(janela.getByLabelText("Categoria do ajuste"), "k1");
    await pessoa.click(janela.getByRole("button", { name: "Dar baixa" }));
    await vi.waitFor(() => {
      const corpo = chamadas.find((c) => c.method === "POST" && c.path.endsWith("/baixas"))?.body as Record<
        string,
        unknown
      >;
      expect(corpo).toMatchObject({
        contasAReceberIds: ["r1", "r2"],
        valorRecebidoCentavos: 9700,
        contaFinanceiraId: "f1",
        categoriaDoAjusteId: "k1",
      });
    });
  });

  it("hides the settle button without the permission to settle", async () => {
    rede(["conta-pagar:ver", "conta-receber:ver"]);
    await renderEm("/gestao/financeiro");
    await userEvent.setup().click(await screen.findByRole("tab", { name: "A receber" }));
    await screen.findByRole("list", { name: "Repasses a receber" });
    expect(screen.queryByRole("button", { name: /Dar baixa/ })).toBeNull();
  });
});

describe("A receber unificado", () => {
  it("shows days late and totals, receives part of a one-off and cancels with a reason", async () => {
    const chamadas = rede(["conta-pagar:ver", "conta-receber:ver", "conta-receber:baixar", "conta-receber:criar"]);
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();
    await pessoa.click(await screen.findByRole("tab", { name: "A receber" }));
    const lista = within(await screen.findByRole("list", { name: "Todas as contas a receber" }));
    expect(lista.getByText("23 dias de atraso")).toBeTruthy();
    expect(screen.getByText(/Saldo: Atrasadas R\$\s400,00/)).toBeTruthy();

    await pessoa.click(lista.getByRole("button", { name: "Receber Aluguel do salão" }));
    const janela = within(await screen.findByRole("dialog", { name: /Receber: Aluguel/ }));
    const valor = janela.getByLabelText("Valor recebido");
    await pessoa.clear(valor);
    await pessoa.type(valor, "15000");
    await pessoa.click(janela.getByRole("button", { name: "Receber" }));
    await vi.waitFor(() => {
      const corpo = chamadas.find((c) => c.path.endsWith("/avulsas/a1/recebimentos"))?.body;
      expect(corpo).toMatchObject({ valorCentavos: 15000, contaFinanceiraId: "f1" });
    });

    await pessoa.click(lista.getByRole("button", { name: "Cancelar Aluguel do salão" }));
    const cancelar = within(await screen.findByRole("dialog", { name: /Cancelar: Aluguel/ }));
    await pessoa.click(cancelar.getByRole("button", { name: "Cancelar conta" }));
    expect(await cancelar.findByText("Diga o motivo do cancelamento.")).toBeTruthy();
    await pessoa.type(cancelar.getByLabelText("Motivo"), "Evento desfeito");
    await pessoa.click(cancelar.getByRole("button", { name: "Cancelar conta" }));
    await vi.waitFor(() => {
      expect(chamadas.find((c) => c.path.endsWith("/avulsas/a1/cancelamento"))?.body).toMatchObject({
        motivo: "Evento desfeito",
      });
    });
  });

  it("hides one-off actions without permission", async () => {
    rede(["conta-pagar:ver", "conta-receber:ver"]);
    await renderEm("/gestao/financeiro");
    await userEvent.setup().click(await screen.findByRole("tab", { name: "A receber" }));
    await screen.findByRole("list", { name: "Todas as contas a receber" });
    expect(screen.queryByRole("button", { name: /Receber Aluguel/ })).toBeNull();
    expect(screen.queryByRole("button", { name: "Nova conta a receber" })).toBeNull();
  });
});

describe("Métodos de pagamento", () => {
  it("configures operator, fee and term of a method", async () => {
    const chamadas = rede(["conta-pagar:ver", "metodo-pagamento:gerenciar"]);
    await renderEm("/gestao/financeiro");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("tab", { name: "Métodos de pagamento" }));
    expect(await screen.findByText("Stone: taxa 2,5%, D+30 corridos")).toBeTruthy();
    await pessoa.click(screen.getByRole("button", { name: "Configurar repasse de Crédito" }));
    const janela = within(await screen.findByRole("dialog", { name: /Repasse: Crédito/ }));
    const taxa = janela.getByLabelText("Taxa (%)");
    await pessoa.clear(taxa);
    await pessoa.type(taxa, "3,1");
    await pessoa.click(janela.getByRole("checkbox", { name: "Contar só dias úteis" }));
    await pessoa.click(janela.getByRole("button", { name: "Salvar" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
        operadora: "Stone",
        taxaBp: 310,
        taxaFixaCentavos: 0,
        prazoDias: 30,
        prazoUtil: true,
      }),
    );
  });
});
