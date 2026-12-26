import { useState } from "react";
import { COLUNAS, ORDEM_INICIAL_DA_TABELA, ORDENS, type Ordem, type OrdemDaTabela } from "./regras";

/** What this browser remembers of a screen (pinned comandas, orders, the station of the kitchen): never sent to the server, and the screen works without it. */
export function usePreferencia<T>(chave: string, ler: (guardado: unknown) => T): [T, (valor: T) => void] {
  const [valor, definir] = useState<T>(() => {
    try {
      return ler(JSON.parse(window.localStorage.getItem(chave) ?? "null"));
    } catch {
      return ler(null);
    }
  });
  const guardar = (novo: T) => {
    definir(novo);
    try {
      window.localStorage.setItem(chave, JSON.stringify(novo));
    } catch {
      // Private mode: the choice lasts until the page closes.
    }
  };
  return [valor, guardar];
}

const lerFixadas = (guardado: unknown): string[] =>
  Array.isArray(guardado) ? guardado.filter((id): id is string => typeof id === "string") : [];

export function useFixadas(): [ReadonlySet<string>, (id: string) => void] {
  const [ids, guardar] = usePreferencia("f4t-comandas-fixadas", lerFixadas);
  return [new Set(ids), (id) => guardar(ids.includes(id) ? ids.filter((i) => i !== id) : [...ids, id])];
}

const lerOrdem = (guardado: unknown): Ordem => ORDENS.find((o) => o === guardado) ?? "recentes";

export const useOrdemDosCartoes = () => usePreferencia("f4t-comandas-ordem", lerOrdem);

function lerOrdemDaTabela(guardado: unknown): OrdemDaTabela {
  const dado = (guardado ?? {}) as Partial<Record<keyof OrdemDaTabela, unknown>>;
  const key = COLUNAS.find((c) => c === dado.key);
  return key && (dado.direction === "ascending" || dado.direction === "descending")
    ? { key, direction: dado.direction }
    : ORDEM_INICIAL_DA_TABELA;
}

export const useOrdemDaTabela = () => usePreferencia("f4t-comandas-tabela", lerOrdemDaTabela);
