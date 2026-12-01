import { Button, EmptyState, Notice, Skeleton, useFaixa } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { type EmCurso, type Filtro, NOME_DA_SITUACAO, SEM_FILTRO } from "./comum";
import { CHAVE_DA_GESTAO, carregarGestao, type DadosDaGestao, Recusado, type Resultado } from "./dados";
import { FolhaDePreco } from "./FolhaDePreco";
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

const SEM_PERMISSAO = "Você não tem permissão para isso.";

/** The line under the product's name in its window: category path, short code and situation. */
function metaDoProduto(produto: ProdutoGestao, categoria: { nome: string; pai: string | null }) {
  const caminho = categoria.pai ? `${categoria.pai} › ${categoria.nome}` : categoria.nome;
  return `${caminho} · cód. ${produto.codigo} · ${NOME_DA_SITUACAO[situacaoDe(produto)]}`;
}

/** Menu management: who may manage products toggles "acabou" and active in one tap and changes a price in a sheet (phone) or in the product window. The server decides every write; the screen only shows its answer. */
export function CardapioPage() {
  const queryClient = useQueryClient();
  const permissoes = usePermissoes();
  const dados = useQuery({ queryKey: CHAVE_DA_GESTAO, queryFn: carregarGestao });
  const celular = useFaixa() === "celular";
  const [filtro, setFiltro] = useState<Filtro>(SEM_FILTRO);
  const [emCurso, setEmCurso] = useState<EmCurso>(null);
  const [erros, setErros] = useState<Record<string, string>>({});
  const [precoDe, setPrecoDe] = useState<string | null>(null);

  /** One write of a whole product. Success replaces the row with the server's answer and tells the waiter's grid to refresh. */
  async function gravar(produto: ProdutoGestao, mudanca: Mudanca): Promise<Resultado> {
    try {
      const { data, response } = await api.PUT("/cardapio/produtos/{id}", {
        params: { path: { id: produto.id } },
        body: corpoDaAlteracao(produto, mudanca),
      });
      if (data) {
        const novo = paraProdutoGestao(data);
        queryClient.setQueryData<DadosDaGestao>(CHAVE_DA_GESTAO, (atual) =>
          atual ? { ...atual, produtos: atual.produtos.map((p) => (p.id === novo.id ? novo : p)) } : atual,
        );
        // The waiter's product grid (and frequents) reads other keys under "cardapio": make them stale so the next look refetches.
        await queryClient.invalidateQueries({ queryKey: ["cardapio"], predicate: (q) => q.queryKey[1] !== "gestao" });
        return { ok: true };
      }

      if (response.status === 403) {
        return { ok: false, mensagem: SEM_PERMISSAO };
      }

      if (response.status === 409) {
        await dados.refetch();
        return {
          ok: false,
          mensagem: "Este produto foi alterado em outro aparelho. A lista foi atualizada; tente de novo.",
        };
      }

      if (response.status === 404) {
        await dados.refetch();
        return { ok: false, mensagem: "Este produto não existe mais. A lista foi atualizada." };
      }

      return { ok: false, mensagem: "Não foi possível salvar. Tente de novo." };
    } catch {
      return { ok: false, mensagem: "Sem conexão. Tente de novo." };
    }
  }

  async function alternar(produto: ProdutoGestao, mudanca: Mudanca) {
    const qual = mudanca.ativo !== undefined ? "ativo" : "acabou";
    setErros(({ [produto.id]: _, ...resto }) => resto);
    setEmCurso({ id: produto.id, qual });
    const r = await gravar(produto, mudanca);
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
  const emPreco = produtos.find((p) => p.id === precoDe) ?? null;
  const vazio = produtos.length === 0;
  const importar = permissoes.pode("cardapio:importar") ? (
    <Link to="/salao/cardapio/importar" className="f4-btn cdp-link" data-variant={vazio ? "primary" : "secondary"}>
      Importar por planilha
    </Link>
  ) : null;
  const lista = {
    produtos,
    categorias,
    filtro,
    onFiltrar: setFiltro,
    emCurso,
    erros,
    onAlterar: (produto: ProdutoGestao, mudanca: Mudanca) => void alternar(produto, mudanca),
    onAbrir: setPrecoDe,
  };

  return (
    <section className="cdp" aria-labelledby="cardapio-titulo">
      <TituloDaTela
        titleId="cardapio-titulo"
        title="Cardápio"
        subtitle="Marque o que acabou, desative o que saiu do cardápio e ajuste preços."
        actions={vazio ? null : importar}
      />

      {vazio ? (
        <EmptyState title="Nenhum produto no cardápio ainda" action={importar}>
          Importe o cardápio por planilha ou cadastre os produtos.
        </EmptyState>
      ) : celular ? (
        <ProdutosLista {...lista} />
      ) : (
        <ProdutosTabela {...lista} />
      )}

      <FolhaDePreco
        produto={emPreco}
        onFechar={() => setPrecoDe(null)}
        onSalvar={(produto, mudanca) => gravar(produto, mudanca)}
        janela={
          celular || !emPreco
            ? undefined
            : {
                meta: metaDoProduto(emPreco, nomesDaCategoria(categorias, emPreco.categoriaId)),
                emCurso: emCurso?.id === emPreco.id ? emCurso.qual : null,
                erro: erros[emPreco.id],
                onAtivo: (ativo) => void alternar(emPreco, { ativo }),
              }
        }
      />
    </section>
  );
}
