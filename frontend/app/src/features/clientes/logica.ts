import type { Tone } from "@flow4tech/design-system";

/**
 * The consent the person at the desk collects (ADR-017). The server only stores the purpose code and the version of the text the customer read: change the sentence and the version goes up.
 */
export const CONSENTIMENTO = {
  finalidade: "atendimento",
  versaoDoTexto: "1",
  texto: "Atendimento: reserva, fiado, aviso de pedido pronto e contato sobre a conta.",
} as const;

/** The same sentence under its name, as a switch shows it: "Atendimento" is the name, this is what it covers. */
export const DESCRICAO_DO_ATENDIMENTO = "Reserva, fiado, aviso de pedido pronto e contato sobre a conta.";

export interface CamposDoCliente {
  nome: string;
  telefone: string;
  email: string;
  documento: string;
}

export const CAMPOS_VAZIOS: CamposDoCliente = { nome: "", telefone: "", email: "", documento: "" };

export type ErrosDoCliente = Partial<Record<keyof CamposDoCliente, string>>;

const digitos = (texto: string) => texto.replace(/\D/g, "");

function telefoneValido(texto: string): boolean {
  let d = digitos(texto);
  if ((d.length === 12 || d.length === 13) && d.startsWith("55")) {
    d = d.slice(2);
  }

  return d.length === 10 || d.length === 11;
}

/** The same shape the server accepts (ADR-017): it only spares the round trip, the server still decides. A blank contact is absent, not invalid. */
export function validarCliente(campos: CamposDoCliente): ErrosDoCliente {
  const erros: ErrosDoCliente = {};
  const nome = campos.nome.trim();
  const email = campos.email.trim();
  const documento = campos.documento.trim();
  if (!nome) {
    erros.nome = "Informe o nome.";
  } else if (nome.length > 120) {
    erros.nome = "Use no máximo 120 caracteres.";
  }

  if (campos.telefone.trim() && !telefoneValido(campos.telefone)) {
    erros.telefone = "Use DDD e número.";
  }

  if (email && (email.length > 254 || !/^[^\s@]+@[^\s@]*\.[^\s@]*$/.test(email))) {
    erros.email = "E-mail inválido.";
  }

  if (documento && ![11, 14].includes(digitos(documento).length)) {
    erros.documento = "CPF tem 11 dígitos e CNPJ tem 14.";
  }

  return erros;
}

/** Anchored on the whole value: only an exact run of digits is rewritten. */
const MASCARAS = {
  telefone: [
    [/^55(\d{2})(\d{4,5})(\d{4})$/, "+55 ($1) $2-$3"],
    [/^(\d{2})(\d{4,5})(\d{4})$/, "($1) $2-$3"],
  ],
  documento: [
    [/^(\d{3})(\d{3})(\d{3})(\d{2})$/, "$1.$2.$3-$4"],
    [/^(\d{2})(\d{3})(\d{3})(\d{4})(\d{2})$/, "$1.$2.$3/$4-$5"],
  ],
} as const;

/**
 * How a contact is read on the screen. The server stores phone and document as digits only; what it masks ("***-**04") arrives already written and, like anything unexpected, comes back as it came.
 */
export function formatarContato(tipo: keyof typeof MASCARAS, valor: string | null): string | null {
  if (valor === null) {
    return null;
  }

  const mascara = MASCARAS[tipo].find(([formato]) => formato.test(valor));
  return mascara ? valor.replace(mascara[0], mascara[1]) : valor;
}

export function paraEnvio(campos: CamposDoCliente) {
  return {
    nome: campos.nome.trim(),
    telefone: campos.telefone.trim() || null,
    email: campos.email.trim() || null,
    documento: campos.documento.trim() || null,
  };
}

export interface Situacao {
  tom: Tone;
  texto: string;
  /** Active with the consent in force: the only customer that is edited or linked to something new. */
  vigente: boolean;
}

export function situacaoDoCliente(cliente: {
  estado: string;
  consentimento: { concedido: boolean; revogadoEm: string | null };
}): Situacao {
  if (cliente.estado !== "ativo") {
    return { tom: "neutral", texto: "Anonimizado", vigente: false };
  }

  return cliente.consentimento.concedido && cliente.consentimento.revogadoEm === null
    ? { tom: "success", texto: "Ativo", vigente: true }
    : { tom: "warning", texto: "Consentimento retirado", vigente: false };
}

/** The first letters of the first two words of a name, leaving out what is in parentheses: "Bruno (balcão)" is "B". */
export function iniciais(nome: string): string {
  return nome
    .replace(/\(.*?\)|\./g, "")
    .trim()
    .split(/\s+/)
    .slice(0, 2)
    .map((palavra) => [...palavra][0] ?? "")
    .join("");
}

const data = new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric" });

export function desde(instante: string | null): string {
  return instante ? data.format(new Date(instante)) : "";
}

export const SEM_PERMISSAO = "Você não tem permissão para isso.";
export const SEM_CONEXAO = "Sem conexão. Tente de novo.";
export const SEM_CONSENTIMENTO = "O cadastro só segue com o consentimento do cliente.";

const MENSAGENS: Record<string, string> = {
  "consentimento-obrigatorio": SEM_CONSENTIMENTO,
  invalido: "Confira os dados: nome, telefone com DDD, e-mail e documento.",
  "nao-encontrado": "Cliente não encontrado.",
  "cliente-nao-encontrado": "Cliente não encontrado.",
  anonimizado: "Este cadastro foi anonimizado e não muda mais.",
  "consentimento-revogado": "O cliente retirou o consentimento: o cadastro não muda mais.",
  "consentimento-ja-revogado": "O consentimento já tinha sido retirado.",
  "fiado-em-aberto": "Quite o fiado antes de anonimizar.",
  "cliente-indisponivel": "Este cliente não pode ser vinculado: sem consentimento vigente.",
  "versao-desatualizada": "Esta comanda foi alterada. Confira e tente de novo.",
  "comanda-nao-aberta": "A comanda não está mais aberta.",
  "nao-encontrada": "Comanda não encontrada.",
};

/** What the person reads when the server refuses. A 403 never says why. */
export function mensagemDeErro(status: number, codigo: string | undefined): string {
  if (status === 403) {
    return SEM_PERMISSAO;
  }

  return MENSAGENS[codigo ?? ""] ?? "Não foi possível concluir. Tente de novo.";
}
