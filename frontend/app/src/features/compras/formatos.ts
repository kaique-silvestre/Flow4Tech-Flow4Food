import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";
import { medidasDe, quantidade } from "../estoque/logica";

export type Compra = components["schemas"]["CompraDto"];
export type Fornecedor = components["schemas"]["FornecedorDto"];

export const data = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });
export const reais = (centavos: number | string | null) => (centavos === null ? null : formatBRL(Number(centavos)));
/** A date without time (yyyy-mm-dd) as dd/mm/yyyy, untouched by the time zone. */
export const dia = (iso: string) => iso.split("-").reverse().join("/");

/** An instant as the day a date field shows (yyyy-mm-dd), on the clock of the device. */
export const diaNoCampo = (instante: string | null) =>
  instante ? data.format(new Date(instante)).slice(0, 10).split("/").reverse().join("-") : "";

const SITUACOES: Record<string, string> = {
  rascunho: "Rascunho",
  aguardando: "Aguardando entrega",
  parcial: "Recebida em parte",
  recebida: "Recebida",
  cancelada: "Cancelada",
  estornada: "Estornada",
};

/** An order to the supplier (F4-0368) is a purchase with a state of its own until it arrives. */
export const nome = (c: Pick<Compra, "numero" | "pedido">) => `${c.pedido ? "Pedido" : "Compra"} #${c.numero}`;

export const situacaoDe = (c: Pick<Compra, "situacao" | "pedido" | "enviadoEm">): string | undefined =>
  c.situacao === "rascunho" && c.enviadoEm
    ? "Mudou, falta enviar de novo"
    : c.situacao === "aguardando" && c.pedido
      ? c.pedido === "confirmado"
        ? "Confirmado"
        : "Enviado"
      : SITUACOES[c.situacao];

/** When it is expected: an order has a day, the other scheduled purchases a time too. */
export const previstoDe = (c: Pick<Compra, "previstoPara" | "pedido">) => {
  const quando = c.previstoPara ? data.format(new Date(c.previstoPara)) : null;
  return c.pedido ? (quando?.slice(0, 10) ?? null) : quando;
};

export const TIPOS: Record<string, string> = { vista: "à vista", prazo: "a prazo", agendada: "agendada" };

type ProximoPedido = NonNullable<Fornecedor["proximoPedido"]>;

const NOMES_DOS_DIAS = ["domingo", "segunda", "terça", "quarta", "quinta", "sexta", "sábado"];
/** The weekday of a date without time (yyyy-mm-dd), untouched by the time zone. */
const diaDaSemana = (iso: string) => NOMES_DOS_DIAS[new Date(`${iso}T00:00:00Z`).getUTCDay()] as string;
/** "16:00" as "16h", "16:30" as "16h30". */
const hora = (hhmm: string) => `${Number(hhmm.slice(0, 2))}h${hhmm.slice(3) === "00" ? "" : hhmm.slice(3)}`;

/** Until when to order, as it is said: "Pedir até amanhã, 16h". The days come counted by the server, on the calendar of the unit. */
export function pedirAte(p: ProximoPedido): string {
  const dias = Number(p.emDias);
  const quando =
    dias === 0
      ? "hoje"
      : dias === 1
        ? "amanhã"
        : dias < 7
          ? diaDaSemana(p.pedirAte)
          : `${diaDaSemana(p.pedirAte)}, ${dia(p.pedirAte).slice(0, 5)}`;
  return `Pedir até ${quando}${p.horarioLimite ? `, ${hora(p.horarioLimite)}` : ""}`;
}

export const chegaEm = (p: ProximoPedido) => `${diaDaSemana(p.entregaEm)}, ${dia(p.entregaEm).slice(0, 5)}`;

export type ItemAPedir = components["schemas"]["ItemAPedirDto"];

/** How long the stock lasts; null when nothing was consumed lately. */
export const dura = (dias: number | string | null) =>
  dias === null
    ? null
    : Number(dias) === 0
      ? "dura menos de 1 dia"
      : `dura ${Number(dias) === 1 ? "1 dia" : `${Number(dias)} dias`}`;

/** How much to order: "3 × Fardo (72 un)" in a package, "2,5 kg" without one. */
export function sugestao({
  quantidade: quantas,
  medida,
  quantidadeNaBase,
  unidadeBase,
}: Pick<ItemAPedir, "quantidade" | "medida" | "quantidadeNaBase" | "unidadeBase">): string {
  const total = quantidade(Number(quantidadeNaBase), unidadeBase);
  return medida === null || medida === unidadeBase || medidasDe(unidadeBase).includes(medida)
    ? total
    : `${Number(quantas).toLocaleString("pt-BR")} × ${medida} (${total})`;
}

/** What an open purchase still brings of an item, and when; one past its day may have been forgotten, and it hides the need. */
export function jaPedido(c: ItemAPedir["aChegar"][number], unidadeBase: string, agora: Date): string {
  const quanto = quantidade(Number(c.quantidadeNaBase), unidadeBase);
  if (c.rascunho) {
    return `No rascunho #${c.numero}: ${quanto}`;
  }

  const previsto = c.previstoPara === null ? null : new Date(c.previstoPara);
  const quando = previsto
    ? `, ${previsto < agora ? "devia ter chegado" : "chega"} em ${data.format(previsto).slice(0, 5)}`
    : "";
  return `Já pedido: ${quanto} (#${c.numero})${quando}`;
}
