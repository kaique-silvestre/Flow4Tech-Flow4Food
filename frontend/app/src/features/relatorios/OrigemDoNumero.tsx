import { Notice, ToneBadge } from "@flow4tech/design-system";
import { avisoDeOrigem, type OrigemDoPeriodo, ROTULO_DA_ORIGEM } from "./logica";

/** The plain notice of a report about the days that came from the old system, and about a number that is not the whole period. Nothing when nothing applies. */
export function OrigemDoNumero({
  atual,
  anterior,
  umDia = false,
}: {
  atual: OrigemDoPeriodo | undefined;
  anterior?: OrigemDoPeriodo | undefined;
  /** The report is of one day: the notice speaks of that day. */
  umDia?: boolean;
}) {
  const aviso = avisoDeOrigem(atual, anterior, umDia);
  if (!aviso) {
    return null;
  }

  return (
    <Notice tone={aviso.tom} title={aviso.titulo}>
      {aviso.frases.join(" ")}
    </Notice>
  );
}

/** The mark of a row that carries (or is) old-system data; nothing for a row of the new system. */
export function SeloDeOrigem({ origem }: { origem: string }) {
  const rotulo = ROTULO_DA_ORIGEM[origem];
  return rotulo ? <ToneBadge tone="neutral">{rotulo}</ToneBadge> : null;
}
