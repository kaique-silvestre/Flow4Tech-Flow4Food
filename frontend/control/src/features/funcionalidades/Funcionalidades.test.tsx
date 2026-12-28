import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const gerente = { ...perfilSuper, permissoes: [...perfilSuper.permissoes, "feature_flag:gerenciar"] };
const catalogo = [
  { chave: "estoque", nome: "Estoque", grupo: "Gestão", ligadaPorPadrao: true },
  { chave: "compras", nome: "Compras", grupo: "Gestão", ligadaPorPadrao: true },
];
const matriz = (regras: unknown[] = [], podeAlterarGlobal = true) => ({ catalogo, regras, podeAlterarGlobal });

describe("funcionalidades", () => {
  it("shows an area that is born off as off while no rule turns it on", async () => {
    const evento = {
      chave: "resultado-de-evento",
      nome: "Resultado por evento",
      grupo: "Gestão",
      ligadaPorPadrao: false,
    };
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(gerente),
      "GET /control/api/funcionalidades": json({ ...matriz(), catalogo: [...catalogo, evento] }),
    });
    renderizarControl("/funcionalidades");
    expect(
      await screen.findByRole("switch", { name: "Resultado por evento para todas as organizações" }),
    ).not.toBeChecked();
    expect(screen.getByRole("switch", { name: "Estoque para todas as organizações" })).toBeChecked();
  });

  it("shows every area with its state for all organizations and the exceptions with who set them", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(gerente),
      "GET /control/api/funcionalidades": json(
        matriz([
          {
            funcionalidade: "estoque",
            organizacaoId: null,
            organizacaoNome: null,
            unidadeId: null,
            unidadeNome: null,
            ligada: false,
            motivo: "piloto",
            autor: "Ana",
            alteradaEm: "2026-12-20T10:00:00Z",
          },
          {
            funcionalidade: "compras",
            organizacaoId: "o1",
            organizacaoNome: "Bar do Zé",
            unidadeId: "u1",
            unidadeNome: "Centro",
            ligada: true,
            motivo: "teste da casa",
            autor: "Rui",
            alteradaEm: "2026-12-20T10:00:00Z",
          },
        ]),
      ),
      "GET /control/api/organizacoes": json({ itens: [], total: 0, pagina: 1, tamanho: 100, contagens: {} }),
    });
    renderizarControl("/funcionalidades");
    expect(await screen.findByText("Desligada para todas")).toBeInTheDocument();
    expect(screen.getByText("Ligada para todas")).toBeInTheDocument();
    expect(screen.getByText(/Compras · Bar do Zé · Centro/)).toBeInTheDocument();
    expect(screen.getByText(/Rui: teste da casa/)).toBeInTheDocument();
  });

  it("shows an area born off as off while no rule names it", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(gerente),
      "GET /control/api/funcionalidades": json({
        catalogo: [{ chave: "margem", nome: "Lucro por produto", grupo: "Gestão", ligadaPorPadrao: false }],
        regras: [],
        podeAlterarGlobal: true,
      }),
      "GET /control/api/organizacoes": json({ itens: [], total: 0, pagina: 1, tamanho: 100, contagens: {} }),
    });
    renderizarControl("/funcionalidades");
    expect(await screen.findByText("Desligada para todas")).toBeInTheDocument();
    expect(screen.getByRole("switch", { name: "Lucro por produto para todas as organizações" })).not.toBeChecked();
  });

  it("asks how many organizations change and sends the change with the reason only after the confirmation", async () => {
    const usuario = userEvent.setup();
    const { chamadas } = simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(gerente),
      "GET /control/api/funcionalidades": json(matriz()),
      "GET /control/api/organizacoes": json({ itens: [], total: 0, pagina: 1, tamanho: 100, contagens: {} }),
      "POST /control/api/funcionalidades/previa": json({ afetadas: 7 }),
      "PUT /control/api/funcionalidades": json({ afetadas: 7 }),
    });
    renderizarControl("/funcionalidades");
    await usuario.click(await screen.findByRole("switch", { name: "Estoque para todas as organizações" }));
    const folha = await screen.findByRole("dialog");
    expect(await within(folha).findByText("7 organizações mudam de estado.")).toBeInTheDocument();
    const confirmar = within(folha).getByRole("button", { name: "Confirmar" });
    expect(confirmar).toBeDisabled();
    await usuario.type(within(folha).getByLabelText("Motivo"), "liberacao aos poucos");
    await usuario.click(confirmar);
    await waitFor(() => expect(chamadas.some((c) => c.method === "PUT")).toBe(true));
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      funcionalidade: "estoque",
      organizacaoAlvo: null,
      unidadeAlvo: null,
      ligada: false,
      motivo: "liberacao aos poucos",
    });
  });

  it("shows an area that is born off as off for all while no rule names it", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(gerente),
      "GET /control/api/funcionalidades": json({
        ...matriz(),
        catalogo: [{ chave: "orcamento", nome: "Orçamento", grupo: "Gestão", ligadaPorPadrao: false }],
      }),
      "GET /control/api/organizacoes": json({ itens: [], total: 0, pagina: 1, tamanho: 100, contagens: {} }),
    });
    renderizarControl("/funcionalidades");
    expect(await screen.findByText("Desligada para todas")).toBeInTheDocument();
    expect(screen.getByRole("switch", { name: "Orçamento para todas as organizações" })).not.toBeChecked();
  });

  it("is read-only without the permission: the switches are off and there is no form", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(perfilLeitura),
      "GET /control/api/funcionalidades": json(matriz()),
    });
    renderizarControl("/funcionalidades");
    expect(await screen.findByText("Só leitura")).toBeInTheDocument();
    expect(screen.getByRole("switch", { name: "Estoque para todas as organizações" })).toBeDisabled();
    expect(screen.queryByText("Nova exceção")).not.toBeInTheDocument();
  });

  it("shows a column per plan that follows the rule for all until the plan has its own, and sends the plan as the target", async () => {
    const usuario = userEvent.setup();
    const { chamadas } = simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(gerente),
      "GET /control/api/funcionalidades": json({
        ...matriz([
          {
            funcionalidade: "compras",
            organizacaoId: null,
            organizacaoNome: null,
            unidadeId: null,
            unidadeNome: null,
            planoId: "p1",
            planoNome: "Essencial",
            ligada: false,
            motivo: "so no completo",
            autor: "Ana",
            alteradaEm: "2026-12-20T10:00:00Z",
          },
        ]),
        planos: [
          { id: "p1", nome: "Essencial", ativo: true },
          { id: "p2", nome: "Completo", ativo: true },
        ],
      }),
      "GET /control/api/organizacoes": json({ itens: [], total: 0, pagina: 1, tamanho: 100, contagens: {} }),
      "POST /control/api/funcionalidades/previa": json({ afetadas: 2 }),
      "PUT /control/api/funcionalidades": json({ afetadas: 2 }),
    });
    renderizarControl("/funcionalidades");
    const comprasEssencial = await screen.findByRole("switch", { name: "Compras no plano Essencial" });
    expect(comprasEssencial).toHaveAttribute("aria-checked", "false");
    expect(screen.getByRole("switch", { name: "Compras no plano Completo" })).toHaveAttribute("aria-checked", "true");
    expect(screen.getByText(/Compras · Plano Essencial/)).toBeInTheDocument();

    await usuario.click(screen.getByRole("switch", { name: "Estoque no plano Completo" }));
    const folha = await screen.findByRole("dialog");
    expect(await within(folha).findByText("2 organizações mudam de estado.")).toBeInTheDocument();
    await usuario.type(within(folha).getByLabelText("Motivo"), "so no plano essencial");
    await usuario.click(within(folha).getByRole("button", { name: "Confirmar" }));
    await waitFor(() => expect(chamadas.some((c) => c.method === "PUT")).toBe(true));
    expect(chamadas.find((c) => c.method === "PUT")?.body).toEqual({
      funcionalidade: "estoque",
      organizacaoAlvo: null,
      unidadeAlvo: null,
      planoAlvo: "p2",
      ligada: false,
      motivo: "so no plano essencial",
    });
  });
});
