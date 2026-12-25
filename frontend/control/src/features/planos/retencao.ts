import { chamar } from "../../api";
import { ErroDeApi, executar, type Resultado } from "../organizacoes/api";

export interface RetencaoDoPlano {
  /** null = the plan follows the global hot period. */
  quenteMeses: number | null;
  quenteEfetivoMeses: number;
}

export interface RetencaoDaOrganizacao {
  global: {
    quenteMeses: number;
    financeiroMeses: number;
    vendasMeses: number;
    auditoriaMeses: number;
  };
  planoNome: string | null;
  quenteDoPlanoMeses: number | null;
  quenteEfetivoMeses: number;
  exclusaoDefinitivaLigada: boolean;
}

async function ler<T>(caminho: string): Promise<T> {
  const resposta = await chamar(caminho);
  if (!resposta.ok) {
    throw new ErroDeApi(resposta.status);
  }

  return (await resposta.json()) as T;
}

export const lerRetencaoDoPlano = (id: string) => ler<RetencaoDoPlano>(`/control/api/planos/${id}/retencao`);
export const lerRetencaoDaOrganizacao = (id: string) =>
  ler<RetencaoDaOrganizacao>(`/control/api/organizacoes/${id}/retencao`);

export const definirRetencaoDoPlano = (
  id: string,
  quenteMeses: number | null,
  motivo: string,
): Promise<Resultado<RetencaoDoPlano>> =>
  executar<RetencaoDoPlano>("PUT", `/control/api/planos/${id}/retencao`, { quenteMeses, motivo });
