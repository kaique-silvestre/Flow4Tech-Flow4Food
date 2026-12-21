import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../../test-utils";
import type { Ficha } from "../api";
import type { Perfis, Usuarios } from "./api";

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
  unidades: [{ id: "u1", nome: "Matriz" }],
  usuarios: [],
  historico: [],
};

const usuarios: Usuarios = {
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
      unidades: [{ id: "u1", nome: "Matriz" }],
    },
    {
      id: "c2",
      nome: "Caixa da Noite",
      email: null,
      usuario: "caixa1",
      dono: false,
      ativo: true,
      deveTrocarSenha: true,
      credencialExpiraEm: "2026-12-30T12:00:00Z",
      ultimoAcesso: null,
      perfis: [],
      unidades: [{ id: "u1", nome: "Matriz" }],
    },
  ],
};

const perfis: Perfis = {
  perfis: [{ id: "p1", nome: "Caixa", modeloChave: "caixa", ativo: true, bloqueado: false, regras: 10, titulares: 0 }],
  modelos: [{ chave: "caixa", nome: "Caixa", permissoes: 10, perfilId: "p1" }],
};

const rotas = (perfil = perfilSuper) => ({
  "POST /control/renovar": json(sessao()),
  "GET /control/eu": json(perfil),
  "GET /control/api/organizacoes/o1": json(ficha),
  "GET /control/api/organizacoes/o1/usuarios": json(usuarios),
  "GET /control/api/organizacoes/o1/perfis": json(perfis),
});

const superComGerenciar = { ...perfilSuper, permissoes: [...perfilSuper.permissoes, "usuario_organizacao:gerenciar"] };

async function abrirAba() {
  renderizarControl("/organizacoes/o1");
  const user = userEvent.setup();
  await user.click(await screen.findByRole("tab", { name: "Usuários" }));
  return user;
}

describe("organizacoes: usuarios", () => {
  it("lists the people with the pending password change and the profiles of the organization", async () => {
    simularApi(rotas(superComGerenciar));
    await abrirAba();
    expect(await screen.findByText("Caixa da Noite")).toBeInTheDocument();
    expect(screen.getByText(/Troca de senha pendente/)).toBeInTheDocument();
    expect(screen.getByText(/0 pessoas/)).toBeInTheDocument();
  });

  it("creates a user with the reason and shows the temporary credential once", async () => {
    const corpos: unknown[] = [];
    simularApi({
      ...rotas(superComGerenciar),
      "POST /control/api/organizacoes/o1/usuarios": (c) => {
        corpos.push(c.body);
        return json({ id: "c3", credencialTemporaria: "Tmp-9999-abc", expiraEm: "2026-12-30T12:00:00Z" }, 201);
      },
    });
    const user = await abrirAba();
    await user.click(await screen.findByRole("button", { name: "Novo usuário" }));
    await user.type(screen.getByLabelText("Nome da pessoa"), "Maria");
    await user.type(screen.getByLabelText("Nome de usuário"), "maria");
    await user.click(screen.getByLabelText("Matriz"));
    await user.type(screen.getByLabelText(/Motivo/), "Chamado 12");
    await user.click(screen.getByRole("button", { name: "Criar usuário" }));
    expect(await screen.findByText("Tmp-9999-abc")).toBeInTheDocument();
    expect(corpos).toEqual([{ usuario: "maria", nome: "Maria", unidadeIds: ["u1"], motivo: "Chamado 12" }]);
  });

  it("explains the protection of the last owner with the words of the app", async () => {
    simularApi({
      ...rotas(superComGerenciar),
      "POST /control/api/organizacoes/o1/usuarios/c1/dono": json({ codigo: "ultimo-dono" }, 409),
    });
    const user = await abrirAba();
    await user.click(await screen.findByRole("button", { name: "Tirar de dono" }));
    await user.type(screen.getByLabelText(/Motivo/), "Teste");
    await user.click(screen.getAllByRole("button", { name: "Tirar de dono" }).at(-1) as HTMLElement);
    expect(await screen.findByText(/precisa de pelo menos um dono ativo/)).toBeInTheDocument();
  });

  it("resets the access and shows the new credential", async () => {
    simularApi({
      ...rotas(superComGerenciar),
      "POST /control/api/organizacoes/o1/usuarios/c2/redefinir-acesso": json({
        id: "c2",
        credencialTemporaria: "Nova-777",
        expiraEm: "2026-12-30T12:00:00Z",
      }),
    });
    const user = await abrirAba();
    await user.click(await screen.findByRole("button", { name: "Redefinir acesso" }));
    await user.type(screen.getByLabelText(/Motivo/), "Esqueceu");
    await user.click(screen.getAllByRole("button", { name: "Redefinir acesso" }).at(-1) as HTMLElement);
    expect(await screen.findByText("Nova-777")).toBeInTheDocument();
  });

  it("hides every act from a profile without the permission", async () => {
    simularApi(rotas(perfilLeitura));
    await abrirAba();
    expect(await screen.findByText("Caixa da Noite")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("button", { name: "Novo usuário" })).not.toBeInTheDocument());
    expect(screen.queryByRole("button", { name: "Desativar" })).not.toBeInTheDocument();
  });
});
