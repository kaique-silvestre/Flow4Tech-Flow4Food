import { DataTable, formatBRL, LogItem, LogList, useFaixa } from "@flow4tech/design-system";
import "./caixa.css";
import { type Contagem, PALAVRA_DA_SITUACAO, palavraDaDiferenca, type Turno, tomDaDiferenca } from "./logica";

/** A difference in words and color. Color is never the only signal: the word is always there. */
export function Diferenca({ centavos, texto }: { centavos: number; texto?: string | null }) {
  return (
    <span className="caixa-dif" data-tone={tomDaDiferenca(centavos)}>
      {texto ?? palavraDaDiferenca(centavos)}
    </span>
  );
}

interface Linha {
  id: string;
  nome: string;
  esperado: number;
  contado: number;
  diferenca: number;
}

const NOME = "Conferência por método";

/**
 * The count of a closed shift: cash first, then each counted method, then what happens to the difference (concluded, waiting for approval, approved).
 * A table from the tablet up; lines on the phone.
 */
export function Conferencia({
  turno,
  contagens,
  nome = NOME,
  semSituacao = false,
}: {
  turno: Turno;
  contagens: readonly Contagem[];
  /** The name of the table, when there is more than one on screen. */
  nome?: string;
  semSituacao?: boolean;
}) {
  const celular = useFaixa() === "celular";
  const linhas: Linha[] = [
    {
      id: "dinheiro",
      nome: "Dinheiro",
      esperado: turno.esperadoCentavos ?? 0,
      contado: turno.contadoCentavos ?? 0,
      diferenca: turno.diferencaCentavos ?? 0,
    },
    ...contagens.map((c) => ({
      id: c.metodoId,
      nome: c.metodoNome,
      esperado: c.esperadoCentavos,
      contado: c.contadoCentavos,
      diferenca: c.diferencaCentavos,
    })),
  ];
  return (
    <div className="caixa-conf">
      {celular ? (
        <LogList label={nome}>
          {linhas.map((l) => (
            <LogItem
              key={l.id}
              title={l.nome}
              detail={`Esperado ${formatBRL(l.esperado)} · Contado ${formatBRL(l.contado)}`}
              end={<Diferenca centavos={l.diferenca} />}
            />
          ))}
        </LogList>
      ) : (
        <DataTable
          caption={nome}
          columns={[
            { key: "forma", header: "Forma", cell: (l) => l.nome },
            { key: "esperado", header: "Esperado", align: "end", cell: (l) => formatBRL(l.esperado) },
            { key: "contado", header: "Contado", align: "end", cell: (l) => formatBRL(l.contado) },
            { key: "diferenca", header: "Diferença", align: "end", cell: (l) => <Diferenca centavos={l.diferenca} /> },
          ]}
          rows={linhas}
          rowKey={(l) => l.id}
        />
      )}
      {semSituacao ? null : (
        <p className="caixa-situacao" data-situacao={turno.situacao}>
          {PALAVRA_DA_SITUACAO[turno.situacao]}
          {turno.situacao === "pendente" ? ": a diferença passou da tolerância e um gerente precisa decidir." : "."}
        </p>
      )}
    </div>
  );
}
