import type { components } from "@flow4tech/api-client";
import { centsFromDigits } from "@flow4tech/design-system";
import { api } from "../../sessao/sessao";
import { mensagemDeErro } from "./logica";

export type Financeiro = components["schemas"]["FinanceiroDoEventoDto"];
type Corpo = components["schemas"]["SalvarFinanceiroDoEventoRequest"];
export type Custo = Financeiro["custos"][number];

/** The same ceilings as the server. */
export const CUSTOS_MAXIMO = 20;
/** The first cost is offered already named: an act is what almost every event pays. */
const SUGERIDO = "Cachê";
const TIPOS_SUGERIDOS = ["Música ao vivo", "Jogo", "Festa"];

/** Why an event cannot carry money, and what to do about it. */
const O_QUE_FALTA: Record<string, string> = {
  "sem-horario": "Falta a hora de início e de fim. Preencha as duas em Editar, na aba Evento.",
  "sem-unidade": "Este evento vale para toda a organização. Para lançar custos, crie o evento em uma unidade.",
  "outra-unidade": "Este evento é de outra unidade. Troque de unidade para ver os custos dele.",
};

export const oQueFalta = (motivo: string): string => O_QUE_FALTA[motivo] ?? "Este evento não aceita custos.";

export interface CustoNaTela {
  chave: string;
  id: string | null;
  descricao: string;
  previsto: string;
  real: string;
}

export interface FormularioDoFinanceiro {
  tipo: string;
  atracao: string;
  custos: CustoNaTela[];
  couvert: string;
  produtoId: string;
  consumacao: string;
}

type Valor = number | string | null | undefined;

const digitos = (valor: Valor): string => (valor === null || valor === undefined ? "" : String(valor));
const centavos = (valor: string): number | null => (valor === "" ? null : centsFromDigits(valor));

export const custoNovo = (descricao = ""): CustoNaTela => ({
  chave: crypto.randomUUID(),
  id: null,
  descricao,
  previsto: "",
  real: "",
});

export function formularioDoFinanceiro(f: Financeiro): FormularioDoFinanceiro {
  return {
    tipo: f.tipo ?? "",
    atracao: f.atracao ?? "",
    custos:
      f.origem === "nenhuma"
        ? [custoNovo(SUGERIDO)]
        : f.custos.map((c) => ({
            chave: c.id,
            id: c.id,
            descricao: c.descricao,
            previsto: digitos(c.previstoCentavos),
            real: digitos(c.realCentavos),
          })),
    couvert: digitos(f.couvertCentavos),
    produtoId: f.produtoId ?? "",
    consumacao: digitos(f.consumacaoMinimaCentavos),
  };
}

/** A new row nobody filled in is not a cost: it is left out instead of refused. */
const emBranco = (c: CustoNaTela): boolean =>
  c.id === null && c.previsto === "" && c.real === "" && ["", SUGERIDO].includes(c.descricao.trim());

export type ErrosDosCustos = Record<string, { descricao?: string; valor?: string }>;

export function errosDosCustos(custos: readonly CustoNaTela[]): ErrosDosCustos {
  const erros: ErrosDosCustos = {};
  for (const c of custos.filter((x) => !emBranco(x))) {
    const descricao = c.descricao.trim() === "";
    const valor = c.previsto === "" && c.real === "";
    if (descricao || valor) {
      erros[c.chave] = {
        ...(descricao ? { descricao: "Diga o que é este custo." } : {}),
        ...(valor ? { valor: "Informe um valor ou remova o custo." } : {}),
      };
    }
  }

  return erros;
}

export function corpoDoFinanceiro(form: FormularioDoFinanceiro, data: string | null, versao: number): Corpo {
  return {
    data,
    tipo: form.tipo.trim() || null,
    atracao: form.atracao.trim() || null,
    custos: form.custos
      .filter((c) => !emBranco(c))
      .map((c) => ({
        custoId: c.id,
        descricao: c.descricao.trim(),
        previstoCentavos: centavos(c.previsto),
        realCentavos: centavos(c.real),
      })),
    couvertCentavos: centavos(form.couvert),
    produtoId: form.produtoId || null,
    consumacaoMinimaCentavos: centavos(form.consumacao),
    versao,
  };
}

/** What was typed so far; `real` is null while no cost has a real value (nothing spent yet is not zero). */
export function totais(custos: readonly CustoNaTela[]): { previsto: number; real: number | null } {
  const soma = (campo: "previsto" | "real") => custos.reduce((t, c) => t + centsFromDigits(c[campo]), 0);
  return { previsto: soma("previsto"), real: custos.some((c) => c.real !== "") ? soma("real") : null };
}

export const tiposOferecidos = (usados: readonly string[]): string[] => [...new Set([...usados, ...TIPOS_SUGERIDOS])];

export async function carregarFinanceiro(id: string, data: string | null): Promise<Financeiro> {
  const { data: resposta } = await api.GET("/calendario/itens/{id}/financeiro", {
    params: { path: { id }, query: data ? { data } : {} },
  });
  if (!resposta) {
    throw new Error("financeiro");
  }

  return resposta;
}

/** What a bill of this cost would be worth: what was really spent once it is known, the plan until then. */
export const aPagar = (c: Custo): number => Number(c.realCentavos ?? c.previstoCentavos ?? 0);

/** The row still says what the server has: only then the amount on the screen is the one the bill takes. */
export const salvoComoEsta = (naTela: CustoNaTela, c: Custo): boolean =>
  naTela.descricao.trim() === c.descricao &&
  centavos(naTela.previsto) === centavos(digitos(c.previstoCentavos)) &&
  centavos(naTela.real) === centavos(digitos(c.realCentavos));

const CUSTO_COM_CONTA = "Este custo já tem conta a pagar. Cancele a conta no Financeiro antes de remover.";

/** `desatualizado`: somebody saved in between, so the screen offers to read again. */
export type RespostaDoFinanceiro =
  | { ok: true; financeiro: Financeiro }
  | { ok: false; desatualizado: boolean; mensagem: string };

async function enviar(
  chamada: () => Promise<{ data?: Financeiro; response: Response; error?: { codigo: string } | undefined }>,
): Promise<RespostaDoFinanceiro> {
  try {
    const { data, response, error } = await chamada();
    if (data) {
      return { ok: true, financeiro: data };
    }

    const codigo = error?.codigo;
    const desatualizado = codigo === "versao-desatualizada";
    return {
      ok: false,
      desatualizado,
      mensagem: desatualizado
        ? "Outra pessoa mudou estes valores enquanto você editava."
        : codigo !== undefined && codigo in O_QUE_FALTA
          ? oQueFalta(codigo)
          : codigo === "custo-com-conta"
            ? CUSTO_COM_CONTA
            : mensagemDeErro(response.status, codigo),
    };
  } catch {
    return { ok: false, desatualizado: false, mensagem: "Sem conexão. Tente de novo." };
  }
}

export const salvarFinanceiro = (id: string, body: Corpo): Promise<RespostaDoFinanceiro> =>
  enviar(() => api.PUT("/calendario/itens/{id}/financeiro", { params: { path: { id } }, body }));

export const voltarParaASerie = (id: string, data: string, versao: number): Promise<RespostaDoFinanceiro> =>
  enviar(() => api.DELETE("/calendario/itens/{id}/financeiro", { params: { path: { id }, query: { data, versao } } }));

export const gerarConta = (
  id: string,
  body: components["schemas"]["GerarContaDoEventoRequest"],
): Promise<RespostaDoFinanceiro> =>
  enviar(() => api.POST("/calendario/itens/{id}/financeiro/contas", { params: { path: { id } }, body }));
