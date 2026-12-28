import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";

export type Consumo = components["schemas"]["ConsumoDoAssistenteDto"];

export const CHAVE_DO_CONSUMO = ["assistente", "consumo"] as const;

const curto = new Intl.NumberFormat("pt-BR", { notation: "compact", maximumFractionDigits: 1 });
const mesPorExtenso = new Intl.DateTimeFormat("pt-BR", { month: "long", timeZone: "UTC" });

/** "1,2 mi", "35 mil": nobody reads the last digits of a token. */
export const emTokens = (tokens: number | string) => `${curto.format(Number(tokens))} tokens`;

export const emPerguntas = (n: number | string) => (Number(n) === 1 ? "1 pergunta" : `${Number(n)} perguntas`);

export const nomeDoMes = (mes: string) => mesPorExtenso.format(new Date(`${mes}T00:00:00Z`));

/** The month in one sentence, the bar that goes with it, and whether it asks for attention. */
export function lerConsumo(c: Consumo): {
  frase: string;
  percentual: number | null;
  tom: "success" | "warning" | "alert";
} {
  if (c.tetoMensal == null) {
    return {
      frase:
        Number(c.mensagens) === 0
          ? "Ninguém perguntou nada neste mês."
          : `A casa fez ${emPerguntas(c.mensagens)}. Não há teto definido.`,
      percentual: null,
      tom: "success",
    };
  }

  const percentual = Math.min(100, Math.floor((Number(c.tokens) * 100) / Number(c.tetoMensal)));
  if (c.situacao === "no-teto") {
    return {
      frase:
        "O assistente parou: o que sobra do teto não paga mais uma pergunta. Ele volta no dia 1º, ou agora se o teto subir.",
      percentual,
      tom: "alert",
    };
  }

  return c.situacao === "perto"
    ? {
        frase: `Já foram ${percentual}% do teto do mês. Ao chegar no teto, o assistente para.`,
        percentual,
        tom: "warning",
      }
    : { frase: `A casa usou ${percentual}% do teto do mês.`, percentual, tom: "success" };
}

/** How many questions a ceiling pays for, by what they have cost here. Null while there are too few to say. */
export function perguntasNoTeto(teto: number, c: Consumo | undefined): number | null {
  const [mensagens, tokens] = [Number(c?.mensagens ?? 0), Number(c?.tokens ?? 0)];
  return mensagens < 5 || tokens === 0 ? null : Math.floor((teto * mensagens) / tokens);
}

export function useConsumo(enabled: boolean) {
  return useQuery({
    queryKey: CHAVE_DO_CONSUMO,
    enabled,
    queryFn: async () => {
      const { data } = await api.GET("/assistente/consumo");
      if (!data) {
        throw new Error("consumo");
      }

      return data;
    },
  });
}
