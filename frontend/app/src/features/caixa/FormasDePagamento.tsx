import { DataTable, formatBRL, SectionCard } from "@flow4tech/design-system";
import { esperadoDaGaveta, type Resumo } from "./logica";

interface Forma {
  id: string;
  nome: string;
  /** Null while the count is blind. */
  centavos: number | null;
}

/**
 * What the system recorded per payment method in the open shift: the cash received, then each other method that took money. No total: the other methods come net of refunds, and the API does not say
 * what was refunded in cash, so the cash line is what came in before refunds and the two do not add up.
 */
export function FormasDePagamento({ resumo }: { resumo: Resumo }) {
  const cego = esperadoDaGaveta(resumo) === null;
  const formas: Forma[] = [
    {
      id: "dinheiro",
      nome: "Dinheiro recebido, antes de estornos",
      centavos: cego ? null : resumo.turno.recebidoDinheiroCentavos,
    },
    ...resumo.porMetodo.map((m) => ({
      id: m.metodoId,
      nome: m.metodoNome,
      centavos: cego ? null : m.esperadoCentavos,
    })),
  ];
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
        />
      </SectionCard>
    </div>
  );
}
