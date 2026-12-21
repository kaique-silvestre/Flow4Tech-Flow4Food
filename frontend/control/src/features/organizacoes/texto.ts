import type { Tone } from "@flow4tech/design-system";
import type { Situacao } from "./api";

export const SITUACOES: Record<Situacao, { nome: string; tom: Tone }> = {
  ativa: { nome: "Ativa", tom: "success" },
  suspensa: { nome: "Suspensa", tom: "warning" },
  encerrada: { nome: "Encerrada", tom: "neutral" },
};

const ACOES: Record<string, string> = {
  "organizacao:criar": "Criou a organização",
  "organizacao:editar": "Editou os dados da organização",
  "organizacao:suspender": "Suspendeu a organização",
  "organizacao:reativar": "Reativou a organização",
  "organizacao:encerrar": "Encerrou a organização",
  "organizacao:definir-limite-de-unidades": "Alterou o limite de unidades",
  "organizacao:criar-unidade": "Criou uma unidade em nome da organização",
  "organizacao:trocar-plano": "Trocou o plano",
  "usuario-organizacao:criar": "Criou um usuário",
  "usuario-organizacao:renomear": "Mudou o nome de um usuário",
  "usuario-organizacao:redefinir-acesso": "Redefiniu o acesso de um usuário",
  "usuario-organizacao:desativar": "Desativou um usuário",
  "usuario-organizacao:definir-dono": "Mudou quem é dono",
  "usuario-organizacao:atribuir-perfil": "Deu um perfil a um usuário",
  "usuario-organizacao:remover-perfil": "Tirou um perfil de um usuário",
  "perfil-organizacao:aplicar-modelo": "Criou um perfil a partir de um modelo",
};

/** "2 de 5", or "2 (sem limite)": what is used against a limit that may not exist. */
export const usoDoLimite = (usado: number, limite: number | null) =>
  limite === null ? `${usado} (sem limite)` : `${usado} de ${limite}`;

export const nomeDaAcao = (acao: string) => ACOES[acao] ?? acao;

export function dataHora(iso: string | null): string {
  return iso === null ? "—" : new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" });
}

export function data(iso: string): string {
  return new Date(iso).toLocaleDateString("pt-BR");
}

/** "hoje", "há 3 dias": the last access in words, with the exact moment on hover. */
export function haQuanto(iso: string | null, agora: number = Date.now()): string {
  if (iso === null) {
    return "nunca";
  }

  const dias = Math.floor((agora - Date.parse(iso)) / 86_400_000);
  if (dias <= 0) {
    return "hoje";
  }

  return dias === 1 ? "ontem" : `há ${dias} dias`;
}

export function iniciais(nome: string): string {
  return nome
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((p) => p.charAt(0).toLocaleUpperCase("pt-BR"))
    .join("");
}

/** The words for a refusal of the server, by its stable code. */
export function mensagemDaRecusa(codigo: string, usadas?: number | null, limite?: number | null): string {
  switch (codigo) {
    case "limite-de-unidades":
      return `Limite de unidades atingido: a organização usa ${usadas ?? "?"} de ${limite ?? "?"}. Aumente o limite primeiro.`;
    case "limite-abaixo-do-uso":
      return "O limite não pode ficar abaixo das unidades que a organização já usa.";
    case "limite-de-usuarios":
      return "Limite de usuários do plano atingido: aumente o limite do plano ou troque a organização de plano.";
    case "limite-de-usuarios-abaixo-do-uso":
      return `O limite de usuários não pode ficar abaixo do uso: ${usadas ?? "?"} usuários ativos${limite === null || limite === undefined ? "" : ` (limite pedido: ${limite})`}.`;
    case "limite-de-unidades-abaixo-do-uso":
      return `O limite de unidades não pode ficar abaixo do uso: ${usadas ?? "?"} unidades${limite === null || limite === undefined ? "" : ` (limite pedido: ${limite})`}.`;
    case "plano-inexistente":
      return "Este plano não existe mais.";
    case "plano-arquivado":
      return "Este plano foi arquivado e não é mais oferecido.";
    case "nome-em-uso":
      return "Já existe um item com este nome.";
    case "organizacao-encerrada":
      return "A organização está encerrada: este ato não vale mais para ela.";
    case "confirmacao-diferente":
      return "O nome digitado não confere com o da organização.";
    case "chave-ja-usada":
      return "Esta tentativa já foi usada com outros dados. Feche e comece de novo.";
    case "dono-recusado":
      return "A organização foi criada, mas o dono não pôde ser: o e-mail já é usado em outra organização?";
    case "usuario-em-uso":
      return "Este nome de usuário já existe na organização.";
    case "ultimo-dono":
      return "A organização precisa de pelo menos um dono ativo: nomeie outro dono antes.";
    case "conta-com-email":
      return "Quem tem e-mail recupera o acesso pelo e-mail: não há credencial para gerar.";
    case "conta-inativa":
      return "A conta está desativada.";
    case "dono-precisa-de-email":
      return "Só quem entra com e-mail pode ser dono.";
    case "perfil-inativo":
      return "Este perfil está desativado e não pode ser dado a ninguém.";
    case "dono-intocavel":
      return "O dono nunca recebe um perfil com negação: ele precisa continuar com acesso.";
    default:
      return "A plataforma recusou o ato.";
  }
}
