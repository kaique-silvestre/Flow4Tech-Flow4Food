import type { RegistroDaAuditoria } from "./auditoriaApi";

const TIPOS: Record<string, string> = {
  administrador: "Administrador",
  seguranca: "Segurança",
  organizacao: "Organização",
  assinatura: "Assinatura",
  plano: "Plano",
  flag: "Funcionalidade",
  comunicado: "Comunicado",
  config: "Configuração",
  exportacao: "Exportação",
  arquivo: "Arquivo",
  impersonacao: "Impersonação",
};

const ACOES: Record<string, string> = {
  "arquivo:restauracao-pedir": "Pediu a restauração de um mês arquivado",
  "administrador:entrar": "Entrou na Control Tower",
  "administrador:login-falhar": "Tentativa de entrada recusada",
  "administrador:sair": "Saiu da Control Tower",
  "administrador:trocar-senha": "Trocou a própria senha",
  "administrador:criar-super": "Criou o super administrador",
  "administrador:refresh-reutilizado": "Sessão encerrada: renovação reaproveitada",
};

/** The type chip says a word; a type nobody named yet shows its own key, capitalized. */
export function nomeDoTipo(tipo: string): string {
  return TIPOS[tipo] ?? tipo.charAt(0).toUpperCase() + tipo.slice(1);
}

/** What happened, in words; an action nobody described yet shows its stable name. */
export function descricaoDaAcao(registro: Pick<RegistroDaAuditoria, "acao">): string {
  return ACOES[registro.acao] ?? registro.acao;
}

const VIOLACOES: Record<string, string> = {
  alterado: "O conteúdo do registro não confere com o hash gravado.",
  removido: "Falta um número na sequência: um registro foi removido.",
  religado: "O encadeamento com o registro anterior não confere.",
};

export function descricaoDaViolacao(tipo: string | null | undefined): string {
  return (tipo ? VIOLACOES[tipo] : undefined) ?? "A cadeia não confere.";
}

const dataHora = new Intl.DateTimeFormat("pt-BR", {
  day: "2-digit",
  month: "2-digit",
  hour: "2-digit",
  minute: "2-digit",
});
const hora = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" });

export const formatarQuando = (iso: string) => dataHora.format(new Date(iso)).replace(",", "");
export const formatarHora = (iso: string) => hora.format(new Date(iso));
