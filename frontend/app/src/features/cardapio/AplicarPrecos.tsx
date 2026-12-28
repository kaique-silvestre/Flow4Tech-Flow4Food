import { BottomSheet, Button, formatBRL, Notice } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { AVISO_DO_PRECO } from "./preco";
import { aplicarPrecos, ondeVale, type ProdutoSimulado, type Recusa } from "./simulacao";

/** "de A para B", drawn as an arrow. */
export function DePara({ de, para }: { de: string; para: string }) {
  return (
    <span className="f4-num">
      {de} <span aria-hidden="true">→</span>
      <span className="f4-visually-hidden">para</span> <strong>{para}</strong>
    </span>
  );
}

export const reais = (centavos: number | string) => formatBRL(Number(centavos));

interface Props {
  /** The products whose price changes, as the simulation showed them. */
  produtos: ProdutoSimulado[];
  onVoltar: () => void;
  onAplicado: (alterados: number) => void;
}

/** The last look before the prices change: from how much to how much, all at once or none. A refusal says which products and why, and the way out is to simulate again with the prices of now. */
export function AplicarPrecos({ produtos, onVoltar, onAplicado }: Props) {
  const cliente = useQueryClient();
  const [salvando, setSalvando] = useState(false);
  const [recusa, setRecusa] = useState<Recusa | null>(null);
  const motivo = (p: ProdutoSimulado) => recusa?.motivos[p.produtoId];
  const emOrdem = recusa ? [...produtos].sort((a, b) => Number(!motivo(a)) - Number(!motivo(b))) : produtos;

  async function aplicar() {
    setSalvando(true);
    const r = await aplicarPrecos(produtos);
    // Applied, refused or unknown: the menu, the profit and the simulation are read again.
    void cliente.invalidateQueries({ queryKey: ["cardapio"] });
    setSalvando(false);
    if (r.ok) {
      onAplicado(r.alterados);
    } else {
      setRecusa(r);
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && !salvando && onVoltar()}
      title="Aplicar preços"
      description={AVISO_DO_PRECO}
      loading={salvando}
      footer={
        recusa ? (
          <Button onClick={onVoltar}>Voltar à simulação</Button>
        ) : (
          <>
            <Button variant="secondary" onClick={onVoltar} disabled={salvando}>
              Voltar
            </Button>
            <Button loading={salvando} onClick={() => void aplicar()}>
              Aplicar preços
            </Button>
          </>
        )
      }
    >
      <div className="cdp-simulador">
        {recusa ? (
          <Notice tone="error" title={recusa.titulo}>
            {recusa.mensagem}
          </Notice>
        ) : (
          <small className="cdp-nota">{ondeVale(produtos)}</small>
        )}
        <ul className="cdp-lista" aria-label="Preços que mudam">
          {emOrdem.map((p) => (
            <li key={p.produtoId} className="cdp-linha">
              <div className="cdp-topo">
                <span>{p.nome}</span>
                <DePara de={reais(p.precoAntesCentavos)} para={reais(p.precoDepoisCentavos)} />
              </div>
              {motivo(p) ? <small className="f4-field-error">{motivo(p)}</small> : null}
            </li>
          ))}
        </ul>
      </div>
    </BottomSheet>
  );
}
