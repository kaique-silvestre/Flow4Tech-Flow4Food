// The Operation panel and the emergency buttons (F4-0281): /control/api/operacao/... on the control session.
import { chamar } from "../../api";

export type SituacaoDaRotina =
  | "em-dia"
  | "atrasada"
  | "com-falhas"
  | "integra"
  | "violada"
  | "parcial"
  | "sem-verificacao";

export interface Fila {
  organizacaoId: string;
  nome: string;
  pendentes: number;
  falhas: number;
  maisAntigaEm: string | null;
}

export interface Rotina {
  chave: string;
  nome: string;
  situacao: SituacaoDaRotina;
  detalhe: string;
}

interface Violacao {
  organizacaoId: string;
  nome: string;
  sequencia: number;
  tipo: string | null;
  verificadoEm: string;
}

export interface Painel {
  pendentes: number;
  falhas: number;
  maisAntigaEm: string | null;
  situacaoDaFila: SituacaoDaRotina;
  filas: Fila[];
  rotinas: Rotina[];
  auditoria: { situacao: SituacaoDaRotina; verificadas: number; semVerificacao: number; violacoes: Violacao[] };
  impersonacao: { desligada: boolean; motivo: string | null; em: string | null; por: string | null };
}

export async function lerPainel(): Promise<Painel> {
  const resposta = await chamar("/control/api/operacao/painel");
  if (!resposta.ok) {
    throw new Error(`control ${resposta.status}`);
  }

  return (await resposta.json()) as Painel;
}

export interface ResultadoDaEmergencia {
  organizacoes: number;
  sessoes: number;
  falhas: number;
  roteiro: string[] | null;
}

export type Resposta<T> =
  | { tipo: "ok"; valor: T }
  | { tipo: "invalida" }
  | { tipo: "nao-encontrada" }
  | { tipo: "erro" };

async function enviar<T>(metodo: "POST" | "PUT", caminho: string, corpo: unknown): Promise<Resposta<T>> {
  try {
    const resposta = await chamar(`/control/api/operacao/emergencia/${caminho}`, {
      method: metodo,
      body: JSON.stringify(corpo),
    });
    if (resposta.ok) {
      return { tipo: "ok", valor: (await resposta.json()) as T };
    }

    return resposta.status === 400
      ? { tipo: "invalida" }
      : resposta.status === 404
        ? { tipo: "nao-encontrada" }
        : { tipo: "erro" };
  } catch {
    return { tipo: "erro" };
  }
}

interface Comum {
  motivo: string;
  confirmacao: string;
}

const corpo = (c: Comum): Comum => ({ motivo: c.motivo, confirmacao: c.confirmacao });

export const revogarOrganizacao = (c: Comum & { organizacao: string }) =>
  enviar<ResultadoDaEmergencia>("POST", `organizacoes/${encodeURIComponent(c.organizacao)}/revogar-sessoes`, corpo(c));

export const revogarUsuario = (c: Comum & { organizacao: string; conta: string }) =>
  enviar<ResultadoDaEmergencia>(
    "POST",
    `organizacoes/${encodeURIComponent(c.organizacao)}/contas/${encodeURIComponent(c.conta)}/revogar-sessoes`,
    corpo(c),
  );

export const revogarTodas = (c: Comum) => enviar<ResultadoDaEmergencia>("POST", "revogar-todas", c);

export const revogarAdministradores = (c: Comum) => enviar<ResultadoDaEmergencia>("POST", "revogar-administradores", c);

export const suspenderOrganizacao = (c: Comum & { organizacao: string }) =>
  enviar<ResultadoDaEmergencia>("POST", `organizacoes/${encodeURIComponent(c.organizacao)}/suspender`, corpo(c));

export const rotacionarSegredos = (c: Comum) => enviar<ResultadoDaEmergencia>("POST", "rotacionar-segredos", c);

export const definirImpersonacao = (c: Comum & { desligada: boolean }) =>
  enviar<Painel["impersonacao"]>("PUT", "impersonacao", c);
