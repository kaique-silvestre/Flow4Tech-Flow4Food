import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { api } from "../../sessao/sessao";
import type { Comanda } from "../tipos";

interface ItensDaComanda {
  /** Units launched and not cancelled. */
  quantidade: number;
  ultimo: { nome: string; quantidade: number; lancadoEm: string } | null;
}

export type ItensPorComanda = ReadonlyMap<string, ItensDaComanda>;

const NENHUM: ItensPorComanda = new Map();

/**
 * The item count and the last launched item of each open comanda (`quantidadeDeItens`, `ultimoItem` of `GET /comandas`), which the list model shared with the phone does not carry.
 * Asked again only when some comanda changed (version, total or last launch), not at every refresh of the list. A comanda the server said nothing about is left out: nothing is shown as zero.
 */
export function useItensDasComandas(comandas: readonly Comanda[] | undefined): ItensPorComanda {
  const retrato = (comandas ?? [])
    .map((c) => `${c.id}:${c.versao}:${c.consumoCentavos}:${c.ultimaAtividadeEm}`)
    .join("|");
  const consulta = useQuery({
    queryKey: ["comandas", "itens", retrato],
    enabled: retrato !== "",
    placeholderData: keepPreviousData,
    queryFn: async (): Promise<ItensPorComanda> => {
      const { data } = await api.GET("/comandas");
      if (!data) {
        throw new Error("itens");
      }

      return new Map(
        data.flatMap((c) => {
          if (c.quantidadeDeItens == null) {
            return [];
          }

          const u = c.ultimoItem;
          const ultimo = u ? { nome: u.nome, quantidade: Number(u.quantidade), lancadoEm: u.lancadoEm } : null;
          return [[String(c.id), { quantidade: Number(c.quantidadeDeItens), ultimo }] as const];
        }),
      );
    },
  });
  return consulta.data ?? NENHUM;
}
