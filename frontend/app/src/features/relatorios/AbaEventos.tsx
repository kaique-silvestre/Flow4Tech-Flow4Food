import type { components } from "@flow4tech/api-client";
import { Button, EmptyState, formatBRL, Notice, SegmentedControl, Toast, ToneBadge } from "@flow4tech/design-system";
import { type ReactNode, useState } from "react";
import { Consulta, Quadro } from "./AbasDeFechamento";
import { exportarRankingDeEventos, useRankingDeEventos } from "./dados";
import { dataCurta, intervaloDoPeriodo, periodoEmPalavras, pluralizar } from "./logica";

type Ranking = components["schemas"]["RankingDeEventos"];
type Linha = components["schemas"]["LinhaDoRanking"];
type Evento = components["schemas"]["EventoDoRanking"];

/** Events are few: the shortest period that says something is a quarter. */
const PERIODOS_DOS_EVENTOS = [
  { value: "90", label: "90 dias" },
  { value: "180", label: "6 meses" },
  { value: "365", label: "1 ano" },
] as const;
type PeriodoDosEventos = (typeof PERIODOS_DOS_EVENTOS)[number]["value"];

const dinheiro = (centavos: number | string) => formatBRL(Number(centavos));

/** The answer first: who to call again, or how the period went when there is nobody to compare. */
function frase(r: Ranking): string {
  const comNome = r.porAtracao.filter((l) => l.nome !== null);
  const [melhor] = comNome;
  if (melhor && comNome.length > 1 && Number(melhor.resultadoMedioCentavos) > 0) {
    return `${melhor.nome} é a atração que mais deixa: ${dinheiro(melhor.resultadoMedioCentavos)} por evento.`;
  }

  const total = r.porTipo.reduce((soma, l) => soma + Number(l.resultadoCentavos), 0);
  return `${pluralizar(r.eventos.length, "evento", "eventos")}: ${total < 0 ? "faltou" : "sobrou"} ${dinheiro(Math.abs(total))} no total.`;
}

function QuadroDoRanking({
  titulo,
  coluna,
  semNome,
  linhas,
  lista,
}: {
  titulo: string;
  coluna: string;
  semNome: string;
  linhas: readonly Linha[];
  lista: boolean;
}) {
  const nome = (l: Linha) => (
    <>
      {l.nome ?? semNome}{" "}
      {Number(l.naMesmaHora) > 0 ? (
        <ToneBadge tone="warning">{`${Number(l.naMesmaHora)} na mesma hora`}</ToneBadge>
      ) : null}
    </>
  );
  return (
    <Quadro<Linha>
      titulo={titulo}
      descricao="Do que mais deixa por evento para o que menos deixa."
      lista={lista}
      linhas={linhas}
      chave={(l) => l.nome ?? ""}
      colunas={[
        { key: "nome", header: coluna, cell: (l) => <b>{nome(l)}</b> },
        numero("eventos", "Eventos", (l) => Number(l.eventos)),
        numero("vendas", "Vendas por evento", (l) => dinheiro(l.vendasMediaCentavos)),
        numero("custos", "Custos dos eventos", (l) => dinheiro(l.custosCentavos)),
        numero("total", "Sobrou no total", (l) => dinheiro(l.resultadoCentavos)),
        numero("media", "Sobrou por evento", (l) => <b>{dinheiro(l.resultadoMedioCentavos)}</b>),
      ]}
      item={(l) => ({
        titulo: nome(l),
        detalhe: `${pluralizar(Number(l.eventos), "evento", "eventos")} · vende ${dinheiro(l.vendasMediaCentavos)} por evento`,
        fim: <b className="f4-num">{dinheiro(l.resultadoMedioCentavos)}</b>,
      })}
    />
  );
}

function numero<T>(key: string, header: string, valor: (l: T) => ReactNode) {
  return { key, header, align: "end" as const, cell: (l: T) => <span className="f4-num">{valor(l)}</span> };
}

/** What was left out or may mislead, one sentence each. */
function avisos(r: Ranking): string[] {
  const [provisorios, semVendas] = [Number(r.provisorios), Number(r.semVendas)];
  const semCusto = r.eventos.filter((e) => e.faltaCusto).length;
  return [
    ...(r.eventos.some((e) => e.naMesmaHora)
      ? ["Eventos na mesma hora ficam cada um com a venda inteira do horário, então os totais deles repetem vendas."]
      : []),
    ...(provisorios > 0
      ? [
          `${pluralizar(provisorios, "evento ficou", "eventos ficaram")} de fora: ainda há comanda aberta ou não acabou.`,
        ]
      : []),
    ...(semVendas > 0
      ? [`${pluralizar(semVendas, "evento ficou", "eventos ficaram")} de fora: as vendas do mês já foram arquivadas.`]
      : []),
    ...(semCusto > 0
      ? [
          `${pluralizar(semCusto, "evento vendeu", "eventos venderam")} produtos sem o custo completo no cardápio, então sobrou menos do que aparece aqui.`,
        ]
      : []),
  ];
}

/** Which act and which kind of event to repeat (F4-0364), with its own period (up to a year) and export. */
export function AbaEventos({ lista, podeExportar }: { lista: boolean; podeExportar: boolean }) {
  const [periodo, setPeriodo] = useState<PeriodoDosEventos>("90");
  const intervalo = intervaloDoPeriodo(periodo, new Date());
  const consulta = useRankingDeEventos(intervalo);
  const [exportando, setExportando] = useState(false);
  const [aviso, setAviso] = useState<string | null>(null);

  async function exportar() {
    setExportando(true);
    const resultado = await exportarRankingDeEventos(intervalo);
    setExportando(false);
    setAviso(
      {
        ok: "Arquivo CSV gerado com o período da tela.",
        negado: "Você não tem permissão para exportar este relatório.",
        falhou: "Não foi possível exportar. Tente de novo.",
      }[resultado],
    );
  }

  return (
    <>
      <div className="relatorios-periodo">
        <SegmentedControl label="Período" options={PERIODOS_DOS_EVENTOS} value={periodo} onChange={setPeriodo} />
        {podeExportar && consulta.data && consulta.data.eventos.length > 0 ? (
          <Button variant="secondary" loading={exportando} onClick={() => void exportar()}>
            Exportar CSV
          </Button>
        ) : null}
      </div>
      {aviso ? <Toast message={aviso} durationMs={5000} onExpire={() => setAviso(null)} /> : null}
      <Consulta
        consulta={consulta}
        carregando="Carregando o ranking de eventos"
        falha="Não foi possível carregar o ranking de eventos."
        forma={{ cartoes: 0, quadros: 2 }}
      >
        {(r) => {
          const notas = avisos(r);
          const nota = notas.length > 0 ? <Notice tone="info">{notas.join(" ")}</Notice> : null;
          if (r.eventos.length === 0) {
            return (
              <>
                {nota}
                <EmptyState title="Nenhum evento com resultado neste período.">
                  Preencha a aba Financeiro do evento no calendário. Quando ele acabar, aparece aqui.
                </EmptyState>
              </>
            );
          }

          return (
            <>
              <p className="relatorios-resposta">{frase(r)}</p>
              {nota}
              {r.porAtracao.some((l) => l.nome !== null) ? (
                <QuadroDoRanking
                  titulo="Por atração"
                  coluna="Atração"
                  semNome="Sem atração"
                  linhas={r.porAtracao}
                  lista={lista}
                />
              ) : null}
              {r.porTipo.some((l) => l.nome !== null) ? (
                <QuadroDoRanking titulo="Por tipo" coluna="Tipo" semNome="Sem tipo" linhas={r.porTipo} lista={lista} />
              ) : null}
              <Quadro<Evento>
                titulo="Evento a evento"
                descricao={periodoEmPalavras(r.de, r.ate)}
                lista={lista}
                linhas={r.eventos}
                chave={(e) => `${e.itemId}-${e.dia}`}
                colunas={[
                  { key: "evento", header: "Evento", cell: (e) => <NomeDoEvento e={e} /> },
                  { key: "dia", header: "Data", cell: (e) => <span className="f4-num">{dataCurta(e.dia)}</span> },
                  { key: "atracao", header: "Atração", cell: (e) => e.atracao ?? "—" },
                  numero("vendas", "Vendas", (e) => dinheiro(e.vendasCentavos)),
                  numero("custos", "Custos do evento", (e) => dinheiro(e.custosCentavos)),
                  numero("resultado", "Sobrou", (e) => <b>{dinheiro(e.resultadoCentavos)}</b>),
                ]}
                item={(e) => ({
                  titulo: <NomeDoEvento e={e} />,
                  detalhe: [dataCurta(e.dia), e.atracao, `vendeu ${dinheiro(e.vendasCentavos)}`]
                    .filter(Boolean)
                    .join(" · "),
                  fim: <b className="f4-num">{dinheiro(e.resultadoCentavos)}</b>,
                })}
              />
            </>
          );
        }}
      </Consulta>
    </>
  );
}

function NomeDoEvento({ e }: { e: Evento }) {
  return (
    <>
      <b>{e.titulo}</b> {e.naMesmaHora ? <ToneBadge tone="warning">Na mesma hora</ToneBadge> : null}
    </>
  );
}
