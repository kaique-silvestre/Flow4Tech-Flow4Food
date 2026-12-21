// The plan catalog of the Control Tower (F4-0285): the HTTP contract of /control/api/planos and of the plan of an organization. Numbers are plain numbers (the generated schema allows strings for them).
import { chamar } from "../../api";
import { ErroDeApi, executar, type Resumo } from "../organizacoes/api";

export interface Plano {
  id: string;
  nome: string;
  /** Integer cents of `moeda`; null = no price (the pilot). */
  precoMensalEmCentavos: number | null;
  moeda: string;
  /** null = no limit. */
  limiteUsuarios: number | null;
  limiteUnidades: number | null;
  /** false = archived: no longer offered, the organizations on it stay on it. */
  ativo: boolean;
  organizacoes: number;
  maiorUsoDeUsuarios: number;
  maiorUsoDeUnidades: number;
}

export interface DadosDoPlano {
  nome: string;
  precoMensalEmCentavos: number | null;
  limiteUsuarios: number | null;
  limiteUnidades: number | null;
  ativo: boolean;
  motivo: string;
}

const BASE = "/control/api/planos";

export async function listar(): Promise<Plano[]> {
  const resposta = await chamar(BASE);
  if (!resposta.ok) {
    throw new ErroDeApi(resposta.status);
  }

  return (await resposta.json()) as Plano[];
}

export const criar = (corpo: DadosDoPlano) => executar<Plano>("POST", BASE, corpo);

export const editar = (id: string, corpo: DadosDoPlano) => executar<Plano>("PUT", `${BASE}/${id}`, corpo);

export const trocarPlano = (organizacaoId: string, planoId: string, motivo: string) =>
  executar<Resumo>("PUT", `/control/api/organizacoes/${organizacaoId}/plano`, { planoId, motivo });
