import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../../test-utils";
import type { Ficha } from "../api";
import type { Assinatura } from "./api";

const ficha: Ficha = {
  resumo: {
    id: "o1",
    nome: "Cantina do Zé",
    documento: null,
    contatoEmail: null,
    contatoTelefone: null,
    situacao: "ativa",
    suspensaEm: null,
    suspensaoMotivo: null,
    encerradaEm: null,
    unidades: 1,
    limiteDeUnidades: 1,
    limiteProprio: null,
    limiteDeUsuarios: null,
    planoId: null,
    planoNome: null,
    usuarios: 2,
    ultimoAcesso: null,
    donoNome: "Zé",
    donoEmail: "ze@cantina.com",
    criadaEm: "2026-01-10T12:00:00Z",
  },
  unidades: [],
  usuarios: [],
  historico: [],
};

const ativa: Assinatura = {
  organizacaoId: "o1",
  nome: "Cantina do Zé",
  estado: "ativa",
  modo: null,
  desde: null,
  motivo: null,
  testeFim: null,
  periodoPagoAte: "2026-12-30T12:00:00Z",
  toleranciaDias: 5,
  excecaoAte: null,
  leituraAte: null,
  acesso: "total",
  emAtraso: false,
  fimDaTolerancia: null,
  travaDeEmergencia: false,
  alcancaveis: ["em_teste", "suspensa", "bloqueada", "encerrada"],
  agendamentos: [],
  historico: [
    {
      em: "2026-12-01T12:00:00Z",
      por: "Marina Alves",
      acao: "assinatura:suspender",
      de: "ativa",
      para: "suspensa",
      motivo: "Cobrança em aberto",
    },
  ],
  limites: { prorrogarTesteDias: 30, cortesiaDias: 60, excecaoDias: 15 },
  podeLiberarBloqueada: false,
  agora: "2026-12-21T12:00:00Z",
};

const comPermissao = (...nomes: string[]) => ({
  ...perfilSuper,
  permissoes: [...perfilSuper.permissoes, ...nomes.map((n) => `assinatura:${n}`)],
});
const gerente = comPermissao(
  "ver",
  "suspender",
  "bloquear",
  "reativar",
  "prorrogar_teste",
  "agendar_mudanca",
  "cancelar",
);

const rotas = (assinatura: Assinatura, perfil = gerente) => ({
  "POST /control/renovar": json(sessao()),
  "GET /control/eu": json(perfil),
  "GET /control/api/organizacoes/o1": json(ficha),
  "GET /control/api/organizacoes/o1/assinatura": json(assinatura),
});

async function abrirAba() {
  renderizarControl("/organizacoes/o1");
  const user = userEvent.setup();
  await user.click(await screen.findByRole("tab", { name: "Assinatura" }));
  return user;
}

describe("organizacoes: assinatura", () => {
  it("marks the current state in the strip of five and shows the history with before, after and reason", async () => {
    simularApi(rotas(ativa));
    await abrirAba();
    const faixa = await screen.findByRole("list", { name: "Estados da assinatura" });
    const itens = within(faixa).getAllByRole("listitem");
    expect(itens).toHaveLength(5);
    expect(itens.map((i) => i.getAttribute("aria-current"))).toEqual([null, "step", null, null, null]);
    expect(within(itens[1] as HTMLElement).getByText("Estado atual")).toBeInTheDocument();
    expect(within(itens[3] as HTMLElement).getByText("Pode ir para cá")).toBeInTheDocument();
    expect(screen.getByText(/ativa → suspensa/)).toBeInTheDocument();
    expect(screen.getByText(/Cobrança em aberto/)).toBeInTheDocument();
  });

  it("offers only the acts the state allows to this profile", async () => {
    simularApi(rotas(ativa));
    await abrirAba();
    expect(await screen.findByRole("button", { name: "Suspender assinatura" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Bloquear" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Cancelar assinatura" })).toBeInTheDocument();
    // Not the acts of other states, nor the ones this profile has no permission for.
    expect(screen.queryByRole("button", { name: "Converter em assinatura" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Reativar assinatura" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Conceder cortesia" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Encerrar agora" })).not.toBeInTheDocument();
  });

  it("hides every act from a profile that only reads", async () => {
    simularApi(rotas(ativa, comPermissao("ver")));
    await abrirAba();
    expect(await screen.findByText("Ativa: acesso total.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Suspender assinatura" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Bloquear" })).not.toBeInTheDocument();
  });

  it("suspends with the mode and the mandatory reason", async () => {
    const corpos: unknown[] = [];
    simularApi({
      ...rotas(ativa),
      "POST /control/api/organizacoes/o1/assinatura/suspender": (c) => {
        corpos.push(c.body);
        return json({ ...ativa, estado: "suspensa", modo: "nenhum", acesso: "nenhum" });
      },
    });
    const user = await abrirAba();
    await user.click(await screen.findByRole("button", { name: "Suspender assinatura" }));
    await user.selectOptions(screen.getByLabelText("Acesso enquanto durar"), "nenhum");
    await user.click(screen.getAllByRole("button", { name: "Suspender" }).at(-1) as HTMLElement);
    expect(await screen.findByText("Diga o motivo: ele fica no histórico.")).toBeInTheDocument();
    expect(corpos).toEqual([]);
    await user.type(screen.getByLabelText(/Motivo/), "Cobrança em aberto");
    await user.click(screen.getAllByRole("button", { name: "Suspender" }).at(-1) as HTMLElement);
    expect(await screen.findByText("Suspender: feito.")).toBeInTheDocument();
    expect(corpos).toEqual([{ modo: "nenhum", motivo: "Cobrança em aberto" }]);
  });

  it("tells that only the super admin releases a blocked organization and offers no release to others", async () => {
    const bloqueada: Assinatura = {
      ...ativa,
      estado: "bloqueada",
      acesso: "nenhum",
      alcancaveis: ["ativa", "suspensa", "encerrada"],
    };
    simularApi(rotas(bloqueada));
    await abrirAba();
    expect(await screen.findByText("Só o super admin libera uma organização bloqueada.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Reativar assinatura" })).not.toBeInTheDocument();
  });

  it("shows the words of a refusal by limit", async () => {
    const teste: Assinatura = { ...ativa, estado: "em_teste", testeFim: "2026-12-30T12:00:00Z", periodoPagoAte: null };
    simularApi({
      ...rotas(teste),
      "POST /control/api/organizacoes/o1/assinatura/prorrogar-teste": json(
        { codigo: "acima-do-limite", limite: 30 },
        409,
      ),
    });
    const user = await abrirAba();
    await user.click(await screen.findByRole("button", { name: "Prorrogar teste" }));
    expect(screen.getByText("Seu limite: até 30 dias por vez.")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Dias a somar"), "45");
    await user.type(screen.getByLabelText(/Motivo/), "Pedido do cliente");
    await user.click(screen.getAllByRole("button", { name: "Prorrogar" }).at(-1) as HTMLElement);
    expect(await screen.findByText(/acima do limite do seu perfil/)).toBeInTheDocument();
  });

  it("cancels a schedule from the list", async () => {
    const agendada: Assinatura = {
      ...ativa,
      agendamentos: [
        {
          id: "g1",
          para: "suspensa",
          modo: "leitura",
          quando: "2026-12-30T12:00:00Z",
          motivo: "Fim do contrato",
          origem: "agendamento",
        },
      ],
    };
    const corpos: unknown[] = [];
    simularApi({
      ...rotas(agendada),
      "POST /control/api/organizacoes/o1/assinatura/agendamentos/g1/cancelar": (c) => {
        corpos.push(c.body);
        return json(ativa);
      },
    });
    const user = await abrirAba();
    expect(await screen.findByText(/Mudança para suspensa/)).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Cancelar agendamento" }));
    expect(await screen.findByText("Agendamento cancelado.")).toBeInTheDocument();
    expect(corpos).toHaveLength(1);
  });

  it("does not render the acts for an ended organization", async () => {
    simularApi(
      rotas(
        { ...ativa, estado: "encerrada", acesso: "leitura", alcancaveis: [], leituraAte: "2027-03-20T12:00:00Z" },
        comPermissao("ver", "suspender"),
      ),
    );
    await abrirAba();
    expect(await screen.findByText(/Encerrada\. Leitura e exportação até/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Suspender assinatura" })).not.toBeInTheDocument();
    expect(perfilLeitura.permissoes).not.toContain("assinatura:suspender");
  });
});
