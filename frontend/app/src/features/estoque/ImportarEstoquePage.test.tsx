import { screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { json, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../test-utils";

afterEach(() => {
  vi.unstubAllGlobals();
  larguraDaJanela(1024);
});

function larguraDaJanela(px: number) {
  Object.defineProperty(window, "innerWidth", { configurable: true, writable: true, value: px });
}

const ROTA = "/gestao/estoque/importar";
const PODE = [...TODAS_AS_PERMISSOES, "estoque:importar"];
const resumo = (extra: Record<string, number> = {}) => ({
  insumosCriados: 0,
  insumosExistentes: 0,
  fornecedoresCriados: 0,
  fornecedoresExistentes: 0,
  saldosLancados: 0,
  saldosJaLancados: 0,
  ...extra,
});
const modelo = {
  colunas: ["tipo", "nome"],
  tipos: ["insumo", "fornecedor", "saldo"],
  formatos: ["csv", "xlsx"],
  exemploCsv: "tipo;nome\ninsumo;Farinha",
  linhasMaximas: 2000,
  bytesMaximos: 1048576,
};
const valida = { valida: true, erros: [], itens: [], resumo: resumo({ insumosCriados: 2, saldosLancados: 2 }) };
const comErros = {
  valida: false,
  erros: [
    { linha: 4, coluna: "unidade", mensagem: "Use a unidade base: un, g ou ml." },
    { linha: 4, coluna: "nome", mensagem: "Nome em branco." },
    { linha: 9, coluna: "quantidade", mensagem: "Quantidade inválida." },
  ],
  itens: [],
  resumo: resumo(),
};

const base = (extra: Record<string, ReturnType<typeof json>> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes: PODE }),
  "GET /estoque/importacao/modelo": json(modelo),
  ...extra,
});

async function escolher(nome = "estoque.csv") {
  const entrada = await screen.findByLabelText("Arquivo da planilha");
  await userEvent.upload(entrada, new File(["tipo;nome"], nome, { type: "text/csv" }));
}

describe("stock import screen", () => {
  it("is absent for who may not import (forbidden, without saying why)", async () => {
    stubRede(base({ "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }) }));
    await renderEm(ROTA);
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeInTheDocument();
  });

  it("treats a 403 on the template as forbidden", async () => {
    stubRede(base({ "GET /estoque/importacao/modelo": new Response(null, { status: 403 }) }));
    await renderEm(ROTA);
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeInTheDocument();
  });

  it("shows an error with retry when the template fails to load", async () => {
    stubRede(base({ "GET /estoque/importacao/modelo": new Response(null, { status: 500 }) }));
    await renderEm(ROTA);
    expect(await screen.findByText("Não foi possível carregar a importação.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeInTheDocument();
  });

  it("reads errors by file line and offers no confirm when the preview is invalid", async () => {
    stubRede(base({ "POST /estoque/importacao/previa": json(comErros) }));
    await renderEm(ROTA);
    await escolher();
    expect(await screen.findByText("3 erros para corrigir")).toBeInTheDocument();
    const linhas = within(screen.getByRole("table", { name: "Erros da planilha" })).getAllByRole("row");
    expect(linhas.map((l) => l.textContent)).toEqual([
      "LinhaColunaProblema",
      "4unidadeUse a unidade base: un, g ou ml.",
      "4nomeNome em branco.",
      "9quantidadeQuantidade inválida.",
    ]);
    expect(screen.queryByRole("button", { name: "Confirmar importação" })).toBeNull();
  });

  it("on the phone groups the errors by line and keeps the way back in the page", async () => {
    larguraDaJanela(390);
    stubRede(base({ "POST /estoque/importacao/previa": json(comErros) }));
    await renderEm(ROTA);
    await escolher();
    expect(await screen.findByText("Linha 4")).toBeInTheDocument();
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.getByRole("link", { name: "‹ Estoque" })).toHaveAttribute("href", "/gestao/estoque");
  });

  it("previews the counts, applies, and links to the stock", async () => {
    const chamadas = stubRede(
      base({
        "POST /estoque/importacao/previa": json(valida),
        "POST /estoque/importacao": json({ resumo: resumo({ insumosCriados: 2, saldosLancados: 2 }) }),
      }),
    );
    await renderEm(ROTA);
    await escolher();
    expect(await screen.findByText("Pronta")).toBeInTheDocument();
    expect(screen.getByText("Saldos iniciais")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByText("Estoque importado")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Ver o estoque" })).toHaveAttribute("href", "/gestao/estoque");
    const envio = chamadas.find((c) => c.path === "/estoque/importacao");
    expect(envio?.body).toEqual({ formato: "csv", conteudoBase64: btoa("tipo;nome") });
  });

  it("says 'nothing to change' for a repeated import", async () => {
    stubRede(
      base({
        "POST /estoque/importacao/previa": json({
          ...valida,
          resumo: resumo({ insumosExistentes: 2, saldosJaLancados: 2 }),
        }),
        "POST /estoque/importacao": json({ resumo: resumo({ insumosExistentes: 2, saldosJaLancados: 2 }) }),
      }),
    );
    await renderEm(ROTA);
    await escolher();
    expect(await screen.findByText(/Nada para mudar/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByRole("heading", { name: "Nada para mudar" })).toBeInTheDocument();
  });

  it("on a 403 at apply shows the bare sentence and goes back to choosing", async () => {
    stubRede(
      base({
        "POST /estoque/importacao/previa": json(valida),
        "POST /estoque/importacao": new Response(null, { status: 403 }),
      }),
    );
    await renderEm(ROTA);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Confirmar importação" })).toBeNull();
  });

  it("on 409 (stock changed) asks for the file again", async () => {
    stubRede(
      base({
        "POST /estoque/importacao/previa": json(valida),
        "POST /estoque/importacao": json({ codigo: "estoque-desatualizado" }, { status: 409 }),
      }),
    );
    await renderEm(ROTA);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByText(/O estoque mudou/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Escolher arquivo" })).toBeInTheDocument();
  });

  it("on 422 at apply shows the error report", async () => {
    stubRede(
      base({
        "POST /estoque/importacao/previa": json(valida),
        "POST /estoque/importacao": json(comErros, { status: 422 }),
      }),
    );
    await renderEm(ROTA);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByText("3 erros para corrigir")).toBeInTheDocument();
  });

  it("refuses a wrong type without calling the server", async () => {
    const chamadas = stubRede(base());
    await renderEm(ROTA);
    const entrada = await screen.findByLabelText("Arquivo da planilha");
    await userEvent.upload(entrada, new File(["x"], "a.pdf"), { applyAccept: false });
    expect(await screen.findByText("Use um arquivo CSV ou XLSX.")).toBeInTheDocument();
    expect(chamadas.some((c) => c.path.includes("previa"))).toBe(false);
  });

  it("offline at apply keeps the file and the resend carries the same body", async () => {
    let tentativa = 0;
    const chamadas = stubRede({
      ...base({ "POST /estoque/importacao/previa": json(valida) }),
      "POST /estoque/importacao": () => {
        if (tentativa++ === 0) {
          throw new TypeError("offline");
        }

        return json({ resumo: resumo({ insumosCriados: 2 }) });
      },
    });
    await renderEm(ROTA);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByText(/Sem conexão/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Tentar de novo" }));
    expect(await screen.findByText("Estoque importado")).toBeInTheDocument();
    const corpos = chamadas.filter((c) => c.path === "/estoque/importacao").map((c) => JSON.stringify(c.body));
    expect(corpos).toHaveLength(2);
    expect(corpos[0]).toBe(corpos[1]);
  });
});
