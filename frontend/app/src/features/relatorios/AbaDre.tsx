import { type Column, EmptyState, formatBRL, Notice, StatCard, StatGrid, ToneBadge } from "@flow4tech/design-system";
import type { UseQueryResult } from "@tanstack/react-query";
import { Consulta, Quadro } from "./AbasDeFechamento";
import {
  type Ausencia,
  type Dre,
  ehAusencia,
  estadoDoDre,
  type LinhaDoDre,
  linhasDoDre,
  type PeriodoDoDre,
  parteDaReceita,
  rotuloDaAusencia,
  type Variacao,
  variacao,
} from "./dre";
import { periodoEmPalavras } from "./logica";
import { OrigemDoNumero } from "./OrigemDoNumero";

const dinheiro = (centavos: number) => formatBRL(centavos);

const FALSO = 1_111_100;
const periodoDoEsqueleto = (anterior: boolean): PeriodoDoDre => ({
  de: "2026-01-01",
  ate: "2026-01-01",
  receitaBrutaCentavos: anterior ? 1_000_000 : FALSO,
  estornosCentavos: 11_100,
  receitaLiquidaCentavos: anterior ? 1_000_000 : FALSO,
  comandasFechadas: 10,
  cmvCentavos: 333_300,
  custoCompleto: true,
  lucroBrutoCentavos: 888_800,
  despesasCentavos: anterior ? FALSO : 1_000_000,
  despesas: [1, 2, 3, 4].map((n) => ({
    categoriaId: `esqueleto-${n}`,
    categoria: "Aluguel e condomínio",
    totalCentavos: 111_100,
    pagamentos: 1,
  })),
  resultadoCentavos: 111_100,
  origem: {
    origem: "novo",
    diasImportados: 0,
    incluiLegado: false,
    completo: true,
    motivo: null,
    motivos: [],
    diasEmConflito: [],
  },
});
// Obviously fake figures (11.111,00, 3.333,00, 1.111,00) as wide as a real month's, with revenue up and expenses down as in a typical month, so the rows wrap as the loaded ones do.
const DRE_DO_ESQUELETO: Dre = {
  unidadeId: "esqueleto",
  regimeDaReceita: "competencia",
  regimeDasDespesas: "caixa",
  atual: periodoDoEsqueleto(false),
  anterior: periodoDoEsqueleto(true),
};

/** The loading shape is the loaded screen itself drawn with placeholder figures, blurred and inert: same cards, notice and rows, so nothing moves when the data arrives. */
function EsqueletoDoDre({ lista }: { lista: boolean }) {
  return (
    <div className="relatorios-dre-esqueleto" aria-hidden="true" inert>
      <Conteudo dre={DRE_DO_ESQUELETO} lista={lista} />
    </div>
  );
}

function Valor({ valor, parcial = false }: { valor: number | Ausencia; parcial?: boolean }) {
  if (ehAusencia(valor)) {
    return <span className="relatorios-ausente">{rotuloDaAusencia(valor)}</span>;
  }

  return (
    <span className="f4-num">
      {dinheiro(valor)}
      {parcial ? <span className="relatorios-ausente"> (parcial)</span> : null}
    </span>
  );
}

function Mudanca({ v }: { v: Variacao }) {
  if (v.sentido === null) {
    return <span className="f4-num">{v.texto}</span>;
  }

  const palavra = v.sentido === "igual" ? "sem mudança" : v.sentido;
  const tom = v.sentido === "melhor" ? "success" : v.sentido === "pior" ? "alert" : "neutral";
  return (
    <span className="relatorios-diferenca">
      <b className="f4-num">{v.texto}</b>
      <ToneBadge tone={tom}>{palavra}</ToneBadge>
    </span>
  );
}

const Rotulo = ({ l }: { l: LinhaDoDre }) => (
  <span className={l.recuo ? "relatorios-recuo" : undefined}>{l.total ? <b>{l.rotulo}</b> : l.rotulo}</span>
);

const variacaoDe = (l: LinhaDoDre) => variacao(l.atual, l.anterior, l.custo);

function Declaracao({ dre, lista }: { dre: Dre; lista: boolean }) {
  const liquida = Number(dre.atual.receitaLiquidaCentavos);
  const colunas: Column<LinhaDoDre>[] = [
    { key: "linha", header: "Linha", cell: (l) => <Rotulo l={l} /> },
    { key: "atual", header: "Período atual", align: "end", cell: (l) => <Valor valor={l.atual} parcial={l.parcial} /> },
    {
      key: "parte",
      header: "% da receita líquida",
      align: "end",
      cell: (l) => <span className="f4-num">{parteDaReceita(l.atual, liquida)}</span>,
    },
    { key: "anterior", header: "Período anterior", align: "end", cell: (l) => <Valor valor={l.anterior} /> },
    { key: "variacao", header: "Variação", align: "end", cell: (l) => <Mudanca v={variacaoDe(l)} /> },
  ];
  return (
    <Quadro<LinhaDoDre>
      titulo="Demonstrativo do período"
      descricao={`${periodoEmPalavras(dre.atual.de, dre.atual.ate)}, comparado a ${periodoEmPalavras(dre.anterior.de, dre.anterior.ate)}.`}
      lista={lista}
      linhas={linhasDoDre(dre)}
      chave={(l) => l.chave}
      colunas={colunas}
      item={(l) => {
        const v = variacaoDe(l);
        return {
          titulo: <Rotulo l={l} />,
          detalhe: ehAusencia(l.anterior) ? (
            "Antes: —"
          ) : (
            <>
              Antes: <Valor valor={l.anterior} />
              {v.sentido ? ` · ${v.texto}` : ""}
              {v.sentido && v.sentido !== "igual" ? ` (${v.sentido})` : ""}
            </>
          ),
          fim: <Valor valor={l.atual} parcial={l.parcial} />,
        };
      }}
      aviso="CMV usa o custo congelado na hora da venda. Compras de insumos entram só no CMV, nunca como despesa, para não contar duas vezes."
    />
  );
}

function Resumo({ dre }: { dre: Dre }) {
  const a = dre.atual;
  const estado = estadoDoDre(dre);
  const liquida = Number(a.receitaLiquidaCentavos);
  const despesas = Number(a.despesasCentavos);
  const cartoes = [
    <StatCard
      key="receita"
      label="Receita líquida"
      value={dinheiro(liquida)}
      note={`${dinheiro(Number(a.receitaBrutaCentavos))} brutos − ${dinheiro(Number(a.estornosCentavos))} estornados`}
    />,
  ];
  if (estado !== "custo-oculto") {
    const lucro = a.lucroBrutoCentavos;
    cartoes.push(
      <StatCard
        key="lucro"
        label="Lucro bruto"
        value={lucro == null ? "—" : dinheiro(Number(lucro))}
        note={lucro == null ? "Custo incompleto: sem cálculo." : `Margem ${parteDaReceita(Number(lucro), liquida)}`}
      />,
    );
  }

  cartoes.push(
    <StatCard
      key="despesas"
      label="Despesas pagas"
      value={dinheiro(despesas)}
      note={`${parteDaReceita(despesas, liquida)} da receita líquida`}
    />,
  );
  if (estado !== "custo-oculto") {
    const r = a.resultadoCentavos;
    const negativo = r != null && Number(r) < 0;
    cartoes.push(
      <StatCard
        key="resultado"
        label="Resultado"
        value={r == null ? "—" : dinheiro(Number(r))}
        tone={negativo ? "alert" : undefined}
        note={
          r == null
            ? "Custo incompleto: sem cálculo."
            : negativo
              ? "Prejuízo no período."
              : `Margem ${parteDaReceita(Number(r), liquida)}`
        }
      />,
    );
  }

  return (
    <div className="relatorios-dre-cartoes" data-quantidade={cartoes.length}>
      <StatGrid label="Resumo do DRE">{cartoes}</StatGrid>
    </div>
  );
}

function Conteudo({ dre, lista }: { dre: Dre; lista: boolean }) {
  const estado = estadoDoDre(dre);
  const origem = <OrigemDoNumero atual={dre.atual.origem} anterior={dre.anterior?.origem} />;
  if (estado === "vazio") {
    return (
      <>
        {origem}
        <EmptyState title="Nenhuma venda nem despesa paga neste período.">
          O DRE aparece quando há comandas fechadas ou contas pagas no período. Mude o período para ver outros dias.
        </EmptyState>
      </>
    );
  }

  return (
    <>
      {origem}
      <Notice tone="info" title="Como os números são contados">
        Receita por competência: entra no dia em que a comanda fecha, e um estorno sai no dia em que acontece. Despesas
        por caixa: contam no dia em que a conta é paga.
      </Notice>
      {estado === "custo-oculto" ? (
        <Notice tone="info">
          CMV, lucro bruto e resultado aparecem para quem tem permissão de ver custos. Sem ela, o resultado não é
          calculado.
        </Notice>
      ) : null}
      {estado === "custo-incompleto" ? (
        <Notice tone="warning">
          Há produtos vendidos sem custo cadastrado. O CMV está parcial e por isso o lucro bruto e o resultado não são
          calculados, em vez de aparecerem maiores do que são.
        </Notice>
      ) : null}
      <Resumo dre={dre} />
      <Declaracao dre={dre} lista={lista} />
    </>
  );
}

/** DRE tab: revenue by competence, expenses by cash, the previous period beside it, and cost fields said in words when they are not there. */
export function AbaDre({ consulta, lista }: { consulta: UseQueryResult<Dre>; lista: boolean }) {
  return (
    <Consulta
      consulta={consulta}
      carregando="Carregando o DRE"
      falha="Não foi possível carregar o DRE."
      esqueleto={<EsqueletoDoDre lista={lista} />}
    >
      {(dre) => <Conteudo dre={dre} lista={lista} />}
    </Consulta>
  );
}
