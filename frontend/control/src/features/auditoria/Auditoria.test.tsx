import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const registro = (n: number, extra: Record<string, unknown> = {}) => ({
  id: `r${n}`,
  sequencia: n,
  em: "2026-12-20T14:30:00Z",
  administradorId: "a1",
  administradorNome: "Marina Alves",
  ip: "203.0.113.10",
  acao: "administrador:entrar",
  tipo: "administrador",
  resultado: "sucesso",
  objetoTipo: null,
  objetoId: null,
  antes: null,
  depois: null,
  hashAnterior: "0".repeat(64),
  hash: `${n}abcdef0`.padEnd(64, "f"),
  ...extra,
});

const pagina = (itens: unknown[], extra: Record<string, unknown> = {}) => ({
  itens,
  total: itens.length,
  pagina: 1,
  tamanho: 25,
  tipos: [{ tipo: "administrador", total: itens.length }],
  administradores: [
    { id: "a1", nome: "Marina Alves" },
    { id: "a2", nome: "Rui Costa" },
  ],
  ...extra,
});

const base = { "POST /control/renovar": json(sessao()), "GET /control/eu": json(perfilSuper) };

describe("auditoria da plataforma", () => {
  it("lists the records newest first with who, type, what happened and the hash of each line", async () => {
    const { chamadas } = simularApi({
      ...base,
      "GET /control/api/auditoria/registros": json(
        pagina([
          registro(3),
          registro(2, {
            acao: "administrador:login-falhar",
            resultado: "negado",
            administradorNome: null,
            ip: "198.51.100.7",
          }),
        ]),
      ),
    });
    renderizarControl("/auditoria");

    expect(await screen.findByRole("heading", { name: "Auditoria" })).toBeInTheDocument();
    const tabela = await screen.findByRole("table", { name: "Registros da auditoria da plataforma" });
    const linhas = within(tabela).getAllByRole("row").slice(1);
    expect(linhas).toHaveLength(2);
    expect(within(linhas[0] as HTMLElement).getByText("Marina Alves")).toBeInTheDocument();
    expect(within(linhas[0] as HTMLElement).getByText("Entrou na Control Tower")).toBeInTheDocument();
    expect(within(linhas[0] as HTMLElement).getByText(/^#3 · 3abcdef0$/)).toBeInTheDocument();
    expect(within(linhas[1] as HTMLElement).getByText("Tentativa de entrada recusada")).toBeInTheDocument();
    expect(within(linhas[1] as HTMLElement).getByText("Resultado: negado")).toBeInTheDocument();
    expect(within(linhas[1] as HTMLElement).getByText("198.51.100.7")).toBeInTheDocument();
    const lista = chamadas.find((c) => c.path === "/control/api/auditoria/registros");
    expect(lista?.search).toBe("?pagina=1&tamanho=25");
    expect(lista?.headers.get("Authorization")).toBe("Bearer token-1");
  });

  it("filters by person, type and period and by text, each one sent to the server", async () => {
    const { chamadas } = simularApi({ ...base, "GET /control/api/auditoria/registros": json(pagina([registro(1)])) });
    renderizarControl("/auditoria");
    const user = userEvent.setup();
    await screen.findByRole("table");
    const ultima = () =>
      new URLSearchParams(chamadas.filter((c) => c.path === "/control/api/auditoria/registros").at(-1)?.search);

    await user.selectOptions(screen.getByLabelText("Administrador"), "a2");
    await waitFor(() => expect(ultima().get("administrador")).toBe("a2"));

    await user.click(screen.getByRole("button", { name: /^Administrador 1$/ }));
    await waitFor(() => expect(ultima().get("tipo")).toBe("administrador"));

    await user.type(screen.getByLabelText("De"), "2026-12-01");
    await user.type(screen.getByLabelText("Até"), "2026-12-20");
    await waitFor(() => expect(ultima().get("ate")).not.toBeNull());
    expect(new Date(ultima().get("de") ?? "").getTime()).toBe(new Date(2026, 11, 1).getTime());
    expect(new Date(ultima().get("ate") ?? "").getTime()).toBe(new Date(2026, 11, 21).getTime()); // the last day is included

    await user.type(screen.getByLabelText("Buscar"), "marina");
    await waitFor(() => expect(ultima().get("q")).toBe("marina"));
    expect(ultima().get("pagina")).toBe("1");
  });

  it("pages by 25 and goes to the next page and to another size", async () => {
    const { chamadas } = simularApi({
      ...base,
      "GET /control/api/auditoria/registros": json(pagina([registro(1)], { total: 60 })),
    });
    renderizarControl("/auditoria");
    const user = userEvent.setup();
    expect(await screen.findByText("Mostrando 1 a 25 de 60")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Próxima" }));
    await waitFor(() => expect(chamadas.at(-1)?.search).toBe("?pagina=2&tamanho=25"));
    await user.selectOptions(screen.getByLabelText("Por página"), "50");
    await waitFor(() => expect(chamadas.at(-1)?.search).toBe("?pagina=1&tamanho=50"));
  });

  it("says nothing was found and clears the filters", async () => {
    const { chamadas } = simularApi({
      ...base,
      "GET /control/api/auditoria/registros": (c) =>
        json(c.search.includes("administrador=a2") ? pagina([], { total: 0, tipos: [] }) : pagina([registro(1)])),
    });
    renderizarControl("/auditoria");
    const user = userEvent.setup();
    await screen.findByRole("table");
    await user.selectOptions(screen.getByLabelText("Administrador"), "a2");
    expect(await screen.findByText("Nada encontrado")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Limpar filtros" }));
    expect(await screen.findByText("Entrou na Control Tower")).toBeInTheDocument();
    expect(chamadas.at(-1)?.search).toBe("?pagina=1&tamanho=25");
  });

  it("verifies the chain: whole, with the count", async () => {
    const { chamadas } = simularApi({
      ...base,
      "GET /control/api/auditoria/registros": json(pagina([registro(1)])),
      "POST /control/api/auditoria/verificar": json({
        integra: true,
        registros: 128,
        primeiraSequenciaViolada: null,
        tipo: null,
        verificadoEm: "2026-12-20T15:00:00Z",
      }),
    });
    renderizarControl("/auditoria");
    await userEvent.setup().click(await screen.findByRole("button", { name: "Verificar integridade" }));
    expect(await screen.findByText("Cadeia íntegra.")).toBeInTheDocument();
    expect(screen.getByText(/128 registros conferidos/)).toBeInTheDocument();
    expect(chamadas.find((c) => c.path === "/control/api/auditoria/verificar")?.headers.get("X-F4T-Csrf")).toBe("1");
  });

  it("verifies the chain: names the first tampered record and says why", async () => {
    simularApi({
      ...base,
      "GET /control/api/auditoria/registros": json(pagina([registro(1)])),
      "POST /control/api/auditoria/verificar": json({
        integra: false,
        registros: 12,
        primeiraSequenciaViolada: 9,
        tipo: "alterado",
        verificadoEm: "2026-12-20T15:00:00Z",
      }),
    });
    renderizarControl("/auditoria");
    await userEvent.setup().click(await screen.findByRole("button", { name: "Verificar integridade" }));
    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent("Integridade quebrada no registro #9");
    expect(alerta).toHaveTextContent("O conteúdo do registro não confere com o hash gravado.");
    expect(screen.queryByText("Cadeia íntegra.")).not.toBeInTheDocument();
  });

  it("offers to try again when the list fails", async () => {
    let falhar = true;
    simularApi({
      ...base,
      "GET /control/api/auditoria/registros": () => (falhar ? json({}, 500) : json(pagina([registro(1)]))),
    });
    renderizarControl("/auditoria");
    const user = userEvent.setup();
    expect(await screen.findByText("Não foi possível carregar a auditoria.")).toBeInTheDocument();
    falhar = false;
    await user.click(screen.getByRole("button", { name: "Tentar novamente" }));
    expect(await screen.findByRole("table")).toBeInTheDocument();
  });

  it("shows the permission screen when the server answers 403 and when the profile lacks it", async () => {
    simularApi({ ...base, "GET /control/api/auditoria/registros": json({}, 403) });
    renderizarControl("/auditoria");
    expect(await screen.findByRole("heading", { name: "Seu perfil não vê esta tela" })).toBeInTheDocument();
    expect(screen.getByText("auditoria_plataforma:ver")).toBeInTheDocument();
    vi.unstubAllGlobals();

    const { chamadas } = simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json({ ...perfilLeitura, permissoes: ["plataforma:ver"] }),
    });
    renderizarControl("/auditoria");
    expect(await screen.findByRole("heading", { name: "Seu perfil não vê esta tela" })).toBeInTheDocument();
    expect(chamadas.some((c) => c.path === "/control/api/auditoria/registros")).toBe(false);
  });
});
