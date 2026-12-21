// The manual billing of the Control Tower (F4-0287): the HTTP contract of /control/api/cobranca and of the payment and adjustment of an organization. Amounts are integer cents of `moeda`.
import { chamar } from "../../api";
import { ErroDeApi, executar } from "../organizacoes/api";

export interface LinhaDeCobranca {
  organizacaoId: string;
  nome: string;
  planoNome: string | null;
  /** The plan price; null = no price. */
  precoEmCentavos: number | null;
  /** The charge now due: the adjustment when there is one, else the price. */
  valorEmCentavos: number | null;
  vencimento: string;
  diasDeAtraso: number;
  toleranciaRestanteDias: number;
  fimDaTolerancia: string | null;
  diasParaVencer: number;
}

interface PagamentoRecente {
  id: string;
  organizacaoId: string;
  nome: string;
  valorEmCentavos: number;
  moeda: string;
  pagoEm: string;
  referencia: string;
  observacao: string | null;
  periodoDepois: string;
  por: string;
  registradoEm: string;
}

export interface Cobranca {
  mrrEmCentavos: number;
  assinaturasAtivas: number;
  aReceberEmCentavos: number;
  emAtrasoEmCentavos: number;
  suspensas: number;
  suspensasEmCentavos: number;
  moeda: string;
  atrasadas: LinhaDeCobranca[];
  proximos: LinhaDeCobranca[];
  recentes: PagamentoRecente[];
  provedor: string;
  /** The largest discount THIS administrator may give, in percent; null = no limit. */
  limiteDoAjustePercentual: number | null;
  agora: string;
}

export interface Pagamento {
  valorEmCentavos: number;
  /** yyyy-mm-dd, the day the money arrived. */
  pagoEm: string;
  referencia: string;
  observacao: string | null;
  reativar: boolean;
}

export const CHAVE_DA_COBRANCA = ["control", "cobranca"] as const;

export async function lerCobranca(): Promise<Cobranca> {
  const resposta = await chamar("/control/api/cobranca");
  if (!resposta.ok) {
    throw new ErroDeApi(resposta.status);
  }

  return (await resposta.json()) as Cobranca;
}

export const registrarPagamento = (organizacaoId: string, pagamento: Pagamento) =>
  executar<unknown>("POST", `/control/api/organizacoes/${encodeURIComponent(organizacaoId)}/pagamentos`, pagamento);

export const ajustarCobranca = (organizacaoId: string, valorEmCentavos: number, motivo: string) =>
  executar<unknown>("POST", `/control/api/organizacoes/${encodeURIComponent(organizacaoId)}/ajuste-de-cobranca`, {
    valorEmCentavos,
    motivo,
  });
