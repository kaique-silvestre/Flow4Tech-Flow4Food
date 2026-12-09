import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";
import type { ContaDaComanda, ItemDaConta } from "./rodada";

/** What a refusal of a write of the comanda carries. */
export type ErroDeApi =
  | {
      codigo?: string;
      versaoAtual?: number | null;
      semEstoque?: string[] | null;
      ignorados?: { produtoNome: string; quantidade: number | string; motivo: string }[];
    }
  | undefined;

export interface RegrasDeDesconto {
  desconto: boolean;
  cortesia: boolean;
  brinde: boolean;
}

const SEM_REGRAS: RegrasDeDesconto = { desconto: false, cortesia: false, brinde: false };

/**
 * Whether the caller has ANY rule for discount, courtesy and gift (the server asks the engine without values, so no limit shows here). It only hides what the server would refuse: until the answer is
 * known, or if it fails, nothing is offered, and the server's 403 stays the last defence.
 */
export function useRegrasDeDesconto(enabled: boolean): RegrasDeDesconto {
  const consulta = useQuery<RegrasDeDesconto>({
    queryKey: ["regras-de-desconto"],
    enabled,
    staleTime: 60_000,
    queryFn: async () => {
      const { data } = await api.GET("/sessao/regras-de-desconto");
      if (!data) {
        throw new Error("regras-de-desconto");
      }

      return { desconto: data.desconto, cortesia: data.cortesia, brinde: data.brinde };
    },
  });
  return consulta.data ?? SEM_REGRAS;
}

/** The bill the server computes. `aCada` reads it again on a timer, for a screen that has no other news of the comanda. */
export function useConta(comandaId: string, enabled: boolean, aCada?: number) {
  return useQuery<ContaDaComanda>({
    queryKey: ["comanda", comandaId, "conta"],
    enabled,
    refetchInterval: aCada ?? false,
    queryFn: async () => {
      const { data } = await api.GET("/comandas/{comandaId}/conta", { params: { path: { comandaId } } });
      if (!data) {
        throw new Error("conta");
      }

      return {
        consumoCentavos: Number(data.consumoCentavos),
        taxaServicoCentavos: Number(data.taxaServicoCentavos),
        totalCentavos: Number(data.totalCentavos),
        pagoCentavos: Number(data.pagoCentavos),
        saldoCentavos: Number(data.saldoCentavos),
        taxaServicoRemovida: Boolean(data.taxaServicoRemovida),
        taxaServicoPercentual: Number(data.taxaServicoPercentual),
        versao: Number(data.versao),
        estado: String(data.estado),
        descontoCentavos: Number(data.descontoCentavos ?? 0),
      };
    },
  });
}

export function useItens(comandaId: string, enabled: boolean) {
  return useQuery<ItemDaConta[]>({
    queryKey: ["comanda", comandaId, "itens"],
    enabled,
    queryFn: async () => {
      const { data } = await api.GET("/comandas/{comandaId}/itens", { params: { path: { comandaId } } });
      if (!data) {
        throw new Error("itens");
      }

      return data.itens.map(paraItemDaConta);
    },
  });
}

type ItemDoServidor = components["schemas"]["ItemDto"];

/** One item as the bill shows it: the server total is (price + add-ons) x quantity, so the unit the row multiplies is the same sum. */
export function paraItemDaConta(i: ItemDoServidor): ItemDaConta {
  const opcoes = (i.opcoes ?? []).map((o) => ({
    id: String(o.opcaoId),
    grupoId: String(o.grupoId),
    nome: String(o.nome),
    precoCentavos: Number(o.precoCentavos),
  }));
  const tipo = i.tipo === "cortesia" || i.tipo === "brinde" ? i.tipo : "normal";
  return {
    id: String(i.id),
    rodadaId: String(i.rodadaId),
    produtoId: String(i.produtoId),
    produtoNome: String(i.produtoNome),
    precoCentavos: Number(i.precoCentavos),
    quantidade: Number(i.quantidade),
    observacao: (i.observacao as string | null) ?? null,
    estado: i.estado === "cancelado" ? "cancelado" : "lancado",
    opcoes,
    unitarioCentavos: Number(i.precoCentavos) + opcoes.reduce((soma, o) => soma + o.precoCentavos, 0),
    tipo,
    motivoDoTipo: (i.motivoDoTipo as string | null | undefined) ?? null,
    valorDeTabelaCentavos: Number(i.valorDeTabelaCentavos ?? 0),
    promocao:
      i.promocaoId && i.promocaoNome
        ? { nome: i.promocaoNome, descontoCentavos: Number(i.promocaoCentavos ?? 0) }
        : null,
  };
}
