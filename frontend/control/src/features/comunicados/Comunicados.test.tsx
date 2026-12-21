import { screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, perfilLeitura, perfilSuper, renderizarControl, sessao, simularApi } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const editor = { ...perfilSuper, permissoes: [...perfilSuper.permissoes, "comunicado:publicar"] };
const resumo = {
  id: "c1",
  titulo: "Manutenção de sábado",
  corpo: "Fora do ar das 2h às 3h.",
  tipo: "manutencao",
  paraTodas: false,
  publicadoEm: "2026-12-20T10:00:00Z",
  expiraEm: "2026-12-30T10:00:00Z",
  estado: "vigente",
  autor: "Ana",
  organizacoes: 2,
  usuarios: 5,
  lidos: 3,
};

describe("comunicados", () => {
  it("lists the announcements with the reading and shows who read one", async () => {
    const usuario = userEvent.setup();
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(editor),
      "GET /control/api/comunicados": json([resumo]),
      "GET /control/api/comunicados/c1": json({
        resumo,
        organizacoes: [{ organizacaoId: "o1", nome: "Bar do Zé", usuarios: 3, lidos: 2 }],
        leituras: [{ organizacaoId: "o1", usuarioId: "u1", nome: "Dona do Bar", lidoEm: "2026-12-20T12:00:00Z" }],
      }),
    });
    renderizarControl("/comunicados");
    expect(await screen.findByText("Manutenção de sábado")).toBeInTheDocument();
    expect(screen.getByText(/3\/5 leram/)).toBeInTheDocument();
    await usuario.click(screen.getByRole("button", { name: "Ver leitura" }));
    expect(await screen.findByText(/Dona do Bar · Bar do Zé/)).toBeInTheDocument();
    expect(screen.getByText(/de 3 pessoas/)).toBeInTheDocument();
  });

  it("publishes for all organizations with an expiry", async () => {
    const usuario = userEvent.setup();
    const { chamadas } = simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(editor),
      "GET /control/api/comunicados": json([]),
      "GET /control/api/organizacoes": json({ itens: [], total: 0, pagina: 1, tamanho: 100, contagens: {} }),
      "POST /control/api/comunicados": json({ id: "c2" }, 201),
    });
    renderizarControl("/comunicados");
    await usuario.click(await screen.findByRole("button", { name: "Publicar comunicado" }));
    const folha = await screen.findByRole("dialog");
    await usuario.type(within(folha).getByLabelText("Título"), "Novidade no caixa");
    await usuario.type(within(folha).getByLabelText("Texto"), "Chegou a conferência.");
    await usuario.click(within(folha).getByRole("button", { name: "Publicar" }));
    await waitFor(() =>
      expect(chamadas.some((c) => c.method === "POST" && c.path === "/control/api/comunicados")).toBe(true),
    );
    const corpo = chamadas.find((c) => c.method === "POST" && c.path === "/control/api/comunicados")?.body as Record<
      string,
      unknown
    >;
    expect(corpo).toMatchObject({ titulo: "Novidade no caixa", tipo: "aviso", paraTodas: true, organizacoes: [] });
    expect(typeof corpo.expiraEm).toBe("string");
  });

  it("only follows the announcements without the permission", async () => {
    simularApi({
      "POST /control/renovar": json(sessao()),
      "GET /control/eu": json(perfilLeitura),
      "GET /control/api/comunicados": json([resumo]),
    });
    renderizarControl("/comunicados");
    expect(await screen.findByText("Seu perfil só acompanha os comunicados.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Publicar comunicado" })).not.toBeInTheDocument();
  });
});
