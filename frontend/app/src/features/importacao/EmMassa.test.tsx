import { screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => vi.unstubAllGlobals());

const ID = "0197e2e0-0000-7000-8000-000000000042";
const zero = { criados: 0, atualizados: 0, semMudanca: 0, totalCentavos: 0 };
const modelo = (colunas: string[]) => ({
  tipo: "x",
  colunas,
  formatos: ["csv", "xlsx"],
  modos: ["criar", "criar-e-atualizar", "so-atualizar"],
  exemploCsv: "a;b",
  linhasMaximas: 2000,
  bytesMaximos: 1048576,
  linhasEmSegundoPlano: 500,
});
const previa = {
  valida: true,
  erros: [],
  itens: [{ linha: 2, chave: "Casa do Peixe", acao: "criar" }],
  resumo: { ...zero, criados: 1 },
};
const execucao = (extra: Record<string, unknown>) => ({
  id: ID,
  tipo: "fornecedores",
  estado: "executando",
  progresso: 0,
  totalLinhas: 600,
  modo: "criar-e-atualizar",
  resumo: null,
  erros: 0,
  motivo: null,
  criadoEm: "2026-01-01T10:00:00Z",
  concluidoEm: null,
  ...extra,
});
const base = (
  extra: Parameters<typeof stubRede>[0] = {},
  permissoes = [...TODAS_AS_PERMISSOES, "importacao:executar"],
) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /importacao/fornecedores/modelo": json(modelo(["nome", "cnpj"])),
  "GET /importacao/fornecedores/mapeamento": json({ colunas: {} }),
  ...extra,
});
async function escolher() {
  const entrada = await screen.findByLabelText("Arquivo da planilha");
  await userEvent.upload(entrada, new File(["Razao;Doc"], "f.csv", { type: "text/csv" }));
}

describe("bulk import", () => {
  it("is forbidden without importacao:executar", async () => {
    stubRede(base({}, TODAS_AS_PERMISSOES));
    await renderEm("/gestao/importar/fornecedores");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeInTheDocument();
  });

  it("lists the four kinds in the hub", async () => {
    stubRede(base());
    await renderEm("/gestao/importar");
    for (const nome of ["Importar fornecedores", "Importar mesas", "Importar métodos de pagamento"]) {
      expect(await screen.findByRole("link", { name: nome })).toBeInTheDocument();
    }
  });

  it("sends the mode and the mapping with the preview and the apply, and keeps the mapping when asked", async () => {
    const chamadas = stubRede(
      base({
        "POST /importacao/fornecedores/previa": json(previa),
        "POST /importacao/fornecedores": json(
          { importacaoId: ID, jaAplicada: false, resumo: { ...zero, criados: 1 } },
          { status: 201 },
        ),
      }),
    );
    await renderEm("/gestao/importar/fornecedores");
    await userEvent.selectOptions(await screen.findByRole("combobox"), "so-atualizar");
    await userEvent.click(screen.getByText("Mapear colunas"));
    await userEvent.type(screen.getByLabelText(/Coluna “nome”/), "Razao");
    await userEvent.click(screen.getByLabelText(/Guardar este mapeamento/));
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    await screen.findByRole("heading", { level: 1, name: "Fornecedores importados" });
    const esperado = { modo: "so-atualizar", mapeamento: { Razao: "nome" } };
    expect(chamadas.find((c) => c.path === "/importacao/fornecedores/previa")?.body).toMatchObject(esperado);
    expect(chamadas.find((c) => c.path === "/importacao/fornecedores")?.body).toMatchObject({
      ...esperado,
      salvarMapeamento: true,
    });
  });

  it("shows the saved mapping again on the next import", async () => {
    stubRede(base({ "GET /importacao/fornecedores/mapeamento": json({ colunas: { Razao: "nome" } }) }));
    await renderEm("/gestao/importar/fornecedores");
    expect(await screen.findByText(/mapeamento salvo carregado/)).toBeInTheDocument();
    expect(screen.getByLabelText(/Coluna “nome”/)).toHaveValue("Razao");
  });

  it("follows a 202 until it ends, then offers the error CSV", async () => {
    let leituras = 0;
    stubRede(
      base({
        "POST /importacao/fornecedores/previa": json(previa),
        "POST /importacao/fornecedores": json(execucao({ estado: "pendente" }), { status: 202 }),
        [`GET /importacao/execucoes/${ID}`]: () => {
          leituras += 1;
          return json(
            leituras < 2
              ? execucao({ progresso: 0 })
              : execucao({ estado: "concluida", progresso: 100, erros: 2, resumo: { ...zero, criados: 598 } }),
          );
        },
      }),
    );
    await renderEm("/gestao/importar/fornecedores");
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByRole("progressbar", { name: "Progresso da importação" })).toBeInTheDocument();
    const csv = await screen.findByRole("link", { name: /relatório de erros/ }, { timeout: 5000 });
    expect(csv).toHaveAttribute("href", `/importacao/execucoes/${ID}/erros`);
    expect(screen.getByText(/598 novos/)).toBeInTheDocument();
  }, 10000);

  it("finds a running import again from the notice link (?execucao=)", async () => {
    stubRede(
      base({
        [`GET /importacao/execucoes/${ID}`]: json(execucao({ estado: "falhou", erros: 3, motivo: "x" })),
      }),
    );
    await renderEm(`/gestao/importar/fornecedores?execucao=${ID}`);
    expect(await screen.findByText("A importação não foi aplicada")).toBeInTheDocument();
    await waitFor(() => expect(screen.getByRole("link", { name: /relatório de erros/ })).toBeInTheDocument());
  });
});
