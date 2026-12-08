import { Button, MoneyField, SectionCard } from "@flow4tech/design-system";
import { useState } from "react";
import type { Resultado } from "./dados";
import type { ProdutoGestao } from "./logica";

export type GravarNaUnidade = (produto: ProdutoGestao, centavos: number | null) => Promise<Resultado>;

/** The price of the session's active unit, saved apart from the product itself. */
export function PrecoDaUnidade({ produto, onGravar }: { produto: ProdutoGestao; onGravar: GravarNaUnidade }) {
  const [digitos, setDigitos] = useState(String(produto.precoDaUnidadeCentavos ?? ""));
  const [indo, setIndo] = useState<"definir" | "remover" | null>(null);
  const [erro, setErro] = useState<string>();

  async function gravar(centavos: number | null) {
    if (centavos === 0) {
      setErro("Informe um preço maior que zero.");
      return;
    }

    setErro(undefined);
    setIndo(centavos === null ? "remover" : "definir");
    const r = await onGravar(produto, centavos);
    setIndo(null);
    if (!r.ok) {
      setErro(r.mensagem);
    } else if (centavos === null) {
      setDigitos("");
    }
  }

  return (
    <SectionCard title="Preço desta unidade" description="Vale só aqui, no lugar do preço normal e da promoção.">
      <MoneyField
        label="Preço nesta unidade"
        digits={digitos}
        onDigitsChange={setDigitos}
        error={erro}
        disabled={indo !== null}
      />
      <div className="cdp-acoes">
        {produto.precoDaUnidadeCentavos !== null ? (
          <Button
            variant="ghost"
            loading={indo === "remover"}
            disabled={indo !== null}
            onClick={() => void gravar(null)}
          >
            Remover da unidade
          </Button>
        ) : null}
        <Button
          variant="secondary"
          loading={indo === "definir"}
          disabled={indo !== null}
          onClick={() => void gravar(Number(digitos))}
        >
          Definir na unidade
        </Button>
      </div>
    </SectionCard>
  );
}
