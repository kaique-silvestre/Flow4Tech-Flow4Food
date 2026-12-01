import { DataTable, formatBRL, SectionCard } from "@flow4tech/design-system";
import { esperadoDaGaveta, type Resumo } from "./logica";

interface Forma {
  id: string;
  nome: string;
  /** Null while the count is blind. */
  centavos: number | null;
}

/** What the system recorded per payment method in the open shift: the cash received, then each other method that took money. */
export function FormasDePagamento({ resumo }: { resumo: Resumo }) {
  const cego = esperadoDaGaveta(resumo) === null;
  const formas: Forma[] = [
    { id: "dinheiro", nome: "Dinheiro", centavos: cego ? null : resumo.turno.recebidoDinheiroCentavos },
    ...resumo.porMetodo.map((m) => ({
      id: m.metodoId,
      nome: m.metodoNome,
      centavos: cego ? null : m.esperadoCentavos,
    })),
  ];
  const total = formas.reduce<number | null>(
    (soma, f) => (soma === null || f.centavos === null ? null : soma + f.centavos),
    0,
  );
  return (
    <div className="caixa-tabela">
      <SectionCard title="Por forma de pagamento">
        <DataTable
          caption="Valores por forma de pagamento"
          columns={[
            { key: "forma", header: "Forma de pagamento", cell: (f) => f.nome },
            {
              key: "valor",
              header: "Valor",
              align: "end",
              cell: (f) =>
                f.centavos === null ? (
                  <span className="caixa-mudo">Oculto até a contagem</span>
                ) : (
                  <span className="f4-num">{formatBRL(f.centavos)}</span>
                ),
            },
          ]}
          rows={formas}
          rowKey={(f) => f.id}
          totals={total === null || formas.length < 2 ? undefined : { forma: "Total", valor: formatBRL(total) }}
        />
      </SectionCard>
    </div>
  );
}
