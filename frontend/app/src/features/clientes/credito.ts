import { formatBRL, type Tone } from "@flow4tech/design-system";
import { SEM_PERMISSAO } from "./logica";

/**
 * Store credit and vouchers (ADR-021) as the screen reads them. The server keeps the balances and decides every action; these rules only word what it answers and spare a round trip for what it would
 * refuse anyway. Amounts are integer cents.
 */

/** The server's typo guard for a limit, a settlement and a voucher (RegrasDeCredito.ValorMaximoCentavos). */
const MAXIMO_CENTAVOS = 100_000_000;
const ACIMA_DO_MAXIMO = `O máximo é ${formatBRL(MAXIMO_CENTAVOS)}.`;

/** Factory methods that spend a balance of the customer: a debt is never settled with them. */
const METODOS_DE_SALDO = ["conta-credito", "vale"];

interface Saldos {
  limiteCentavos: number;
  dividaCentavos: number;
}

export function situacaoDoFiado({ limiteCentavos, dividaCentavos }: Saldos): { tom: Tone; texto: string } {
  if (dividaCentavos > limiteCentavos) {
    return { tom: "warning", texto: "Acima do limite" };
  }

  if (dividaCentavos > 0) {
    return { tom: "warning", texto: "Em aberto" };
  }

  return limiteCentavos > 0 ? { tom: "success", texto: "Em dia" } : { tom: "neutral", texto: "Sem limite" };
}

/** A customer who never had a limit, a debt or a change is one who pays on the spot. */
export function contaEmUso(conta: Saldos & { lancamentos: readonly unknown[] }): boolean {
  return conta.limiteCentavos > 0 || conta.dividaCentavos > 0 || conta.lancamentos.length > 0;
}

export function totaisDoFiado(contas: readonly Saldos[]) {
  return {
    abertoCentavos: contas.reduce((soma, c) => soma + c.dividaCentavos, 0),
    devedores: contas.filter((c) => c.dividaCentavos > 0).length,
    limiteCentavos: contas.reduce((soma, c) => soma + c.limiteCentavos, 0),
    comLimite: contas.filter((c) => c.limiteCentavos > 0).length,
  };
}

/** The server answers at most this many changes of an account (GestaoDeFiado.LimiteDoExtrato). */
export const LIMITE_DO_EXTRATO = 100;

const LANCAMENTOS: Record<string, string> = {
  venda: "Venda fiada",
  recebimento: "Pagamento recebido",
  estorno: "Estorno de venda",
};

const instante = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });

/** One change of a debt as the statement reads it: the sign is the server's (a sale adds, a receipt and a refund take away). */
export function linhaDoExtrato(l: {
  tipo: string;
  valorCentavos: number | string;
  dividaAposCentavos: number | string;
  metodoNome: string | null;
  registradoEm: string;
}) {
  const valor = Number(l.valorCentavos);
  return {
    titulo: LANCAMENTOS[l.tipo] ?? "Lançamento",
    valor: `${valor < 0 ? "−" : ""}${formatBRL(Math.abs(valor))}`,
    detalhe: [
      instante.format(new Date(l.registradoEm)),
      l.metodoNome,
      `em aberto depois: ${formatBRL(Number(l.dividaAposCentavos))}`,
    ]
      .filter(Boolean)
      .join(" · "),
  };
}

const semAcento = (texto: string) =>
  texto
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase();

/** The list of accounts comes whole, so its search stays on the device. */
export function filtrarPorNome<T extends { nome: string }>(itens: readonly T[], busca: string): T[] {
  const procurado = semAcento(busca.trim());
  return itens.filter((i) => semAcento(i.nome).includes(procurado));
}

export function metodosParaQuitar<T extends { chave: string | null; ativo: boolean; ordem: number | string }>(
  metodos: readonly T[],
): T[] {
  return metodos
    .filter((m) => m.ativo && !METODOS_DE_SALDO.includes(m.chave ?? ""))
    .sort((a, b) => Number(a.ordem) - Number(b.ordem));
}

export function erroDoRecebimento(digitos: string, dividaCentavos: number): string | null {
  const valor = Number(digitos);
  if (valor < 1) {
    return "Informe o valor.";
  }

  return valor > dividaCentavos ? `O valor passa do que está em aberto (${formatBRL(dividaCentavos)}).` : null;
}

/** Zero is a limit (it blocks new sales), but not a way to start selling on credit. */
export function erroDoLimite(digitos: string, liberando: boolean): string | null {
  if (digitos === "") {
    return "Informe o limite.";
  }

  const valor = Number(digitos);
  if (liberando && valor === 0) {
    return "Informe um limite maior que zero.";
  }

  return valor > MAXIMO_CENTAVOS ? ACIMA_DO_MAXIMO : null;
}

/** What both kinds of balance word the same way: a refusal by right never says why, anything unknown asks to try again. */
function mensagem(status: number, codigo: string | undefined, textos: Record<string, string>): string {
  if (status === 403) {
    return SEM_PERMISSAO;
  }

  if (codigo === "cliente-nao-encontrado") {
    return "Cliente não encontrado.";
  }

  return textos[codigo ?? ""] ?? "Não foi possível concluir. Tente de novo.";
}

export const mensagemDoFiado = (status: number, codigo: string | undefined) =>
  mensagem(status, codigo, {
    invalido: "Confira o valor informado.",
    "excede-divida": "O valor passa do que está em aberto. Confira o saldo.",
    "caixa-fechado": "Não há turno de caixa aberto. Abra o caixa para receber.",
    "metodo-inativo": "Esta forma de pagamento foi desativada. Escolha outra.",
    "metodo-invalido": "Esta forma de pagamento não quita fiado. Escolha outra.",
    "cliente-indisponivel": "Sem consentimento vigente, o limite deste cliente não pode aumentar.",
    "id-em-uso": "Um recebimento anterior deste envio já foi gravado. Confira o saldo antes de registrar outro.",
  });

export const mensagemDoVoucher = (status: number, codigo: string | undefined) =>
  mensagem(status, codigo, {
    invalido: "Confira o valor, a validade e o motivo.",
    "validade-passada": "A validade não pode ser anterior a hoje.",
    "cliente-indisponivel": "Sem consentimento vigente, o cliente não recebe voucher.",
    "id-em-uso": "Um voucher deste envio já foi emitido. Confira a lista antes de emitir outro.",
  });

interface SaldoDoVoucher {
  emitidoCentavos: number | string;
  saldoCentavos: number | string;
  vencido: boolean;
}

export function situacaoDoVoucher(v: SaldoDoVoucher): { tom: Tone; texto: string } {
  if (Number(v.saldoCentavos) === 0) {
    return { tom: "neutral", texto: "Usado" };
  }

  if (v.vencido) {
    return { tom: "alert", texto: "Vencido" };
  }

  return {
    tom: "success",
    texto: Number(v.saldoCentavos) < Number(v.emitidoCentavos) ? "Usado em parte" : "Disponível",
  };
}

export function saldoParaUsar(vouchers: readonly SaldoDoVoucher[]): number {
  return vouchers.reduce((soma, v) => soma + (v.vencido ? 0 : Number(v.saldoCentavos)), 0);
}

/** The last day of use is a calendar day ("2026-12-01"), not an instant. */
export function diaDoVoucher(validade: string | null): string {
  return validade ? validade.split("-").reverse().join("/") : "Sem validade";
}

export function erroDoVoucher(digitos: string, motivo: string): { valor?: string; motivo?: string } {
  const valor = Number(digitos);
  return {
    ...(valor < 1 ? { valor: "Informe o valor." } : valor > MAXIMO_CENTAVOS ? { valor: ACIMA_DO_MAXIMO } : {}),
    ...(motivo.trim() ? {} : { motivo: "Diga o motivo." }),
  };
}
