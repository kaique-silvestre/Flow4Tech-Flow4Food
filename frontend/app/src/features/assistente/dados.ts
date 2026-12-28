import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { api } from "../sessao/sessao";

export type Configuracao = components["schemas"]["ConfiguracaoDoAssistenteDto"];
export type ChaveDeIa = components["schemas"]["ChaveDeIaDto"];
export type Modelo = components["schemas"]["ModeloDeIaDto"];
/** Where a key is written: for every unit of the house, or only for the active one. */
export type Camada = "organizacao" | "unidade";

export const CHAVE_DA_CONFIGURACAO = ["assistente", "configuracao"] as const;

/** What each refusal means for who is setting it up, and what to do next. `provedor`: the name of the company. */
const MENSAGENS: Record<string, (provedor: string) => string> = {
  invalido: () => "Essa chave não parece completa. Copie de novo, inteira, e cole aqui.",
  indisponivel: () => "O assistente ainda não está disponível. Fale com o suporte da Flow4Tech.",
  "sem-chave": () => "Cole a chave de novo para continuar.",
  "aceite-necessario": () => "O aviso mudou. Feche, abra de novo e leia antes de aceitar.",
  mudou: () => "A chave mudou em outro aparelho. Feche, abra e tente de novo.",
  "chave-recusada": (p) => `A ${p} não aceitou essa chave. Confira se copiou inteira ou crie outra.`,
  "sem-credito": (p) =>
    `A conta da ${p} está sem crédito ou chegou ao limite de gasto. Coloque crédito e tente de novo.`,
  "sem-permissao": (p) => `Essa chave não tem permissão para usar a ${p}. Crie outra com acesso completo.`,
  "muitos-pedidos": (p) => `A ${p} pediu para esperar. Tente de novo em um minuto.`,
  "modelo-recusado": (p) =>
    `A ${p} não liberou este modelo para a sua conta. Escolha outro ou confira o crédito e o limite de gasto.`,
  "provedor-fora": (p) => `A ${p} não respondeu. Tente de novo em alguns minutos.`,
};

/** One call: its answer, or the sentence to show. */
export async function chamar<T>(
  pedido: () => Promise<{ data?: T; error?: unknown; response: Response }>,
  provedor: string,
): Promise<{ data: T | undefined; erro: null } | { data?: undefined; erro: string }> {
  try {
    const { data, error, response } = await pedido();
    if (response.ok) {
      return { data, erro: null };
    }

    const codigo = (error as { codigo?: string } | undefined)?.codigo ?? "";
    return {
      erro:
        response.status === 403
          ? SEM_PERMISSAO
          : (MENSAGENS[codigo]?.(provedor) ?? "Não foi possível concluir. Tente de novo."),
    };
  } catch {
    return { erro: "Sem conexão. Tente de novo." };
  }
}

export function useConfiguracaoDoAssistente(enabled: boolean) {
  return useQuery({
    queryKey: CHAVE_DA_CONFIGURACAO,
    enabled,
    queryFn: async () => {
      const { data } = await api.GET("/assistente/configuracao");
      if (!data) {
        throw new Error("assistente");
      }

      return data;
    },
  });
}
