import { Button, Select, TextField } from "@flow4tech/design-system";
import type { ReactNode } from "react";
import { type Insumo, medidasDe } from "../estoque/logica";

export const LINHA = { insumoId: "", quantia: "", medida: "", valor: "" };

export type Linha = typeof LINHA & { chave: number };

/** The items of a purchase or of an order being typed: item, quantity and measure, and what else the form asks of each. */
export function Linhas({
  linhas,
  insumos,
  fornecidos,
  mudar,
  children,
}: {
  linhas: readonly Linha[];
  insumos: readonly Insumo[];
  /** What the chosen supplier usually brings: it comes first. */
  fornecidos: readonly string[];
  mudar: (linhas: Linha[]) => void;
  children?: (linha: Linha, posicao: number, mudarLinha: (mudanca: Partial<Linha>) => void) => ReactNode;
}) {
  const opcoes = insumos
    .filter((i) => i.ativo || linhas.some((l) => l.insumoId === i.id))
    .sort((a, b) => Number(fornecidos.includes(b.id)) - Number(fornecidos.includes(a.id)));
  return (
    <>
      {linhas.map((l, n) => {
        const insumo = insumos.find((i) => i.id === l.insumoId);
        const medidas = insumo ? [...medidasDe(insumo.unidadeBase), ...insumo.embalagens.map((e) => e.nome)] : [];
        const mudarLinha = (mudanca: Partial<Linha>) =>
          mudar(linhas.map((x) => (x.chave === l.chave ? { ...x, ...mudanca } : x)));
        return (
          <div key={l.chave} className="est-embalagem">
            <Select
              label={`Insumo ${n + 1}`}
              value={l.insumoId}
              onChange={(e) => {
                const unidade = insumos.find((i) => i.id === e.target.value)?.unidadeBase;
                mudarLinha({ insumoId: e.target.value, medida: unidade ? (medidasDe(unidade)[0] as string) : "" });
              }}
            >
              <option value="">Escolha</option>
              {opcoes.map((i) => (
                <option key={i.id} value={i.id}>
                  {i.nome}
                </option>
              ))}
            </Select>
            <TextField
              label={`Quantidade ${n + 1}`}
              inputMode="decimal"
              value={l.quantia}
              onChange={(e) => mudarLinha({ quantia: e.target.value })}
            />
            <Select label={`Medida ${n + 1}`} value={l.medida} onChange={(e) => mudarLinha({ medida: e.target.value })}>
              {medidas.map((m) => (
                <option key={m} value={m}>
                  {m}
                </option>
              ))}
            </Select>
            {children?.(l, n, mudarLinha)}
            {linhas.length > 1 ? (
              <Button
                variant="ghost"
                size="sm"
                aria-label={`Remover linha ${n + 1}`}
                onClick={() => mudar(linhas.filter((x) => x.chave !== l.chave))}
              >
                Remover
              </Button>
            ) : null}
          </div>
        );
      })}
      <Button
        variant="secondary"
        size="sm"
        onClick={() => mudar([...linhas, { ...LINHA, chave: Math.max(...linhas.map((l) => l.chave)) + 1 }])}
      >
        Adicionar item
      </Button>
    </>
  );
}
