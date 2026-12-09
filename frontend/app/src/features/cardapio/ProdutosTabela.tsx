import {
  Avatar,
  Button,
  type Column,
  DataTable,
  formatBRL,
  Pagination,
  SearchField,
  Select,
  StatCard,
  StatGrid,
  ToneBadge,
  Toolbar,
} from "@flow4tech/design-system";
import { useState } from "react";
import { useAgora } from "../comandas/agora";
import { textoDaMargem, textoDaProducao, useFichas } from "../estoque/fichas";
import { usePermissoes } from "../sessao/permissoes";
import {
  ChipsDeSituacao,
  OpcoesDeCategoria,
  type PropsDosProdutos,
  peloFiltro,
  SEM_FILTRO,
  SeloDeSituacao,
  SemResultado,
} from "./comum";
import {
  type CategoriaGestao,
  daCategoria,
  nomesDaCategoria,
  type Ordem,
  ordenar,
  type ProdutoGestao,
  promocaoEmVigor,
  resumir,
  situacaoDe,
} from "./logica";

const POR_PAGINA = [10, 25, 50] as const;

function Preco({ produto, agora }: { produto: ProdutoGestao; agora: number }) {
  return (
    <>
      <strong className="f4-num">{formatBRL(produto.precoEfetivoCentavos)}</strong>
      {produto.promocao ? (
        <small className="cdp-nota">
          {promocaoEmVigor(produto, agora) ? (
            <>
              <span className="f4-visually-hidden">Preço normal </span>
              <s className="f4-num">{formatBRL(produto.precoCentavos)}</s>{" "}
            </>
          ) : null}
          Promoção
        </small>
      ) : null}
      {produto.precoDaUnidadeCentavos !== null ? <small className="cdp-nota">Preço da unidade</small> : null}
    </>
  );
}

/** The menu on the tablet and the computer (prototype #m=web&screen=cardapio): indicators, filters and one paginated table. A row opens the product. */
export function ProdutosTabela({
  categorias,
  produtos,
  filtro,
  onFiltrar,
  emCurso,
  erros,
  onAlterar,
  onAbrir,
}: PropsDosProdutos & { categorias: readonly CategoriaGestao[] }) {
  const [categoria, setCategoria] = useState("");
  const [ordem, setOrdem] = useState<Ordem>("nome");
  const [pagina, setPagina] = useState(1);
  const [porPagina, setPorPagina] = useState<number>(POR_PAGINA[0]);
  const agora = useAgora();
  const fichas = useFichas().data?.fichas;
  const comCusto = usePermissoes().pode("cardapio:custo-ver");
  const fichaDe = (id: string) => fichas?.find((f) => f.id === id);
  const daFicha: Column<ProdutoGestao>[] = [
    {
      key: "producao",
      header: "Pode produzir",
      align: "end",
      cell: (p) => <span className="f4-num">{textoDaProducao(fichaDe(p.id)?.producao)}</span>,
    },
  ];
  if (comCusto) {
    daFicha.push({
      key: "margem",
      header: "Margem",
      align: "end",
      cell: (p) => (
        <>
          <span className="f4-num">{textoDaMargem(fichaDe(p.id)?.margemPercentual)}</span>
          {fichaDe(p.id)?.margemBaixa ? <ToneBadge tone="warning">Margem baixa</ToneBadge> : null}
        </>
      ),
    });
  }

  const resumo = resumir(produtos, agora);
  const visiveis = ordenar(daCategoria(peloFiltro(produtos, filtro), categorias, categoria), ordem);
  // A write may take rows out of the filtered list: the page never points past its end.
  const atual = Math.min(pagina, Math.max(1, Math.ceil(visiveis.length / porPagina)));

  /** A new question starts on the first page. */
  const doInicio = (mudar: () => void) => {
    mudar();
    setPagina(1);
  };

  const colunas: Column<ProdutoGestao>[] = [
    {
      key: "produto",
      header: "Produto",
      cell: (p) => (
        <span className="cdp-quem">
          <Avatar name={p.nome} size="md" square />
          <span>
            {/* The row is the keyboard stop; the name opens it for the pointer and names the action for a screen reader. */}
            <button
              type="button"
              className="cdp-nome"
              tabIndex={-1}
              aria-label={`Abrir ${p.nome}`}
              onClick={() => onAbrir(p.id)}
            >
              {p.nome}
            </button>
            <small className="cdp-nota">cód. {p.codigo}</small>
          </span>
        </span>
      ),
    },
    {
      key: "categoria",
      header: "Categoria",
      className: "cdp-categoria",
      cell: (p) => {
        const { nome, pai } = nomesDaCategoria(categorias, p.categoriaId);
        return (
          <>
            {nome}
            {pai ? <small className="cdp-nota">{pai}</small> : null}
          </>
        );
      },
    },
    { key: "preco", header: "Preço", align: "end", cell: (p) => <Preco produto={p} agora={agora} /> },
    {
      key: "situacao",
      header: "Situação",
      cell: (p) => (
        <>
          <SeloDeSituacao situacao={situacaoDe(p)} />
          {/* Inactive says so above; "acabou" stays visible too, since the button beside it undoes it. */}
          {!p.ativo && p.indisponivel ? <small className="cdp-nota">Acabou</small> : null}
          {p.semEstoque && situacaoDe(p) !== "sem-estoque" ? <small className="cdp-nota">Sem estoque</small> : null}
          {erros[p.id] ? (
            <p role="alert" className="f4-field-error">
              {erros[p.id]}
            </p>
          ) : null}
        </>
      ),
    },
    ...(fichas ? daFicha : []),
    {
      key: "acoes",
      header: <span className="f4-visually-hidden">Ações</span>,
      align: "end",
      cell: (p) => {
        const acao = p.indisponivel ? "Voltou" : "Acabou";
        const qual = emCurso?.id === p.id ? emCurso.qual : null;
        return (
          <Button
            variant={p.indisponivel ? "secondary" : "ghost"}
            size="sm"
            aria-label={`${acao}: ${p.nome}`}
            loading={qual === "acabou"}
            disabled={qual !== null}
            onClick={() => onAlterar(p, { indisponivel: !p.indisponivel })}
          >
            {acao}
          </Button>
        );
      },
    },
  ];

  return (
    <>
      <StatGrid label="Resumo">
        <StatCard
          label="Produtos ativos"
          value={resumo.ativos}
          note={resumo.inativos === 1 ? "1 inativo" : `${resumo.inativos} inativos`}
        />
        <StatCard label="Acabou agora" value={resumo.acabou} note="Não podem ser lançados" />
        <StatCard label="Em promoção agora" value={resumo.emPromocao} note="Preço promocional em vigor" />
      </StatGrid>

      <Toolbar>
        <SearchField
          label="Buscar produto"
          placeholder="Buscar por nome ou código"
          value={filtro.busca}
          onChange={(e) => doInicio(() => onFiltrar({ ...filtro, busca: e.target.value }))}
        />
        <ChipsDeSituacao
          produtos={produtos}
          valor={filtro.situacao}
          onEscolher={(situacao) => doInicio(() => onFiltrar({ ...filtro, situacao }))}
        />
        <Select
          label="Categoria"
          hideLabel
          value={categoria}
          onChange={(e) => doInicio(() => setCategoria(e.target.value))}
        >
          <option value="">Todas as categorias</option>
          <OpcoesDeCategoria categorias={categorias} tudo />
        </Select>
        <Select
          label="Ordenar"
          hideLabel
          value={ordem}
          onChange={(e) => doInicio(() => setOrdem(e.target.value as Ordem))}
        >
          <option value="nome">Ordem: nome</option>
          <option value="codigo">Ordem: código</option>
          <option value="preco">Ordem: preço</option>
        </Select>
      </Toolbar>

      {visiveis.length === 0 ? (
        <SemResultado
          busca={filtro.busca}
          onLimpar={() =>
            doInicio(() => {
              setCategoria("");
              onFiltrar(SEM_FILTRO);
            })
          }
        />
      ) : (
        <DataTable
          caption="Produtos"
          columns={colunas}
          rows={visiveis.slice((atual - 1) * porPagina, atual * porPagina)}
          rowKey={(p) => p.id}
          rowState={(p) => (p.ativo ? undefined : "off")}
          onRowClick={(p) => onAbrir(p.id)}
          tall
          footer={
            <Pagination
              page={atual}
              pageSize={porPagina}
              total={visiveis.length}
              onPageChange={setPagina}
              pageSizes={POR_PAGINA}
              onPageSizeChange={(n) => doInicio(() => setPorPagina(n))}
            />
          }
        />
      )}
    </>
  );
}
