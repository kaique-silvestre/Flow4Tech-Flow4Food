import { BottomSheet, Button } from "@flow4tech/design-system";
import { useState } from "react";
import { useDestinoDePreparo } from "./destino";

/** The default station of a category: what its products follow until they have one of their own. */
export function PracaDaCategoria({
  categoria,
  onFechar,
}: {
  categoria: { id: string; nome: string };
  onFechar: () => void;
}) {
  const [salvando, setSalvando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  const destino = useDestinoDePreparo("categoria", categoria.id, salvando);

  async function salvar() {
    setSalvando(true);
    const naoSalvou = await destino.salvar(categoria.id);
    setSalvando(false);
    setFalha(naoSalvou);
    if (naoSalvou === null) {
      onFechar();
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar()}
      title={`Praça de ${categoria.nome}`}
      description="Vale para os produtos que não têm praça própria."
      dialogo
      error={falha ?? undefined}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={salvando}>
            Cancelar
          </Button>
          <Button loading={salvando} onClick={() => void salvar()}>
            Salvar
          </Button>
        </>
      }
    >
      {destino.campo}
    </BottomSheet>
  );
}
