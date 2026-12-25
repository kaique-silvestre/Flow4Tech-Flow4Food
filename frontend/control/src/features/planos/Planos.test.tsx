import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";
import type { Ficha } from "../organizacoes/api";
import { mensagemDaRecusa } from "../organizacoes/texto";
import type { Plano } from "./api";
import { limiteDoCampo } from "./texto";

const plano = (extra: Partial<Plano> = {}): Plano => ({
  id: "p1",
  nome: "Piloto",
  precoMensalEmCentavos: null,
  moeda: "BRL",
  limiteUsuarios: null,
  limiteUnidades: null,
  ativo: true,
  organizacoes: 2,
  maiorUsoDeUsuarios: 4,
  maiorUsoDeUnidades: 1,
  ...extra,
});

const base = (perfil = perfilSuper) => ({
  "POST /control/renovar": json(sessao()),
  "GET /control/eu": json(perfil),
});

describe("planos: catalogo", () => {
  it("lists the plans with price and limits, 'sem preço' and 'sem limite' for the pilot, and the use that guards the limits", async () => {
    simularApi({
      ...base(),
      "GET /control/api/planos": json([
        plano(),
        plano({
          id: "p2",
          nome: "Essencial",
          precoMensalEmCentavos: 9900,
          limiteUsuarios: 10,
          limiteUnidades: 1,
          organizacoes: 0,
        }),
      ]),
    });
    renderizarControl("/planos");
    const piloto = (await screen.findByText("Piloto")).closest("tr");
    expect(piloto).not.toBeNull();
    expect(within(piloto as HTMLElement).getByText("Sem preço")).toBeInTheDocument();
    expect(within(piloto as HTMLElement).getAllByText("Sem limite")).toHaveLength(2);
    expect(within(piloto as HTMLElement).getByText("maior uso: 4 usuários")).toBeInTheDocument();
    const essencial = screen.getByText("Essencial").closest("tr") as HTMLElement;
    expect(within(essencial).getByText(/99,00/)).toBeInTheDocument();
    expect(within(essencial).getByText("10")).toBeInTheDocument();
  });

  it("creates a plan with the price in cents, blank limits as null and the reason", async () => {
    const { chamadas } = simularApi({
      ...base(),
      "GET /control/api/planos": json([plano()]),
      "POST /control/api/planos": json(plano({ id: "p3", nome: "Rede" }), 201),
    });
    renderizarControl("/planos");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: /Novo plano/ }));
    const janela = await screen.findByRole("dialog");
    await user.type(within(janela).getByLabelText("Nome"), "Rede");
    await user.type(within(janela).getByLabelText("Preço mensal"), "29900");
    await user.type(within(janela).getByLabelText("Limite de unidades"), "5");
    await user.type(within(janela).getByLabelText("Motivo"), "Plano para redes");
    await user.click(within(janela).getByRole("button", { name: "Salvar plano" }));
    expect(await screen.findByText("Plano criado.")).toBeInTheDocument();
    const envio = chamadas.find((c) => c.method === "POST" && c.path === "/control/api/planos");
    expect(envio?.body).toEqual({
      nome: "Rede",
      precoMensalEmCentavos: 29900,
      limiteUsuarios: null,
      limiteUnidades: 5,
      ativo: true,
      motivo: "Plano para redes",
    });
  });

  it("shows the server's refusal of a limit below the use with the numbers, and keeps the window open", async () => {
    simularApi({
      ...base(),
      "GET /control/api/planos": json([plano({ limiteUsuarios: 10 })]),
      "PUT /control/api/planos/p1": json({ codigo: "limite-de-usuarios-abaixo-do-uso", usadas: 4, limite: 2 }, 409),
    });
    renderizarControl("/planos");
    const user = userEvent.setup();
    await user.click(await screen.findByText("Piloto"));
    const janela = await screen.findByRole("dialog");
    const campo = within(janela).getByLabelText("Limite de usuários");
    await user.clear(campo);
    await user.type(campo, "2");
    await user.type(within(janela).getByLabelText("Motivo"), "Reduzir");
    await user.click(within(janela).getByRole("button", { name: "Salvar plano" }));
    expect(await within(janela).findByRole("alert")).toHaveTextContent("4 usuários ativos");
    expect(within(janela).getByLabelText("Limite de usuários")).toHaveValue(2);
  });

  it("sets the hot period of a plan, blank meaning the global one, with the reason", async () => {
    const { chamadas } = simularApi({
      ...base(),
      "GET /control/api/planos": json([plano()]),
      "GET /control/api/planos/p1/retencao": json({ planoId: "p1", quenteMeses: null, quenteEfetivoMeses: 24 }),
      "PUT /control/api/planos/p1/retencao": json({ planoId: "p1", quenteMeses: 36, quenteEfetivoMeses: 36 }),
    });
    renderizarControl("/planos");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: "Quente (meses)" }));
    const janela = await screen.findByRole("dialog");
    await user.type(await within(janela).findByLabelText("Quente (meses)"), "36");
    await user.type(within(janela).getByLabelText("Motivo"), "Plano maior");
    await user.click(within(janela).getByRole("button", { name: "Salvar retenção" }));
    expect(await screen.findByText("Retenção do plano atualizada.")).toBeInTheDocument();
    const envio = chamadas.find((c) => c.method === "PUT" && c.path === "/control/api/planos/p1/retencao");
    expect(envio?.body).toEqual({ quenteMeses: 36, motivo: "Plano maior" });
  });

  it("lets a read-only profile see the plans but not create or edit them", async () => {
    simularApi({ ...base(perfilLeitura), "GET /control/api/planos": json([plano()]) });
    renderizarControl("/planos");
    expect(await screen.findByText("Piloto")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Novo plano/ })).not.toBeInTheDocument();
  });

  it("reads a limit field: blank is no limit, whole numbers from 1 are limits, the rest is invalid", () => {
    expect(limiteDoCampo("")).toBeNull();
    expect(limiteDoCampo("7")).toBe(7);
    expect(limiteDoCampo("0")).toBeUndefined();
    expect(limiteDoCampo("1.5")).toBeUndefined();
    expect(mensagemDaRecusa("limite-de-usuarios")).toContain("Limite de usuários do plano");
  });
});

describe("planos: aba da organizacao", () => {
  const ficha = (extra: Partial<Ficha["resumo"]> = {}): Ficha => ({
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
      limiteDeUnidades: null,
      limiteProprio: null,
      usuarios: 3,
      limiteDeUsuarios: null,
      planoId: "p1",
      planoNome: "Piloto",
      ultimoAcesso: null,
      donoNome: null,
      donoEmail: null,
      criadaEm: "2026-01-10T12:00:00Z",
      ...extra,
    },
    unidades: [],
    usuarios: [],
    historico: [
      {
        em: "2026-02-01T10:00:00Z",
        por: "marina@flow4tech.com.br",
        acao: "organizacao:trocar-plano",
        motivo: "upgrade",
      },
    ],
  });

  it("shows the plan, the use against 'sem limite' and the history of switches", async () => {
    simularApi({
      ...base(),
      "GET /control/api/organizacoes/o1": json(ficha()),
      "GET /control/api/planos": json([plano()]),
      "GET /control/api/organizacoes/o1/retencao": json({
        global: { quenteMeses: 24, financeiroMeses: 60, vendasMeses: 60, auditoriaMeses: 60 },
        planoId: "p1",
        planoNome: "Piloto",
        quenteDoPlanoMeses: 36,
        quenteEfetivoMeses: 36,
        exclusaoDefinitivaLigada: false,
      }),
    });
    renderizarControl("/organizacoes/o1");
    await userEvent.setup().click(await screen.findByRole("tab", { name: "Plano" }));
    expect(await screen.findByText("3 (sem limite)")).toBeInTheDocument();
    expect(await screen.findByText("36 meses")).toBeInTheDocument();
    expect(screen.getByText("definido pelo plano Piloto")).toBeInTheDocument();
    expect(screen.getByText(/Exclusão definitiva desligada/)).toBeInTheDocument();
    expect(screen.getAllByText("Piloto").length).toBeGreaterThan(0);
    expect(screen.getByText(/upgrade/)).toBeInTheDocument();
  });

  it("switches the plan with the chosen plan and the reason, and explains a refusal below the use", async () => {
    let recusar = true;
    const { chamadas } = simularApi({
      ...base(),
      "GET /control/api/organizacoes/o1": json(ficha()),
      "GET /control/api/planos": json([
        plano(),
        plano({ id: "p2", nome: "Essencial", precoMensalEmCentavos: 9900, limiteUsuarios: 2, limiteUnidades: 1 }),
      ]),
      "PUT /control/api/organizacoes/o1/plano": () => {
        if (recusar) {
          recusar = false;
          return json({ codigo: "limite-de-usuarios-abaixo-do-uso" }, 409);
        }

        return json(ficha({ planoId: "p2", planoNome: "Essencial" }).resumo);
      },
    });
    renderizarControl("/organizacoes/o1");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("tab", { name: "Plano" }));
    await user.click(await screen.findByRole("button", { name: "Trocar plano" }));
    const janela = await screen.findByRole("dialog");
    await user.selectOptions(await within(janela).findByLabelText("Novo plano"), "p2");
    await user.type(within(janela).getByLabelText("Motivo"), "Downgrade pedido");
    await user.click(within(janela).getByRole("button", { name: "Trocar plano" }));
    expect(await within(janela).findByRole("alert")).toHaveTextContent("limite de usuários");

    await user.click(within(janela).getByRole("button", { name: "Trocar plano" }));
    expect(await screen.findByText("Plano trocado.")).toBeInTheDocument();
    const envios = chamadas.filter((c) => c.method === "PUT" && c.path === "/control/api/organizacoes/o1/plano");
    expect(envios.at(-1)?.body).toEqual({ planoId: "p2", motivo: "Downgrade pedido" });
  });

  it("hides the switch from who cannot manage plans", async () => {
    simularApi({
      ...base(perfilLeitura),
      "GET /control/api/organizacoes/o1": json(ficha()),
      "GET /control/api/planos": json([plano()]),
    });
    renderizarControl("/organizacoes/o1");
    await userEvent.setup().click(await screen.findByRole("tab", { name: "Plano" }));
    expect(
      await screen.findByText("Nenhuma troca de plano registrada.", {}, { timeout: 100 }).catch(() => null),
    ).toBeNull();
    expect(screen.queryByRole("button", { name: "Trocar plano" })).not.toBeInTheDocument();
  });
});
