import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { api } from "../sessao/sessao";
import { SEM_PERMISSAO } from "./dados";
import { CHAVE_DO_LUCRO } from "./lucro";

export type PedidoDeSimulacao = components["schemas"]["SimularPrecosRequest"];
export type Simulacao = components["schemas"]["SimulacaoDePrecosDto"];
export type ProdutoSimulado = components["schemas"]["ProdutoSimuladoDto"];

export const CHAVE_DA_TERMINACAO = "margem.terminacao-do-preco";
export const TERMINACOES = [
  ["90", ",90"],
  ["99", ",99"],
  ["50", ",50"],
  ["00", ",00"],
  ["livre", "Sem arredondar"],
] as const;

/** A percent as typed ("5", "7,5"), or null when it is not one from `minimo` to 100. */
export function lerAumento(texto: string, minimo = 0.01): number | null {
  const limpo = texto.trim().replace(",", ".");
  const valor = Number(limpo);
  return /^\d{1,3}(\.\d{1,2})?$/.test(limpo) && valor >= minimo && valor <= 100 ? valor : null;
}

/** The answer to a request, half a second after the last change; null asks nothing. The server does every sum. */
export function useSimulacao(pedido: PedidoDeSimulacao | null) {
  const chave = JSON.stringify(pedido);
  const [assentada, setAssentada] = useState(chave);
  useEffect(() => {
    const espera = setTimeout(() => setAssentada(chave), 400);
    return () => clearTimeout(espera);
  }, [chave]);
  const consulta = useQuery({
    queryKey: [...CHAVE_DO_LUCRO, "simulacao", assentada],
    enabled: assentada !== "null",
    gcTime: 0,
    placeholderData: keepPreviousData,
    queryFn: async () => {
      const { data } = await api.POST("/cardapio/margem/simulacao", {
        body: JSON.parse(assentada) as PedidoDeSimulacao,
      });
      if (!data) {
        throw new Error("simulacao");
      }

      return data;
    },
  });
  return { ...consulta, atrasada: assentada !== chave || consulta.isPlaceholderData };
}

export const mudou = (p: ProdutoSimulado) => Number(p.precoAntesCentavos) !== Number(p.precoDepoisCentavos);

/** The answer of the simulation in one sentence. */
export function fraseDaSimulacao({ produtos, total }: Simulacao): string {
  if (!produtos.some(mudou)) {
    return "Nenhum preço muda";
  }

  if (!total) {
    return "Sem vendas no período para medir o lucro";
  }

  const diferenca = Number(total.depois.lucroCentavos) - Number(total.antes.lucroCentavos);
  if (diferenca === 0) {
    return "O lucro ficaria igual";
  }

  return `${formatBRL(Math.abs(diferenca))} ${diferenca > 0 ? "a mais" : "a menos"} de lucro no período`;
}

/** How much of the sales can go before the new prices stop paying. */
export function fraseDoRisco({ total }: Simulacao): string | null {
  if (!total) {
    return null;
  }

  if (total.quedaMaximaPercentual === null) {
    return Number(total.depois.lucroCentavos) <= 0
      ? "Com esses preços, a venda ainda não cobre o custo dos insumos."
      : "Mesmo sem perder vendas, esses preços não dão mais lucro que os de hoje.";
  }

  const queda = Number(total.quedaMaximaPercentual);
  return queda >= 100
    ? "Hoje essas vendas não dão lucro: com os preços novos, qualquer venda já compensa."
    : `Compensa se as vendas do que mudou de preço não caírem mais de ${queda.toLocaleString("pt-BR")}%.`;
}

/** The server takes at most this many products at a time. */
export const MAXIMO_POR_VEZ = 100;

/** Nothing changed (or nobody knows, when the answer never came). `motivos`: by product, the ones refused. */
export interface Recusa {
  ok: false;
  titulo: string;
  mensagem: string;
  motivos: Record<string, string>;
}

const MOTIVOS: Record<string, string> = {
  limite: "Passa do limite que você pode mudar.",
  mudou: "Alguém mudou este produto agora há pouco.",
  promocao: "Fica abaixo do preço da promoção.",
  "nao-encontrado": "Não está mais no cardápio.",
};

const nenhum = (mensagem: string, motivos: Record<string, string> = {}): Recusa => ({
  ok: false,
  titulo: "Nenhum preço mudou",
  mensagem,
  motivos,
});

/** Puts the simulated prices in force, all or none. Each goes with the version and the price that were on the screen. */
export async function aplicarPrecos(
  produtos: readonly ProdutoSimulado[],
): Promise<{ ok: true; alterados: number } | Recusa> {
  try {
    const { data, error, response } = await api.POST("/cardapio/margem/precos", {
      body: {
        precos: produtos.map((p) => ({
          produtoId: p.produtoId,
          versao: p.versao,
          precoAtualCentavos: p.precoAntesCentavos,
          precoCentavos: p.precoDepoisCentavos,
        })),
      },
    });
    if (data) {
      return { ok: true, alterados: Number(data.alterados) };
    }

    if (response.status < 500) {
      // A refusal at the door has no body.
      const recusados = (error as components["schemas"]["PrecosRecusadosDto"] | "" | undefined) || { recusados: [] };
      if (recusados.recusados.length === 0) {
        return nenhum(response.status === 403 ? SEM_PERMISSAO : "Confira os preços e tente de novo.");
      }

      const motivos = Object.fromEntries(
        recusados.recusados.map((r) => [r.produtoId, MOTIVOS[r.motivo] ?? "Não foi aceito."]),
      );
      const n = recusados.recusados.length;
      return nenhum(
        `${n === 1 ? "1 produto foi recusado" : `${n} produtos foram recusados`}, e por isso os outros também ficaram como estavam.`,
        motivos,
      );
    }
  } catch {
    // No answer: said below.
  }

  return {
    ok: false,
    titulo: "Não deu para confirmar",
    mensagem: "A resposta não chegou. Volte e confira os preços antes de tentar de novo.",
    motivos: {},
  };
}

/** Where the new prices hold: a price of its own changes only in this unit, the others change wherever there is none. */
export function ondeVale(produtos: readonly ProdutoSimulado[]): string {
  const daUnidade = produtos.filter((p) => p.precoDaUnidade).length;
  const total = produtos.length === 1 ? "1 produto muda de preço" : `${produtos.length} produtos mudam de preço`;
  if (daUnidade === produtos.length) {
    return `${total}, só nesta unidade.`;
  }

  const todas = `${total}, em todas as unidades que não têm preço próprio.`;
  return daUnidade === 0
    ? todas
    : `${todas} ${daUnidade === 1 ? "1 deles tem preço próprio aqui e muda" : `${daUnidade} deles têm preço próprio aqui e mudam`} só nesta unidade.`;
}
