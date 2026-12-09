import {
  Avatar,
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  Notice,
  Pagination,
  SearchField,
  Select,
  Skeleton,
  StatCard,
  StatGrid,
  ToneBadge,
  Toolbar,
  useFaixa,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useState } from "react";
// The management look (table row, name button, chips, window fields) is the one of the menu screen.
import "../cardapio/cardapio.css";
import "./estoque.css";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { RegraGeralSheet } from "./Alertas";
import { BaixaSheet, type TipoDeBaixa } from "./Baixas";
import { InsumoSheet } from "./InsumoSheet";
import { emEstoque, filtrar, type Insumo, naSituacao, quantidade, type Situacao } from "./logica";

const SEM_PERMISSAO = "Você não tem permissão para isso.";
const POR_PAGINA = [10, 25, 50] as const;
const SITUACOES: [Situacao, string][] = [
  ["ativos", "Ativos"],
  ["sem-controle", "Sem controle"],
  ["inativos", "Inativos"],
];

async function carregar(): Promise<Insumo[]> {
  const { data } = await api.GET("/estoque/insumos");
  if (!data) {
    throw new Error("insumos");
  }

  return data;
}

function Selo({ insumo }: { insumo: Insumo }) {
  if (!insumo.ativo) {
    return <ToneBadge tone="neutral">Inativo</ToneBadge>;
  }

  return insumo.controlaEstoque ? (
    <ToneBadge tone="success">Ativo</ToneBadge>
  ) : (
    <ToneBadge tone="neutral">Sem controle</ToneBadge>
  );
}

const embalagensDe = (i: Insumo) =>
  i.embalagens.map((e) => `${e.nome} ${quantidade(Number(e.quantidade), i.unidadeBase)}`).join(" · ");

function colunas(comCusto: boolean, onAbrir: (id: string) => void): Column<Insumo>[] {
  const custo: Column<Insumo>[] = [
    {
      key: "custo",
      header: "Custo médio",
      align: "end",
      cell: (i) =>
        i.custo ? (
          <>
            <span className="f4-num">{formatBRL(Number(i.custo.custoMedioCentavos))}</span>
            <small className="cdp-nota">por {i.custo.custoMedioPor}</small>
          </>
        ) : (
          "–"
        ),
    },
    {
      key: "valor",
      header: "Valor",
      align: "end",
      cell: (i) =>
        i.custo ? <span className="f4-num">{formatBRL(Number(i.custo.valorEmEstoqueCentavos))}</span> : "–",
    },
  ];
  return [
    {
      key: "insumo",
      header: "Insumo",
      cell: (i) => (
        <span className="cdp-quem">
          <Avatar name={i.nome} size="md" square />
          <span>
            <button
              type="button"
              className="cdp-nome"
              tabIndex={-1}
              aria-label={`Abrir ${i.nome}`}
              onClick={() => onAbrir(i.id)}
            >
              {i.nome}
            </button>
            <small className="cdp-nota">{i.categoria}</small>
          </span>
        </span>
      ),
    },
    {
      key: "embalagens",
      header: "Medida e embalagens",
      className: "cdp-categoria",
      cell: (i) => (
        <>
          {i.unidadeBase}
          <small className="cdp-nota">{embalagensDe(i)}</small>
        </>
      ),
    },
    {
      key: "saldo",
      header: "Em estoque",
      align: "end",
      cell: (i) => (i.controlaEstoque ? <span className="f4-num">{emEstoque(i)}</span> : "–"),
    },
    { key: "situacao", header: "Situação", cell: (i) => <Selo insumo={i} /> },
    ...(comCusto ? custo : []),
  ];
}

/** The stock items of the organization and their balances in the unit at /gestao/estoque (prototype #screen=estoque, tab Insumos). The limits and warnings of each item are in its window. */
export function EstoquePage() {
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("estoque:ver");
  const consulta = useQuery({ queryKey: ["estoque", "insumos"], queryFn: carregar, enabled: pode });
  const celular = useFaixa() === "celular";
  const navegar = useNavigate();
  const [busca, setBusca] = useState("");
  const [situacao, setSituacao] = useState<Situacao>("ativos");
  const [categoria, setCategoria] = useState("");
  const [pagina, setPagina] = useState(1);
  const [porPagina, setPorPagina] = useState<number>(POR_PAGINA[0]);
  /** An id, "novo", or nothing open. */
  const [aberto, setAberto] = useState<string | null>(null);
  const [regraGeral, setRegraGeral] = useState(false);
  const [baixandoProduto, setBaixandoProduto] = useState(false);

  if (!permissoes.carregado || (pode && consulta.isPending)) {
    return <Skeleton rows={6} label="Carregando o estoque" />;
  }

  if (!pode) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  if (!consulta.data) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar os insumos.
      </Notice>
    );
  }

  const insumos = consulta.data;
  const comCusto = permissoes.pode("estoque:ver-custo");
  const ativos = insumos.filter((i) => i.ativo);
  const categorias = [...new Set(insumos.map((i) => i.categoria))].sort((a, b) => a.localeCompare(b, "pt-BR"));
  const visiveis = filtrar(insumos, busca, situacao, categoria);
  const divergentes = insumos.filter((i) => i.saldo?.divergente).map((i) => i.nome);
  const atual = Math.min(pagina, Math.max(1, Math.ceil(visiveis.length / porPagina)));
  const daPagina = visiveis.slice((atual - 1) * porPagina, atual * porPagina);
  const emEdicao = insumos.find((i) => i.id === aberto);
  /** A new question starts on the first page. */
  const doInicio = (mudar: () => void) => {
    mudar();
    setPagina(1);
  };
  const novo = permissoes.pode("insumo:criar") ? <Button onClick={() => setAberto("novo")}>Novo insumo</Button> : null;
  const inventario = permissoes.pode("estoque:inventario-contar") ? (
    <Button variant="secondary" onClick={() => void navegar({ to: "/gestao/inventario" })}>
      Inventário
    </Button>
  ) : null;
  const importar = permissoes.pode("estoque:importar") ? (
    <Button variant="secondary" onClick={() => void navegar({ to: "/gestao/estoque/importar" })}>
      Importar planilha
    </Button>
  ) : null;
  const baixas: TipoDeBaixa[] = [];
  if (permissoes.pode("estoque:registrar-perda")) {
    baixas.push("perda");
  }

  if (permissoes.pode("estoque:consumo-interno")) {
    baixas.push("consumo");
  }

  // Choosing a product needs the menu.
  const baixarProduto =
    baixas.length > 0 && permissoes.pode("produto:ver") ? (
      <Button variant="secondary" onClick={() => setBaixandoProduto(true)}>
        Baixar produto
      </Button>
    ) : null;
  const paginas = (
    <Pagination
      page={atual}
      pageSize={porPagina}
      total={visiveis.length}
      onPageChange={setPagina}
      pageSizes={POR_PAGINA}
      onPageSizeChange={(n) => doInicio(() => setPorPagina(n))}
    />
  );

  return (
    <section className="cdp" aria-labelledby="estoque-titulo">
      <TituloDaTela
        reservaDeFoco
        titleId="estoque-titulo"
        title="Estoque"
        subtitle="Os insumos da casa e o saldo desta unidade."
        actions={
          <>
            {permissoes.pode("organizacao:configurar") ? (
              <Button variant="secondary" onClick={() => setRegraGeral(true)}>
                Regra geral de alerta
              </Button>
            ) : null}
            {baixarProduto}
            {inventario}
            {importar}
            {novo}
          </>
        }
      />

      {divergentes.length > 0 ? (
        <Notice tone="error">O saldo não confere com as movimentações: {divergentes.join(", ")}.</Notice>
      ) : null}

      {insumos.length === 0 ? (
        <EmptyState title="Nenhum insumo cadastrado ainda">
          Cadastre o que você compra para depois controlar o saldo.
        </EmptyState>
      ) : (
        <>
          {celular ? null : (
            <StatGrid label="Resumo">
              <StatCard
                label="Insumos ativos"
                value={ativos.length}
                note={insumos.length - ativos.length === 1 ? "1 inativo" : `${insumos.length - ativos.length} inativos`}
              />
              <StatCard
                label="Sem controle de estoque"
                value={ativos.filter((i) => !i.controlaEstoque).length}
                note="Não são contados"
              />
              {comCusto ? (
                <StatCard
                  label="Valor em estoque"
                  value={formatBRL(ativos.reduce((s, i) => s + Number(i.custo?.valorEmEstoqueCentavos ?? 0), 0))}
                  note="Pelo custo médio"
                />
              ) : null}
            </StatGrid>
          )}
          <Toolbar>
            <SearchField
              label="Buscar insumo"
              placeholder="Buscar por nome ou código de barras"
              value={busca}
              onChange={(e) => doInicio(() => setBusca(e.target.value))}
            />
            <fieldset className="cdp-chips" aria-label="Situação">
              {SITUACOES.map(([chave, rotulo]) => (
                <Chip
                  key={chave}
                  selected={situacao === chave}
                  count={insumos.filter((i) => naSituacao(i, chave)).length}
                  onClick={() => doInicio(() => setSituacao(chave))}
                >
                  {rotulo}
                </Chip>
              ))}
            </fieldset>
            <Select
              label="Categoria"
              hideLabel
              value={categoria}
              onChange={(e) => doInicio(() => setCategoria(e.target.value))}
            >
              <option value="">Todas as categorias</option>
              {categorias.map((c) => (
                <option key={c} value={c}>
                  {c}
                </option>
              ))}
            </Select>
          </Toolbar>
          {visiveis.length === 0 ? (
            <EmptyState
              title="Nenhum insumo encontrado"
              action={
                <Button
                  variant="secondary"
                  onClick={() =>
                    doInicio(() => {
                      setBusca("");
                      setSituacao("ativos");
                      setCategoria("");
                    })
                  }
                >
                  Limpar filtros
                </Button>
              }
            >
              Mude a busca ou os filtros.
            </EmptyState>
          ) : celular ? (
            <>
              <ul className="cdp-lista" aria-label="Insumos">
                {daPagina.map((i) => (
                  <li key={i.id} className="cdp-linha" data-parado={!i.ativo || undefined}>
                    <button type="button" className="cdp-nome est-linha" onClick={() => setAberto(i.id)}>
                      {i.nome}
                    </button>
                    <small className="cdp-nota">
                      {[i.categoria, i.unidadeBase, embalagensDe(i)].filter(Boolean).join(" · ")}
                    </small>
                    {i.controlaEstoque ? <small className="cdp-nota f4-num">Em estoque {emEstoque(i)}</small> : null}
                    {comCusto && i.custo ? (
                      <small className="cdp-nota f4-num">
                        {formatBRL(Number(i.custo.custoMedioCentavos))} por {i.custo.custoMedioPor}
                      </small>
                    ) : null}
                    <div>
                      <Selo insumo={i} />
                    </div>
                  </li>
                ))}
              </ul>
              {paginas}
            </>
          ) : (
            <DataTable
              caption="Insumos"
              columns={colunas(comCusto, setAberto)}
              rows={daPagina}
              rowKey={(i) => i.id}
              rowState={(i) => (i.ativo ? undefined : "off")}
              onRowClick={(i) => setAberto(i.id)}
              tall
              footer={paginas}
            />
          )}
        </>
      )}

      {regraGeral ? <RegraGeralSheet onFechar={() => setRegraGeral(false)} /> : null}
      {baixandoProduto ? (
        <BaixaSheet tipos={baixas} onFechar={() => setBaixandoProduto(false)} onMudou={() => void consulta.refetch()} />
      ) : null}

      {aberto === "novo" || emEdicao ? (
        <InsumoSheet
          key={aberto}
          insumo={emEdicao}
          categorias={categorias}
          permissoes={permissoes}
          onFechar={() => setAberto(null)}
          onMudou={() => void consulta.refetch()}
        />
      ) : null}
    </section>
  );
}
