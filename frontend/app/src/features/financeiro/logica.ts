import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";

export type Conta = components["schemas"]["ContaAPagarDto"];

/** A date without time (yyyy-mm-dd) as dd/mm/aaaa, untouched by the time zone. */
export const dia = (iso: string) => iso.split("-").reverse().join("/");

/** Today as yyyy-mm-dd on the clock of the person (the server decides with the one of the unit). */
export function hojeIso(agora: Date = new Date()): string {
  const mes = String(agora.getMonth() + 1).padStart(2, "0");
  const diaDoMes = String(agora.getDate()).padStart(2, "0");
  return `${agora.getFullYear()}-${mes}-${diaDoMes}`;
}

const MS_POR_DIA = 86_400_000;

/** Whole days from `de` to `ate` (both yyyy-mm-dd); negative when `ate` is before. */
export function diasEntre(de: string, ate: string): number {
  return Math.round((Date.parse(`${ate}T00:00:00Z`) - Date.parse(`${de}T00:00:00Z`)) / MS_POR_DIA);
}

export type Tom = "success" | "warning" | "alert" | "neutral";

/** What a bill says about itself in one badge: the word carries the meaning, the tone only helps. */
export function situacaoDaConta(
  conta: Pick<Conta, "situacao" | "pagoCentavos" | "venceEm">,
  hoje: string,
): { tom: Tom; texto: string } {
  if (conta.situacao === "cancelada") {
    return { tom: "neutral", texto: "Cancelada" };
  }

  if (conta.situacao === "paga") {
    return { tom: "success", texto: "Paga" };
  }

  const emParte = Number(conta.pagoCentavos) > 0 ? " (em parte)" : "";
  const dias = diasEntre(hoje, conta.venceEm);
  if (dias < 0) {
    return { tom: "alert", texto: `Vencida há ${-dias} ${dias === -1 ? "dia" : "dias"}${emParte}` };
  }

  if (dias === 0) {
    return { tom: "warning", texto: `Vence hoje${emParte}` };
  }

  return { tom: dias <= 7 ? "warning" : "neutral", texto: `Vence em ${dias} ${dias === 1 ? "dia" : "dias"}${emParte}` };
}

/** A bill still owing money. */
export const emAberto = (conta: Conta) => conta.situacao !== "paga" && conta.situacao !== "cancelada";

export const SITUACOES = [
  ["todas", "Todas"],
  ["aberta", "A vencer"],
  ["atrasada", "Atrasadas"],
  ["paga", "Pagas"],
  ["cancelada", "Canceladas"],
] as const;

export type FiltroDeSituacao = (typeof SITUACOES)[number][0];

export const METODOS: readonly (readonly [string, string])[] = [
  ["pix", "Pix"],
  ["transferencia", "Transferência"],
  ["boleto", "Boleto"],
  ["dinheiro", "Dinheiro"],
  ["cartao", "Cartão"],
  ["debito-automatico", "Débito automático"],
  ["outro", "Outro"],
];

export const nomeDoMetodo = (metodo: string) => METODOS.find(([chave]) => chave === metodo)?.[1] ?? metodo;

export type Repeticao = "uma" | "parcelas" | "mensal";

/** The most the server takes: a split in 2 to 60, a monthly repeat in 2 to 24. */
export const LIMITES = { parcelas: [2, 60], meses: [2, 24] } as const;

/** What one installment costs: the total split in cents, the first ones carrying the leftover cents (as the server does). */
export function parcelasDe(totalCentavos: number, quantas: number): number[] {
  const base = Math.floor(totalCentavos / quantas);
  const resto = totalCentavos - base * quantas;
  return Array.from({ length: quantas }, (_, i) => base + (i < resto ? 1 : 0));
}

export interface DadosDaNovaConta {
  descricao: string;
  categoriaId: string;
  valor: string;
  venceEm: string;
  repeticao: Repeticao;
  quantas: string;
}

/** Why the form cannot be sent, or the body to send. */
export function corpoDaNovaConta(d: DadosDaNovaConta):
  | string
  | {
      categoriaId: string;
      valorCentavos: number;
      venceEm: string;
      descricao: string | null;
      parcelas?: number;
      repetirMensalmente?: number;
    } {
  const centavos = Number(d.valor);
  if (!d.categoriaId) {
    return "Escolha a categoria.";
  }

  if (!Number.isFinite(centavos) || centavos < 1) {
    return "Informe um valor maior que zero.";
  }

  if (!d.venceEm) {
    return "Informe o vencimento.";
  }

  const corpo = {
    categoriaId: d.categoriaId,
    valorCentavos: centavos,
    venceEm: d.venceEm,
    descricao: d.descricao.trim() || null,
  };
  if (d.repeticao === "uma") {
    return corpo;
  }

  const [minimo, maximo] = d.repeticao === "parcelas" ? LIMITES.parcelas : LIMITES.meses;
  const n = Number(d.quantas);
  if (!Number.isInteger(n) || n < minimo || n > maximo) {
    return `Informe de ${minimo} a ${maximo} ${d.repeticao === "parcelas" ? "parcelas" : "meses"}.`;
  }

  if (d.repeticao === "parcelas" && centavos < n) {
    return "O valor total não cobre uma parcela de R$ 0,01 em cada.";
  }

  return d.repeticao === "parcelas" ? { ...corpo, parcelas: n } : { ...corpo, repetirMensalmente: n };
}

/** The line under the form that says what will be created. */
export function resumoDaRepeticao(d: DadosDaNovaConta): string | null {
  const centavos = Number(d.valor);
  const n = Number(d.quantas);
  if (d.repeticao === "uma" || !Number.isInteger(n) || !(centavos > 0)) {
    return null;
  }

  // Half typed ("" or 1) says nothing yet.
  const [minimo, maximo] = d.repeticao === "parcelas" ? LIMITES.parcelas : LIMITES.meses;
  if (n < minimo || n > maximo) {
    return null;
  }

  if (d.repeticao === "mensal") {
    return `${n} contas de ${formatBRL(centavos)}, uma por mês, a partir do vencimento.`;
  }

  if (centavos < n) {
    return null;
  }

  const [primeira, ultima] = [parcelasDe(centavos, n)[0] as number, parcelasDe(centavos, n)[n - 1] as number];
  return primeira === ultima
    ? `${n} parcelas de ${formatBRL(primeira)}, uma por mês, a partir do vencimento.`
    : `${n} parcelas de ${formatBRL(primeira)} (a última de ${formatBRL(ultima)}), uma por mês.`;
}

export const MENSAGENS: Record<string, string> = {
  invalido: "Confira os campos: valor maior que zero, vencimento e o que a regra aceita.",
  "versao-desatualizada": "Outra pessoa mudou esta conta. Feche e abra de novo.",
  "acima-do-saldo": "O valor passa do que falta pagar.",
  "conta-encerrada": "Esta conta já foi paga ou cancelada. Feche e abra de novo.",
  "tem-pagamento": "Esta conta tem pagamento: estorne o pagamento antes.",
  "ja-estornado": "Este pagamento já foi estornado.",
  "anexos-demais": "A conta já tem 5 anexos.",
  "nome-em-uso": "Já existe uma categoria com este nome.",
  "categoria-em-uso": "Esta categoria tem contas ou orçamento: desative em vez de apagar.",
  "nao-encontrado": "Não encontramos a conta. Feche e abra de novo.",
  "conta-inativa": "Esta conta financeira está desativada.",
  "nao-aberta": "Algum recebível já foi baixado ou cancelado. Feche e abra de novo.",
  "saldo-insuficiente": "A conta não tem saldo para essa saída.",
};

/** The size the server accepts for an attachment. */
export const MAXIMO_DO_ANEXO = 512 * 1024;
