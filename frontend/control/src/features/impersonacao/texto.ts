import type { Modo, Recusa } from "./api";

export const NOME_DO_MODO: Record<Modo, string> = { leitura: "Somente leitura", escrita: "Leitura e escrita" };

/** The words of each refusal of the server: the screen never invents a reason of its own. */
export const mensagemDaRecusa: Record<Recusa, string> = {
  "impersonacao-desligada": "A impersonação está desligada por emergência. Ninguém entra até o super admin religar.",
  "modo-nao-permitido": "Sua política não libera escrita. Peça ao super admin ou entre em somente leitura.",
  "tempo-excedido": "A duração passa do limite da sua política.",
  "motivo-obrigatorio": "Sua política exige o motivo (ou o número do chamado).",
  "conta-inativa": "Esta pessoa está desativada: não dá para entrar como ela.",
  "super-protegido": "O super admin não tem política: ele impersona sem restrição (D15).",
  invalido: "Confira a pessoa, o modo e a duração.",
  "nao-encontrada": "Esta organização ou pessoa não está ao seu alcance.",
  "sem-permissao": "Seu perfil não pode fazer isto.",
  erro: "Não foi possível concluir. Tente de novo.",
};

export const DURACOES = [5, 10, 15, 30, 60, 120, 240] as const;
