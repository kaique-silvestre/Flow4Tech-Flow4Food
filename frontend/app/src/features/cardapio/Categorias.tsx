import {
  BottomSheet,
  Button,
  type Column,
  DataTable,
  EmptyState,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useState } from "react";
import { CONFIGURAR_PRACAS } from "../cozinha/dados";
import { PracaDaCategoria } from "../cozinha/PracaDaCategoria";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { comItem, enviar, useAtualizarCardapio } from "./dados";
import {
  arvoreDeCategorias,
  type CategoriaGestao,
  daCategoria,
  type ProdutoGestao,
  paraCategoriaGestao,
} from "./logica";

/** The sheet on screen: a new category (maybe inside another), a new name, or the confirmation of turning one off. */
export type FolhaDeCategoria =
  | { tipo: "nova"; pai: CategoriaGestao | null }
  | { tipo: "renomear" | "desativar"; categoria: CategoriaGestao };

interface Props {
  categorias: readonly CategoriaGestao[];
  produtos: readonly ProdutoGestao[];
  celular: boolean;
  folha: FolhaDeCategoria | null;
  onFolha: (folha: FolhaDeCategoria | null) => void;
  onRecarregar: () => void;
}

const AO_DESATIVAR =
  "Ela sai das abas do lançamento. Os produtos dela continuam na busca e à venda; para tirar um produto, desative o produto.";

function textosDa(folha: FolhaDeCategoria | null) {
  if (folha?.tipo === "nova") {
    return folha.pai
      ? { titulo: "Nova subcategoria", descricao: `Dentro de ${folha.pai.nome}.`, acao: "Criar" }
      : { titulo: "Nova categoria", descricao: undefined, acao: "Criar" };
  }

  return folha?.tipo === "desativar"
    ? { titulo: `Desativar ${folha.categoria.nome}`, descricao: AO_DESATIVAR, acao: "Desativar" }
    : { titulo: "Renomear categoria", descricao: undefined, acao: "Salvar" };
}

/** The two levels of categories (prototype ctab=cat): a table from 500px, a list on the phone. */
export function Categorias({ categorias, produtos, celular, folha, onFolha, onRecarregar }: Props) {
  const atualizar = useAtualizarCardapio();
  const [indo, setIndo] = useState<string | null>(null);
  /** `id` is the row that shows a refusal; null = the sheet. */
  const [erro, setErro] = useState<{ id: string | null; mensagem: string } | null>(null);
  const [nome, setNome] = useState("");
  const [daPraca, setDaPraca] = useState<CategoriaGestao | null>(null);
  const podePraca = usePermissoes().pode(CONFIGURAR_PRACAS);

  async function gravar(pedido: Parameters<typeof enviar<Parameters<typeof paraCategoriaGestao>[0]>>[0], id: string) {
    setErro(null);
    setIndo(id);
    const r = await enviar(pedido);
    setIndo(null);
    if (r.ok) {
      const nova = paraCategoriaGestao(r.data);
      await atualizar((d) => ({ ...d, categorias: comItem(d.categorias, nova) }));
      return true;
    }

    let mensagem = r.mensagem;
    if (r.codigo === "em-uso") {
      mensagem = "Já existe uma categoria com este nome.";
    } else if (r.status === 409 || r.status === 404) {
      onRecarregar();
      mensagem = "As categorias mudaram em outro aparelho. A lista foi atualizada; tente de novo.";
    }

    setErro({ id: folha ? null : id, mensagem });
    return false;
  }

  const alterar = ({ id, nome, ativa, versao, categoriaPaiId }: CategoriaGestao) =>
    gravar(
      () =>
        api.PUT("/cardapio/categorias/{id}", {
          params: { path: { id } },
          body: { nome, ativa, versao, categoriaPaiId },
        }),
      id,
    );

  function abrir(proxima: FolhaDeCategoria) {
    setErro(null);
    setNome(proxima.tipo === "renomear" ? proxima.categoria.nome : "");
    onFolha(proxima);
  }

  function fechar() {
    setNome("");
    setErro(null);
    onFolha(null);
  }

  async function confirmar() {
    if (!folha) {
      return;
    }

    if (folha.tipo !== "desativar" && !nome.trim()) {
      setErro({ id: null, mensagem: "Dê um nome à categoria." });
      return;
    }

    // The sheet holds the category as it was opened; after a 409 the reloaded list has the version that counts.
    const certo =
      folha.tipo === "nova"
        ? await gravar(
            () => api.POST("/cardapio/categorias", { body: { nome, categoriaPaiId: folha.pai?.id ?? null } }),
            "nova",
          )
        : await alterar({
            ...(categorias.find((c) => c.id === folha.categoria.id) ?? folha.categoria),
            ...(folha.tipo === "renomear" ? { nome } : { ativa: false }),
          });
    if (certo) {
      fechar();
    }
  }

  const linhas = arvoreDeCategorias(categorias).flatMap((pai) => [pai, ...pai.filhas]);
  const quantos = (c: CategoriaGestao) => daCategoria(produtos, categorias, c.id).length;
  const nomeDe = (c: CategoriaGestao) =>
    c.categoriaPaiId ? <span className="cdp-filha">{c.nome}</span> : <strong>{c.nome}</strong>;
  const situacao = (c: CategoriaGestao) => (
    <ToneBadge tone={c.ativa ? "success" : "neutral"}>{c.ativa ? "Ativa" : "Inativa"}</ToneBadge>
  );
  const botao = (rotulo: string, c: CategoriaGestao, onClick: () => void, visivel = rotulo) => (
    <Button variant="ghost" size="sm" aria-label={`${rotulo} ${c.nome}`} disabled={indo !== null} onClick={onClick}>
      {visivel}
    </Button>
  );
  const acoes = (c: CategoriaGestao) => (
    <>
      <span className="cdp-acoes">
        {c.categoriaPaiId ? null : (
          <Button
            variant="secondary"
            size="sm"
            aria-label={`Nova subcategoria em ${c.nome}`}
            onClick={() => abrir({ tipo: "nova", pai: c })}
          >
            Nova subcategoria
          </Button>
        )}
        {podePraca ? botao("Praça de", c, () => setDaPraca(c), "Praça") : null}
        {botao("Renomear", c, () => abrir({ tipo: "renomear", categoria: c }))}
        {c.ativa
          ? botao("Desativar", c, () => abrir({ tipo: "desativar", categoria: c }))
          : botao("Ativar", c, () => void alterar({ ...c, ativa: true }))}
      </span>
      {erro?.id === c.id ? (
        <p role="alert" className="f4-field-error">
          {erro.mensagem}
        </p>
      ) : null}
    </>
  );
  const colunas: Column<CategoriaGestao>[] = [
    { key: "nome", header: "Nome", cell: nomeDe },
    { key: "produtos", header: "Produtos", cell: quantos },
    { key: "situacao", header: "Situação", cell: situacao },
    { key: "acoes", header: <span className="f4-visually-hidden">Ações</span>, align: "end", cell: acoes },
  ];
  const textos = textosDa(folha);

  return (
    <>
      {linhas.length === 0 ? (
        <EmptyState title="Nenhuma categoria ainda">Crie a primeira para cadastrar produtos.</EmptyState>
      ) : celular ? (
        <ul className="cdp-lista" aria-label="Categorias">
          {linhas.map((c) => (
            <li key={c.id} className="cdp-linha">
              <div className="cdp-topo">
                {nomeDe(c)}
                {situacao(c)}
              </div>
              <small>{quantos(c) === 1 ? "1 produto" : `${quantos(c)} produtos`}</small>
              {acoes(c)}
            </li>
          ))}
        </ul>
      ) : (
        <DataTable caption="Categorias" columns={colunas} rows={linhas} rowKey={(c) => c.id} />
      )}
      <BottomSheet
        open={folha !== null}
        onOpenChange={(aberta) => {
          if (!aberta) {
            fechar();
          }
        }}
        title={textos.titulo}
        description={textos.descricao}
        dialogo
        error={erro?.id === null ? erro.mensagem : undefined}
        footer={
          <>
            <Button variant="secondary" onClick={fechar} disabled={indo !== null}>
              Cancelar
            </Button>
            <Button loading={indo !== null} onClick={() => void confirmar()}>
              {textos.acao}
            </Button>
          </>
        }
      >
        {folha && folha.tipo !== "desativar" ? (
          <TextField
            label="Nome"
            autoComplete="off"
            maxLength={80}
            value={nome}
            onChange={(e) => setNome(e.target.value)}
          />
        ) : null}
      </BottomSheet>
      {daPraca ? <PracaDaCategoria categoria={daPraca} onFechar={() => setDaPraca(null)} /> : null}
    </>
  );
}
