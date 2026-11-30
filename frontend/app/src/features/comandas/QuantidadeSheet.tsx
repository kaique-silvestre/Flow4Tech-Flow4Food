import { BottomSheet, Button, formatBRL } from "@flow4tech/design-system";
import { type FormEvent, useState } from "react";
import type { Produto } from "./cardapio";
import { QUANTIDADE_MAXIMA } from "./rodada";

const ATALHOS = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 15] as const;

interface Props {
  produto: Produto;
  /** What the floor calls the comanda (the trail of the sheet). */
  comanda: string;
  onFechar: () => void;
  onEscolher: (quantidade: number) => void;
}

/** "×N": how many of one product go into the round, in one tap or typed. Reference: prototipos/index.html#m=mobile&c=12 (sheet "Quantos?"). Mount it per product. */
export function QuantidadeSheet({ produto, comanda, onFechar, onEscolher }: Props) {
  const [outra, setOutra] = useState("");
  const digitada = Number(outra);
  const valida = Number.isInteger(digitada) && digitada >= 1 && digitada <= QUANTIDADE_MAXIMA;

  function adicionar(e: FormEvent) {
    e.preventDefault();
    if (valida) {
      onEscolher(digitada);
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      title="Quantos?"
      description={`${produto.nome} · ${formatBRL(produto.precoCentavos)} cada. Toque no número: já entra na rodada.`}
      trail={[comanda, "Quantidade"]}
    >
      <div className="quantidades" role="group" aria-label="Quantidade">
        {ATALHOS.map((n) => (
          <button key={n} type="button" className="f4-num" onClick={() => onEscolher(n)}>
            {n}
          </button>
        ))}
      </div>
      <form className="quantidade-outra" onSubmit={adicionar}>
        <input
          className="f4-input"
          inputMode="numeric"
          autoComplete="off"
          maxLength={3}
          aria-label="Outra quantidade"
          placeholder="Outra quantidade"
          value={outra}
          onChange={(e) => setOutra(e.target.value.replace(/\D/g, ""))}
        />
        <Button type="submit" variant="secondary" disabled={!valida}>
          Adicionar
        </Button>
      </form>
    </BottomSheet>
  );
}
