import type { components } from "@flow4tech/api-client";

type ColaboradorDto = components["schemas"]["ColaboradorDto"];
type ComissaoDto = components["schemas"]["ComissaoDto"];
type RegraDto = components["schemas"]["RegraDeComissaoDto"];

/** The roles the server knows, in the order the form lists them (prototype `EQ_F`, plus the manager and "other" the server accepts). */
export const FUNCOES = [
  ["garcom", "Garçom"],
  ["caixa", "Caixa"],
  ["cozinha", "Cozinha e bar"],
  ["gerente", "Gerente"],
  ["outro", "Outra função"],
] as const;

export const nomeDaFuncao = (funcao: string): string => FUNCOES.find(([valor]) => valor === funcao)?.[1] ?? funcao;

export interface Colaborador {
  id: string;
  nome: string;
  funcao: string;
  telefone: string | null;
  /** The person has an account: only the server links it, the form keeps it as it is. */
  usuarioId: string | null;
  /** The waiter's own percentage; null follows the rule. */
  excecao: number | null;
  ativo: boolean;
  versao: number;
  unidadeIds: readonly string[];
}

export interface Regra {
  percentual: number;
  incluirTaxaDeServico: boolean;
  abaterDescontos: boolean;
  travadaPelaOrganizacao: boolean;
}

export interface Comissao {
  vigente: Regra;
  daOrganizacao: Regra;
  excecoes: readonly { colaboradorId: string; nome: string; percentual: number; ativo: boolean }[];
}

export function paraColaborador(dto: ColaboradorDto): Colaborador {
  return {
    id: dto.id,
    nome: dto.nome,
    funcao: dto.funcao,
    telefone: dto.telefone,
    usuarioId: dto.usuarioId,
    excecao: dto.comissaoExcecaoPercentual === null ? null : Number(dto.comissaoExcecaoPercentual),
    ativo: dto.ativo,
    versao: Number(dto.versao),
    unidadeIds: dto.unidadeIds,
  };
}

const paraRegra = (dto: RegraDto): Regra => ({
  percentual: Number(dto.percentual),
  incluirTaxaDeServico: dto.incluirTaxaDeServico,
  abaterDescontos: dto.abaterDescontos,
  travadaPelaOrganizacao: dto.travadaPelaOrganizacao,
});

export function paraComissao(dto: ComissaoDto): Comissao {
  return {
    vigente: paraRegra(dto.vigente),
    daOrganizacao: paraRegra(dto.daOrganizacao),
    excecoes: dto.excecoes.map((e) => ({ ...e, percentual: Number(e.percentual) })),
  };
}

/** "6,5%": the Brazilian comma, no trailing zeros. */
export const textoDoPercentual = (valor: number): string => `${String(valor).replace(".", ",")}%`;

/** A percentage typed by a person: "6", "6,5" or "6.5", from 0 to 100 with two decimals at most (the server's rule). Undefined when it is not one. */
export function lerPercentual(texto: string): number | undefined {
  const limpo = texto.trim().replace(",", ".");
  if (!/^\d{1,3}(\.\d{1,2})?$/.test(limpo)) {
    return undefined;
  }

  const valor = Number(limpo);
  return valor <= 100 ? valor : undefined;
}

export const textoDaBase = (regra: Pick<Regra, "incluirTaxaDeServico" | "abaterDescontos">): string =>
  `sobre a venda ${regra.incluirTaxaDeServico ? "com" : "sem"} taxa de serviço${regra.abaterDescontos ? ", descontando os descontos" : ""}`;

export interface Formulario {
  nome: string;
  funcao: string;
  telefone: string;
  unidadeIds: readonly string[];
  ativo: boolean;
}

export const formularioNovo = (unidadeAtiva: string | undefined): Formulario => ({
  nome: "",
  funcao: "garcom",
  telefone: "",
  unidadeIds: unidadeAtiva ? [unidadeAtiva] : [],
  ativo: true,
});

export const formularioDo = (c: Colaborador): Formulario => ({
  nome: c.nome,
  funcao: c.funcao,
  telefone: c.telefone ?? "",
  unidadeIds: c.unidadeIds,
  ativo: c.ativo,
});

export type Erros = Partial<Record<"nome" | "unidades", string>>;

export function validar(form: Formulario): Erros {
  const erros: Erros = {};
  const nome = form.nome.trim();
  if (nome.length < 2 || nome.length > 80) {
    erros.nome = "Informe o nome, com 2 a 80 letras.";
  }

  if (form.unidadeIds.length === 0) {
    erros.unidades = "Escolha ao menos uma unidade.";
  }

  return erros;
}

/** Who the search finds: by name or role, without caring for accents or case. */
export function busca(colaboradores: readonly Colaborador[], texto: string): Colaborador[] {
  const sem = (s: string) => s.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();
  const q = sem(texto.trim());
  return colaboradores.filter((c) => q === "" || sem(`${c.nome} ${nomeDaFuncao(c.funcao)}`).includes(q));
}

export function mensagemDeErro(status: number, codigo: string | undefined): string {
  if (status === 403) {
    return "Você não tem permissão para isso.";
  }

  switch (codigo) {
    case "nome-em-uso":
      return "Já existe um colaborador com este nome.";
    case "usuario-em-uso":
      return "Este usuário já está ligado a outro colaborador.";
    case "versao-desatualizada":
      return "Este colaborador foi alterado em outro aparelho. A lista foi atualizada; confira e salve de novo.";
    case "nao-encontrado":
      return "Este colaborador não está mais disponível.";
    case "travada":
      return "A organização travou esta regra: a unidade não pode mudá-la.";
    case "sem-unidade-ativa":
      return "Escolha uma unidade para mudar a regra dela.";
    case "invalido":
      return "O servidor não aceitou os dados. Confira os campos.";
    default:
      return "Não foi possível salvar. Tente de novo.";
  }
}
