// The organizations of the Control Tower (F4-0277): the HTTP contract of /control/api/organizacoes and the answers a screen reads. Numbers are plain numbers (the generated schema allows strings for them).
import { chamar } from "../../api";

/** The five states of the subscription (F4-0286). */
export type Situacao = "em_teste" | "ativa" | "suspensa" | "bloqueada" | "encerrada";

export interface Resumo {
  id: string;
  nome: string;
  documento: string | null;
  contatoEmail: string | null;
  contatoTelefone: string | null;
  situacao: Situacao;
  suspensaEm: string | null;
  suspensaoMotivo: string | null;
  encerradaEm: string | null;
  unidades: number;
  /** The own limit, else the plan's, else the default; null = no limit. */
  limiteDeUnidades: number | null;
  limiteProprio: number | null;
  usuarios: number;
  /** The plan's limit of active accounts; null = no limit (or no plan). */
  limiteDeUsuarios: number | null;
  planoId: string | null;
  planoNome: string | null;
  ultimoAcesso: string | null;
  donoNome: string | null;
  donoEmail: string | null;
  criadaEm: string;
}

export interface Pagina {
  itens: Resumo[];
  total: number;
  pagina: number;
  tamanho: number;
  contagens: Record<string, number>;
}

interface UnidadeDaFicha {
  id: string;
  nome: string;
}

interface UsuarioDaFicha {
  id: string;
  nome: string;
  email: string | null;
  usuario: string | null;
  dono: boolean;
  ativo: boolean;
  perfis: string[];
  ultimoAcesso: string | null;
}

interface Evento {
  em: string;
  por: string;
  acao: string;
  motivo: string | null;
}

export interface Ficha {
  resumo: Resumo;
  unidades: UnidadeDaFicha[];
  usuarios: UsuarioDaFicha[];
  historico: Evento[];
}

export interface Criada {
  organizacaoId: string;
  unidadeId: string | null;
  donoId: string | null;
  credencialTemporaria: string | null;
  jaExistia: boolean;
}

/** A business refusal (409): the code is stable, the numbers are what the server found. */
export interface Recusa {
  codigo: string;
  usadas?: number | null;
  limite?: number | null;
  divergencias?: string[] | null;
}

export type Resultado<T> =
  | { tipo: "ok"; valor: T }
  | { tipo: "recusada"; recusa: Recusa }
  | { tipo: "invalida" }
  | { tipo: "nao-encontrada" }
  | { tipo: "sem-permissao" }
  | { tipo: "indisponivel" }
  | { tipo: "erro" };

/** A read that failed: the status tells the screen what to say (404 not found or outside the scope, 503 no operator credential). */
export class ErroDeApi extends Error {
  readonly status: number;

  constructor(status: number) {
    super(`control ${status}`);
    this.status = status;
  }
}

const BASE = "/control/api/organizacoes";

export interface FiltroDaLista {
  busca: string;
  /** `em-atraso` is not a state: the active ones past their due date. */
  situacao: "todas" | Situacao | "em-atraso";
  pagina: number;
}

export async function listar(filtro: FiltroDaLista): Promise<Pagina> {
  const consulta = new URLSearchParams({ pagina: String(filtro.pagina), tamanho: "25", situacao: filtro.situacao });
  if (filtro.busca.trim() !== "") {
    consulta.set("busca", filtro.busca.trim());
  }

  const resposta = await chamar(`${BASE}?${consulta.toString()}`);
  if (!resposta.ok) {
    throw new ErroDeApi(resposta.status);
  }

  return (await resposta.json()) as Pagina;
}

export async function obter(id: string): Promise<Ficha> {
  const resposta = await chamar(`${BASE}/${encodeURIComponent(id)}`);
  if (!resposta.ok) {
    throw new ErroDeApi(resposta.status);
  }

  return (await resposta.json()) as Ficha;
}

export async function executar<T>(metodo: "POST" | "PUT", caminho: string, corpo: unknown): Promise<Resultado<T>> {
  let resposta: Response;
  try {
    resposta = await chamar(caminho, { method: metodo, body: JSON.stringify(corpo) });
  } catch {
    return { tipo: "erro" };
  }

  if (resposta.ok) {
    // 204: an act with nothing to answer.
    const texto = await resposta.text();
    return { tipo: "ok", valor: (texto === "" ? undefined : JSON.parse(texto)) as T };
  }

  switch (resposta.status) {
    case 400:
      return { tipo: "invalida" };
    case 403:
      return { tipo: "sem-permissao" };
    case 404:
      return { tipo: "nao-encontrada" };
    case 409:
      return { tipo: "recusada", recusa: (await resposta.json().catch(() => ({ codigo: "recusada" }))) as Recusa };
    case 503:
      return { tipo: "indisponivel" };
    default:
      return { tipo: "erro" };
  }
}

export interface NovaOrganizacao {
  chave: string;
  nome: string;
  primeiraUnidade: string;
  donoEmail: string;
  donoNome: string;
}

/** The same key again answers with the same organization and no credential: a double click or a retry never makes two. */
export const criar = (corpo: NovaOrganizacao) => executar<Criada>("POST", BASE, corpo);

export interface DadosEditados {
  nome: string;
  documento: string;
  contatoEmail: string;
  contatoTelefone: string;
  motivo: string;
}

export const editar = (id: string, corpo: DadosEditados) => executar<Resumo>("PUT", `${BASE}/${id}`, corpo);

export const suspender = (id: string, motivo: string) =>
  executar<Resumo>("POST", `${BASE}/${id}/suspender`, { motivo });

export const reativar = (id: string, motivo: string) => executar<Resumo>("POST", `${BASE}/${id}/reativar`, { motivo });

export const encerrar = (id: string, motivo: string, confirmacao: string) =>
  executar<Resumo>("POST", `${BASE}/${id}/encerrar`, { motivo, confirmacao });

export const criarUnidade = (id: string, nome: string, motivo: string) =>
  executar<{ unidadeId: string; usadas: number; limite: number }>("POST", `${BASE}/${id}/unidades`, { nome, motivo });

/** The support asks an archived month back (`AAAA-MM`, F4-0319). 204 both for a new request and for one already asked or done; there is no read of the state. */
export const pedirRestauracao = (id: string, mes: string, motivo: string) =>
  executar<void>("POST", `${BASE}/${id}/arquivos/restauracoes`, { mes, motivo });

/** `limite` null: back to the default of the platform. */
export const definirLimite = (id: string, limite: number | null, motivo: string) =>
  executar<Resumo>("PUT", `${BASE}/${id}/limite-de-unidades`, { limite, motivo });
