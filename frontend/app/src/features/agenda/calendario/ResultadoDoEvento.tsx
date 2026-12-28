import { Button, formatBRL, Notice, Skeleton } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { carregarResultado, fraseDoResultado, notaDoResultado, plural, recalcularResultado } from "./financeiro";

interface Props {
  itemId: string;
  /** The original date of the occurrence when the event repeats; null for a plain event. */
  data: string | null;
  editar: boolean;
  /** Changes whenever the values of the event were saved: the result is read again. */
  vez: number;
}

/** Was the event worth it (F4-0363): the answer in one sentence, and the sum behind it for who wants to see. */
export function ResultadoDoEvento({ itemId, data, editar, vez }: Props) {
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

  const { vendas: v, custos: c } = r;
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
