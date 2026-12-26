import type { components } from "@flow4tech/api-client";
import { Button, EmptyState, Notice, Skeleton, Tab, TabList, TabPanel, Tabs, useFaixa } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useState } from "react";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { Categorias, type FolhaDeCategoria } from "./Categorias";
import { type EmCurso, type Filtro, NOME_DA_SITUACAO, SEM_FILTRO } from "./comum";
import {
  CHAVE_DA_GESTAO,
  carregarGestao,
  comItem,
  enviar,
  Recusado,
  type Resultado,
  SEM_PERMISSAO,
  useAtualizarCardapio,
} from "./dados";
import { FolhaDePreco } from "./FolhaDePreco";
import { JanelaDoProduto, type NovoProduto } from "./JanelaDoProduto";
import {
  corpoDaAlteracao,
  type Mudanca,
  nomesDaCategoria,
  type ProdutoGestao,
  paraProdutoGestao,
  situacaoDe,
} from "./logica";
import { ProdutosLista } from "./ProdutosLista";
import { ProdutosTabela } from "./ProdutosTabela";
import "./cardapio.css";

type ProdutoDto = components["schemas"]["ProdutoDto"];

/** The line under the product's name in its window: category path, short code and situation. */
function metaDoProduto(produto: ProdutoGestao, categoria: { nome: string; pai: string | null }) {
  const caminho = categoria.pai ? `${categoria.pai} › ${categoria.nome}` : categoria.nome;
  return `${caminho} · cód. ${produto.codigo} · ${NOME_DA_SITUACAO[situacaoDe(produto)]}`;
}

/** Menu management: who may manage products creates them and their categories, edits data, options and prices, and toggles "acabou" and active in one tap. The server decides every write; the screen only shows its answer. */
export function CardapioPage() {
  const atualizar = useAtualizarCardapio();
  const navigate = useNavigate();
  const aba: string = useSearch({ strict: false }).aba ?? "produtos";
  const permissoes = usePermissoes();
  const dados = useQuery({ queryKey: CHAVE_DA_GESTAO, queryFn: carregarGestao });
  const celular = useFaixa() === "celular";
  const [filtro, setFiltro] = useState<Filtro>(SEM_FILTRO);
  const [emCurso, setEmCurso] = useState<EmCurso>(null);
  const [erros, setErros] = useState<Record<string, string>>({});
  /** The product on screen: its price sheet (phone) or its window; `id: null` is a new product. */
  const [aberto, setAberto] = useState<{ id: string | null; janela: boolean } | null>(null);
  const [folhaDeCategoria, setFolhaDeCategoria] = useState<FolhaDeCategoria | null>(null);

  /** The server's answer to one write of a product: on the screen when it worked, in words when it did not. */
  async function aplicar(pedido: Parameters<typeof enviar<ProdutoDto>>[0]): Promise<Resultado> {
    const r = await enviar(pedido);
    if (r.ok) {
      const novo = paraProdutoGestao(r.data);
      await atualizar((d) => ({ ...d, produtos: comItem(d.produtos, novo) }));
      return { ok: true, id: novo.id };
    }

    if (r.codigo === "em-uso") {
      return { ...r, mensagem: "Este código já é de outro produto." };
    }

    if (r.status === 409 || r.status === 404) {
      await dados.refetch();
      const sumiu =
        r.codigo === "categoria-inexistente"
          ? "A categoria escolhida não existe mais. A lista foi atualizada."
          : "Este produto não existe mais. A lista foi atualizada.";
      const mensagem =
        r.status === 409
          ? "Este produto foi alterado em outro aparelho. A lista foi atualizada; tente de novo."
          : sumiu;
      return { ...r, mensagem };
    }

    return r;
  }

  /** The whole product, as the update route wants it. */
  const gravar = (produto: ProdutoGestao, mudanca: Mudanca) =>
    aplicar(() =>
      api.PUT("/cardapio/produtos/{id}", {
        params: { path: { id: produto.id } },
        body: corpoDaAlteracao(produto, mudanca),
      }),
    );

  const criar = (novo: NovoProduto) =>
    aplicar(() => api.POST("/cardapio/produtos", { body: { ...novo, indisponivel: false } }));

  const gravarNaUnidade = (produto: ProdutoGestao, centavos: number | null) => {
    const params = { path: { id: produto.id } };
    return aplicar(() =>
      centavos === null
        ? api.DELETE("/cardapio/produtos/{id}/preco-unidade", { params })
        : api.PUT("/cardapio/produtos/{id}/preco-unidade", { params, body: { precoCentavos: centavos } }),
    );
  };

  /** "Voltou" takes the mark of the unit away, and the one of the organization when it has both. */
  async function voltou(produto: ProdutoGestao) {
    const naUnidade = await aplicar(() =>
      api.PUT("/cardapio/produtos/{id}/acabou", { params: { path: { id: produto.id } }, body: { acabou: false } }),
    );
    return naUnidade.ok && produto.indisponivel ? gravar(produto, { indisponivel: false }) : naUnidade;
  }

  async function alternar(produto: ProdutoGestao, mudanca: Mudanca) {
    const qual = mudanca.ativo !== undefined ? "ativo" : "acabou";
    setErros(({ [produto.id]: _, ...resto }) => resto);
    setEmCurso({ id: produto.id, qual });
    const r = await (mudanca.indisponivel === false && produto.acabouNaUnidade
      ? voltou(produto)
      : gravar(produto, mudanca));
    setEmCurso(null);
    if (!r.ok) {
      setErros((atual) => ({ ...atual, [produto.id]: r.mensagem }));
    }
  }

  if (!permissoes.carregado || dados.isPending) {
    return <Skeleton rows={6} label="Carregando o cardápio" />;
  }

  if (!permissoes.pode("produto:gerenciar") || dados.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  if (dados.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void dados.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar o cardápio.
      </Notice>
    );
  }

  const { produtos, categorias } = dados.data;
  const escolhido = produtos.find((p) => p.id === aberto?.id) ?? null;
  const vazio = produtos.length === 0;
  const emCategorias = aba === "categorias";
  const podePreco = permissoes.pode("cardapio:preco-alterar");
  const acoes = (
    <>
      {permissoes.pode("cardapio:importar") ? (
        <Link to="/salao/cardapio/importar" className="f4-btn cdp-link" data-variant="secondary">
          Importar por planilha
        </Link>
      ) : null}
      {permissoes.pode("cardapio:ficha-importar") ? (
        <Link to="/salao/cardapio/importar-fichas" className="f4-btn cdp-link" data-variant="secondary">
          Importar fichas técnicas
        </Link>
      ) : null}
      <Button onClick={() => setAberto({ id: null, janela: true })}>Novo produto</Button>
    </>
  );
  const lista = {
    produtos,
    categorias,
    filtro,
    onFiltrar: setFiltro,
    emCurso,
    erros,
    onAlterar: (produto: ProdutoGestao, mudanca: Mudanca) => void alternar(produto, mudanca),
    onAbrir: (id: string) => setAberto({ id, janela: !celular }),
  };

  return (
    <section className="cdp" aria-labelledby="cardapio-titulo">
      <TituloDaTela
        titleId="cardapio-titulo"
        title="Cardápio"
        subtitle={
          emCategorias
            ? "Categorias em dois níveis. Elas organizam as abas do lançamento."
            : "Marque o que acabou, desative o que saiu do cardápio e ajuste preços."
        }
        actions={
          emCategorias ? (
            <Button onClick={() => setFolhaDeCategoria({ tipo: "nova", pai: null })}>Nova categoria</Button>
          ) : vazio ? null : (
            acoes
          )
        }
      />

      <Tabs
        value={aba}
        onValueChange={(proxima) =>
          void navigate({ to: "/salao/cardapio", search: proxima === "categorias" ? { aba: proxima } : {} })
        }
      >
        <TabList aria-label="Seções do cardápio">
          <Tab value="produtos">Produtos</Tab>
          <Tab value="categorias">Categorias</Tab>
        </TabList>
        <TabPanel value="produtos" className="cdp">
          {vazio ? (
            <EmptyState title="Nenhum produto no cardápio ainda" action={acoes}>
              Importe o cardápio por planilha ou cadastre os produtos.
            </EmptyState>
          ) : celular ? (
            <ProdutosLista {...lista} podePreco={podePreco} onEditar={(id) => setAberto({ id, janela: true })} />
          ) : (
            <ProdutosTabela {...lista} />
          )}
        </TabPanel>
        <TabPanel value="categorias" className="cdp">
          <Categorias
            categorias={categorias}
            produtos={produtos}
            celular={celular}
            folha={folhaDeCategoria}
            onFolha={setFolhaDeCategoria}
            onRecarregar={() => void dados.refetch()}
          />
        </TabPanel>
      </Tabs>

      <FolhaDePreco
        produto={aberto && !aberto.janela ? escolhido : null}
        onFechar={() => setAberto(null)}
        onSalvar={gravar}
        onGravarNaUnidade={gravarNaUnidade}
      />
      <JanelaDoProduto
        aberta={aberto?.janela === true && (aberto.id === null || escolhido !== null)}
        produto={escolhido}
        categorias={categorias}
        meta={escolhido ? metaDoProduto(escolhido, nomesDaCategoria(categorias, escolhido.categoriaId)) : ""}
        emCurso={emCurso && emCurso.id === escolhido?.id ? emCurso.qual : null}
        erro={escolhido ? erros[escolhido.id] : undefined}
        comOpcoes={permissoes.pode("produto:ver")}
        comFicha={permissoes.pode("cardapio:ficha-ver")}
        podePreco={podePreco}
        onFechar={() => setAberto(null)}
        onAtivo={(ativo) => escolhido && void alternar(escolhido, { ativo })}
        onSalvar={gravar}
        onCriar={criar}
        onGravarNaUnidade={gravarNaUnidade}
      />
    </section>
  );
}
