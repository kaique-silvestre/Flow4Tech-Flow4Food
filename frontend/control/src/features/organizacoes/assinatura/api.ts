// The cycle of the subscription of an organization in the Control Tower (F4-0286): the HTTP contract of /control/api/organizacoes/{id}/assinatura.
import { chamar } from "../../../api";
import { ErroDeApi, executar, type Resultado } from "../api";

export type Estado = "em_teste" | "ativa" | "suspensa" | "bloqueada" | "encerrada";
export type Modo = "leitura" | "nenhum";

/** The five states in the order of the strip. */
export const ESTADOS: readonly Estado[] = ["em_teste", "ativa", "suspensa", "bloqueada", "encerrada"];

interface Agendamento {
  id: string;
  para: Estado;
  modo: Modo | null;
  quando: string;
  motivo: string;
  origem: "agendamento" | "cancelamento";
}

interface EventoDaAssinatura {
  em: string;
  por: string;
  acao: string;
  de: string | null;
  para: string | null;
  motivo: string | null;
}

/** What this administrator may do on their own, in days; null = no limit (the super admin). */
interface Limites {
  prorrogarTesteDias: number | null;
  cortesiaDias: number | null;
  excecaoDias: number | null;
}

export interface Assinatura {
  organizacaoId: string;
  nome: string;
  estado: Estado;
  modo: Modo | null;
  desde: string | null;
  motivo: string | null;
  testeFim: string | null;
  periodoPagoAte: string | null;
  toleranciaDias: number;
  excecaoAte: string | null;
  leituraAte: string | null;
  acesso: "total" | "leitura" | "nenhum";
  emAtraso: boolean;
  fimDaTolerancia: string | null;
  travaDeEmergencia: boolean;
  alcancaveis: Estado[];
  agendamentos: Agendamento[];
  historico: EventoDaAssinatura[];
  limites: Limites;
  podeLiberarBloqueada: boolean;
  agora: string;
}

const base = (id: string) => `/control/api/organizacoes/${encodeURIComponent(id)}/assinatura`;

export async function obterAssinatura(id: string): Promise<Assinatura> {
  const resposta = await chamar(base(id));
  if (!resposta.ok) {
    throw new ErroDeApi(resposta.status);
  }

  return (await resposta.json()) as Assinatura;
}

export type Ato =
  | { ato: "iniciar-teste"; dias: number }
  | { ato: "prorrogar-teste"; dias: number }
  | { ato: "converter" }
  | { ato: "cortesia"; dias: number }
  | { ato: "excecao"; ate: string }
  | { ato: "suspender"; modo: Modo }
  | { ato: "bloquear" }
  | { ato: "reativar"; para: "ativa" | "suspensa"; modo?: Modo }
  | { ato: "cancelar" }
  | { ato: "desfazer-cancelamento" }
  | { ato: "agendar"; para: "suspensa" | "bloqueada" | "encerrada"; modo?: Modo; quando: string }
  | { ato: "encerrar"; confirmacao: string };

export function agir(id: string, ato: Ato, motivo: string): Promise<Resultado<Assinatura>> {
  const { ato: caminho, ...campos } = ato;
  return executar<Assinatura>("POST", `${base(id)}/${caminho}`, { ...campos, motivo });
}

export const cancelarAgendamento = (id: string, agendamento: string, motivo: string) =>
  executar<Assinatura>("POST", `${base(id)}/agendamentos/${encodeURIComponent(agendamento)}/cancelar`, { motivo });
