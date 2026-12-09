import type { components } from "@flow4tech/api-client";

type ListaDto = components["schemas"]["ListaDeComissoesDto"];
type LancamentoDto = components["schemas"]["LancamentoDeComissaoDto"];
type ResumoDto = components["schemas"]["ResumoDoGarcomDto"];

export type SituacaoDoLancamento = "aberta" | "paga" | "revertida" | "excluida";

export interface Lancamento {
  id: string;
  comandaNumero: number;
  garcomId: string;
  garcomNome: string;
  /** "venda" (one per closed comanda) or "estorno" (negative: a refund made after the sale entry was sent). */
  tipo: string;
  baseCentavos: number;
  percentual: number;
  valorCentavos: number;
  valorOriginalCentavos: number;
  situacao: SituacaoDoLancamento;
  motivo: string | null;
  fechadaEm: string;
  pagaEm: string | null;
  versao: number;
}

export interface ResumoDoGarcom {
  garcomId: string;
  nome: string;
  vendas: number;
  vendidoCentavos: number;
  abertaCentavos: number;
  pagaCentavos: number;
}

export interface Livro {
  lancamentos: readonly Lancamento[];
  resumo: readonly ResumoDoGarcom[];
}

const SITUACOES: readonly string[] = ["aberta", "paga", "revertida", "excluida"];

const paraLancamento = (d: LancamentoDto): Lancamento => ({
  id: d.id,
  comandaNumero: Number(d.comandaNumero),
  garcomId: d.garcomId,
  garcomNome: d.garcomNome,
  tipo: d.tipo,
  baseCentavos: Number(d.baseCentavos),
  percentual: Number(d.percentual),
  valorCentavos: Number(d.valorCentavos),
  valorOriginalCentavos: Number(d.valorOriginalCentavos),
  situacao: SITUACOES.includes(d.situacao) ? (d.situacao as SituacaoDoLancamento) : "aberta",
  motivo: d.motivo,
  fechadaEm: d.fechadaEm,
  pagaEm: d.pagaEm,
  versao: Number(d.versao),
});

const paraResumo = (d: ResumoDto): ResumoDoGarcom => ({
  garcomId: d.garcomId,
  nome: d.nome,
  vendas: Number(d.vendas),
  vendidoCentavos: Number(d.vendidoCentavos),
  abertaCentavos: Number(d.abertaCentavos),
  pagaCentavos: Number(d.pagaCentavos),
});

export const paraLivro = (dto: ListaDto): Livro => ({
  lancamentos: dto.lancamentos.map(paraLancamento),
  resumo: dto.resumo.map(paraResumo),
});

export type Filtro = "aberta" | "paga" | "encerradas" | "todas";

export const FILTROS: readonly (readonly [Filtro, string])[] = [
  ["aberta", "A pagar"],
  ["paga", "Pagas"],
  ["encerradas", "Revertidas ou excluídas"],
  ["todas", "Todas"],
];

const dentro = (l: Lancamento, filtro: Filtro): boolean =>
  filtro === "todas" ||
  (filtro === "encerradas" ? l.situacao === "revertida" || l.situacao === "excluida" : l.situacao === filtro);

const sem = (s: string) => s.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();

/** The entries of one chip, the person chosen (empty = everyone) and the text (waiter or comanda number), newest first. */
export function filtrar(
  lancamentos: readonly Lancamento[],
  filtro: Filtro,
  garcomId: string,
  texto: string,
): Lancamento[] {
  const q = sem(texto.trim());
  return lancamentos
    .filter(
      (l) =>
        dentro(l, filtro) &&
        (garcomId === "" || l.garcomId === garcomId) &&
        (q === "" || sem(`${l.garcomNome} comanda ${l.comandaNumero}`).includes(q)),
    )
    .sort((a, b) => b.fechadaEm.localeCompare(a.fechadaEm));
}

export const contar = (lancamentos: readonly Lancamento[], filtro: Filtro): number =>
  lancamentos.filter((l) => dentro(l, filtro)).length;

export function totais(resumo: readonly ResumoDoGarcom[]) {
  return {
    aberta: resumo.reduce((s, r) => s + r.abertaCentavos, 0),
    paga: resumo.reduce((s, r) => s + r.pagaCentavos, 0),
    vendido: resumo.reduce((s, r) => s + r.vendidoCentavos, 0),
    vendas: resumo.reduce((s, r) => s + r.vendas, 0),
  };
}

const MOTIVO_MINIMO = 3;
const MOTIVO_MAXIMO = 200;

export const motivoValido = (texto: string): boolean =>
  texto.trim().length >= MOTIVO_MINIMO && texto.trim().length <= MOTIVO_MAXIMO;

export const nomeDaSituacao = (l: Lancamento): { tom: "success" | "warning" | "alert" | "neutral"; texto: string } => {
  switch (l.situacao) {
    case "paga":
      return { tom: "success", texto: "Paga" };
    case "revertida":
      return { tom: "neutral", texto: "Revertida" };
    case "excluida":
      return { tom: "neutral", texto: "Excluída" };
    default:
      return { tom: "warning", texto: "A pagar" };
  }
};

export const ehEstorno = (l: Lancamento): boolean => l.tipo === "estorno";

/** Today as yyyy-mm-dd on the clock of the person. */
export function hojeIso(agora: Date = new Date()): string {
  const mes = String(agora.getMonth() + 1).padStart(2, "0");
  const dia = String(agora.getDate()).padStart(2, "0");
  return `${agora.getFullYear()}-${mes}-${dia}`;
}

/** A date or instant as dd/mm/aaaa. */
export const dataBr = (valor: string): string => {
  const [ano, mes, dia] = valor.slice(0, 10).split("-");
  return `${dia}/${mes}/${ano}`;
};

export function mensagemDaComissao(status: number, codigo: string | undefined): string {
  if (status === 403) {
    return "Você não tem permissão para isso.";
  }

  switch (codigo) {
    case "versao-desatualizada":
      return "Este lançamento mudou em outro aparelho. A lista foi atualizada; confira e tente de novo.";
    case "encerrado":
      return "Este lançamento já foi pago, revertido ou excluído.";
    case "sem-saldo":
      return "Não há saldo positivo a pagar para esta pessoa.";
    case "nao-encontrado":
      return "Este lançamento não está mais disponível.";
    case "invalido":
      return "O servidor não aceitou os dados. Confira os campos.";
    default:
      return "Não foi possível concluir. Tente de novo.";
  }
}

/** "1 lançamento", "3 lançamentos". */
export const lancamentos = (n: number): string => `${n} ${n === 1 ? "lançamento" : "lançamentos"}`;
