import type { components } from "@flow4tech/api-client";
import {
  Button,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  StatCard,
  StatGrid,
  ToneBadge,
} from "@flow4tech/design-system";
import type { UseQueryResult } from "@tanstack/react-query";
import type { ReactNode } from "react";
import { Recusado } from "./dados";
import {
  chaveDoProduto,
  cmvEmPorcento,
  nomeDoOperador,
  periodoEmPalavras,
  quantidadeComUnidade,
  rotuloDaSituacaoDoTurno,
  rotuloDoTipoDeCortesia,
  veredictoDaDiferenca,
} from "./logica";
import { OrigemDoNumero } from "./OrigemDoNumero";

type Turno = components["schemas"]["TurnoDeCaixaDto"];
type CaixaDoOperador = components["schemas"]["CaixaPorOperadorDto"];
type Fechamento = components["schemas"]["FechamentoDeCaixaDto"];
type Perdas = components["schemas"]["PerdasECortesiasDto"];
type Cortesia = components["schemas"]["CortesiaDto"];
type Perda = components["schemas"]["PerdaDto"];
type Cmv = components["schemas"]["CmvPorProdutoDto"];
type ProdutoCmv = components["schemas"]["CmvDoProdutoDto"];

type Nomes = ReadonlyMap<string, string>;

const dinheiro = (centavos: number | string) => formatBRL(Number(centavos));
const instante = (iso: string) =>
  new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" }).format(
    new Date(iso),
  );
/** The server lists at most this many lines; the totals always cover the whole period. */
const LIMITE_DAS_LISTAS = 1000;

const SEM_PERMISSAO_DA_ABA = "Você não tem permissão para ver este relatório.";

export interface FormaDoEsqueleto {
  cartoes: number;
  /** Cards under the summary: `quadros` full-width ones, or `lado` two side by side. */
  quadros?: number;
  lado?: boolean;
}

const ALTURA_DO_QUADRO = 252;

function CartaoEsqueleto({ alto }: { alto?: number | undefined }) {
  return (
    <span className="relatorios-esq" style={alto ? { minHeight: alto } : undefined}>
      <span className="relatorios-esq-barra" style={{ width: "40%" }} />
      <span className="relatorios-esq-barra" style={{ width: "55%", height: 24 }} />
      <span className="relatorios-esq-barra" style={{ width: "75%" }} />
    </span>
  );
}

/** Neutral shells with the size of the real summary cards and tables: nothing moves when the data arrives. */
function EsqueletoDaAba({ carregando, forma }: { carregando: string; forma: FormaDoEsqueleto }) {
  const cartoes = Array.from({ length: forma.cartoes }, (_, i) => `cartao-${i + 1}`);
  const quadros = Array.from({ length: forma.quadros ?? 1 }, (_, i) => `quadro-${i + 1}`);
  return (
    <div className="relatorios-esqueleto" role="status" aria-label={carregando} aria-busy="true">
      <div className={forma.cartoes === 3 ? "relatorios-tres" : undefined}>
        <div className="f4-statgrid">
          {cartoes.map((id) => (
            <CartaoEsqueleto key={id} />
          ))}
        </div>
      </div>
      {forma.lado ? (
        <div className="relatorios-duas">
          <CartaoEsqueleto alto={420} />
          <CartaoEsqueleto alto={420} />
        </div>
      ) : (
        quadros.map((id) => <CartaoEsqueleto key={id} alto={ALTURA_DO_QUADRO} />)
      )}
    </div>
  );
}

/** What a query shows before its data: a skeleton the shape of the cards and the table, a refusal by right, or the failure with a retry. */
export function Consulta<T>({
  consulta,
  carregando,
  falha,
  forma = { cartoes: 4, quadros: 2 },
  esqueleto,
  children,
}: {
  consulta: UseQueryResult<T>;
  carregando: string;
  falha: string;
  /** The shape of the loaded page, so the skeleton and the page are the same height. */
  forma?: FormaDoEsqueleto;
  /** The neutral shape of the loaded screen, when it is not the cards-and-two-blocks default. */
  esqueleto?: ReactNode;
  children: (dados: T) => ReactNode;
}) {
  if (consulta.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO_DA_ABA}</Notice>;
  }

  if (consulta.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        {falha}
      </Notice>
    );
  }

  if (consulta.data === undefined) {
    if (esqueleto) {
      return (
        <div className="relatorios-esqueleto" role="status" aria-label={carregando} aria-busy="true">
          {esqueleto}
        </div>
      );
    }

    return <EsqueletoDaAba carregando={carregando} forma={forma} />;
  }

  return <>{children(consulta.data)}</>;
}

/** A table on the desk, a list of two-line rows on the phone. */
export function Quadro<Row>({
  titulo,
  descricao,
  lista,
  linhas,
  chave,
  colunas,
  item,
  aviso,
}: {
  titulo: string;
  descricao: string;
  lista: boolean;
  linhas: readonly Row[];
  chave: (linha: Row) => string;
  colunas: readonly Column<Row>[];
  item: (linha: Row) => { titulo: ReactNode; detalhe: ReactNode; fim: ReactNode };
  aviso?: string | undefined;
}) {
  return (
    <SectionCard title={titulo} description={descricao}>
      {lista ? (
        <LogList label={titulo}>
          {linhas.map((l) => {
            const i = item(l);
            return <LogItem key={chave(l)} title={i.titulo} detail={i.detalhe} end={i.fim} />;
          })}
        </LogList>
      ) : (
        <DataTable caption={titulo} columns={colunas} rows={linhas} rowKey={chave} />
      )}
      {aviso ? <p className="relatorios-nota relatorios-aviso">{aviso}</p> : null}
    </SectionCard>
  );
}

function Diferenca({ centavos }: { centavos: number | string }) {
  const v = veredictoDaDiferenca(centavos);
  return (
    <span className="relatorios-diferenca">
      <b className="f4-num">{dinheiro(centavos)}</b>
      <ToneBadge tone={v.tom}>{v.rotulo}</ToneBadge>
    </span>
  );
}

/* ----- Caixa ----- */

export function AbaCaixa({
  consulta,
  nomes,
  lista,
}: {
  consulta: UseQueryResult<Fechamento>;
  nomes: Nomes;
  lista: boolean;
}) {
  return (
    <Consulta
      consulta={consulta}
      carregando="Carregando o fechamento de caixa"
      falha="Não foi possível carregar o fechamento de caixa."
    >
      {(f) =>
        f.turnos.length === 0 ? (
          <>
            <OrigemDoNumero atual={f.origem} />
            <EmptyState title="Nenhum turno fechado neste período.">
              Os turnos aparecem aqui depois do fechamento do caixa. Mude o período para ver outros dias.
            </EmptyState>
          </>
        ) : (
          <>
            <OrigemDoNumero atual={f.origem} />
            <StatGrid label="Resumo do caixa">
              <StatCard label="Esperado" value={dinheiro(f.esperadoCentavos)} note="Dinheiro que o sistema previa." />
              <StatCard label="Informado" value={dinheiro(f.contadoCentavos)} note="Dinheiro contado no fechamento." />
              <StatCard
                label="Diferença"
                value={dinheiro(f.diferencaCentavos)}
                note={veredictoDaDiferenca(f.diferencaCentavos).rotulo}
                tone={Number(f.diferencaCentavos) === 0 ? undefined : "alert"}
              />
              <StatCard label="Turnos fechados" value={f.turnos.length} note={periodoEmPalavras(f.de, f.ate)} />
            </StatGrid>
            <Quadro<CaixaDoOperador>
              titulo="Por operador"
              descricao="O que cada pessoa tinha para entregar e o que entregou."
              lista={lista}
              linhas={f.porOperador}
              chave={(o) => o.operadorId}
              colunas={[
                { key: "operador", header: "Operador", cell: (o) => <b>{nomeDoOperador(o.operadorId, nomes)}</b> },
                {
                  key: "turnos",
                  header: "Turnos",
                  align: "end",
                  cell: (o) => <span className="f4-num">{Number(o.turnos)}</span>,
                },
                {
                  key: "esperado",
                  header: "Esperado",
                  align: "end",
                  cell: (o) => <span className="f4-num">{dinheiro(o.esperadoCentavos)}</span>,
                },
                {
                  key: "contado",
                  header: "Informado",
                  align: "end",
                  cell: (o) => <span className="f4-num">{dinheiro(o.contadoCentavos)}</span>,
                },
                {
                  key: "diferenca",
                  header: "Diferença",
                  align: "end",
                  cell: (o) => <Diferenca centavos={o.diferencaCentavos} />,
                },
              ]}
              item={(o) => ({
                titulo: nomeDoOperador(o.operadorId, nomes),
                detalhe: `${Number(o.turnos)} ${Number(o.turnos) === 1 ? "turno" : "turnos"} · esperado ${dinheiro(o.esperadoCentavos)} · informado ${dinheiro(o.contadoCentavos)}`,
                fim: <Diferenca centavos={o.diferencaCentavos} />,
              })}
            />
            <Quadro<Turno>
              titulo="Turnos"
              descricao="Cada fechamento como foi gravado."
              lista={lista}
              linhas={f.turnos}
              chave={(t) => t.turnoId}
              colunas={[
                {
                  key: "fechado",
                  header: "Fechado em",
                  cell: (t) => <span className="f4-num">{instante(t.fechadoEm)}</span>,
                },
                { key: "operador", header: "Operador", cell: (t) => nomeDoOperador(t.operadorId, nomes) },
                {
                  key: "esperado",
                  header: "Esperado",
                  align: "end",
                  cell: (t) => <span className="f4-num">{dinheiro(t.esperadoCentavos)}</span>,
                },
                {
                  key: "contado",
                  header: "Informado",
                  align: "end",
                  cell: (t) => <span className="f4-num">{dinheiro(t.contadoCentavos)}</span>,
                },
                {
                  key: "diferenca",
                  header: "Diferença",
                  align: "end",
                  cell: (t) => <Diferenca centavos={t.diferencaCentavos} />,
                },
                {
                  key: "situacao",
                  header: "Situação",
                  cell: (t) => (
                    <ToneBadge tone={t.situacao === "pendente" ? "warning" : "neutral"}>
                      {rotuloDaSituacaoDoTurno(t.situacao)}
                    </ToneBadge>
                  ),
                },
              ]}
              item={(t) => ({
                titulo: `${nomeDoOperador(t.operadorId, nomes)} · ${instante(t.fechadoEm)}`,
                detalhe: `Esperado ${dinheiro(t.esperadoCentavos)} · informado ${dinheiro(t.contadoCentavos)} · ${rotuloDaSituacaoDoTurno(t.situacao)}`,
                fim: <Diferenca centavos={t.diferencaCentavos} />,
              })}
            />
          </>
        )
      }
    </Consulta>
  );
}

/* ----- Perdas e cortesias ----- */

export function AbaPerdas({
  consulta,
  nomes,
  lista,
  verCustos,
}: {
  consulta: UseQueryResult<Perdas>;
  nomes: Nomes;
  lista: boolean;
  verCustos: boolean;
}) {
  return (
    <Consulta
      consulta={consulta}
      carregando="Carregando perdas e cortesias"
      falha="Não foi possível carregar perdas e cortesias."
    >
      {(p) => {
        const valorDasPerdas = p.valorDasPerdasCentavos;
        const mostraValor = verCustos && valorDasPerdas !== undefined && valorDasPerdas !== null;
        const vazio =
          p.cortesias.length === 0 &&
          p.perdas.length === 0 &&
          Number(p.totalDePerdas) === 0 &&
          Number(p.totalDeCortesias) === 0;
        if (vazio) {
          return (
            <>
              <OrigemDoNumero atual={p.origem} />
              <EmptyState title="Nenhuma perda nem cortesia neste período.">
                Cortesias, brindes e baixas por perda aparecem aqui com o motivo e quem respondeu por elas.
              </EmptyState>
            </>
          );
        }

        return (
          <>
            <OrigemDoNumero atual={p.origem} />
            <StatGrid label="Resumo de perdas e cortesias">
              <StatCard
                label="Cortesias e brindes"
                value={Number(p.totalDeCortesias)}
                note={periodoEmPalavras(p.de, p.ate)}
              />
              <StatCard
                label="Valor de tabela"
                value={dinheiro(p.valorDeTabelaDasCortesiasCentavos)}
                note="Quanto as cortesias custariam ao cliente."
              />
              <StatCard label="Perdas" value={Number(p.totalDePerdas)} note="Baixas de estoque por perda." />
              {mostraValor ? (
                <StatCard label="Custo das perdas" value={dinheiro(valorDasPerdas)} note="Pelo custo do insumo." />
              ) : null}
            </StatGrid>
            {p.cortesias.length === 0 ? (
              <SectionCard title="Cortesias e brindes" description="Itens que não cobraram nada.">
                <EmptyState title="Nenhuma cortesia neste período." />
              </SectionCard>
            ) : (
              <Quadro<Cortesia>
                titulo="Cortesias e brindes"
                descricao="Itens que não cobraram nada, com o motivo."
                lista={lista}
                linhas={p.cortesias}
                chave={(c) => c.itemId}
                aviso={
                  p.cortesias.length >= LIMITE_DAS_LISTAS
                    ? `A lista mostra as ${LIMITE_DAS_LISTAS} primeiras linhas; os totais cobrem o período todo.`
                    : undefined
                }
                colunas={[
                  {
                    key: "dia",
                    header: "Dia",
                    cell: (c) => <span className="f4-num">{c.dia.split("-").reverse().join("/")}</span>,
                  },
                  { key: "produto", header: "Produto", cell: (c) => <b>{c.produtoNome}</b> },
                  {
                    key: "tipo",
                    header: "Tipo",
                    cell: (c) => <ToneBadge tone="neutral">{rotuloDoTipoDeCortesia(c.tipo)}</ToneBadge>,
                  },
                  {
                    key: "qtd",
                    header: "Qtd.",
                    align: "end",
                    cell: (c) => <span className="f4-num">{Number(c.quantidade)}</span>,
                  },
                  {
                    key: "valor",
                    header: "Valor de tabela",
                    align: "end",
                    cell: (c) => <span className="f4-num">{dinheiro(c.valorDeTabelaCentavos)}</span>,
                  },
                  {
                    key: "motivo",
                    header: "Motivo",
                    cell: (c) => <span className="relatorios-motivo">{c.motivo}</span>,
                  },
                  { key: "resp", header: "Responsável", cell: (c) => nomeDoOperador(c.responsavelId, nomes) },
                ]}
                item={(c) => ({
                  titulo: `${Number(c.quantidade)}× ${c.produtoNome}`,
                  detalhe: `${rotuloDoTipoDeCortesia(c.tipo)} · ${c.motivo} · ${nomeDoOperador(c.responsavelId, nomes)}`,
                  fim: <b className="f4-num">{dinheiro(c.valorDeTabelaCentavos)}</b>,
                })}
              />
            )}
            {p.perdas.length === 0 ? (
              <SectionCard title="Perdas de estoque" description="Insumos baixados por perda.">
                <EmptyState title="Nenhuma perda neste período." />
              </SectionCard>
            ) : (
              <Quadro<Perda>
                titulo="Perdas de estoque"
                descricao="Insumos baixados por perda, com o motivo."
                lista={lista}
                linhas={p.perdas}
                chave={(l) => l.movimentoId}
                aviso={
                  p.perdas.length >= LIMITE_DAS_LISTAS
                    ? `A lista mostra as ${LIMITE_DAS_LISTAS} primeiras linhas; os totais cobrem o período todo.`
                    : undefined
                }
                colunas={[
                  {
                    key: "dia",
                    header: "Dia",
                    cell: (l) => <span className="f4-num">{l.dia.split("-").reverse().join("/")}</span>,
                  },
                  { key: "insumo", header: "Insumo", cell: (l) => <b>{l.insumoNome}</b> },
                  {
                    key: "qtd",
                    header: "Quantidade",
                    align: "end",
                    cell: (l) => <span className="f4-num">{quantidadeComUnidade(l.quantidade, l.unidadeBase)}</span>,
                  },
                  ...(verCustos
                    ? [
                        {
                          key: "valor",
                          header: "Custo",
                          align: "end" as const,
                          cell: (l: Perda) => (
                            <span className="f4-num">{l.valorCentavos == null ? "—" : dinheiro(l.valorCentavos)}</span>
                          ),
                        },
                      ]
                    : []),
                  {
                    key: "motivo",
                    header: "Motivo",
                    cell: (l) => <span className="relatorios-motivo">{l.motivo}</span>,
                  },
                  { key: "resp", header: "Responsável", cell: (l) => nomeDoOperador(l.responsavelId, nomes) },
                ]}
                item={(l) => ({
                  titulo: `${l.insumoNome} · ${quantidadeComUnidade(l.quantidade, l.unidadeBase)}`,
                  detalhe: `${l.motivo} · ${nomeDoOperador(l.responsavelId, nomes)}`,
                  fim:
                    verCustos && l.valorCentavos != null ? <b className="f4-num">{dinheiro(l.valorCentavos)}</b> : null,
                })}
              />
            )}
          </>
        );
      }}
    </Consulta>
  );
}

/* ----- CMV por produto ----- */

const temCusto = (p: ProdutoCmv) => p.custoCentavos !== undefined && p.custoCentavos !== null;

function CmvDaLinha({ p }: { p: ProdutoCmv }) {
  if (p.custoCompleto === false) {
    return <ToneBadge tone="warning">Custo incompleto</ToneBadge>;
  }

  return <span className="f4-num">{p.cmvPontosBase == null ? "—" : cmvEmPorcento(p.cmvPontosBase)}</span>;
}

export function AbaCmv({
  consulta,
  lista,
  verCustos,
}: {
  consulta: UseQueryResult<Cmv>;
  lista: boolean;
  verCustos: boolean;
}) {
  return (
    <Consulta consulta={consulta} carregando="Carregando o CMV" falha="Não foi possível carregar o CMV por produto.">
      {(c) => {
        if (c.produtos.length === 0) {
          return (
            <>
              <OrigemDoNumero atual={c.origem} />
              <EmptyState title="Nenhum produto vendido neste período.">
                O CMV aparece quando há comandas fechadas com produtos do cardápio no período.
              </EmptyState>
            </>
          );
        }

        const custos = verCustos && c.custoCentavos != null;
        return (
          <>
            <OrigemDoNumero atual={c.origem} />
            <StatGrid label="Resumo do CMV">
              <StatCard
                label="Receita dos produtos"
                value={dinheiro(c.receitaCentavos)}
                note={periodoEmPalavras(c.de, c.ate)}
              />
              {custos ? (
                <>
                  <StatCard
                    label="Custo"
                    value={dinheiro(c.custoCentavos ?? 0)}
                    note="Custo congelado na hora da venda."
                  />
                  <StatCard
                    label="Margem"
                    value={c.margemCentavos == null ? "—" : dinheiro(c.margemCentavos)}
                    note={c.margemCentavos == null ? "Há produtos com custo incompleto." : "Receita menos custo."}
                  />
                  <StatCard
                    label="CMV"
                    value={c.cmvPontosBase == null ? "—" : cmvEmPorcento(c.cmvPontosBase)}
                    note={c.cmvPontosBase == null ? "Há produtos com custo incompleto." : "Custo sobre a receita."}
                  />
                </>
              ) : null}
            </StatGrid>
            {custos ? null : (
              <Notice tone="info">Custo, margem e CMV aparecem para quem tem permissão de ver custos.</Notice>
            )}
            <Quadro<ProdutoCmv>
              titulo="CMV por produto"
              descricao={custos ? "Do que mais custa para o que menos custa." : "Quanto cada produto vendeu e faturou."}
              lista={lista}
              linhas={c.produtos}
              chave={(p) => chaveDoProduto(p.produtoId, p.produtoNome)}
              colunas={[
                { key: "produto", header: "Produto", cell: (p) => <b>{p.produtoNome}</b> },
                {
                  key: "qtd",
                  header: "Vendidos",
                  align: "end",
                  cell: (p) => <span className="f4-num">{Number(p.quantidade)}</span>,
                },
                {
                  key: "receita",
                  header: "Receita",
                  align: "end",
                  cell: (p) => <span className="f4-num">{dinheiro(p.receitaCentavos)}</span>,
                },
                ...(custos
                  ? [
                      {
                        key: "custo",
                        header: "Custo",
                        align: "end" as const,
                        cell: (p: ProdutoCmv) => (
                          <span className="f4-num">{temCusto(p) ? dinheiro(p.custoCentavos ?? 0) : "—"}</span>
                        ),
                      },
                      {
                        key: "margem",
                        header: "Margem",
                        align: "end" as const,
                        cell: (p: ProdutoCmv) => (
                          <span className="f4-num">{p.margemCentavos == null ? "—" : dinheiro(p.margemCentavos)}</span>
                        ),
                      },
                      {
                        key: "cmv",
                        header: "CMV",
                        align: "end" as const,
                        cell: (p: ProdutoCmv) => <CmvDaLinha p={p} />,
                      },
                    ]
                  : []),
              ]}
              item={(p) => ({
                titulo: p.produtoNome,
                detalhe: `${Number(p.quantidade)} vendidos${custos && temCusto(p) ? ` · custo ${dinheiro(p.custoCentavos ?? 0)}` : ""}`,
                fim: custos ? <CmvDaLinha p={p} /> : <b className="f4-num">{dinheiro(p.receitaCentavos)}</b>,
              })}
            />
          </>
        );
      }}
    </Consulta>
  );
}
