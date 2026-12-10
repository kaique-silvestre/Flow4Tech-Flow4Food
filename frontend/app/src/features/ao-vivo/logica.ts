import type { Tone } from "@flow4tech/design-system";
import { rotaSegura } from "../dashboard/logica";

/** Where the live stream is. `ao-vivo` only after the server sent the panel on this connection; `sem-rede` when the device itself is offline. */
export type Conexao = "conectando" | "ao-vivo" | "reconectando" | "sem-rede";

const CONEXOES: Readonly<Record<Conexao, { texto: string; tom: Tone }>> = {
  "ao-vivo": { texto: "Ao vivo", tom: "success" },
  conectando: { texto: "Conectando", tom: "neutral" },
  reconectando: { texto: "Reconectando", tom: "warning" },
  "sem-rede": { texto: "Sem conexão", tom: "alert" },
};

export const conexaoEmPalavras = (conexao: Conexao) => CONEXOES[conexao];

const SECOES = ["faturamento", "comandas", "caixa", "estoque"] as const;
export type Secao = (typeof SECOES)[number];

/** The sections the server sent. One that is absent (or null) is "not for you": it is not drawn, and above all never drawn as zero. */
export function secoesDoPainel(painel: Partial<Record<Secao, unknown>>): Secao[] {
  return SECOES.filter((s) => painel[s] != null);
}

export function itemCritico(disponivel: number): { texto: string; tom: Tone } {
  return disponivel <= 0 ? { texto: "Zerado", tom: "alert" } : { texto: "Baixo", tom: "warning" };
}

/** The shortcut the server gave, only when it is a path of this app. */
export function valorDoAtalho(atalho: string | null | undefined): string | null {
  return atalho ? rotaSegura(atalho) : null;
}

export function horaDeLeitura(instante: Date): string {
  return new Intl.DateTimeFormat("pt-BR", {
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hour12: false,
  }).format(instante);
}
