import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";
import { hojeEmSaoPaulo } from "./CobrancaPage";

afterEach(() => {
  vi.unstubAllGlobals();
});

const financeiro = {
  ...perfilSuper,
  perfil: "Financeiro",
  permissoes: [...perfilSuper.permissoes, "assinatura:registrar_pagamento", "cobranca:ajustar"],
};

const linha = (extra: Record<string, unknown>) => ({
  organizacaoId: "o1",
  nome: "Bar do Zé",
  planoNome: "Profissional",
  precoEmCentavos: 34900,
  valorEmCentavos: 34900,
  vencimento: "2026-12-18T15:00:00Z",
  diasDeAtraso: 3,
  toleranciaRestanteDias: 2,
  fimDaTolerancia: "2026-12-23T15:00:00Z",
  diasParaVencer: 0,
  ...extra,
});

const cobranca = {
  mrrEmCentavos: 3000000,
  assinaturasAtivas: 3,
  aReceberEmCentavos: 8000,
  emAtrasoEmCentavos: 34900,
  suspensas: 1,
  suspensasEmCentavos: 10000,
  moeda: "BRL",
  atrasadas: [linha({})],
  proximos: [
    linha({
      organizacaoId: "o2",
      nome: "Padaria Sol",
      valorEmCentavos: 8000,
      precoEmCentavos: 10000,
      vencimento: "2026-12-31T15:00:00Z",
      diasDeAtraso: 0,
      toleranciaRestanteDias: 0,
      diasParaVencer: 10,
    }),
  ],
  recentes: [
    {
      id: "p1",
      organizacaoId: "o3",
      nome: "Café Lua",
      valorEmCentavos: 19900,
      moeda: "BRL",
      pagoEm: "2026-12-20",
      referencia: "PIX-E2E-7",
      observacao: null,
      periodoDepois: "2027-01-19T15:00:00Z",
      por: "Ana",
      registradoEm: "2026-12-20T15:00:00Z",
    },
  ],
  provedor: "manual",
  limiteDoAjustePercentual: 20,
  agora: "2026-12-21T15:00:00Z",
};

describe("cobrança", () => {
  it("shows the MRR, the delays with the tolerance left, the next due dates with the adjusted value and the recent payments", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(financeiro),
      "GET /control/api/cobranca": json(cobranca),
    });
    renderizarControl("/cobranca");
    const numeros = await screen.findByRole("region", { name: "Números da cobrança" });
    expect(within(numeros).getByText(/30\.000,00/)).toBeInTheDocument();
    expect(within(numeros).getByText("3 assinaturas ativas")).toBeInTheDocument();
    expect(within(numeros).getByText("1 organização na tolerância")).toBeInTheDocument();
    expect(screen.getByText("venceu há 3 d · restam 2 d")).toBeInTheDocument();
    expect(screen.getByText(/ajustado de R\$\s100,00/)).toBeInTheDocument();
    expect(screen.getByText("10 d")).toBeInTheDocument();
    expect(screen.getByText(/PIX-E2E-7 · por Ana/)).toBeInTheDocument();
  });

  it("records a payment with the value of the charge, today's date and the reference", async () => {
    const usuario = userEvent.setup();
    const { chamadas } = simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(financeiro),
      "GET /control/api/cobranca": json(cobranca),
      "POST /control/api/organizacoes/o1/pagamentos": json({}),
    });
    renderizarControl("/cobranca");
    const atrasadas = await screen.findByRole("table", { name: "Em atraso" });
    await usuario.click(within(atrasadas).getByRole("button", { name: "Registrar pagamento" }));
    const folha = await screen.findByRole("dialog");
    await usuario.type(within(folha).getByLabelText(/Referência/), "PIX-E2E-9");
    await usuario.click(within(folha).getByRole("button", { name: "Registrar pagamento" }));
    await waitFor(() => expect(chamadas.some((c) => c.method === "POST" && c.path.endsWith("/pagamentos"))).toBe(true));
    expect(chamadas.find((c) => c.path.endsWith("/pagamentos"))?.body).toEqual({
      valorEmCentavos: 34900,
      pagoEm: hojeEmSaoPaulo(),
      referencia: "PIX-E2E-9",
      observacao: null,
      reativar: true,
    });
    expect(await screen.findByText("Pagamento de Bar do Zé registrado.")).toBeInTheDocument();
  });

  it("shows the refusal of an adjustment above the limit in the window", async () => {
    const usuario = userEvent.setup();
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(financeiro),
      "GET /control/api/cobranca": json(cobranca),
      "POST /control/api/organizacoes/o2/ajuste-de-cobranca": json({ codigo: "acima-do-limite", limite: 20 }, 409),
    });
    renderizarControl("/cobranca");
    const proximos = await screen.findByRole("table", { name: "Próximos vencimentos" });
    await usuario.click(within(proximos).getByRole("button", { name: "Ajustar" }));
    const folha = await screen.findByRole("dialog");
    expect(within(folha).getByText(/Seu limite: até 20% de desconto/)).toBeInTheDocument();
    await usuario.type(within(folha).getByLabelText("Novo valor desta cobrança"), "7000");
    await usuario.type(within(folha).getByLabelText("Motivo"), "Desconto pontual");
    await usuario.click(within(folha).getByRole("button", { name: "Ajustar" }));
    expect(await within(folha).findByText(/acima do limite do seu perfil/)).toBeInTheDocument();
  });

  it("only shows the numbers to a profile that may not record or adjust", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(perfilLeitura),
      "GET /control/api/cobranca": json(cobranca),
    });
    renderizarControl("/cobranca");
    expect(await screen.findByRole("table", { name: "Em atraso" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Registrar pagamento" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Ajustar" })).not.toBeInTheDocument();
  });
});
