import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "./test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const visaoVazia = {
  ativas: 0,
  emTeste: null,
  emTesteAcabando: null,
  comandasHoje: 0,
  serie: [],
  atencao: [],
  uso: [],
  total: 0,
  pagina: 1,
  tamanho: 10,
};
const semSessao = { "POST /control/renovar": json({}, 401) };

describe("entrada", () => {
  it("sends a person with no session to the sign-in screen", async () => {
    simularApi(semSessao);
    const { router } = renderizarControl("/visao-geral");
    expect(await screen.findByRole("heading", { name: "Control Tower" })).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/entrar");
  });

  it("signs in, sends the e-mail and password and opens the overview with the bar and the menu", async () => {
    const { chamadas } = simularApi({
      ...semSessao,
      "POST /control/login": json(sessao()),
      "GET /control/eu": json(perfilSuper),
      "GET /control/api/visao-geral": json(visaoVazia),
    });
    const { router } = renderizarControl("/entrar");
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("E-mail"), "marina@flow4tech.com.br");
    await user.type(screen.getByLabelText("Senha"), "uma-senha-longa");
    await user.click(screen.getByRole("button", { name: "Entrar" }));

    expect(await screen.findByText("Organizações ativas")).toBeInTheDocument();
    expect(router.state.location.pathname).toBe("/visao-geral");
    const login = chamadas.find((c) => c.path === "/control/login");
    expect(login?.body).toEqual({ email: "marina@flow4tech.com.br", senha: "uma-senha-longa" });
    expect(login?.headers.get("X-F4T-Csrf")).toBe("1");
    expect(login?.credentials).toBe("include");
    expect(chamadas.find((c) => c.path === "/control/eu")?.headers.get("Authorization")).toBe("Bearer token-1");
    expect(screen.getByText("Produção")).toBeInTheDocument();
    expect(screen.getByText("IP permitido · 203.0.113.10")).toBeInTheDocument();
  });

  it("answers a refused sign-in with one generic message and clears the password", async () => {
    simularApi({ ...semSessao, "POST /control/login": json({}, 401) });
    renderizarControl("/entrar");
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("E-mail"), "x@y.com");
    await user.type(screen.getByLabelText("Senha"), "errada");
    await user.click(screen.getByRole("button", { name: "Entrar" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Não foi possível entrar");
    expect(screen.getByLabelText("Senha")).toHaveValue("");
  });

  it("says the server is unreachable when the request fails", async () => {
    simularApi({ ...semSessao, "POST /control/login": () => Promise.reject(new TypeError("rede")) });
    renderizarControl("/entrar");
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("E-mail"), "x@y.com");
    await user.type(screen.getByLabelText("Senha"), "abc");
    await user.click(screen.getByRole("button", { name: "Entrar" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Sem conexão");
  });

  it("restores a session from the refresh cookie without showing the sign-in", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(perfilSuper),
      "GET /control/api/organizacoes": json({ itens: [], total: 0, pagina: 1, tamanho: 25, contagens: {} }),
    });
    renderizarControl("/organizacoes");
    expect(await screen.findByRole("heading", { name: "Organizações" })).toBeInTheDocument();
  });
});

describe("troca obrigatoria de senha", () => {
  it("holds a temporary password on the change screen, then opens the overview", async () => {
    const { chamadas } = simularApi({
      ...semSessao,
      "POST /control/login": json(sessao({ deveTrocarSenha: true })),
      "POST /control/trocar-senha": json({}),
      "GET /control/eu": json(perfilSuper),
      "GET /control/api/visao-geral": json(visaoVazia),
    });
    const { router } = renderizarControl("/entrar");
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("E-mail"), "marina@flow4tech.com.br");
    await user.type(screen.getByLabelText("Senha"), "temporaria");
    await user.click(screen.getByRole("button", { name: "Entrar" }));

    expect(await screen.findByText("Troque a senha para continuar")).toBeInTheDocument();
    await router.navigate({ to: "/visao-geral" });
    expect(router.state.location.pathname).toBe("/nova-senha");

    await user.type(screen.getByLabelText("Senha atual"), "temporaria");
    await user.type(screen.getByLabelText("Nova senha"), "uma-senha-nova-e-longa");
    await user.type(screen.getByLabelText("Repita a nova senha"), "uma-senha-nova-e-longa");
    await user.click(screen.getByRole("button", { name: "Trocar senha" }));

    expect(await screen.findByText("Organizações ativas")).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/control/trocar-senha")?.body).toEqual({
      senhaAtual: "temporaria",
      novaSenha: "uma-senha-nova-e-longa",
    });
  });

  it("refuses a confirmation that differs and a new password equal to the current one before any request", async () => {
    const { chamadas } = simularApi({ "POST /control/renovar": json(sessao({ deveTrocarSenha: true })) });
    renderizarControl("/nova-senha");
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("Senha atual"), "temporaria");
    await user.type(screen.getByLabelText("Nova senha"), "temporaria");
    await user.type(screen.getByLabelText("Repita a nova senha"), "temporaria");
    await user.click(screen.getByRole("button", { name: "Trocar senha" }));
    expect(await screen.findByText("A nova senha precisa ser diferente da atual.")).toBeInTheDocument();

    await user.clear(screen.getByLabelText("Nova senha"));
    await user.type(screen.getByLabelText("Nova senha"), "outra-senha-longa");
    await user.click(screen.getByRole("button", { name: "Trocar senha" }));
    expect(await screen.findByText("As senhas não são iguais.")).toBeInTheDocument();
    expect(chamadas.some((c) => c.path === "/control/trocar-senha")).toBe(false);
  });

  it("shows a wrong current password on its field and keeps the session", async () => {
    simularApi({
      "POST /control/renovar": json(sessao({ deveTrocarSenha: true })),
      "POST /control/trocar-senha": json({}, 401),
    });
    renderizarControl("/nova-senha");
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("Senha atual"), "errada");
    await user.type(screen.getByLabelText("Nova senha"), "uma-senha-nova-e-longa");
    await user.type(screen.getByLabelText("Repita a nova senha"), "uma-senha-nova-e-longa");
    await user.click(screen.getByRole("button", { name: "Trocar senha" }));
    expect(await screen.findByText("A senha atual não confere.")).toBeInTheDocument();
    expect(screen.queryByText("Control Tower", { selector: "h1" })).toBeInTheDocument();
  });

  it("shows the password policy refusal as a message", async () => {
    simularApi({
      "POST /control/renovar": json(sessao({ deveTrocarSenha: true })),
      "POST /control/trocar-senha": json({}, 400),
    });
    renderizarControl("/nova-senha");
    const user = userEvent.setup();
    await user.type(await screen.findByLabelText("Senha atual"), "temporaria");
    await user.type(screen.getByLabelText("Nova senha"), "curta");
    await user.type(screen.getByLabelText("Repita a nova senha"), "curta");
    await user.click(screen.getByRole("button", { name: "Trocar senha" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("política de senhas");
  });
});

describe("shell e menu filtrado", () => {
  it("draws only the groups and items the profile's permissions open", async () => {
    simularApi({ "POST /control/renovar": json(sessao()), "GET /control/eu": json(perfilLeitura) });
    renderizarControl("/visao-geral");
    const menu = await screen.findByRole("navigation", { name: "Menu da plataforma" });
    await within(menu).findByRole("link", { name: "Visão geral" });
    const itens = within(menu)
      .getAllByRole("link")
      .map((l) => l.textContent);
    expect(itens).toEqual([
      "Visão geral",
      "Organizações",
      "Cobrança",
      "Planos",
      "Funcionalidades",
      "Comunicados",
      "Auditoria",
      "Configurações",
    ]);
    expect(within(menu).queryByRole("link", { name: "Operação" })).not.toBeInTheDocument();
    expect(within(menu).queryByRole("link", { name: "Administradores" })).not.toBeInTheDocument();
    expect(within(menu).getByText("Operação e segurança")).toBeInTheDocument();
  });

  it("opens the screen of a menu item and marks it as the current one", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(perfilSuper),
      "GET /control/api/cobranca": json({
        mrrEmCentavos: 0,
        assinaturasAtivas: 0,
        aReceberEmCentavos: 0,
        emAtrasoEmCentavos: 0,
        suspensas: 0,
        suspensasEmCentavos: 0,
        moeda: "BRL",
        atrasadas: [],
        proximos: [],
        recentes: [],
        provedor: "manual",
        limiteDoAjustePercentual: null,
        agora: "2026-12-21T12:00:00Z",
      }),
    });
    renderizarControl("/visao-geral");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("link", { name: "Cobrança" }));
    expect(await screen.findByRole("heading", { name: "Cobrança" })).toBeInTheDocument();
    expect(await screen.findByRole("region", { name: "Números da cobrança" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Cobrança" })).toHaveAttribute("aria-current", "page");
  });

  it("shows what the profile lacks when it opens a screen by its address", async () => {
    simularApi({ "POST /control/renovar": json(sessao()), "GET /control/eu": json(perfilLeitura) });
    renderizarControl("/administradores");
    expect(await screen.findByRole("heading", { name: "Seu perfil não vê esta tela" })).toBeInTheDocument();
    expect(within(screen.getByRole("main")).getByText("Somente leitura")).toBeInTheDocument();
    expect(screen.getByText("admin_plataforma:gerenciar")).toBeInTheDocument();
    expect(screen.queryByText("Em construção")).not.toBeInTheDocument();
    await userEvent.setup().click(screen.getByRole("link", { name: "Voltar à visão geral" }));
    expect(await screen.findByRole("heading", { name: "Visão geral" })).toBeInTheDocument();
  });

  it("keeps the bar with the Production pill while the profile loads", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": () => new Promise<Response>(() => undefined),
    });
    renderizarControl("/visao-geral");
    expect(await screen.findByText("Produção")).toBeInTheDocument();
    expect(screen.queryByText(/IP permitido/)).not.toBeInTheDocument();
  });

  it("sends the refresh cookie and the CSRF header on renewal and sign-out", async () => {
    const { chamadas } = simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(perfilSuper),
      "POST /control/sair": json({}),
    });
    renderizarControl("/visao-geral");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: "Sair" }));
    await screen.findByLabelText("E-mail");
    for (const c of chamadas.filter((x) => x.path === "/control/renovar" || x.path === "/control/sair")) {
      expect(c.credentials).toBe("include");
      expect(c.headers.get("X-F4T-Csrf")).toBe("1");
    }
  });

  it("sends a 403 on the profile (temporary credential) to the password change, not to a no-permission screen", async () => {
    simularApi({ "POST /control/renovar": json(sessao()), "GET /control/eu": json({}, 403) });
    const { router } = renderizarControl("/visao-geral");
    await waitFor(() => expect(router.state.location.pathname).toBe("/nova-senha"));
    expect(await screen.findByText("Troque a senha para continuar")).toBeInTheDocument();
    expect(screen.queryByText("Seu perfil não vê esta tela")).not.toBeInTheDocument();
  });

  it("writes the environment code as the pill text", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json({ ...perfilSuper, ambiente: "homologacao" }),
    });
    renderizarControl("/visao-geral");
    expect(await screen.findByText("Homologação")).toBeInTheDocument();
  });

  it("offers a retry when the profile cannot be loaded", async () => {
    let falhou = true;
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": () => {
        if (falhou) {
          falhou = false;
          return json({}, 500);
        }
        return json(perfilSuper);
      },
    });
    renderizarControl("/visao-geral");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByRole("heading", { name: "Visão geral" })).toBeInTheDocument();
  });

  it("signs out: tells the server, forgets the session and returns to the sign-in", async () => {
    const { chamadas } = simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(perfilSuper),
      "POST /control/sair": json({}),
    });
    const { router } = renderizarControl("/visao-geral");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: "Sair" }));
    await waitFor(() => expect(router.state.location.pathname).toBe("/entrar"));
    expect(chamadas.some((c) => c.path === "/control/sair")).toBe(true);
    expect(await screen.findByLabelText("E-mail")).toBeInTheDocument();
  });

  it("renews the session once on a 401 and repeats the request", async () => {
    let eu = 0;
    const { chamadas } = simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": () => (++eu === 1 ? json({}, 401) : json(perfilSuper)),
    });
    renderizarControl("/visao-geral");
    expect(await screen.findByRole("heading", { name: "Visão geral" })).toBeInTheDocument();
    expect(chamadas.filter((c) => c.path === "/control/renovar")).toHaveLength(2);
  });

  it("ends the session when the renewed one is refused again", async () => {
    let renovacoes = 0;
    simularApi({
      "POST /control/renovar": () => (++renovacoes <= 2 ? json(sessao()) : json({}, 401)),
      "GET /control/eu": json({}, 401),
    });
    const { router } = renderizarControl("/visao-geral");
    await waitFor(() => expect(router.state.location.pathname).toBe("/entrar"));
    expect(await screen.findByLabelText("E-mail")).toBeInTheDocument();
  });
});
