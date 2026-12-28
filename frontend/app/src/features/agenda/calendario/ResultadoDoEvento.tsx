import { Button, formatBRL, Notice, Skeleton } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import {
  carregarResultado,
  diaEMes,
  fraseDaComparacao,
  fraseDoEmpate,
  fraseDoResultado,
  notaDoResultado,
  plural,
  recalcularResultado,
} from "./financeiro";

interface Props {
  itemId: string;
  /** The original date of the occurrence when the event repeats; null for a plain event. */
  data: string | null;
  /** The day the event happens. */
  dia: string;
  editar: boolean;
  /** Changes whenever the values of the event were saved: the result is read again. */
  vez: number;
}

/** Was the event worth it (F4-0363), how much more it brought and how much it has to sell (F4-0364): the answer in one sentence, and the sum behind it for who wants to see. */
export function ResultadoDoEvento({ itemId, data, dia, editar, vez }: Props) {
  const queryClient = useQueryClient();
  const queryKey = ["evento-resultado", itemId, data, vez];
  const consulta = useQuery({ queryKey, queryFn: () => carregarResultado(itemId, data), gcTime: 0 });
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  const r = consulta.data;

  async function recalcular() {
    setEnviando(true);
    setFalha(null);
    const resposta = await recalcularResultado(itemId, data);
    setEnviando(false);
    if (resposta.ok) {
      queryClient.setQueryData(queryKey, resposta.resultado);
    } else {
      setFalha(resposta.mensagem);
    }
  }

  if (consulta.isPending) {
    return <Skeleton rows={1} label="Calculando o resultado" />;
  }

  if (!r) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" size="sm" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível calcular o resultado do evento.
      </Notice>
    );
  }

  // What is missing for the event to have values is said once, by the tab.
  if (r.motivo) {
    return null;
  }

  const { vendas: v, custos: c, comparacao } = r;
  const empate = fraseDoEmpate(r);
  const comparada = fraseDaComparacao(r, dia);
  const nota = notaDoResultado(r);
  const semReal = Number(c?.semReal ?? 0);
  const semCusto = Number(v?.produtosSemCusto ?? 0);
  return (
    <section className="cal-res" aria-label="Resultado do evento">
      {r.resultadoCentavos === null ? null : (
        <p className="cal-res-frase" data-tom={Number(r.resultadoCentavos) < 0 ? "ruim" : "bom"}>
          {fraseDoResultado(Number(r.resultadoCentavos), r.estado === "provisorio")}
        </p>
      )}
      {empate ? (
        <p className={r.estado === "nao-comecou" && r.empateCentavos !== null ? "cal-res-frase" : "cal-nota"}>
          {empate}
        </p>
      ) : null}
      {comparada ? <p className="cal-nota">{comparada}</p> : null}
      {nota ? <p className="cal-nota">{nota}</p> : null}
      {v && r.naMesmaHora.length > 0 ? (
        <Notice tone="info">
          {`Na mesma hora: ${r.naMesmaHora.join(", ")}. As vendas desse horário contam inteiras em cada evento.`}
        </Notice>
      ) : null}
      {v && c ? (
        <details className="cal-fin-mais">
          <summary>Ver a conta</summary>
          <dl className="cal-res-conta">
            <div>
              <dt>Consumo</dt>
              <dd>{formatBRL(Number(v.consumoCentavos))}</dd>
            </div>
            {Number(v.couvertQuantidade) > 0 ? (
              <div>
                <dt>Couvert ({v.couvertQuantidade})</dt>
                <dd>{formatBRL(Number(v.couvertCentavos))}</dd>
              </div>
            ) : null}
            <div>
              <dt>Custo do que foi vendido</dt>
              <dd>{formatBRL(-Number(v.custoDoVendidoCentavos))}</dd>
            </div>
            <div>
              <dt>
                Custos do evento
                <small>
                  {`Previsto ${formatBRL(Number(c.previstoCentavos))} · Real ${c.realCentavos === null ? "não informado" : formatBRL(Number(c.realCentavos))}`}
                </small>
              </dt>
              <dd>{formatBRL(-Number(c.usadoCentavos))}</dd>
            </div>
            {r.estado === "fechado" && r.empateCentavos !== null ? (
              <div>
                <dt>Vendas para empatar</dt>
                <dd>{formatBRL(Number(r.empateCentavos))}</dd>
              </div>
            ) : null}
            {comparacao ? (
              <div>
                <dt>
                  Vendas em um dia comum
                  <small>{`Média de ${comparacao.datas.map(diaEMes).join(", ")}, sem evento, no mesmo horário`}</small>
                </dt>
                <dd>{formatBRL(Number(comparacao.vendasMediaCentavos))}</dd>
              </div>
            ) : null}
          </dl>
          {semReal > 0 ? (
            <p className="cal-nota">
              {`${plural(semReal, "custo sem valor real entrou", "custos sem valor real entraram")} pelo previsto.`}
            </p>
          ) : null}
          {semCusto > 0 ? (
            <p className="cal-nota">
              {`${plural(semCusto, "produto vendido não tem", "produtos vendidos não têm")} o custo completo no cardápio, então sobrou menos do que aparece aqui.`}
            </p>
          ) : null}
          <p className="cal-nota">Sem taxa de serviço nem gorjeta.</p>
          {editar && r.podeRecalcular ? (
            <Button variant="secondary" size="sm" loading={enviando} onClick={() => void recalcular()}>
              Calcular de novo
            </Button>
          ) : null}
          {falha ? <Notice tone="error">{falha}</Notice> : null}
        </details>
      ) : null}
    </section>
  );
}
