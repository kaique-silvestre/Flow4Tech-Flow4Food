import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  fluxoControlavel,
  json,
  jsonDoContrato,
  renderEm,
  sessaoJson,
  stubRede,
  TODAS_AS_PERMISSOES,
} from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
});

const sal = {
  id: "i1",
  nome: "Sal",
  categoria: "Mercearia",
  unidadeBase: "g",
  codigoDeBarras: null,
  controlaEstoque: true,
  ativo: true,
  versao: 1,
  embalagens: [],
  custo: null,
  saldo: null,
};

const aviso = (nome: string, desde: string) => ({
  insumoId: nome,
  nome,
  unidadeBase: "g",
  disponivel: 500,
  limite: 1000,
  desde,
});

function rede(permissoes: string[], extra: Parameters<typeof stubRede>[0] = {}) {
  return stubRede({
    "POST /refresh": json(sessaoJson()),
    "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, "estoque:ver", ...permissoes] }),
    "GET /estoque/insumos": jsonDoContrato("get", "/estoque/insumos", 200, [sal]),
    "GET /estoque/insumos/i1/alerta": jsonDoContrato("get", "/estoque/insumos/{id}/alerta", 200, {
      tipo: "geral",
      valor: null,
      ideal: 10000,
      limite: 2000,
      percentualGeral: 20,
      silenciado: false,
      versao: 1,
      historico: [
        { versao: 1, tipo: "geral", valor: null, ideal: 10000, quem: "Bruno", quando: "2026-12-08T15:00:00Z" },
      ],
    }),
    ...extra,
  });
}

async function abrirAlerta() {
  const pessoa = userEvent.setup();
  await renderEm("/gestao/estoque");
  await pessoa.click(await screen.findByRole("button", { name: "Abrir Sal" }));
  const folha = within(await screen.findByRole("dialog"));
  await pessoa.click(folha.getByRole("tab", { name: "Alerta" }));
  await folha.findByText(/Avisa com 2 kg/);
  return { pessoa, folha };
}

describe("Alertas de estoque", () => {
  it("shows the standing warnings anywhere in the app, as the stream says, and lets them be dismissed", async () => {
    const fluxo = fluxoControlavel();
    rede(["estoque:alerta-receber"], { "GET /estoque/alertas/fluxo": fluxo.resposta });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    fluxo.enviar(`event: alertas\ndata: ${JSON.stringify([aviso("Sal", "2026-12-08T15:00:00Z")])}\n\n`);
    expect(await screen.findByText(/Estoque baixo: Sal \(500 g\)/)).toBeTruthy();
    await pessoa.click(screen.getByRole("button", { name: "Dispensar" }));
    expect(screen.queryByText(/Estoque baixo/)).toBeNull();

    const dois = [aviso("Sal", "2026-12-08T15:00:00Z"), aviso("Óleo", "2026-12-08T16:00:00Z")];
    fluxo.enviar(`event: alertas\ndata: ${JSON.stringify(dois)}\n\n`);
    expect(await screen.findByText(/Estoque baixo: Sal .*Óleo/)).toBeTruthy();
  });

  it("saves a fixed limit typed in kilos with the version it read, and silences", async () => {
    const chamadas = rede(["estoque:alerta-configurar"], {
      "PUT /estoque/insumos/i1/alerta": new Response(null, { status: 204 }),
      "PUT /estoque/insumos/i1/alerta/silencio": new Response(null, { status: 204 }),
    });
    const { pessoa, folha } = await abrirAlerta();

    await pessoa.selectOptions(folha.getByLabelText("Regra"), "fixo");
    await pessoa.type(folha.getByLabelText("Avisar com"), "5");
    await pessoa.click(folha.getByRole("button", { name: "Salvar alerta" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path === "/estoque/insumos/i1/alerta" && c.method === "PUT")?.body).toEqual({
        tipo: "fixo",
        valor: 5,
        ideal: 10,
        medida: "kg",
        versao: 1,
      }),
    );
    await pessoa.click(await folha.findByRole("switch", { name: "Silenciar este insumo" }));
    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.path.endsWith("/silencio"))?.body).toEqual({ silenciado: true }),
    );
  });

  it("only shows the rule and its history to who may not configure it", async () => {
    rede([]);
    const { folha } = await abrirAlerta();

    expect(folha.getByText(/Bruno/)).toBeTruthy();
    expect(folha.queryByRole("button", { name: "Salvar alerta" })).toBeNull();
    expect(folha.queryByRole("switch", { name: "Silenciar este insumo" })).toBeNull();
    expect(screen.queryByRole("button", { name: "Regra geral de alerta", hidden: true })).toBeNull();
  });

  it("changes the general percentage of this unit", async () => {
    const chamadas = rede(["organizacao:configurar"], {
      "GET /configuracoes": json([{ chave: "estoque.alerta-percentual", valor: "20" }]),
      "PUT /configuracoes/estoque.alerta-percentual": new Response(null, { status: 204 }),
    });
    await renderEm("/gestao/estoque");
    const pessoa = userEvent.setup();

    await pessoa.click(await screen.findByRole("button", { name: "Regra geral de alerta" }));
    const folha = within(await screen.findByRole("dialog"));
    const campo = await folha.findByLabelText("Porcentagem do estoque ideal");
    await pessoa.clear(campo);
    await pessoa.type(campo, "30");
    await pessoa.click(folha.getByRole("button", { name: "Salvar" }));

    await vi.waitFor(() =>
      expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({ camada: "unidade", valor: "30" }),
    );
  });
});
