import type { components } from "@flow4tech/api-client";
import {
  Button,
  EmptyState,
  Notice,
  SectionCard,
  SegmentedControl,
  StatCard,
  StatGrid,
  Toast,
  ToneBadge,
} from "@flow4tech/design-system";
import { useState } from "react";
import { Consulta, Quadro } from "./AbasDeFechamento";
import { exportarRelatorio, useTemposDaCozinha } from "./dados";
import {
  duracaoEmPalavras,
  horaEmPalavras,
  intervaloDoPeriodo,
  PERIODOS,
  periodoEmPalavras,
  pluralizar,
  pontosEmPorcento,
  porcento,
  SEM_FILTROS,
} from "./logica";

type Resumo = components["schemas"]["ResumoDeTempos"];
type Praca = components["schemas"]["TemposDaPraca"];
type Produto = components["schemas"]["TemposDoProduto"];
type Hora = components["schemas"]["TemposDaHora"];

/** The server covers up to 92 days, so this report also offers a quarter. */
const PERIODOS_DOS_TEMPOS = [...PERIODOS, { value: "90", label: "90 dias" }] as const;
type PeriodoDosTempos = (typeof PERIODOS_DOS_TEMPOS)[number]["value"];

const media = (e: Resumo["preparo"]) => (e ? duracaoEmPalavras(e.mediaSegundos) : "—");
const p90 = (e: Resumo["preparo"]) => (e ? duracaoEmPalavras(e.p90Segundos) : "—");
const noAlvo = (t: Resumo) => (t.noAlvoPontosBase === null ? "—" : pontosEmPorcento(t.noAlvoPontosBase));
const nomeDaPraca = (p: Praca) => p.nome ?? "Sem praça";
const nove = (e: Resumo["preparo"], semMarca: string) => (e ? `9 em cada 10 em até ${p90(e)}.` : semMarca);

function PorHorario({ horas }: { horas: readonly Hora[] }) {
  const maior = Math.max(...horas.map((h) => Number(h.tempos.preparo?.mediaSegundos ?? 0)), 0);
  const medidas = horas.filter((h) => h.tempos.preparo !== null).length;
  return (
    <SectionCard
      title="Por horário"
      description="Tempo médio até ficar pronto, pela hora em que o pedido foi enviado. Ajuda a ver os picos."
    >
      <ul className="relatorios-metodos" aria-label="Tempo até ficar pronto por horário">
        {horas.map((h) => {
          const segundos = Number(h.tempos.preparo?.mediaSegundos ?? 0);
          return (
            <li key={Number(h.hora)}>
              <div className="relatorios-metodo-linha">
                <span className="relatorios-metodo-nome">
                  {horaEmPalavras(h.hora)}
                  <span className="relatorios-nota f4-num">
                    {pluralizar(Number(h.tempos.pedidos), "pedido", "pedidos")}
                    {h.tempos.noAlvoPontosBase === null ? "" : ` · ${noAlvo(h.tempos)} no tempo-alvo`}
                  </span>
                  {medidas > 1 && segundos === maior ? <ToneBadge tone="warning">Mais demorado</ToneBadge> : null}
                </span>
                <b className="f4-num">{media(h.tempos.preparo)}</b>
              </div>
              <div className="relatorios-barra" aria-hidden="true">
                <div style={{ width: `${porcento(segundos, maior)}%` }} />
              </div>
            </li>
          );
        })}
      </ul>
    </SectionCard>
  );
}

/** The columns both tables share: the three times and the share within the target. */
function colunasDosTempos<T extends { tempos: Resumo }>() {
  const numero = (key: string, header: string, valor: (t: Resumo) => string | number) => ({
    key,
    header,
    align: "end" as const,
    cell: (l: T) => <span className="f4-num">{valor(l.tempos)}</span>,
  });
  return [
    numero("espera", "Até começar", (t) => media(t.espera)),
    numero("preparo", "Até ficar pronto", (t) => media(t.preparo)),
    numero("p90", "9 em cada 10 em até", (t) => p90(t.preparo)),
    numero("entrega", "Pronto até entregar", (t) => media(t.entrega)),
    numero("alvo", "No tempo-alvo", noAlvo),
  ];
}

function detalhe(t: Resumo, quantos: string) {
  return `${quantos} · 9 em cada 10 em até ${p90(t.preparo)} · ${noAlvo(t)} no tempo-alvo`;
}

/** How long the kitchen and the bar take, by station, hour and product, with its own period (up to a quarter) and export. */
export function AbaTempos({ lista, podeExportar }: { lista: boolean; podeExportar: boolean }) {
  const [periodo, setPeriodo] = useState<PeriodoDosTempos>("hoje");
  const intervalo = intervaloDoPeriodo(periodo, new Date());
  const consulta = useTemposDaCozinha(intervalo);
  const [exportando, setExportando] = useState(false);
  const [aviso, setAviso] = useState<string | null>(null);
  const semDados = !consulta.data || Number(consulta.data.total.itens) === 0;

  async function exportar() {
    setExportando(true);
    const resultado = await exportarRelatorio("tempos-da-cozinha", intervalo, SEM_FILTROS);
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
        <SegmentedControl label="Período" options={PERIODOS_DOS_TEMPOS} value={periodo} onChange={setPeriodo} />
        {podeExportar && !semDados ? (
          <Button variant="secondary" loading={exportando} onClick={() => void exportar()}>
            Exportar CSV
          </Button>
        ) : null}
      </div>
      {aviso ? <Toast message={aviso} durationMs={5000} onExpire={() => setAviso(null)} /> : null}
      <Consulta
        consulta={consulta}
        carregando="Carregando os tempos da cozinha"
        falha="Não foi possível carregar os tempos da cozinha."
      >
        {(r) => {
          const t = r.total;
          const semPronto = Number(t.semPronto);
          if (Number(t.itens) === 0) {
            return (
              <EmptyState title="Nenhum pedido na cozinha neste período.">
                Os tempos aparecem quando a unidade usa a fila de preparo e a equipe marca os pedidos na tela da
                cozinha.
              </EmptyState>
            );
          }

          const alvos = r.alvosMinutos.map(Number);
          const [menor, maior] = [Math.min(...alvos), Math.max(...alvos)];
          return (
            <>
              <StatGrid label="Resumo dos tempos da cozinha">
                <StatCard
                  label="Até ficar pronto"
                  value={media(t.preparo)}
                  note={nove(t.preparo, "Nenhum item marcado como pronto.")}
                />
                <StatCard
                  label="No tempo-alvo"
                  value={noAlvo(t)}
                  note={`${Number(t.noAlvo)} de ${pluralizar(Number(t.avaliados), "pedido", "pedidos")}. Alvo: ${menor === maior ? menor : `${menor} a ${maior}`} min.`}
                />
                <StatCard
                  label="Até começar"
                  value={media(t.espera)}
                  note={nove(t.espera, "A equipe não marca quando começa.")}
                />
                <StatCard
                  label="Pronto até entregar"
                  value={media(t.entrega)}
                  note={nove(t.entrega, "Nenhum item marcado como entregue.")}
                />
              </StatGrid>
              {semPronto > 0 ? (
                <Notice tone="info">
                  {`${pluralizar(semPronto, "item ainda não foi marcado como pronto e ficou", "itens ainda não foram marcados como prontos e ficaram")} fora dos tempos.`}
                </Notice>
              ) : null}
              <Quadro<Praca>
                titulo="Por praça"
                descricao={`${periodoEmPalavras(r.de, r.ate)}, da praça mais demorada para a mais rápida.`}
                lista={lista}
                linhas={r.pracas}
                chave={(p) => p.pracaId ?? "sem-praca"}
                colunas={[
                  { key: "praca", header: "Praça", cell: (p) => <b>{nomeDaPraca(p)}</b> },
                  {
                    key: "pedidos",
                    header: "Pedidos",
                    align: "end",
                    cell: (p) => <span className="f4-num">{Number(p.tempos.pedidos)}</span>,
                  },
                  ...colunasDosTempos<Praca>(),
                ]}
                item={(p) => ({
                  titulo: nomeDaPraca(p),
                  detalhe: detalhe(p.tempos, pluralizar(Number(p.tempos.pedidos), "pedido", "pedidos")),
                  fim: <b className="f4-num">{media(p.tempos.preparo)}</b>,
                })}
              />
              <PorHorario horas={r.horas} />
              <Quadro<Produto>
                titulo="Por produto"
                descricao="Do mais demorado para o mais rápido. Aqui o tempo-alvo é contado item a item."
                lista={lista}
                linhas={r.produtos}
                chave={(p) => p.produtoId}
                colunas={[
                  { key: "produto", header: "Produto", cell: (p) => <b>{p.nome}</b> },
                  {
                    key: "itens",
                    header: "Itens",
                    align: "end",
                    cell: (p) => <span className="f4-num">{Number(p.tempos.itens)}</span>,
                  },
                  ...colunasDosTempos<Produto>(),
                ]}
                item={(p) => ({
                  titulo: p.nome,
                  detalhe: detalhe(p.tempos, pluralizar(Number(p.tempos.itens), "item", "itens")),
                  fim: <b className="f4-num">{media(p.tempos.preparo)}</b>,
                })}
              />
            </>
          );
        }}
      </Consulta>
    </>
  );
}
