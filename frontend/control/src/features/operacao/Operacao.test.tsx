import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const superComEmergencia = { ...perfilSuper, permissoes: [...perfilSuper.permissoes, "seguranca:emergencia"] };
const operacoes = {
  ...perfilSuper,
  perfil: "Operações",
  permissoes: ["plataforma:ver", "operacao:ver_filas_e_jobs"],
};

const painel = (extra: Record<string, unknown> = {}) => ({
  pendentes: 3,
  falhas: 1,
  maisAntigaEm: "2026-12-20T14:30:00Z",
  situacaoDaFila: "com-falhas",
  filas: [{ organizacaoId: "o1", nome: "Bar do Zé", pendentes: 3, falhas: 1, maisAntigaEm: "2026-12-20T14:30:00Z" }],
  rotinas: [
    {
      chave: "entrega-de-eventos",
      nome: "Entrega de eventos (outbox)",
      situacao: "com-falhas",
      detalhe: "1 evento(s) com falha",
    },
    {
      chave: "verificacao-da-auditoria",
      nome: "Verificação da cadeia de auditoria",
      situacao: "integra",
      detalhe: "Todas verificadas, sem violação",
    },
  ],
  auditoria: { situacao: "integra", verificadas: 1, semVerificacao: 0, violacoes: [] },
  impersonacao: { desligada: false, motivo: null, em: null, por: null },
  ...extra,
});

const base = (perfil: unknown, p: unknown = painel()) => ({
  "POST /control/renovar": json(sessao()),
  "GET /control/eu": json(perfil),
  "GET /control/api/operacao/painel": json(p),
});

describe("operação", () => {
  it("shows queues, routines and the audit check with the situation in words, without the emergency zone for who lacks the permission", async () => {
    simularApi(base(operacoes));
    renderizarControl("/operacao");

    expect(await screen.findByRole("table", { name: "Rotinas da plataforma" })).toBeInTheDocument();
    const fila = await screen.findByRole("table", { name: "Organizações com eventos pendentes ou com falha" });
    expect(within(fila).getByText("Bar do Zé")).toBeInTheDocument();
    expect(screen.getAllByText("Com falhas").length).toBeGreaterThan(0);
    expect(screen.getByText("Íntegra")).toBeInTheDocument();
    expect(screen.queryByRole("heading", { name: "Emergência" })).not.toBeInTheDocument();
  });

  it("warns in words when an audit chain is violated", async () => {
    simularApi(
      base(
        operacoes,
        painel({
          auditoria: {
            situacao: "violada",
            verificadas: 1,
            semVerificacao: 0,
            violacoes: [
              {
                organizacaoId: "o1",
                nome: "Bar do Zé",
                sequencia: 7,
                tipo: "alterado",
                verificadoEm: "2026-12-20T14:30:00Z",
              },
            ],
          },
        }),
      ),
    );
    renderizarControl("/operacao");

    expect(await screen.findByText("Cadeia de auditoria violada.")).toBeInTheDocument();
    expect(screen.getByText(/Bar do Zé \(registro #7\)/)).toBeInTheDocument();
  });

  it("asks for CONFIRMAR and a reason before an emergency button sends anything, then sends both", async () => {
    const { chamadas } = simularApi({
      ...base(superComEmergencia),
      "POST /control/api/operacao/emergencia/revogar-todas": json({
        organizacoes: 2,
        sessoes: 5,
        falhas: 0,
        roteiro: null,
      }),
    });
    renderizarControl("/operacao");
    const user = userEvent.setup();

    expect(await screen.findByRole("heading", { name: "Emergência" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Revogar sessões de todos" }));
    const janela = await screen.findByRole("dialog");
    await user.click(within(janela).getByRole("button", { name: "Revogar sessões de todos" }));
    expect(chamadas.some((c) => c.method === "POST" && c.path.includes("emergencia"))).toBe(false);
    expect(
      await within(janela).findByText("Digite CONFIRMAR e diga o motivo (pelo menos 5 letras)."),
    ).toBeInTheDocument();

    await user.type(within(janela).getByLabelText("Motivo"), "Suspeita de vazamento");
    await user.type(within(janela).getByLabelText("Digite CONFIRMAR para continuar"), "CONFIRMAR");
    await user.click(within(janela).getByRole("button", { name: "Revogar sessões de todos" }));

    expect(await within(janela).findByText("5 sessão(ões) revogada(s).")).toBeInTheDocument();
    const envio = chamadas.find((c) => c.path === "/control/api/operacao/emergencia/revogar-todas");
    expect(envio?.body).toEqual({ motivo: "Suspeita de vazamento", confirmacao: "CONFIRMAR" });
  });

  it("shows the runbook steps after rotating secrets", async () => {
    simularApi({
      ...base(superComEmergencia),
      "POST /control/api/operacao/emergencia/rotacionar-segredos": json({
        organizacoes: 1,
        sessoes: 2,
        falhas: 0,
        roteiro: ["Gere o valor novo de cada segredo.", "Troque a chave do app."],
      }),
    });
    renderizarControl("/operacao");
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Revogar sessões e ver o roteiro" }));
    const janela = await screen.findByRole("dialog");
    await user.type(within(janela).getByLabelText("Motivo"), "Chave exposta");
    await user.type(within(janela).getByLabelText("Digite CONFIRMAR para continuar"), "CONFIRMAR");
    await user.click(within(janela).getByRole("button", { name: "Revogar sessões e ver o roteiro" }));

    const roteiro = await within(janela).findByRole("list", { name: "Roteiro de rotação de segredos" });
    await waitFor(() => expect(within(roteiro).getAllByRole("listitem")).toHaveLength(2));
  });

  it("offers to release the impersonation again when it is off", async () => {
    simularApi(
      base(superComEmergencia, painel({ impersonacao: { desligada: true, motivo: "x", em: null, por: "Marina" } })),
    );
    renderizarControl("/operacao");

    expect(await screen.findByRole("button", { name: "Liberar impersonação" })).toBeInTheDocument();
    expect(screen.getByText("desligada")).toBeInTheDocument();
  });
});
