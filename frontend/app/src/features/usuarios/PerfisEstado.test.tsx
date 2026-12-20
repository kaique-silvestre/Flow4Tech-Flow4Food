import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";
import type { Coluna, Regra } from "./matriz";

afterEach(() => vi.unstubAllGlobals());

const GERE = [...TODAS_AS_PERMISSOES, "perfil:ver", "perfil:gerir"];
const regra = (permissao: string): Regra => ({
  efeito: "allow",
  permissao,
  unidadeDaRegraId: null,
  maxPercentual: null,
  maxValorCentavos: null,
  tetoDiarioCentavos: null,
});
const turno = (extra: Partial<Coluna> = {}): Coluna => ({
  chave: "t1",
  nome: "Turno",
  id: "t1",
  editavel: true,
  modelo: null,
  acompanhaModelo: false,
  regras: [regra("comanda:ver")],
  ativo: true,
  bloqueado: false,
  ...extra,
});
const CATALOGO = ["caixa:sangria", "comanda:desconto", "comanda:ver"];
const conta = (id: string, perfilIds: string[]) => ({
  id,
  nome: id,
  usuario: id,
  dono: false,
  ativa: true,
  unidadeIds: [],
  perfilIds,
  ultimoAcessoEm: null,
  ultimoDispositivo: null,
  ultimoIp: null,
});
const matriz = (perfis: Coluna[]) => jsonDoContrato("get", "/perfis/matriz", 200, { permissoes: CATALOGO, perfis });
const base = (extra: Record<string, Parameters<typeof stubRede>[0][string]> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /sessao/permissoes": json({ permissoes: GERE }),
  "GET /perfis/matriz": matriz([turno()]),
  "GET /contas": json([]),
  "GET /perfis/permissoes-pendentes": json([]),
  ...extra,
});
const situacao = () => screen.findByRole("region", { name: "Situação do perfil" });

describe("profile state: delete and deactivate", () => {
  it("locks deactivate and delete while people hold the profile, saying why before the press", async () => {
    const chamadas = stubRede(base({ "GET /contas": json([conta("a", ["t1"]), conta("b", ["t1"])]) }));
    await renderEm("/gestao/perfis");

    const bloco = within(await situacao());
    expect(bloco.getByRole("button", { name: "Desativar" })).toBeDisabled();
    expect(bloco.getByRole("button", { name: "Excluir" })).toBeDisabled();
    expect(bloco.getByText("Em uso por 2 pessoas.")).toBeVisible();
    expect(chamadas.some((c) => c.method === "DELETE")).toBe(false);
  });

  it("counts the profiles that follow it as use", async () => {
    const segue = turno({ chave: "s1", id: "s1", nome: "Noite", modelo: "t1", acompanhaModelo: true });
    stubRede(base({ "GET /perfis/matriz": matriz([turno(), segue]) }));
    await renderEm("/gestao/perfis?perfil=t1");

    expect(within(await situacao()).getByText("Em uso por 1 perfil que o acompanha.")).toBeVisible();
  });

  it("deletes a profile nobody uses only after the confirmation", async () => {
    const chamadas = stubRede(base({ "DELETE /perfis/t1": new Response(null, { status: 204 }) }));
    await renderEm("/gestao/perfis");

    await userEvent.click(within(await situacao()).getByRole("button", { name: "Excluir" }));
    const dialogo = await screen.findByRole("dialog", { name: 'Excluir "Turno"?' });
    expect(chamadas.some((c) => c.method === "DELETE")).toBe(false);
    await userEvent.click(within(dialogo).getByRole("button", { name: "Excluir" }));
    await vi.waitFor(() => expect(chamadas.some((c) => c.method === "DELETE" && c.path === "/perfis/t1")).toBe(true));
  });

  it("shows the conflict of the server when the screen was stale (409 perfil-em-uso)", async () => {
    stubRede(base({ "DELETE /perfis/t1": new Response(JSON.stringify({ codigo: "perfil-em-uso" }), { status: 409 }) }));
    await renderEm("/gestao/perfis");

    await userEvent.click(within(await situacao()).getByRole("button", { name: "Excluir" }));
    const dialogo = await screen.findByRole("dialog", { name: 'Excluir "Turno"?' });
    await userEvent.click(within(dialogo).getByRole("button", { name: "Excluir" }));
    expect(await within(dialogo).findByText(/Este perfil está em uso: .*convites pendentes/)).toBeVisible();
  });

  it("deactivates after the confirmation and activates at once", async () => {
    const chamadas = stubRede(
      base({
        "PUT /perfis/t1/ativo": new Response(null, { status: 204 }),
        "GET /perfis/matriz": matriz([turno({ ativo: false })]),
      }),
    );
    await renderEm("/gestao/perfis");

    expect(await screen.findByText(/Perfil inativo: não pode ser dado a ninguém/)).toBeVisible();
    await userEvent.click(within(await situacao()).getByRole("button", { name: "Ativar" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT" && c.path === "/perfis/t1/ativo")?.body).toEqual({ ativo: true }),
    );
  });
});

describe("profile state: lock", () => {
  it("shows a locked profile as read only, in words, and unlocks it", async () => {
    const chamadas = stubRede(
      base({
        "GET /perfis/matriz": matriz([turno({ bloqueado: true, editavel: false })]),
        "PUT /perfis/t1/bloqueio": new Response(null, { status: 204 }),
      }),
    );
    await renderEm("/gestao/perfis");

    expect(await screen.findByText(/Perfil bloqueado: as regras não se editam/)).toBeVisible();
    // The name is the owner's, not a factory name to capitalise.
    expect(screen.getByRole("heading", { name: "Turno" })).toBeVisible();
    await userEvent.click(within(await situacao()).getByRole("button", { name: "Desbloquear" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/perfis/t1/bloqueio")?.body).toEqual({ bloqueado: false }),
    );
  });

  it("says a conflict of the lock in words", async () => {
    stubRede(base({ "PUT /perfis/t1/bloqueio": new Response(null, { status: 403 }) }));
    await renderEm("/gestao/perfis");

    await userEvent.click(within(await situacao()).getByRole("button", { name: "Bloquear regras" }));
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });
});

describe("profile state: own permissions", () => {
  it("says up front that the profile the person uses cannot be edited, instead of waiting for a bare 403", async () => {
    stubRede(base({ "GET /contas": json([conta("conta-1", ["t1"])]) }));
    await renderEm("/gestao/perfis");

    expect(await screen.findByText(/Você usa este perfil: não pode mudar as próprias permissões/)).toBeVisible();
    await userEvent.click(
      await screen.findByText((_, e) => e?.tagName === "SUMMARY" && /Comandas/.test(e.textContent ?? "")),
    );
    expect(screen.getByRole("checkbox", { name: /^Ver comandas/ })).toBeDisabled();
  });
});

describe("profile state: permissions the model gained", () => {
  const pendencia = {
    perfilId: "t1",
    nome: "Turno",
    modeloChave: "caixa",
    permissoes: ["caixa:sangria", "comanda:desconto"],
  };

  it("lists them unticked and hands over only the ones the owner ticks", async () => {
    const chamadas = stubRede(
      base({
        "GET /perfis/permissoes-pendentes": json([pendencia]),
        "POST /perfis/t1/distribuir-permissoes": new Response(null, { status: 204 }),
      }),
    );
    await renderEm("/gestao/perfis");

    expect(await screen.findByRole("heading", { name: "2 permissões novas do modelo" })).toBeVisible();
    const grupo = within(screen.getByRole("group", { name: "Permissões novas" }));
    expect(grupo.getAllByRole("checkbox").every((c) => !(c as HTMLInputElement).checked)).toBe(true);
    const dar = screen.getByRole("button", { name: "Dar ao perfil" });
    expect(dar).toBeDisabled();
    expect(screen.getByText("Marque ao menos uma permissão para poder dar.")).toBeVisible();
    await userEvent.click(grupo.getByRole("checkbox", { name: /Sangria/ }));
    await userEvent.click(screen.getByRole("button", { name: "Dar 1 permissão ao perfil" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/perfis/t1/distribuir-permissoes")?.body).toEqual({
        permissoes: ["caixa:sangria"],
      }),
    );
    expect(await screen.findByText(/1 permissão dada ao perfil/)).toBeVisible();
  });

  it("only reads them without the right to manage", async () => {
    stubRede(
      base({
        "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "perfil:ver"] }),
        "GET /perfis/permissoes-pendentes": json([pendencia]),
      }),
    );
    await renderEm("/gestao/perfis");

    expect(await screen.findByRole("heading", { name: "2 permissões novas do modelo" })).toBeVisible();
    expect(screen.queryByRole("group", { name: "Permissões novas" })).toBeNull();
    expect(screen.queryByRole("button", { name: /Dar/ })).toBeNull();
  });

  it("holds the boxes with the reason while the profile is locked", async () => {
    stubRede(
      base({
        "GET /perfis/matriz": matriz([turno({ bloqueado: true, editavel: false })]),
        "GET /perfis/permissoes-pendentes": json([pendencia]),
      }),
    );
    await renderEm("/gestao/perfis");

    expect(await screen.findByText("Perfil bloqueado: desbloqueie as regras para dar permissões.")).toBeVisible();
    expect(
      within(screen.getByRole("group", { name: "Permissões novas" })).getByRole("checkbox", { name: /Sangria/ }),
    ).toBeDisabled();
  });
});
