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

interface Caso {
  nome: string;
  tela: string;
  permissao: string;
  rota: string;
  titulo: string;
  resultado: string;
  voltar: string;
  volta: string;
  colunas: string[];
  atualiza?: string;
}

const CASOS: Caso[] = [
  {
    nome: "customers",
    colunas: ["nome", "documento", "telefone", "email", "consentimento"],
    tela: "/gestao/clientes/importar",
    permissao: "cliente:importar",
    rota: "/clientes/importacao",
    titulo: "Importar clientes",
    resultado: "Clientes importados",
    voltar: "Ver os clientes",
    volta: "/gestao/clientes",
  },
  {
    nome: "commissions",
    colunas: ["garcom", "origem", "valor", "data"],
    tela: "/gestao/equipe/importar-comissoes",
    permissao: "comissao:importar",
    rota: "/equipe/comissoes/importacao",
    titulo: "Importar comissões em aberto",
    resultado: "Comissões importadas",
    voltar: "Ver as comissões",
    volta: "/gestao/equipe",
  },
  {
    nome: "bills",
    colunas: ["fornecedor", "documento", "vencimento", "valor", "categoria", "descricao"],
    tela: "/gestao/financeiro/importar",
    permissao: "conta-pagar:importar",
    rota: "/financeiro/contas-a-pagar/importacao",
    titulo: "Importar contas a pagar",
    resultado: "Contas importadas",
    voltar: "Ver o financeiro",
    volta: "/gestao/financeiro",
  },
  {
    nome: "recipes",
    colunas: ["produto", "insumo", "quantidade", "unidade"],
    tela: "/salao/cardapio/importar-fichas",
    permissao: "cardapio:ficha-importar",
    rota: "/estoque/fichas/importacao",
    titulo: "Importar fichas técnicas",
    resultado: "Fichas importadas",
    voltar: "Ver o cardápio",
    volta: "/salao/cardapio",
    atualiza: "Substitui a ficha",
  },
];

const resumo = (extra: Record<string, number> = {}) => ({
  criados: 0,
  atualizados: 0,
  semMudanca: 0,
  totalCentavos: 0,
  ...extra,
});
const modelo = (c: Caso) => ({
  colunas: c.colunas,
  formatos: ["csv", "xlsx"],
  exemploCsv: "nome;consentimento\nAna;sim",
  linhasMaximas: 2000,
  bytesMaximos: 1048576,
});
const valida = {
  valida: true,
  erros: [],
  itens: [
    { linha: 2, chave: "Ana", acao: "criar" },
    { linha: 3, chave: "Bia", acao: "atualizar" },
    { linha: 4, chave: "Caio", acao: "sem-mudanca" },
  ],
  resumo: resumo({ criados: 1, atualizados: 1, semMudanca: 1, totalCentavos: 125000 }),
};
const comErros = {
  valida: false,
  erros: [
    { linha: 4, coluna: "consentimento", mensagem: "O consentimento precisa ser sim." },
    { linha: 4, coluna: "nome", mensagem: "Informe o nome." },
    { linha: 9, coluna: "documento", mensagem: "Documento inválido." },
  ],
  itens: [],
  resumo: resumo(),
};
const aplicada = (extra: Record<string, unknown> = {}) => ({
  importacaoId: "0197e2e0-0000-7000-8000-000000000042",
  jaAplicada: false,
  resumo: valida.resumo,
  ...extra,
});

const base = (c: Caso, extra: Record<string, ReturnType<typeof json>> = {}) => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes: [...TODAS_AS_PERMISSOES, c.permissao] }),
  [`GET ${c.rota}/modelo`]: json(modelo(c)),
  ...extra,
});

async function escolher(nome = "planilha.csv") {
  const entrada = await screen.findByLabelText("Arquivo da planilha");
  await userEvent.upload(entrada, new File(["nome;consentimento"], nome, { type: "text/csv" }));
}

describe.each(CASOS)("register import: $nome", (c) => {
  it("is forbidden without the permission, saying nothing about why", async () => {
    stubRede(base(c, { "GET /sessao/permissoes": json({ permissoes: TODAS_AS_PERMISSOES }) }));
    await renderEm(c.tela);
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeInTheDocument();
  });

  it("treats a 403 on the template as forbidden", async () => {
    stubRede(base(c, { [`GET ${c.rota}/modelo`]: new Response(null, { status: 403 }) }));
    await renderEm(c.tela);
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeInTheDocument();
  });

  it("shows an error with retry when the template fails", async () => {
    stubRede(base(c, { [`GET ${c.rota}/modelo`]: new Response(null, { status: 500 }) }));
    await renderEm(c.tela);
    expect(await screen.findByText("Não foi possível carregar a importação.")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Tentar novamente" })).toBeInTheDocument();
  });

  it("shows the guidance and the template columns before the file", async () => {
    stubRede(base(c));
    await renderEm(c.tela);
    const lista = await screen.findByRole("list", { name: "Colunas do modelo" });
    expect(await screen.findByRole("heading", { level: 1, name: c.titulo })).toBeInTheDocument();
    const colunas = within(lista).getAllByRole("listitem");
    expect(colunas.map((l) => l.textContent)).toEqual(c.colunas);
  });

  it("reads errors by file line, with column and reason, and offers no confirm", async () => {
    stubRede(base(c, { [`POST ${c.rota}/previa`]: json(comErros) }));
    await renderEm(c.tela);
    await escolher();
    expect(await screen.findByText("3 erros para corrigir")).toBeInTheDocument();
    const linhas = within(screen.getByRole("table", { name: "Erros da planilha" })).getAllByRole("row");
    expect(linhas.map((l) => l.textContent)).toEqual([
      "LinhaColunaProblema",
      "4consentimentoO consentimento precisa ser sim.",
      "4nomeInforme o nome.",
      "9documentoDocumento inválido.",
    ]);
    expect(screen.queryByRole("button", { name: "Confirmar importação" })).toBeNull();
    expect(screen.getByText(/Nada foi importado/)).toBeInTheDocument();
  });

  it("on the phone groups the errors by line and keeps the way back", async () => {
    larguraDaJanela(390);
    stubRede(base(c, { [`POST ${c.rota}/previa`]: json(comErros) }));
    await renderEm(c.tela);
    await escolher();
    expect(await screen.findByText("Linha 4")).toBeInTheDocument();
    expect(screen.getByText("Linha 9")).toBeInTheDocument();
    expect(screen.queryByRole("table")).toBeNull();
    expect(screen.getByRole("link", { name: /^‹ / })).toHaveAttribute("href", c.volta);
  });

  it("previews counts and each line, applies with one importacaoId and offers the way out", async () => {
    const chamadas = stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json(aplicada(), { status: 201 }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    expect(await screen.findByText("Pronta")).toBeInTheDocument();
    const tabela = within(screen.getByRole("table", { name: "O que cada linha faz" })).getAllByRole("row");
    expect(tabela.map((l) => l.textContent)).toEqual([
      "LinhaRegistroO que acontece",
      "2AnaNovo",
      `3Bia${c.atualiza ?? "Atualiza"}`,
      "4CaioSem mudança",
    ]);
    // Nothing is written until the confirm.
    expect(chamadas.some((x) => x.path === c.rota)).toBe(false);
    await userEvent.click(screen.getByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByRole("heading", { level: 1, name: c.resultado })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: c.voltar })).toHaveAttribute("href", c.volta);
    const envio = chamadas.find((x) => x.path === c.rota);
    expect(envio?.body).toMatchObject({ formato: "csv", conteudoBase64: btoa("nome;consentimento") });
    expect(String((envio?.body as Record<string, unknown> | undefined)?.["importacaoId"])).toMatch(/^[0-9a-f-]{36}$/);
  });

  it("says 'nothing to change' on a 200 with zero counts and offers no undo", async () => {
    stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json(aplicada({ resumo: resumo({ semMudanca: 3 }) })),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByRole("heading", { level: 1, name: "Nada para mudar" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Desfazer esta importação" })).toBeNull();
  });

  it("undoes a 201 import after a confirmation that says what it does", async () => {
    const id = "0197e2e0-0000-7000-8000-000000000042";
    const chamadas = stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json(aplicada({ importacaoId: id }), { status: 201 }),
        [`POST ${c.rota}/${id}/desfazer`]: json({ importacaoId: id, revertidos: 2 }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    await userEvent.click(await screen.findByRole("button", { name: "Desfazer esta importação" }));
    expect(screen.getByText(/Só a importação mais recente/)).toBeInTheDocument();
    // Nothing is undone before the second press.
    expect(chamadas.some((x) => x.path.endsWith("/desfazer"))).toBe(false);
    await userEvent.click(screen.getByRole("button", { name: "Desfazer importação" }));
    expect(await screen.findByRole("heading", { level: 1, name: "Importação desfeita" })).toBeInTheDocument();
    expect(screen.getByText(/^2 .* voltaram ao que eram\.$/)).toBeInTheDocument();
  });

  it("can keep the import instead of undoing it", async () => {
    stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json(aplicada(), { status: 201 }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    await userEvent.click(await screen.findByRole("button", { name: "Desfazer esta importação" }));
    await userEvent.click(screen.getByRole("button", { name: "Manter a importação" }));
    expect(screen.getByRole("button", { name: "Desfazer esta importação" })).toBeInTheDocument();
  });

  it("on 422 at apply shows the error report", async () => {
    stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json(comErros, { status: 422 }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByText("3 erros para corrigir")).toBeInTheDocument();
  });

  it("on 409 with a stale register asks for the file again", async () => {
    stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json({ codigo: "cadastro-desatualizado" }, { status: 409 }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByText(/mudaram enquanto você conferia/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Escolher arquivo" })).toBeInTheDocument();
  });

  it("shows the server sentence for an invalid file and refuses a wrong type without calling it", async () => {
    const chamadas = stubRede(
      base(c, { [`POST ${c.rota}/previa`]: json({ codigo: "arquivo-com-formula" }, { status: 400 }) }),
    );
    await renderEm(c.tela);
    await escolher();
    expect(await screen.findByText(/tem fórmula/)).toBeInTheDocument();
    const antes = chamadas.length;
    await userEvent.upload(screen.getByLabelText("Arquivo da planilha"), new File(["x"], "a.pdf"), {
      applyAccept: false,
    });
    expect(await screen.findByText("Use um arquivo CSV ou XLSX.")).toBeInTheDocument();
    expect(chamadas.length).toBe(antes);
  });

  it("offline at apply keeps the file and a resend carries the same importacaoId", async () => {
    let tentativa = 0;
    const chamadas = stubRede({
      ...base(c, { [`POST ${c.rota}/previa`]: json(valida) }),
      [`POST ${c.rota}`]: () => {
        if (tentativa++ === 0) {
          throw new TypeError("offline");
        }

        return json(aplicada(), { status: 201 });
      },
    });
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    expect(await screen.findByText(/Sem conexão/)).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Tentar de novo" }));
    expect(await screen.findByRole("heading", { level: 1, name: c.resultado })).toBeInTheDocument();
    const ids = chamadas.filter((x) => x.path === c.rota).map((x) => (x.body as { importacaoId: string }).importacaoId);
    expect(ids).toHaveLength(2);
    expect(ids[0]).toBe(ids[1]);
  });
});

describe("what each sheet warns about", () => {
  it("customers: the consent column is explained", async () => {
    stubRede(base(CASOS[0] as Caso));
    await renderEm("/gestao/clientes/importar");
    expect(await screen.findByText(/coluna consentimento precisa ter “sim”/)).toBeInTheDocument();
  });

  it.each([1, 2])("money sheets: the 1250,00 format caveat is shown (%i)", async (i) => {
    const c = CASOS[i] as Caso;
    stubRede(base(c));
    await renderEm(c.tela);
    expect(await screen.findByText(/escreva 1250,00 e não 1\.250,00/)).toBeInTheDocument();
  });
});

describe("recipes (fichas técnicas)", () => {
  const c = CASOS[3] as Caso;
  const id = "0197e2e0-0000-7000-8000-000000000042";

  it("explains the optional unit, the 3-decimal limit and the replace-as-a-whole rule before the file", async () => {
    stubRede(base(c));
    await renderEm(c.tela);
    expect(await screen.findByText(/coluna unidade é opcional/)).toBeInTheDocument();
    expect(screen.getByText(/até 3 casas decimais/)).toBeInTheDocument();
    expect(screen.getByText(/substitui a ficha inteira do produto/)).toBeInTheDocument();
  });

  it("warns that existing recipes will be replaced, counts products and shows no money", async () => {
    stubRede(base(c, { [`POST ${c.rota}/previa`]: json(valida) }));
    await renderEm(c.tela);
    await escolher();
    const aviso = await screen.findByText(/1 ficha será substituída: Bia\./);
    // The warning sits right above the confirm button, not far up the page.
    const confirmar = screen.getByRole("button", { name: "Confirmar importação" });
    expect(aviso.closest(".f4-notice")?.nextElementSibling).toBe(confirmar.parentElement);
    const contagens = screen.getByRole("list", { name: "O que a planilha faz" });
    expect(within(contagens).getByText("Fichas novas")).toBeInTheDocument();
    expect(within(contagens).getByText("Fichas substituídas")).toBeInTheDocument();
    expect(contagens.textContent).not.toMatch(/R\$/);
  });

  it("names the replaced products and caps the list with 'e mais N'", async () => {
    const itens = ["Coxinha", "Pizza", "Pastel", "Kibe", "Esfiha", "Quibe", "Empada"].map((n, k) => ({
      linha: k + 2,
      chave: `${n} (substitui a ficha de 2 insumos por 3)`,
      acao: "atualizar",
    }));
    stubRede(base(c, { [`POST ${c.rota}/previa`]: json({ ...valida, itens, resumo: resumo({ atualizados: 7 }) }) }));
    await renderEm(c.tela);
    await escolher();
    expect(
      await screen.findByText(/7 fichas serão substituídas: Coxinha, Pizza, Pastel, Kibe, Esfiha e mais 2\./),
    ).toBeInTheDocument();
  });

  it("collapses the guide once a file is chosen, still reachable", async () => {
    stubRede(base(c, { [`POST ${c.rota}/previa`]: json(valida) }));
    await renderEm(c.tela);
    const resumo = await screen.findByText("Antes de montar a planilha");
    expect(resumo.closest("details")).toHaveAttribute("open");
    await escolher();
    await screen.findByText("Pronta");
    expect(resumo.closest("details")).not.toHaveAttribute("open");
    await userEvent.click(resumo);
    expect(resumo.closest("details")).toHaveAttribute("open");
  });

  it("shows no replacement warning when every recipe is new", async () => {
    stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json({
          ...valida,
          itens: [{ linha: 2, chave: "Ana", acao: "criar" }],
          resumo: resumo({ criados: 1 }),
        }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await screen.findByText("Pronta");
    expect(screen.queryByText(/serão substituídas|será substituída/)).toBeNull();
  });

  it.each([
    ["ficha-ja-usada-em-venda", /já foi vendido com a ficha nova/],
    ["ficha-alterada-depois", /foi editada depois/],
    ["fichas-ocupadas", /vendas em andamento/],
  ] as const)("a refused undo (%s) is said in plain Portuguese", async (codigo, texto) => {
    stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json(aplicada({ importacaoId: id }), { status: 201 }),
        [`POST ${c.rota}/${id}/desfazer`]: json({ codigo }, { status: 409 }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    await userEvent.click(await screen.findByRole("button", { name: "Desfazer esta importação" }));
    await userEvent.click(screen.getByRole("button", { name: "Desfazer importação" }));
    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent(texto);
    expect(alerta.textContent).not.toContain(codigo);
  });
});

describe("undo refusals are said in plain Portuguese", () => {
  it.each([
    [0, "cliente-com-fiado", /já tem fiado/],
    [1, "comissao-ja-paga", /já foi paga/],
    [2, "conta-com-pagamento", /já tem pagamento/],
    [0, "importacao-nao-recente", /Só a importação mais recente pode ser desfeita/],
  ] as const)("case %i: %s", async (i, codigo, texto) => {
    const c = CASOS[i] as Caso;
    const id = "0197e2e0-0000-7000-8000-000000000042";
    stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json(aplicada({ importacaoId: id }), { status: 201 }),
        [`POST ${c.rota}/${id}/desfazer`]: json({ codigo }, { status: 409 }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    await userEvent.click(await screen.findByRole("button", { name: "Desfazer esta importação" }));
    await userEvent.click(screen.getByRole("button", { name: "Desfazer importação" }));
    const alerta = await screen.findByRole("alert");
    expect(alerta).toHaveTextContent(texto);
    expect(alerta.textContent).not.toContain(codigo);
  });
});

describe("an import that was already undone", () => {
  it("is shown as undone, not as a failure with the red button still there", async () => {
    const c = CASOS[0] as Caso;
    const id = "0197e2e0-0000-7000-8000-000000000042";
    stubRede(
      base(c, {
        [`POST ${c.rota}/previa`]: json(valida),
        [`POST ${c.rota}`]: json(aplicada({ importacaoId: id }), { status: 201 }),
        [`POST ${c.rota}/${id}/desfazer`]: json({ codigo: "importacao-ja-desfeita" }, { status: 409 }),
      }),
    );
    await renderEm(c.tela);
    await escolher();
    await userEvent.click(await screen.findByRole("button", { name: "Confirmar importação" }));
    await userEvent.click(await screen.findByRole("button", { name: "Desfazer esta importação" }));
    await userEvent.click(screen.getByRole("button", { name: "Desfazer importação" }));
    expect(await screen.findByRole("heading", { level: 1, name: "Importação desfeita" })).toBeInTheDocument();
    expect(screen.getAllByText(/já tinha sido desfeita/)).toHaveLength(1);
    expect(screen.getByText("Nada foi alterado agora.", { selector: "p[role=status]" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Desfazer importação" })).toBeNull();
    expect(screen.queryByText("As mudanças já estão valendo.")).toBeNull();
  });
});

describe("the entry points follow the permission", () => {
  const telas = [
    ["/gestao/clientes", "cliente:ver", "cliente:importar", "/gestao/clientes/importar"],
    ["/gestao/financeiro", "conta-pagar:ver", "conta-pagar:importar", "/gestao/financeiro/importar"],
  ] as const;

  it.each(telas)("%s shows the link only with %s + importar", async (tela, ver, importar, destino) => {
    const rede = (permissoes: string[]) => ({
      "POST /refresh": json(sessaoJson()),
      "GET /comandas": json([]),
      "GET /mesas": json([]),
      "GET /clientes": json([]),
      "GET /financeiro/categorias": json([]),
      "GET /financeiro/contas-a-pagar": json({
        contas: [],
        totais: { quantidade: 0, valorCentavos: 0, pagoCentavos: 0, saldoCentavos: 0, atrasadoCentavos: 0 },
      }),
      "GET /sessao/permissoes": json({ permissoes }),
    });
    stubRede(rede([...TODAS_AS_PERMISSOES, ver]));
    const sem = await renderEm(tela);
    await screen.findByRole("heading", { level: 1 });
    expect(screen.queryByRole("link", { name: "Importar por planilha" })).toBeNull();
    sem.unmount();

    stubRede(rede([...TODAS_AS_PERMISSOES, ver, importar]));
    await renderEm(tela);
    expect(await screen.findByRole("link", { name: "Importar por planilha" })).toHaveAttribute("href", destino);
  });
});

describe("the commissions entry point", () => {
  it("shows the link on the commissions tab only with comissao:importar", async () => {
    const rede = (permissoes: string[]) => ({
      "POST /refresh": json(sessaoJson()),
      "GET /comandas": json([]),
      "GET /unidades": json([{ id: "u1", nome: "Unidade Centro" }]),
      "GET /equipe/comissoes": json({ lancamentos: [], saldos: [] }),
      "GET /equipe/colaboradores": json([]),
      "GET /equipe/comissoes/regra": json({}),
      "GET /sessao/permissoes": json({ permissoes }),
    });
    stubRede(rede([...TODAS_AS_PERMISSOES, "comissao:ver"]));
    const sem = await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("tab", { name: "Comissões" }));
    expect(screen.queryByRole("link", { name: "Importar por planilha" })).toBeNull();
    sem.unmount();

    stubRede(rede([...TODAS_AS_PERMISSOES, "comissao:ver", "comissao:importar"]));
    await renderEm("/gestao/equipe");
    await userEvent.click(await screen.findByRole("tab", { name: "Comissões" }));
    expect(await screen.findByRole("link", { name: "Importar por planilha" })).toHaveAttribute(
      "href",
      "/gestao/equipe/importar-comissoes",
    );
  });
});
