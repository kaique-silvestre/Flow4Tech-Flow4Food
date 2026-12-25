import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";
import type { Parametros, VersaoDoHistorico } from "./api";

afterEach(() => {
  vi.unstubAllGlobals();
});

const padrao = (): Parametros => ({
  assinaturas: {
    testeDias: 30,
    toleranciaDias: 5,
    fimDoTeste: "suspensa",
    acessoDaSuspensa: "somente-leitura",
    janelaDeLeituraDias: 90,
    retencaoMeses: 12,
    limites: {
      prorrogarTesteFinanceiroDias: 30,
      prorrogarTesteOperacoesDias: 15,
      cortesiaDias: 60,
      excecaoDias: 15,
      ajustePercentual: 20,
    },
  },
  plataforma: {
    contatoEmail: "suporte@flow4tech.com.br",
    contatoTelefone: "",
    limiteUsuarios: 15,
    limiteUnidades: 1,
    textoSuspensa: "Acesso em pausa.",
    textoBloqueada: "Acesso bloqueado.",
    textoEncerrada: "Assinatura encerrada.",
  },
  retencao: {
    quenteMeses: 24,
    financeiroMeses: 60,
    vendasMeses: 60,
    auditoriaMeses: 60,
    anexosMeses: 60,
    notificacoesDias: 90,
    logTecnicoDias: 30,
    avisoDias: 15,
  },
  acesso: {
    ips: [
      { endereco: "203.0.113.10", descricao: "Escritório" },
      { endereco: "198.51.100.0/24", descricao: "VPN" },
    ],
  },
});

const completo = {
  ...perfilSuper,
  permissoes: [...perfilSuper.permissoes, "configuracao_plataforma:editar", "assinatura:configurar_politicas"],
};
const semPoliticas = { ...perfilSuper, permissoes: [...perfilSuper.permissoes, "configuracao_plataforma:editar"] };

const versao = (n: number, extra: Partial<VersaoDoHistorico> = {}): VersaoDoHistorico => ({
  versao: n,
  motivo: `Motivo ${n} da mudança`,
  administradorId: "a1",
  administradorNome: "Marina Alves",
  criadaEm: "2026-12-20T15:00:00Z",
  alterados: ["assinaturas.testeDias"],
  parametros: padrao(),
  ...extra,
});

function abrir(
  perfil: typeof perfilSuper,
  rotas: Record<string, Parameters<typeof simularApi>[0][string]> = {},
  vigente = 3,
) {
  const api = simularApi({
    "POST /control/renovar": json(sessao()),
    "GET /control/eu": json(perfil),
    "GET /control/api/parametros": json({ versao: vigente, parametros: padrao() }),
    "GET /control/api/parametros/historico": json([
      versao(3),
      versao(2, { restauraVersao: 1, alterados: ["plataforma.contatoEmail"] }),
      versao(1),
    ]),
    ...rotas,
  });
  renderizarControl("/configuracoes");
  return api;
}

const barra = () => screen.queryByRole("region", { name: "Alterações não salvas" });
const erroDeLista = (codigo: string) =>
  json({ codigo: "invalido", problemas: [{ campo: "acesso.ips", codigo }], versaoAtual: null }, 400);

describe("configurações: leitura e rascunho", () => {
  it("shows the approved defaults and keeps one draft across the tabs, with the unsaved bar and discard", async () => {
    abrir(completo);
    const user = userEvent.setup();
    expect(await screen.findByLabelText(/Duração padrão do teste/)).toHaveValue(30);
    expect(screen.getByLabelText(/Tolerância de atraso/)).toHaveValue(5);
    expect(screen.getByLabelText(/Janela de leitura após encerrar/)).toHaveValue(90);
    expect(screen.getByLabelText("Ao fim do teste")).toHaveValue("suspensa");
    expect(screen.getByLabelText(/Prorrogar teste: Financeiro/)).toHaveValue(30);
    expect(screen.getByLabelText(/Prorrogar teste: Operações/)).toHaveValue(15);
    expect(screen.getByLabelText(/Cortesia: limite/)).toHaveValue(60);
    expect(screen.getByLabelText(/Exceção manual: limite/)).toHaveValue(15);
    expect(screen.getByLabelText(/Ajuste de cobrança: limite/)).toHaveValue(20);
    expect(barra()).not.toBeInTheDocument();

    await user.clear(screen.getByLabelText(/Duração padrão do teste/));
    await user.type(screen.getByLabelText(/Duração padrão do teste/), "45");
    expect(within(barra() as HTMLElement).getByText("1")).toBeInTheDocument();
    await user.click(screen.getByRole("tab", { name: "Plataforma" }));
    await user.clear(await screen.findByLabelText("E-mail de suporte"));
    await user.type(screen.getByLabelText("E-mail de suporte"), "ajuda@flow4tech.com.br");
    expect(barra()).toHaveTextContent("2 alterações não salvas");
    await user.click(screen.getByRole("tab", { name: "Assinaturas" }));
    expect(await screen.findByLabelText(/Duração padrão do teste/)).toHaveValue(45);

    await user.click(screen.getByRole("button", { name: "Descartar" }));
    expect(screen.getByLabelText(/Duração padrão do teste/)).toHaveValue(30);
    expect(barra()).not.toBeInTheDocument();
  });

  it("shows the retention group in the Plataforma tab and counts a change to it", async () => {
    abrir(completo);
    const user = userEvent.setup();
    await user.click(await screen.findByRole("tab", { name: "Plataforma" }));
    expect(await screen.findByLabelText(/Dados quentes/)).toHaveValue(24);
    expect(screen.getByLabelText(/Log técnico/)).toHaveValue(30);
    await user.clear(screen.getByLabelText(/Dados quentes/));
    await user.type(screen.getByLabelText(/Dados quentes/), "36");
    expect(barra()).toHaveTextContent("1 alteração não salva");
  });

  it("is read-only for a profile without the edit permission, and says which one is missing", async () => {
    abrir(perfilSuper);
    const user = userEvent.setup();
    expect(await screen.findByLabelText(/Duração padrão do teste/)).toBeDisabled();
    expect(screen.getByText("configuracao_plataforma:editar")).toBeInTheDocument();
    await user.click(screen.getByRole("tab", { name: "Acesso e IP" }));
    expect(await screen.findByText("203.0.113.10")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Adicionar IP" })).not.toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Remover 203/ })).not.toBeInTheDocument();
    await user.click(screen.getByRole("tab", { name: "Histórico" }));
    expect(await screen.findByText("Versão 2")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Restaurar a versão/ })).not.toBeInTheDocument();
  });

  it("keeps the subscription policy read-only without its own permission while the other tabs stay editable", async () => {
    abrir(semPoliticas);
    const user = userEvent.setup();
    expect(await screen.findByLabelText(/Duração padrão do teste/)).toBeDisabled();
    expect(screen.getByText("assinatura:configurar_politicas")).toBeInTheDocument();
    await user.click(screen.getByRole("tab", { name: "Plataforma" }));
    expect(await screen.findByLabelText("E-mail de suporte")).toBeEnabled();
  });

  it("answers an empty number on its field and sends nothing", async () => {
    const { chamadas } = abrir(completo);
    const user = userEvent.setup();
    await user.clear(await screen.findByLabelText(/Duração padrão do teste/));
    await user.click(screen.getByRole("button", { name: "Salvar…" }));
    expect(await screen.findByText("Preencha este campo.")).toBeInTheDocument();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(chamadas.some((c) => c.method === "PUT")).toBe(false);
  });
});

describe("configurações: salvar e restaurar", () => {
  it("lists the changes, asks for the reason, sends the version it read and shows the new version", async () => {
    const { chamadas } = abrir(completo, {
      "PUT /control/api/parametros": (c) => {
        const corpo = c.body as { motivo: string; parametros: Parametros };
        return corpo.motivo.trim() === ""
          ? json(
              { codigo: "invalido", problemas: [{ campo: "motivo", codigo: "obrigatorio" }], versaoAtual: null },
              400,
            )
          : json({ versao: 4, parametros: corpo.parametros });
      },
    });
    const user = userEvent.setup();
    await user.clear(await screen.findByLabelText(/Duração padrão do teste/));
    await user.type(screen.getByLabelText(/Duração padrão do teste/), "45");
    await user.click(screen.getByRole("button", { name: "Salvar…" }));
    const folha = await screen.findByRole("dialog");
    expect(within(folha).getByText(/30 dias → 45 dias/)).toBeInTheDocument();

    await user.click(within(folha).getByRole("button", { name: "Salvar" }));
    expect(await within(folha).findByText("Preencha este campo.")).toBeInTheDocument();

    await user.type(within(folha).getByLabelText("Motivo"), "Piloto precisa de mais tempo");
    await user.click(within(folha).getByRole("button", { name: "Salvar" }));
    expect(await screen.findByText("Configuração salva como versão 4.")).toBeInTheDocument();
    const put = chamadas.filter((c) => c.method === "PUT").at(-1);
    expect(put?.body).toMatchObject({
      versaoBase: 3,
      motivo: "Piloto precisa de mais tempo",
      parametros: { assinaturas: { testeDias: 45 } },
    });
    expect(put?.headers.get("X-F4T-Csrf")).toBe("1");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
    expect(barra()).not.toBeInTheDocument();
    expect(screen.getByLabelText(/Duração padrão do teste/)).toHaveValue(45);
  });

  it("shows a newer version saved by someone else and offers to reload", async () => {
    abrir(completo, {
      "PUT /control/api/parametros": json({ codigo: "versao-desatualizada", problemas: [], versaoAtual: 5 }, 409),
    });
    const user = userEvent.setup();
    await user.clear(await screen.findByLabelText(/Duração padrão do teste/));
    await user.type(screen.getByLabelText(/Duração padrão do teste/), "45");
    await user.click(screen.getByRole("button", { name: "Salvar…" }));
    const folha = await screen.findByRole("dialog");
    await user.type(within(folha).getByLabelText("Motivo"), "Mais tempo para o piloto");
    await user.click(within(folha).getByRole("button", { name: "Salvar" }));
    expect(await within(folha).findByText(/Outra pessoa salvou a versão 5/)).toBeInTheDocument();
    expect(within(folha).getByRole("button", { name: "Recarregar" })).toBeInTheDocument();
  });

  it("restores an old version with a reason against the version it read", async () => {
    const { chamadas } = abrir(completo, {
      "POST /control/api/parametros/restaurar": json({ versao: 4, parametros: padrao() }),
    });
    const user = userEvent.setup();
    await user.click(await screen.findByRole("tab", { name: "Histórico" }));
    expect(await screen.findByText("Versão 3")).toBeInTheDocument();
    expect(screen.getByText("vigente")).toBeInTheDocument();
    expect(screen.getByText(/Restaura a versão 1/)).toBeInTheDocument();
    expect(screen.getAllByText(/Marina Alves/).length).toBeGreaterThan(0);
    expect(screen.queryByRole("button", { name: "Restaurar a versão 3" })).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Restaurar a versão 1" }));
    const folha = await screen.findByRole("dialog");
    expect(within(folha).getByRole("heading", { name: "Restaurar a versão 1" })).toBeInTheDocument();
    await user.type(within(folha).getByLabelText("Motivo"), "Voltar ao que funcionava");
    await user.click(within(folha).getByRole("button", { name: "Restaurar" }));
    expect(await screen.findByText("Configuração salva como versão 4.")).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/control/api/parametros/restaurar")?.body).toEqual({
      versao: 1,
      versaoBase: 3,
      motivo: "Voltar ao que funcionava",
    });
  });
});

describe("configurações: acesso e IP", () => {
  it("tags the callers own address and adds an address to the draft", async () => {
    abrir(completo);
    const user = userEvent.setup();
    await user.click(await screen.findByRole("tab", { name: "Acesso e IP" }));
    const minha = (await screen.findByText("203.0.113.10")).closest("li") as HTMLElement;
    expect(within(minha).getByText("seu IP")).toBeInTheDocument();
    expect(
      within(screen.getByText("198.51.100.0/24").closest("li") as HTMLElement).queryByText("seu IP"),
    ).not.toBeInTheDocument();

    await user.type(screen.getByLabelText("Novo endereço"), "192.0.2.1");
    await user.type(screen.getByLabelText("Descrição"), "Casa da Marina");
    await user.click(screen.getByRole("button", { name: "Adicionar IP" }));
    expect(await screen.findByText("192.0.2.1")).toBeInTheDocument();
    expect(screen.getByText("Casa da Marina")).toBeInTheDocument();
    expect(barra()).toHaveTextContent("1 alteração não salva");
  });

  it("shows the server refusal to remove the own address and keeps the draft", async () => {
    const { chamadas } = abrir(completo, { "PUT /control/api/parametros": erroDeLista("remove-o-proprio-ip") });
    const user = userEvent.setup();
    await user.click(await screen.findByRole("tab", { name: "Acesso e IP" }));
    await user.click(await screen.findByRole("button", { name: "Remover 203.0.113.10" }));
    await user.click(screen.getByRole("button", { name: "Salvar…" }));
    await user.type(within(await screen.findByRole("dialog")).getByLabelText("Motivo"), "Tirar o escritório antigo");
    await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Salvar" }));

    const aviso = await screen.findByText(/Não é possível remover o seu próprio IP/);
    expect(aviso).toBeInTheDocument();
    expect(chamadas.filter((c) => c.method === "PUT")).toHaveLength(1);
    const enviado = chamadas.find((c) => c.method === "PUT")?.body as { parametros: Parametros } | undefined;
    expect(enviado?.parametros.acesso.ips).toEqual([{ endereco: "198.51.100.0/24", descricao: "VPN" }]);
    await waitFor(() => expect(screen.queryByRole("dialog")).not.toBeInTheDocument());
    expect(barra()).toHaveTextContent("1 alteração não salva");
  });

  it("shows the refusal to empty the list", async () => {
    abrir(completo, { "PUT /control/api/parametros": erroDeLista("lista-vazia") });
    const user = userEvent.setup();
    await user.click(await screen.findByRole("tab", { name: "Acesso e IP" }));
    await user.click(await screen.findByRole("button", { name: "Remover 203.0.113.10" }));
    await user.click(screen.getByRole("button", { name: "Remover 198.51.100.0/24" }));
    await user.click(screen.getByRole("button", { name: "Salvar…" }));
    await user.type(
      within(await screen.findByRole("dialog")).getByLabelText("Motivo"),
      "Esvaziar a lista de enderecos",
    );
    await user.click(within(screen.getByRole("dialog")).getByRole("button", { name: "Salvar" }));
    expect(await screen.findByText(/não pode ficar vazia/)).toBeInTheDocument();
  });
});
