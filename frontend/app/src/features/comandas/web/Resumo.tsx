import { formatBRL, StatCard, StatGrid } from "@flow4tech/design-system";
import { useEffect, useRef, useState } from "react";
import type { Comanda } from "../tipos";
import { ALERTA_APOS_MINUTOS, duracaoNaWeb, resumir } from "./regras";

const DESTAQUE_MS = 1400;

/** True for a moment after the value changes (never on the first render). */
function useMudou(valor: string): boolean {
  const anterior = useRef(valor);
  const [mudou, definir] = useState(false);
  useEffect(() => {
    if (anterior.current === valor) {
      return undefined;
    }

    anterior.current = valor;
    definir(true);
    const timer = window.setTimeout(() => definir(false), DESTAQUE_MS);
    return () => window.clearTimeout(timer);
  }, [valor]);
  return mudou;
}

function Indicador({ rotulo, valor, nota }: { rotulo: string; valor: string; nota?: string | undefined }) {
  const mudou = useMudou(valor);
  // An amount keeps its currency and its cents quieter than the digits.
  const [, inteiro, centavos] = /^R\$\s*(.*),(\d{2})$/.exec(valor) ?? [];
  return (
    <StatCard
      label={rotulo}
      value={
        inteiro === undefined ? (
          valor
        ) : (
          <span className="cw-dinheiro">
            <small>R$ </small>
            {inteiro}
            <small>,{centavos}</small>
          </span>
        )
      }
      note={nota}
      highlight={mudou}
    />
  );
}

/** The four numbers over the open comandas of the list (never over the filtered ones). A value the server did not send is left out, not shown as zero. */
export function Resumo({ comandas, agora }: { comandas: readonly Comanda[]; agora: number }) {
  const r = resumir(comandas, agora);
  return (
    <StatGrid label="Resumo">
      <Indicador
        rotulo="Abertas"
        valor={String(r.abertas)}
        nota={r.emAlerta > 0 ? `${r.emAlerta} acima de ${ALERTA_APOS_MINUTOS} min` : "Nenhuma em alerta"}
      />
      {r.consumoCentavos === null ? null : (
        <Indicador
          rotulo="Em consumo"
          valor={formatBRL(r.consumoCentavos)}
          nota={r.ativas === 1 ? "1 comanda ativa" : `${r.ativas} comandas ativas`}
        />
      )}
      <Indicador
        rotulo="Aguardando pagamento"
        valor={String(r.aguardando)}
        nota={r.aReceberCentavos === null ? undefined : `${formatBRL(r.aReceberCentavos)} a receber`}
      />
      <Indicador
        rotulo="Tempo médio aberta"
        valor={duracaoNaWeb(r.tempoMedioMinutos)}
        nota={`Alerta a partir de ${duracaoNaWeb(ALERTA_APOS_MINUTOS)}`}
      />
    </StatGrid>
  );
}
