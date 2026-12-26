import {
  Button,
  Checkbox,
  type Column,
  EmptyState,
  formatBRL,
  Notice,
  SectionCard,
  Select,
  StatCard,
  StatGrid,
  ToneBadge,
} from "@flow4tech/design-system";
import type { UseQueryResult } from "@tanstack/react-query";
import { useState } from "react";
import { Consulta, Quadro } from "./AbasDeFechamento";
import { type Intervalo, type OpcoesDoDre, useComposicaoDoDre, useUnidadesDoDre } from "./dados";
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
  plano: {
    receitaBrutaCentavos: FALSO,
    descontosCentavos: 0,
    cortesiasCentavos: 0,
    estornosCentavos: 11_100,
    taxasDeOperadoraCentavos: 0,
    outrasDeducoesCentavos: 0,
    deducoesCentavos: 11_100,
    receitaLiquidaCentavos: FALSO,
    cmvCentavos: 333_300,
    margemDeContribuicaoCentavos: 888_800,
    despesasCentavos: 1_000_000,
    grupos: [1, 2, 3].map((n) => ({ grupo: `esqueleto-${n}`, totalCentavos: 333_300, categorias: [] })),
    resultadoCentavos: 111_100,
  },
});
// Obviously fake figures (11.111,00, 3.333,00, 1.111,00) as wide as a real month's, with revenue up and expenses down as in a typical month, so the rows wrap as the loaded ones do.
const DRE_DO_ESQUELETO = {
  unidadeId: "esqueleto",
  regimeDaReceita: "competencia",
  regimeDasDespesas: "caixa",
  atual: periodoDoEsqueleto(false),
  anterior: periodoDoEsqueleto(true),
  anoAnterior: periodoDoEsqueleto(true),
  unidades: [],
  porUnidade: [],
} as unknown as Dre;

/** The loading shape is the loaded screen itself drawn with placeholder figures, blurred and inert: same cards, notice and rows, so nothing moves when the data arrives. */
function EsqueletoDoDre({ lista, intervalo, opcoes }: { lista: boolean; intervalo: Intervalo; opcoes: OpcoesDoDre }) {
  return (
    <div className="relatorios-dre-esqueleto" aria-hidden="true" inert>
      <Conteudo dre={DRE_DO_ESQUELETO} lista={lista} />
      <Plano dre={DRE_DO_ESQUELETO} intervalo={intervalo} opcoes={opcoes} lista={lista} />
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

const rotuloDoRegime = (r: string) => (r === "caixa" ? "caixa" : "competência");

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
    { key: "anoAnterior", header: "Ano anterior", align: "end", cell: (l) => <Valor valor={l.anoAnterior} /> },
    { key: "variacao", header: "Variação", align: "end", cell: (l) => <Mudanca v={variacaoDe(l)} /> },
  ];
  return (
    <Quadro<LinhaDoDre>
      titulo="Demonstrativo do período"
      descricao={`Regime de ${rotuloDoRegime(dre.regimeDaReceita)}. ${periodoEmPalavras(dre.atual.de, dre.atual.ate)}, comparado a ${periodoEmPalavras(dre.anterior.de, dre.anterior.ate)} e a ${periodoEmPalavras(dre.anoAnterior.de, dre.anoAnterior.ate)}.`}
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
        Receita por {rotuloDoRegime(dre.regimeDaReceita)}:{" "}
        {dre.regimeDaReceita === "caixa"
          ? "entra no dia em que o pagamento é recebido."
          : "entra no dia em que a comanda fecha, e um estorno sai no dia em que acontece."}{" "}
        Despesas por {rotuloDoRegime(dre.regimeDasDespesas)}:{" "}
        {dre.regimeDasDespesas === "caixa" ? "contam no dia em que a conta é paga." : "contam na competência da conta."}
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

/** Plan lines (chart of accounts) with a drill-down per line that has one. */
function Plano({
  dre,
  intervalo,
  opcoes,
  lista,
}: {
  dre: Dre;
  intervalo: Intervalo;
  opcoes: OpcoesDoDre;
  lista: boolean;
}) {
  const [aberta, setAberta] = useState<string | null>(null);
  const composicao = useComposicaoDoDre(intervalo, opcoes, aberta);
  const p = dre.atual.plano;
  type L = { chave: string; rotulo: string; valor: number | Ausencia; recuo: boolean; detalhe: string | null };
  const l = (
    chave: string,
    rotulo: string,
    v: number | string | null,
    recuo = true,
    detalhe: string | null = null,
  ): L => ({
    chave,
    rotulo,
    valor: v == null ? "sem-permissao" : Number(v),
    recuo,
    detalhe,
  });
  const linhas: L[] = [
    l("bruta", "Receita bruta", p.receitaBrutaCentavos, false),
    l("descontos", "(−) Descontos", p.descontosCentavos),
    l("cortesias", "(−) Cortesias", p.cortesiasCentavos),
    l("estornos", "(−) Estornos", p.estornosCentavos),
    l("taxas", "(−) Taxas de operadora", p.taxasDeOperadoraCentavos, true, "taxas-de-operadora"),
    l("outras", "(−) Outras deduções", p.outrasDeducoesCentavos),
    l("liquida", "Receita líquida", p.receitaLiquidaCentavos, false),
    ...(p.cmvCentavos == null ? [] : [l("cmv", "(−) CMV", p.cmvCentavos, true, "cmv")]),
    ...(p.margemDeContribuicaoCentavos == null
      ? []
      : [l("margem", "Margem de contribuição", p.margemDeContribuicaoCentavos, false)]),
    ...p.grupos.map((g) => l(`grupo-${g.grupo}`, `(−) ${g.grupo}`, g.totalCentavos, true, `despesas:${g.grupo}`)),
    l("despesas", "Despesas", p.despesasCentavos, false),
    ...(p.resultadoCentavos == null ? [] : [l("resultado", "Resultado", p.resultadoCentavos, false)]),
  ];
  const detalhe = (x: L) =>
    x.detalhe ? (
      <Button variant="ghost" size="sm" onClick={() => setAberta(aberta === x.detalhe ? null : x.detalhe)}>
        {aberta === x.detalhe ? "Fechar detalhe" : "Ver detalhe"}
      </Button>
    ) : null;
  const colunas: Column<L>[] = [
    {
      key: "linha",
      header: "Plano de contas",
      cell: (x) => <span className={x.recuo ? "relatorios-recuo" : undefined}>{x.rotulo}</span>,
    },
    { key: "valor", header: "Período atual", align: "end", cell: (x) => <Valor valor={x.valor} /> },
    { key: "detalhe", header: "Detalhe", align: "end", cell: detalhe },
  ];
  return (
    <>
      <Quadro<L>
        titulo="Plano de contas"
        descricao="As linhas do período atual agrupadas pelo plano. Abra uma linha para ver o que a compõe."
        lista={lista}
        linhas={linhas}
        chave={(x) => x.chave}
        colunas={colunas}
        item={(x) => ({ titulo: x.rotulo, detalhe: detalhe(x), fim: <Valor valor={x.valor} /> })}
      />
      {aberta ? (
        <SectionCard title="Composição da linha" description={aberta}>
          {composicao.isError ? (
            <Notice tone="error">Não foi possível carregar o detalhe.</Notice>
          ) : composicao.data ? (
            <Quadro
              titulo={`Itens de ${composicao.data.linha}`}
              descricao={`Total ${dinheiro(Number(composicao.data.totalCentavos))}`}
              lista={lista}
              linhas={composicao.data.itens}
              chave={(i) => `${i.unidadeId}-${i.dia}-${i.descricao}-${i.valorCentavos}`}
              colunas={[
                { key: "descricao", header: "Descrição", cell: (i) => i.descricao },
                { key: "dia", header: "Dia", cell: (i) => i.dia ?? "—" },
                {
                  key: "valor",
                  header: "Valor",
                  align: "end",
                  cell: (i) => <span className="f4-num">{dinheiro(Number(i.valorCentavos))}</span>,
                },
              ]}
              item={(i) => ({
                titulo: i.descricao,
                detalhe: [i.dia, i.detalhe].filter(Boolean).join(" · ") || "—",
                fim: <span className="f4-num">{dinheiro(Number(i.valorCentavos))}</span>,
              })}
            />
          ) : (
            <p className="relatorios-nota">Carregando o detalhe…</p>
          )}
        </SectionCard>
      ) : null}
    </>
  );
}

/** Side by side: each selected unit's result, with the consolidated statement above. */
function LadoALado({ dre, lista }: { dre: Dre; lista: boolean }) {
  type U = Dre["porUnidade"][number];
  const f = (v: number | string | null | undefined): number | Ausencia => (v == null ? "sem-permissao" : Number(v));
  return (
    <Quadro<U>
      titulo="Unidades lado a lado"
      descricao="O mesmo período e regime, uma linha por unidade. O consolidado está no demonstrativo."
      lista={lista}
      linhas={dre.porUnidade}
      chave={(u) => u.unidadeId}
      colunas={[
        { key: "nome", header: "Unidade", cell: (u) => u.nome },
        {
          key: "liquida",
          header: "Receita líquida",
          align: "end",
          cell: (u) => <Valor valor={f(u.atual.receitaLiquidaCentavos)} />,
        },
        {
          key: "despesas",
          header: "Despesas",
          align: "end",
          cell: (u) => <Valor valor={f(u.atual.despesasCentavos)} />,
        },
        {
          key: "resultado",
          header: "Resultado",
          align: "end",
          cell: (u) => <Valor valor={f(u.atual.resultadoCentavos)} />,
        },
      ]}
      item={(u) => ({
        titulo: u.nome,
        detalhe: (
          <>
            Despesas <Valor valor={f(u.atual.despesasCentavos)} />
          </>
        ),
        fim: <Valor valor={f(u.atual.resultadoCentavos)} />,
      })}
    />
  );
}

/** Regime switch, and (with the right) the units to consolidate or compare. */
function Opcoes({
  opcoes,
  aoMudar,
  podeUnidades,
}: {
  opcoes: OpcoesDoDre;
  aoMudar: (o: OpcoesDoDre) => void;
  podeUnidades: boolean;
}) {
  const unidades = useUnidadesDoDre(podeUnidades);
  return (
    <div className="relatorios-dia">
      <Select
        label="Regime"
        value={opcoes.regime}
        onChange={(e) => aoMudar({ ...opcoes, regime: e.target.value === "caixa" ? "caixa" : "competencia" })}
      >
        <option value="competencia">Competência</option>
        <option value="caixa">Caixa</option>
      </Select>
      {podeUnidades && unidades.data && unidades.data.length > 1 ? (
        <fieldset className="relatorios-unidades">
          <legend>Unidades (duas ou mais mostram o consolidado e lado a lado)</legend>
          {unidades.data.map((u) => (
            <Checkbox
              key={u.id}
              label={u.nome}
              checked={opcoes.unidades.includes(u.id)}
              onChange={(e) =>
                aoMudar({
                  ...opcoes,
                  unidades: e.target.checked ? [...opcoes.unidades, u.id] : opcoes.unidades.filter((x) => x !== u.id),
                })
              }
            />
          ))}
        </fieldset>
      ) : null}
    </div>
  );
}

/** DRE tab: regime in the header, the previous period and the year before beside it, plan lines with drill-down, units side by side, and cost fields said in words when they are not there. */
export function AbaDre({
  consulta,
  lista,
  intervalo,
  opcoes,
  aoMudar,
  podeUnidades,
}: {
  consulta: UseQueryResult<Dre>;
  lista: boolean;
  intervalo: Intervalo;
  opcoes: OpcoesDoDre;
  aoMudar: (o: OpcoesDoDre) => void;
  podeUnidades: boolean;
}) {
  return (
    <>
      <Opcoes opcoes={opcoes} aoMudar={aoMudar} podeUnidades={podeUnidades} />
      <Consulta
        consulta={consulta}
        carregando="Carregando o DRE"
        falha="Não foi possível carregar o DRE."
        esqueleto={<EsqueletoDoDre lista={lista} intervalo={intervalo} opcoes={opcoes} />}
      >
        {(dre) => (
          <>
            <Conteudo dre={dre} lista={lista} />
            {estadoDoDre(dre) === "vazio" ? null : (
              <>
                {dre.porUnidade.length > 1 ? <LadoALado dre={dre} lista={lista} /> : null}
                <Plano dre={dre} intervalo={intervalo} opcoes={opcoes} lista={lista} />
              </>
            )}
          </>
        )}
      </Consulta>
    </>
  );
}
