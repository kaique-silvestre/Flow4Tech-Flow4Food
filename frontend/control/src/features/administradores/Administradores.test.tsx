import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const super_ = {
  id: "s1",
  nome: "Marina Alves",
  email: "marina@flow4tech.com.br",
  perfil: "super",
  superAdmin: true,
  ativo: true,
  pendente: false,
  ultimoLoginEm: "2026-12-20T12:00:00Z",
  ultimoIp: "203.0.113.10",
};
const bia = {
  ...super_,
  id: "d1",
  nome: "Bia Nogueira",
  email: "bia@flow4tech.com.br",
  perfil: "suporte",
  superAdmin: false,
  ultimoIp: "203.0.113.20",
};
const rui = {
  ...bia,
  id: "d2",
  nome: "Rui Costa",
  email: "rui@flow4tech.com.br",
  perfil: "leitura",
  pendente: true,
  ultimoLoginEm: null,
  ultimoIp: null,
};
const desligado = {
  ...bia,
  id: "d3",
  nome: "Caio Lima",
  email: "caio@flow4tech.com.br",
  perfil: "financeiro",
  ativo: false,
};

const perfis = {
  perfis: ["super", "suporte", "financeiro", "operacoes", "leitura"],
  permissoes: [
    {
      nome: "plataforma:ver",
      auditada: false,
      comLimite: false,
      perfis: ["super", "suporte", "financeiro", "operacoes", "leitura"],
    },
    { nome: "plano:gerenciar", auditada: true, comLimite: false, perfis: ["super", "financeiro"] },
    { nome: "cobranca:ajustar", auditada: true, comLimite: true, perfis: ["super", "financeiro"] },
  ],
};

const base = {
  "POST /control/renovar": json(sessao()),
  "GET /control/eu": json(perfilSuper),
  "GET /control/api/administradores": json([super_, bia, rui, desligado]),
  "GET /control/api/perfis": json(perfis),
};

const ficha = (resumo: typeof bia) => ({
  ...resumo,
  criadoEm: "2026-12-01T09:00:00Z",
  criadoPor: "Marina Alves",
  sessoesAtivas: 2,
  desativadoEm: null,
  desativadoPor: null,
  permissoes: [] as string[],
});

describe("lista de administradores", () => {
  it("shows profile, status, last login and address, and marks the super admin as protected", async () => {
    simularApi(base);
    renderizarControl("/administradores");
    const tabela = await screen.findByRole("table", { name: "Administradores" });
    const linhas = within(tabela).getAllByRole("row");
    expect(linhas).toHaveLength(5);
    expect(within(linhas[1] as HTMLElement).getByText("Marina Alves")).toBeInTheDocument();
    expect(within(linhas[1] as HTMLElement).getByText("Protegida")).toBeInTheDocument();
    expect(within(linhas[2] as HTMLElement).getByText("Suporte")).toBeInTheDocument();
    expect(within(linhas[2] as HTMLElement).getByText("203.0.113.20")).toBeInTheDocument();
    expect(within(linhas[3] as HTMLElement).getByText("Convite pendente")).toBeInTheDocument();
    expect(within(linhas[4] as HTMLElement).getByText("Desativado")).toBeInTheDocument();
  });

  it("names the signed-in profile by its label, not by the key the server stores", async () => {
    simularApi({ ...base, "GET /control/eu": json({ ...perfilSuper, perfil: "operacoes" }) });
    renderizarControl("/administradores");
    expect(await screen.findByText("Operações")).toBeInTheDocument();
    expect(screen.queryByText("operacoes")).not.toBeInTheDocument();
  });

  it("holds a profile without the permission on the screen that names it", async () => {
    simularApi({ ...base, "GET /control/eu": json(perfilLeitura) });
    renderizarControl("/administradores");
    expect(await screen.findByText("Seu perfil não vê esta tela")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: /Novo administrador/ })).not.toBeInTheDocument();
  });
});

describe("matriz de perfis", () => {
  it("draws permission by profile with the A and L marks", async () => {
    simularApi(base);
    renderizarControl("/administradores");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("tab", { name: "Perfis e permissões" }));
    const matriz = await screen.findByRole("table", { name: "Permissões de cada perfil" });
    const ajustar = within(matriz).getByText("cobranca:ajustar").closest("tr") as HTMLElement;
    expect(within(ajustar).getByText("A")).toBeInTheDocument();
    expect(within(ajustar).getByText("L")).toBeInTheDocument();
    expect(within(ajustar).getAllByRole("img", { name: "concede" })).toHaveLength(2);
    const ver = within(matriz).getByText("plataforma:ver").closest("tr") as HTMLElement;
    expect(within(ver).queryByText("A")).not.toBeInTheDocument();
    expect(within(ver).getAllByRole("img", { name: "concede" })).toHaveLength(5);
  });
});

describe("novo administrador", () => {
  async function abrir() {
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: /Novo administrador/ }));
    return { user, janela: await screen.findByRole("dialog", { name: "Novo administrador" }) };
  }

  it("never offers the super admin profile", async () => {
    simularApi(base);
    renderizarControl("/administradores");
    const { janela } = await abrir();
    const opcoes = within(within(janela).getByLabelText("Perfil"))
      .getAllByRole("option")
      .map((o) => o.textContent);
    expect(opcoes).toEqual(["Suporte", "Financeiro", "Operações", "Somente leitura"]);
  });

  it("retypes the password first, creates, shows the temporary credential once and forgets it on close", async () => {
    let criou = false;
    const { chamadas } = simularApi({
      ...base,
      "GET /control/api/administradores": () =>
        json(
          criou
            ? [super_, bia, rui, desligado, { ...bia, id: "d9", nome: "Nova Pessoa", email: "nova@flow4tech.com.br" }]
            : [super_, bia, rui, desligado],
        ),
      "POST /control/api/reautenticar": new Response(null, { status: 204 }),
      "POST /control/api/administradores": () => {
        criou = true;
        return json({ id: "d9", credencialTemporaria: "Zq7-segredo-unico-8", expiraEm: "2026-12-27T12:00:00Z" }, 201);
      },
    });
    renderizarControl("/administradores");
    const { user, janela } = await abrir();
    await user.type(within(janela).getByLabelText("Nome"), "Nova Pessoa");
    await user.type(within(janela).getByLabelText("E-mail"), "nova@flow4tech.com.br");
    await user.selectOptions(within(janela).getByLabelText("Perfil"), "financeiro");
    await user.type(within(janela).getByLabelText("Sua senha, para confirmar"), "minha-senha-longa");
    await user.click(within(janela).getByRole("button", { name: "Criar administrador" }));

    const revelada = await screen.findByRole("dialog", { name: "Administrador criado" });
    expect(within(revelada).getByLabelText("Credencial temporária")).toHaveValue("Zq7-segredo-unico-8");
    const ordem = chamadas.filter((c) => c.method === "POST" && c.path !== "/control/renovar").map((c) => c.path);
    expect(ordem).toEqual(["/control/api/reautenticar", "/control/api/administradores"]);
    expect(chamadas.find((c) => c.path === "/control/api/reautenticar")?.body).toEqual({ senha: "minha-senha-longa" });
    expect(chamadas.find((c) => c.path === "/control/api/administradores" && c.method === "POST")?.body).toEqual({
      nome: "Nova Pessoa",
      email: "nova@flow4tech.com.br",
      perfil: "financeiro",
    });

    await user.click(within(revelada).getByRole("button", { name: "Concluir" }));
    await waitFor(() => expect(screen.queryByText("Zq7-segredo-unico-8")).not.toBeInTheDocument());
    expect(await screen.findByText("Nova Pessoa")).toBeInTheDocument();
    expect(document.body).not.toHaveTextContent("Zq7-segredo-unico-8");
  });

  it("stops at a wrong password without creating anything", async () => {
    const { chamadas } = simularApi({
      ...base,
      "POST /control/api/reautenticar": json({ codigo: "senha-invalida" }, 400),
    });
    renderizarControl("/administradores");
    const { user, janela } = await abrir();
    await user.type(within(janela).getByLabelText("Nome"), "Nova Pessoa");
    await user.type(within(janela).getByLabelText("E-mail"), "nova@flow4tech.com.br");
    await user.type(within(janela).getByLabelText("Sua senha, para confirmar"), "errada-errada");
    await user.click(within(janela).getByRole("button", { name: "Criar administrador" }));

    expect(await within(janela).findByText("Senha incorreta.")).toBeInTheDocument();
    expect(chamadas.some((c) => c.method === "POST" && c.path === "/control/api/administradores")).toBe(false);
    expect(within(janela).getByLabelText("Sua senha, para confirmar")).toHaveValue("");
  });

  it("says a taken e-mail and keeps the window open with what was typed", async () => {
    simularApi({
      ...base,
      "POST /control/api/reautenticar": new Response(null, { status: 204 }),
      "POST /control/api/administradores": json({ codigo: "email-em-uso" }, 409),
    });
    renderizarControl("/administradores");
    const { user, janela } = await abrir();
    await user.type(within(janela).getByLabelText("Nome"), "Bia Outra");
    await user.type(within(janela).getByLabelText("E-mail"), "bia@flow4tech.com.br");
    await user.type(within(janela).getByLabelText("Sua senha, para confirmar"), "minha-senha-longa");
    await user.click(within(janela).getByRole("button", { name: "Criar administrador" }));

    expect(await within(janela).findByText("Já existe administrador com este e-mail.")).toBeInTheDocument();
    expect(within(janela).getByLabelText("Nome")).toHaveValue("Bia Outra");
  });
});

describe("ficha do administrador", () => {
  it("protects the super admin: no way to change the profile or deactivate", async () => {
    simularApi({ ...base, "GET /control/api/administradores/s1": json(ficha(super_)) });
    renderizarControl("/administradores");
    const user = userEvent.setup();
    await user.click(within(await screen.findByRole("table", { name: "Administradores" })).getByText("Marina Alves"));
    const janela = await screen.findByRole("dialog", { name: "Marina Alves" });
    expect(await within(janela).findByText("Conta protegida")).toBeInTheDocument();
    expect(within(janela).getByLabelText("Perfil")).toBeDisabled();
    expect(within(janela).queryByRole("button", { name: "Desativar conta" })).not.toBeInTheDocument();
    expect(within(janela).queryByRole("button", { name: "Salvar perfil" })).not.toBeInTheDocument();
  });

  it("deactivates after retyping the password and refreshes the list", async () => {
    const { chamadas } = simularApi({
      ...base,
      "GET /control/api/administradores/d1": json(ficha(bia)),
      "POST /control/api/reautenticar": new Response(null, { status: 204 }),
      "POST /control/api/administradores/d1/desativar": new Response(null, { status: 204 }),
    });
    renderizarControl("/administradores");
    const user = userEvent.setup();
    await user.click(await screen.findByText("Bia Nogueira"));
    const janela = await screen.findByRole("dialog", { name: "Bia Nogueira" });
    expect(await within(janela).findByText("2")).toBeInTheDocument(); // open sessions
    await user.type(within(janela).getByLabelText("Sua senha, para confirmar"), "minha-senha-longa");
    await user.click(within(janela).getByRole("button", { name: "Desativar conta" }));

    await waitFor(() =>
      expect(chamadas.some((c) => c.path === "/control/api/administradores/d1/desativar")).toBe(true),
    );
    const posts = chamadas.filter((c) => c.method === "POST" && c.path !== "/control/renovar").map((c) => c.path);
    expect(posts).toEqual(["/control/api/reautenticar", "/control/api/administradores/d1/desativar"]);
    await waitFor(() =>
      expect(
        chamadas.filter((c) => c.method === "GET" && c.path === "/control/api/administradores").length,
      ).toBeGreaterThan(1),
    );
  });

  it("changes the profile with the password and says the server's refusal when the super admin is the target", async () => {
    const { chamadas } = simularApi({
      ...base,
      "GET /control/api/administradores/d1": json(ficha(bia)),
      "POST /control/api/reautenticar": new Response(null, { status: 204 }),
      "POST /control/api/administradores/d1/perfil": json({ codigo: "super-protegido" }, 409),
    });
    renderizarControl("/administradores");
    const user = userEvent.setup();
    await user.click(await screen.findByText("Bia Nogueira"));
    const janela = await screen.findByRole("dialog", { name: "Bia Nogueira" });
    await user.selectOptions(await within(janela).findByLabelText("Perfil"), "operacoes");
    await user.type(within(janela).getByLabelText("Sua senha, para confirmar"), "minha-senha-longa");
    await user.click(within(janela).getByRole("button", { name: "Salvar perfil" }));

    expect(await within(janela).findByText(/ninguém a remove nem a rebaixa/)).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/control/api/administradores/d1/perfil")?.body).toEqual({
      perfil: "operacoes",
    });
  });
});
