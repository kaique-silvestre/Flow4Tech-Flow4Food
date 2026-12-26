import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";
import type { Ficha, Pagina, Resumo } from "./api";
import { haQuanto, mensagemDaRecusa } from "./texto";

const resumo = (extra: Partial<Resumo> = {}): Resumo => ({
  id: "o1",
  nome: "Cantina do Zé",
  documento: "12.345.678/0001-90",
  contatoEmail: "ze@cantina.com",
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
  usuarios: 3,
  ultimoAcesso: null,
  donoNome: "Zé",
  donoEmail: "ze@cantina.com",
  criadaEm: "2026-01-10T12:00:00Z",
  ...extra,
});

const pagina = (itens: Resumo[]): Pagina => ({
  itens,
  total: itens.length,
  pagina: 1,
  tamanho: 25,
  contagens: { todas: itens.length, ativa: itens.length, suspensa: 0, encerrada: 0 },
});

const ficha = (extra: Partial<Resumo> = {}): Ficha => ({
  resumo: resumo(extra),
  unidades: [{ id: "u1", nome: "Matriz" }],
  usuarios: [],
  historico: [
    { em: "2026-02-01T10:00:00Z", por: "marina@flow4tech.com.br", acao: "organizacao:suspender", motivo: "atraso" },
  ],
});

const base = (perfil = perfilSuper) => ({
  "POST /control/renovar": json(sessao()),
  "GET /control/eu": json(perfil),
});

describe("organizacoes: lista", () => {
  it("lists the organizations with the chip counts and the unit usage", async () => {
    simularApi({ ...base(), "GET /control/api/organizacoes": json(pagina([resumo()])) });
    renderizarControl("/organizacoes");
    expect(await screen.findByText("Cantina do Zé")).toBeInTheDocument();
    expect(screen.getByText("1/1")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /Ativas/ })).toHaveTextContent("1");
  });

  it("sends the search and the status to the server and asks the page size of 25", async () => {
    const { fetchSimulado } = simularApi({ ...base(), "GET /control/api/organizacoes": json(pagina([resumo()])) });
    renderizarControl("/organizacoes");
    const user = userEvent.setup();
    await screen.findByText("Cantina do Zé");
    await user.type(screen.getByRole("searchbox"), "zé");
    await user.click(screen.getByRole("button", { name: /Suspensas/ }));
    await waitFor(() => {
      const ultimo = fetchSimulado.mock.calls
        .map(([e]) => (e instanceof Request ? e.url : String(e)))
        .filter((u) => u.includes("/control/api/organizacoes?"))
        .at(-1);
      expect(ultimo).toContain("situacao=suspensa");
      expect(ultimo).toContain("busca=z");
    });
    const urls = fetchSimulado.mock.calls
      .map(([entrada]) => (entrada instanceof Request ? entrada.url : String(entrada)))
      .filter((u) => u.includes("/control/api/organizacoes?"));
    const ultima = new URL(urls.at(-1) ?? "", "http://x").searchParams;
    expect(ultima.get("busca")).toBe("zé");
    expect(ultima.get("situacao")).toBe("suspensa");
    expect(ultima.get("tamanho")).toBe("25");
  });

  it("hides the new-organization button from a profile that cannot create", async () => {
    simularApi({ ...base(perfilLeitura), "GET /control/api/organizacoes": json(pagina([resumo()])) });
    renderizarControl("/organizacoes");
    await screen.findByText("Cantina do Zé");
    expect(screen.queryByRole("button", { name: /Nova organização/ })).not.toBeInTheDocument();
  });

  it("creates with the key of the opening and shows the credential once", async () => {
    const chaves: string[] = [];
    simularApi({
      ...base({ ...perfilSuper, permissoes: [...perfilSuper.permissoes, "organizacao:criar"] }),
      "GET /control/api/organizacoes": json(pagina([])),
      "POST /control/api/organizacoes": (c) => {
        chaves.push((c.body as { chave: string }).chave);
        return json(
          { organizacaoId: "o9", unidadeId: "u9", donoId: "d9", credencialTemporaria: "Abc-123-xyz", jaExistia: false },
          201,
        );
      },
    });
    renderizarControl("/organizacoes");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: /Nova organização/ }));
    await user.type(screen.getByLabelText("Nome da organização"), "Padaria Sol");
    await user.type(screen.getByLabelText("Primeira unidade"), "Matriz");
    await user.type(screen.getByLabelText("Nome do dono"), "Ana");
    await user.type(screen.getByLabelText("E-mail do dono"), "ana@sol.com");
    await user.click(screen.getByRole("button", { name: "Criar organização" }));
    expect(await screen.findByText("Abc-123-xyz")).toBeInTheDocument();
    expect(chaves).toHaveLength(1);
    expect(chaves[0]).toMatch(/^[0-9a-f-]{36}$/);
  });
});

describe("organizacoes: ficha", () => {
  const rotas = (extra: Record<string, never> = {}) => ({
    ...base(),
    "GET /control/api/organizacoes/o1": json(ficha()),
    ...extra,
  });

  it("shows the card with tabs and the history with author and reason", async () => {
    simularApi(rotas());
    renderizarControl("/organizacoes/o1");
    expect(await screen.findByRole("heading", { name: "Cantina do Zé" })).toBeInTheDocument();
    await userEvent.setup().click(screen.getByRole("tab", { name: "Histórico" }));
    expect(await screen.findByText(/Suspendeu a organização/)).toBeInTheDocument();
    expect(screen.getByText(/atraso/)).toBeInTheDocument();
  });

  describe("archived month (F4-0319)", () => {
    const suporte = { ...perfilSuper, permissoes: [...perfilSuper.permissoes, "exportacao_dados:cliente"] };
    async function pedir(resposta: Response) {
      const api = simularApi({
        ...base(suporte),
        "GET /control/api/organizacoes/o1": json(ficha()),
        "POST /control/api/organizacoes/o1/arquivos/restauracoes": resposta,
      });
      renderizarControl("/organizacoes/o1");
      const user = userEvent.setup();
      await user.click(await screen.findByRole("button", { name: "Restaurar mês arquivado" }));
      const janela = await screen.findByRole("dialog");
      await user.type(within(janela).getByLabelText("Mês"), "2024-01");
      await user.type(within(janela).getByLabelText("Motivo"), "chamado 12");
      await user.click(within(janela).getByRole("button", { name: "Pedir restauração" }));
      return { ...api, janela };
    }

    it("asks the month with the reason and says it was asked", async () => {
      const { chamadas } = await pedir(new Response(null, { status: 204 }));
      expect(await screen.findByText(/Restauração de 01\/2024 pedida/)).toBeInTheDocument();
      expect(chamadas.find((c) => c.path.endsWith("/restauracoes"))?.body).toEqual({
        mes: "2024-01",
        motivo: "chamado 12",
      });
    });

    it("keeps the window and says why a month was refused", async () => {
      const { janela } = await pedir(json({ codigo: "mes-nao-arquivado" }, 409));
      expect(await within(janela).findByRole("alert")).toHaveTextContent("não está arquivado");
    });

    it("is absent without the permission", async () => {
      simularApi({ ...base(), "GET /control/api/organizacoes/o1": json(ficha()) });
      renderizarControl("/organizacoes/o1");
      await screen.findByRole("heading", { name: "Cantina do Zé" });
      expect(screen.queryByRole("button", { name: "Restaurar mês arquivado" })).not.toBeInTheDocument();
    });
  });

  it("answers not found with the same words for a missing or out-of-scope organization", async () => {
    simularApi({ ...base(), "GET /control/api/organizacoes/o1": new Response(null, { status: 404 }) });
    renderizarControl("/organizacoes/o1");
    expect(await screen.findByText("Organização não encontrada")).toBeInTheDocument();
  });

  it("explains the unit limit refusal with the numbers of the server", async () => {
    simularApi({
      ...base({ ...perfilSuper, permissoes: [...perfilSuper.permissoes, "unidade_organizacao:criar"] }),
      "GET /control/api/organizacoes/o1": json(ficha({ unidades: 0 })),
      "POST /control/api/organizacoes/o1/unidades": json({ codigo: "limite-de-unidades", usadas: 1, limite: 1 }, 409),
    });
    renderizarControl("/organizacoes/o1");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("tab", { name: "Unidades" }));
    await user.click(screen.getByRole("button", { name: "Criar unidade" }));
    const janela = await screen.findByRole("dialog");
    await user.type(within(janela).getByLabelText("Nome da unidade"), "Filial");
    await user.type(within(janela).getByLabelText("Motivo"), "pedido do cliente");
    await user.click(within(janela).getByRole("button", { name: "Criar unidade" }));
    expect(await within(janela).findByRole("alert")).toHaveTextContent("usa 1 de 1");
  });

  it("suspends with the reason and the card reads suspended", async () => {
    let suspensa = false;
    const { chamadas } = simularApi({
      ...base({ ...perfilSuper, permissoes: [...perfilSuper.permissoes, "assinatura:suspender"] }),
      "GET /control/api/organizacoes/o1": () =>
        json(suspensa ? ficha({ situacao: "suspensa", suspensaoMotivo: "atraso" }) : ficha()),
      "POST /control/api/organizacoes/o1/suspender": () => {
        suspensa = true;
        return json(resumo({ situacao: "suspensa" }));
      },
    });
    renderizarControl("/organizacoes/o1");
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: "Suspender" }));
    const janela = await screen.findByRole("dialog");
    await user.click(within(janela).getByRole("button", { name: "Suspender" }));
    expect(await within(janela).findByRole("alert")).toHaveTextContent("Diga o motivo");
    await user.type(within(janela).getByLabelText("Motivo"), "atraso");
    await user.click(within(janela).getByRole("button", { name: "Suspender" }));
    expect(await screen.findByText("Acesso suspenso")).toBeInTheDocument();
    expect(chamadas.find((c) => c.path.endsWith("/suspender"))?.body).toEqual({ motivo: "atraso" });
  });
});

describe("texto", () => {
  it("says the last access in words", () => {
    const agora = Date.parse("2026-03-10T12:00:00Z");
    expect(haQuanto(null, agora)).toBe("nunca");
    expect(haQuanto("2026-03-10T01:00:00Z", agora)).toBe("hoje");
    expect(haQuanto("2026-03-07T12:00:00Z", agora)).toBe("há 3 dias");
  });

  it("names the numbers of a unit limit refusal", () => {
    expect(mensagemDaRecusa("limite-de-unidades", 2, 2)).toContain("2 de 2");
  });
});
