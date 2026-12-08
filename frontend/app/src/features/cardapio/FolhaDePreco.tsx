import { BottomSheet, Button } from "@flow4tech/design-system";
import { useState } from "react";
import type { Resultado } from "./dados";
import type { Mudanca, ProdutoGestao } from "./logica";
import { type GravarNaUnidade, PrecoDaUnidade } from "./PrecoDaUnidade";
import { AVISO_DO_PRECO, AvisoDaUnidade, usePreco } from "./preco";

interface Props {
  produto: ProdutoGestao | null;
  onFechar: () => void;
  onSalvar: (produto: ProdutoGestao, mudanca: Mudanca) => Promise<Resultado>;
  onGravarNaUnidade: GravarNaUnidade;
}

/** The phone's price sheet of one product. The key makes the form start fresh from that product's values every time. */
export function FolhaDePreco({ produto, ...rest }: Props) {
  return (
    <BottomSheet
      open={produto !== null}
      onOpenChange={(aberta) => {
        if (!aberta) {
          rest.onFechar();
        }
      }}
      title={produto ? `Preço de ${produto.nome}` : "Preço"}
      description={AVISO_DO_PRECO}
    >
      {produto ? <Formulario key={produto.id} produto={produto} {...rest} /> : null}
    </BottomSheet>
  );
}

function Formulario({ produto, onFechar, onSalvar, onGravarNaUnidade }: Props & { produto: ProdutoGestao }) {
  const [salvando, setSalvando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  const preco = usePreco(produto, salvando);

  async function salvar() {
    setFalha(null);
    const mudanca = preco.ler();
    if (!mudanca) {
      return;
    }

    setSalvando(true);
    const r = await onSalvar(produto, mudanca);
    setSalvando(false);
    if (r.ok) {
      onFechar();
    } else {
      setFalha(r.mensagem);
    }
  }

  return (
    <>
      <AvisoDaUnidade produto={produto} />
      {preco.campos}
      {falha ? (
        <p role="alert" className="f4-field-error">
          {falha}
        </p>
      ) : null}
      <PrecoDaUnidade produto={produto} onGravar={onGravarNaUnidade} />
      <div className="f4-sheet-footer">
        <Button variant="secondary" onClick={onFechar} disabled={salvando}>
          Cancelar
        </Button>
        <Button loading={salvando} onClick={() => void salvar()}>
          Salvar preço
        </Button>
      </div>
    </>
  );
}
