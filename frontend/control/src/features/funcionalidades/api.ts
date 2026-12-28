// Feature switches of the Control Tower (F4-0283): the HTTP contract of /control/api/funcionalidades. Plain types (the generated schema marks defaults optional).
import { chamar } from "../../api";

export interface ItemDoCatalogo {
  chave: string;
  nome: string;
  grupo: string;
  /** The state for all while no rule names the area. */
  ligadaPorPadrao: boolean;
}

export interface Regra {
  funcionalidade: string;
  organizacaoId: string | null;
  organizacaoNome: string | null;
  unidadeId: string | null;
  unidadeNome: string | null;
  ligada: boolean;
  motivo: string;
  autor: string;
  alteradaEm: string;
  /** The plan the rule aims at (F4-0287); never with an organization. */
  planoId?: string | null;
  planoNome?: string | null;
}

/** A column of the matrix: a plan of the catalog (F4-0287). */
interface PlanoDaMatriz {
  id: string;
  nome: string;
  ativo: boolean;
}

export interface Matriz {
  catalogo: ItemDoCatalogo[];
  regras: Regra[];
  podeAlterarGlobal: boolean;
  planos?: PlanoDaMatriz[];
}

/** `ligada` null removes the rule at that level (inherits); `organizacaoAlvo` and `planoAlvo` null is the rule for all organizations; `planoAlvo` = the organizations of a plan. */
export interface Alteracao {
  funcionalidade: string;
  organizacaoAlvo: string | null;
  unidadeAlvo: string | null;
  ligada: boolean | null;
  planoAlvo?: string | null;
}

export const CHAVE_DA_MATRIZ = ["control", "funcionalidades"] as const;

export async function lerMatriz(): Promise<Matriz> {
  const resposta = await chamar("/control/api/funcionalidades");
  if (!resposta.ok) {
    throw new Error(`funcionalidades ${resposta.status}`);
  }

  return (await resposta.json()) as Matriz;
}

export async function previa(alteracao: Alteracao): Promise<number> {
  const resposta = await chamar("/control/api/funcionalidades/previa", {
    method: "POST",
    body: JSON.stringify(alteracao),
  });
  if (!resposta.ok) {
    throw new Error(`previa ${resposta.status}`);
  }

  return ((await resposta.json()) as { afetadas: number }).afetadas;
}

export type ResultadoDaAlteracao =
  | { tipo: "ok"; afetadas: number }
  | { tipo: "invalida" }
  | { tipo: "escopo" }
  | { tipo: "nao-encontrada" }
  | { tipo: "sem-permissao" }
  | { tipo: "erro" };

export async function alterar(alteracao: Alteracao, motivo: string): Promise<ResultadoDaAlteracao> {
  const resposta = await chamar("/control/api/funcionalidades", {
    method: "PUT",
    body: JSON.stringify({ ...alteracao, motivo }),
  });
  if (resposta.ok) {
    return { tipo: "ok", afetadas: ((await resposta.json()) as { afetadas: number }).afetadas };
  }

  switch (resposta.status) {
    case 400:
      return { tipo: "invalida" };
    case 403:
      return { tipo: "sem-permissao" };
    case 404:
      return { tipo: "nao-encontrada" };
    case 409:
      return { tipo: "escopo" };
    default:
      return { tipo: "erro" };
  }
}

export interface OrganizacaoDaLista {
  id: string;
  nome: string;
}

export interface UnidadeDaOrganizacao {
  id: string;
  nome: string;
}

export async function listarOrganizacoes(): Promise<OrganizacaoDaLista[]> {
  const resposta = await chamar("/control/api/organizacoes?tamanho=100&situacao=todas");
  if (!resposta.ok) {
    throw new Error(`organizacoes ${resposta.status}`);
  }

  return ((await resposta.json()) as { itens: OrganizacaoDaLista[] }).itens;
}

export async function listarUnidades(organizacaoId: string): Promise<UnidadeDaOrganizacao[]> {
  const resposta = await chamar(`/control/api/organizacoes/${encodeURIComponent(organizacaoId)}`);
  if (!resposta.ok) {
    throw new Error(`organizacao ${resposta.status}`);
  }

  return ((await resposta.json()) as { unidades: UnidadeDaOrganizacao[] }).unidades;
}
