import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";
import type { Ficha } from "../organizacoes/api";
import type { Situacao } from "./api";

afterEach(() => {
  vi.unstubAllGlobals();
});

const suporte = {
  ...perfilSuper,
  id: "a3",
  nome: "Bia Nogueira",
  perfil: "Suporte",
  permissoes: ["plataforma:ver", "organizacao:ver", "suporte:impersonar"],
};

const ficha: Ficha = {
  resumo: {
    id: "o1",
    nome: "Cantina do Zé",
    documento: null,
    contatoEmail: null,
    contatoTelefone: null,
    situacao: "suspensa",
    suspensaEm: "2026-12-01T00:00:00Z",
    suspensaoMotivo: "Pagamento atrasado",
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
  unidades: [{ id: "u1", nome: "Matriz" }],
  usuarios: [],
  historico: [],
};

const usuarios = {
  unidades: [{ id: "u1", nome: "Matriz" }],
  usuarios: [
    {
      id: "c1",
      nome: "Zé",
      email: "ze@cantina.com",
      usuario: null,
      dono: true,
      ativo: true,
      deveTrocarSenha: false,
      credencialExpiraEm: null,
      ultimoAcesso: null,
      perfis: [],
      unidades: [],
    },
    {
      id: "c2",
      nome: "Lia",
      email: null,
      usuario: "lia",
      dono: false,
      ativo: true,
      deveTrocarSenha: false,
      credencialExpiraEm: null,
      ultimoAcesso: null,
      perfis: [],
      unidades: [],
    },
    {
      id: "c3",
      nome: "Inativo",
      email: null,
      usuario: "off",
      dono: false,
      ativo: false,
      deveTrocarSenha: false,
      credencialExpiraEm: null,
      ultimoAcesso: null,
      perfis: [],
      unidades: [],
    },
  ],
};

const situacao = (extra: Partial<Situacao> = {}): Situacao => ({
  permitido: true,
  razao: null,
  livre: false,
  permiteEscrita: false,
  minutosMaximos: 30,
  motivoObrigatorio: true,
  desligada: false,
  ...extra,
});

const rotas = (perfil = suporte, s: Situacao = situacao()) => ({
  "POST /control/renovar": json(sessao()),
  "GET /control/eu": json(perfil),
  "GET /control/api/organizacoes/o1": json(ficha),
  "GET /control/api/organizacoes/o1/impersonacao": json(s),
  "GET /control/api/organizacoes/o1/usuarios": json(usuarios),
});

describe("impersonar na ficha da organizacao", () => {
  it("asks the person, mode, duration and reason within the policy and opens the app with the code in the fragment", async () => {
    const abrir = vi.fn();
    vi.stubGlobal("open", abrir);
    const { chamadas } = simularApi({
      ...rotas(),
      "POST /control/api/organizacoes/o1/impersonacao": json(
        {
          impersonacaoId: "i1",
          codigo: "i1.abc.def",
          expiraEm: "2026-12-20T12:01:30Z",
          usuarioNome: "Lia",
          modo: "leitura",
          minutos: 30,
          urlDoApp: "https://app.flow4.test/#imp=i1.abc.def",
        },
        201,
      ),
    });
    renderizarControl("/organizacoes/o1");
    const user = userEvent.setup();
    // It works with the organization suspended: the button is there and enabled. The page is lazy: a cold CI worker took over the default 1 s to show it (F4-0295).
    const botao = await screen.findByRole("button", { name: "Impersonar" }, { timeout: 5000 });
    await waitFor(() => expect(botao).toBeEnabled());
    await user.click(botao);
    const janela = await screen.findByRole("dialog", { name: "Impersonar em Cantina do Zé" });
    await waitFor(() => expect(within(janela).getByRole("option", { name: "Lia" })).toBeInTheDocument());
    // Only the active people; only the durations up to the ceiling of the policy; write is closed.
    expect(within(janela).queryByRole("option", { name: "Inativo" })).not.toBeInTheDocument();
    const duracoes = within(within(janela).getByLabelText("Duração"))
      .getAllByRole("option")
      .map((o) => o.textContent);
    expect(duracoes).toEqual(["5 minutos", "10 minutos", "15 minutos", "30 minutos"]);
    expect(within(janela).getByRole("option", { name: "Leitura e escrita" })).toBeDisabled();
    await user.selectOptions(within(janela).getByLabelText("Entrar como"), "c2");
    await user.selectOptions(within(janela).getByLabelText("Duração"), "30");

    // The reason is mandatory by the policy: nothing is sent without it.
    await user.click(within(janela).getByRole("button", { name: "Iniciar sessão" }));
    expect(await within(janela).findByText(/exige o motivo/)).toBeInTheDocument();
    expect(chamadas.some((c) => c.method === "POST" && c.path.endsWith("/impersonacao"))).toBe(false);

    await user.type(within(janela).getByLabelText("Motivo ou chamado"), "Chamado 482: caixa nao fecha");
    await user.click(within(janela).getByRole("button", { name: "Iniciar sessão" }));

    expect(await within(janela).findByText(/Pronto: o app abriu/)).toBeInTheDocument();
    const pedido = chamadas.find((c) => c.method === "POST" && c.path === "/control/api/organizacoes/o1/impersonacao");
    expect(pedido?.body).toEqual({
      contaId: "c2",
      modo: "leitura",
      minutos: 30,
      motivo: "Chamado 482: caixa nao fecha",
    });
    expect(abrir).toHaveBeenCalledWith("https://app.flow4.test/#imp=i1.abc.def", "_blank", "noopener");
  });

  it("says the server's refusal in the window and keeps what was typed", async () => {
    simularApi({
      ...rotas(),
      "POST /control/api/organizacoes/o1/impersonacao": json({ codigo: "tempo-excedido" }, 403),
    });
    renderizarControl("/organizacoes/o1");
    const user = userEvent.setup();
    const botao = await screen.findByRole("button", { name: "Impersonar" });
    await waitFor(() => expect(botao).toBeEnabled());
    await user.click(botao);
    const janela = await screen.findByRole("dialog", { name: "Impersonar em Cantina do Zé" });
    await waitFor(() => expect(within(janela).getByRole("option", { name: "Lia" })).toBeInTheDocument());
    await user.type(within(janela).getByLabelText("Motivo ou chamado"), "Ver o caixa");
    await user.click(within(janela).getByRole("button", { name: "Iniciar sessão" }));

    expect(await within(janela).findByText("A duração passa do limite da sua política.")).toBeInTheDocument();
    expect(within(janela).getByLabelText("Motivo ou chamado")).toHaveValue("Ver o caixa");
  });

  it("offers the free administrator write mode, no time limit and an optional reason", async () => {
    simularApi(
      rotas(
        { ...suporte, perfil: "Super admin" },
        situacao({ livre: true, permiteEscrita: true, minutosMaximos: null, motivoObrigatorio: false }),
      ),
    );
    renderizarControl("/organizacoes/o1");
    const user = userEvent.setup();
    const botao = await screen.findByRole("button", { name: "Impersonar" });
    await waitFor(() => expect(botao).toBeEnabled());
    await user.click(botao);
    const janela = await screen.findByRole("dialog", { name: "Impersonar em Cantina do Zé" });
    expect(within(janela).getByRole("option", { name: "Leitura e escrita" })).toBeEnabled();
    expect(within(janela).getByRole("option", { name: "Sem limite de tempo" })).toBeInTheDocument();
    expect(within(janela).getByLabelText(/Motivo ou chamado \(opcional/)).toBeInTheDocument();
  });

  it("disables the button with the reason when the global switch is off", async () => {
    simularApi(rotas(suporte, situacao({ permitido: false, razao: "impersonacao-desligada", desligada: true })));
    renderizarControl("/organizacoes/o1");
    const botao = await screen.findByRole("button", { name: "Impersonar" });
    await waitFor(() => expect(botao).toHaveAttribute("title", expect.stringContaining("desligada por emergência")));
    expect(botao).toBeDisabled();
  });

  it("does not show the button to a profile without the impersonation permission", async () => {
    simularApi({
      ...rotas({ ...suporte, permissoes: ["plataforma:ver", "organizacao:ver"] }),
    });
    renderizarControl("/organizacoes/o1");
    await screen.findByRole("heading", { name: "Cantina do Zé" });
    expect(screen.queryByRole("button", { name: "Impersonar" })).not.toBeInTheDocument();
  });
});

describe("politica na ficha do administrador", () => {
  const bia = {
    id: "d1",
    nome: "Bia Nogueira",
    email: "bia@flow4tech.com.br",
    perfil: "suporte",
    superAdmin: false,
    ativo: true,
    pendente: false,
    ultimoLoginEm: "2026-12-20T12:00:00Z",
    ultimoIp: "203.0.113.20",
  };
  const base = {
    "POST /control/renovar": json(sessao()),
    "GET /control/eu": json({
      ...perfilSuper,
      permissoes: [...perfilSuper.permissoes, "suporte:impersonar_politica_configurar"],
    }),
    "GET /control/api/administradores": json([bia]),
    "GET /control/api/perfis": json({ perfis: ["super", "suporte"], permissoes: [] }),
    "GET /control/api/administradores/d1": json({
      ...bia,
      criadoEm: "2026-12-01T09:00:00Z",
      criadoPor: "Marina Alves",
      sessoesAtivas: 0,
      desativadoEm: null,
      desativadoPor: null,
      permissoes: ["suporte:impersonar"],
    }),
  };

  it("shows the default and saves the grant, the ceiling and the reason as the super admin edits them", async () => {
    const { chamadas } = simularApi({
      ...base,
      "GET /control/api/administradores/d1/politica-de-impersonacao": json({
        livre: false,
        padrao: true,
        permiteEscrita: false,
        minutosMaximos: 30,
        motivoObrigatorio: true,
      }),
      "PUT /control/api/administradores/d1/politica-de-impersonacao": json({
        livre: false,
        padrao: false,
        permiteEscrita: true,
        minutosMaximos: 60,
        motivoObrigatorio: false,
      }),
    });
    renderizarControl("/administradores");
    const user = userEvent.setup();
    await user.click(await screen.findByText("Bia Nogueira"));
    const janela = await screen.findByRole("dialog", { name: "Bia Nogueira" });
    expect(await within(janela).findByText("Padrão do perfil, ainda não personalizada.")).toBeInTheDocument();
    const salvar = within(janela).getByRole("button", { name: "Salvar política" });
    expect(salvar).toBeDisabled();
    await user.click(within(janela).getByLabelText(/Pode entrar com escrita/));
    await user.selectOptions(within(janela).getByLabelText("Tempo máximo"), "60");
    await user.click(within(janela).getByLabelText("Motivo ou chamado obrigatório"));
    await user.click(salvar);

    expect(await within(janela).findByText("Política salva.")).toBeInTheDocument();
    const gravada = chamadas.find((c) => c.method === "PUT");
    expect(gravada?.body).toEqual({ permiteEscrita: true, minutosMaximos: 60, motivoObrigatorio: false });
  });

  it("is read only for a profile that cannot configure it", async () => {
    simularApi({
      ...base,
      "GET /control/eu": json(perfilSuper),
      "GET /control/api/administradores/d1/politica-de-impersonacao": json({
        livre: false,
        padrao: false,
        permiteEscrita: false,
        minutosMaximos: 15,
        motivoObrigatorio: true,
      }),
    });
    renderizarControl("/administradores");
    const user = userEvent.setup();
    await user.click(await screen.findByText("Bia Nogueira"));
    const janela = await screen.findByRole("dialog", { name: "Bia Nogueira" });
    expect(await within(janela).findByText("Somente leitura · até 15 min · motivo obrigatório")).toBeInTheDocument();
    expect(within(janela).getByLabelText("Tempo máximo")).toBeDisabled();
    expect(within(janela).queryByRole("button", { name: "Salvar política" })).not.toBeInTheDocument();
  });
});
