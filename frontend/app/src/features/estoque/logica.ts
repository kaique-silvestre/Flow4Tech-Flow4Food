import type { components } from "@flow4tech/api-client";

export type Insumo = components["schemas"]["InsumoDto"];
export type Situacao = "ativos" | "sem-controle" | "inativos";

/** The categories of the prototype, offered beside the ones already in use; any other can be typed. */
export const CATEGORIAS = ["Bebidas", "Carnes", "Hortifruti", "Mercearia", "Descartáveis"];

export const NOME_DA_UNIDADE: Record<string, string> = { un: "Unidade", g: "Grama", ml: "Mililitro" };

/** The multiple first: packages are bought in kilos and litres. */
export function medidasDe(unidadeBase: string): string[] {
  return unidadeBase === "g" ? ["kg", "g"] : unidadeBase === "ml" ? ["L", "ml"] : ["un"];
}

const numero = (valor: number) => valor.toLocaleString("pt-BR", { maximumFractionDigits: 3 });

/** Shown in the multiple only when nothing is lost by it (a whole number of grams or millilitres). */
function naTela(naBase: number, unidadeBase: string): { valor: number; medida: string } {
  const [multiplo] = medidasDe(unidadeBase);
  return unidadeBase !== "un" && naBase >= 1000 && Number.isInteger(naBase)
    ? { valor: naBase / 1000, medida: multiplo as string }
    : { valor: naBase, medida: unidadeBase };
}

export function quantidade(naBase: number, unidadeBase: string): string {
  const { valor, medida } = naTela(naBase, unidadeBase);
  return `${numero(valor)} ${medida}`;
}

export interface EmbalagemNoFormulario {
  nome: string;
  quantidade: string;
  medida: string;
}

export function embalagemNaTela(
  embalagem: { nome: string; quantidade: number },
  unidadeBase: string,
): EmbalagemNoFormulario {
  const { valor, medida } = naTela(embalagem.quantidade, unidadeBase);
  return { nome: embalagem.nome, quantidade: String(valor).replace(".", ","), medida };
}

/** Positive, three decimals at most (the server's rule); null otherwise. */
export function lerQuantidade(texto: string): number | null {
  const limpo = texto.trim().replace(",", ".");
  const valor = Number(limpo);
  return /^\d+(\.\d{1,3})?$/.test(limpo) && valor > 0 ? valor : null;
}

/** How full the open bottle is, in quarters (the server's rule: 1 to 4). */
export const NIVEIS_DA_ABERTA: readonly (readonly [string, string])[] = [
  ["4", "Cheia"],
  ["3", "3/4"],
  ["2", "Metade"],
  ["1", "1/4"],
];

export interface ContagemComAberta {
  quantidade: number;
  aberta: { quartos: number } | { ml: number };
  totalMl: number;
}

/** Closed bottles plus the open one, for the person to check before saving; null while something is missing or wrong. No closed bottle may be left blank. The server does the count that is stored. */
export function contarComAberta(
  mlPorGarrafa: number,
  fechadas: string,
  nivel: string,
  ml: string,
): ContagemComAberta | null {
  const texto = fechadas.trim();
  if (!/^\d{0,7}$/.test(texto) || Number(texto) > 1_000_000) {
    return null;
  }

  const quantidade = Number(texto);
  const noNivel = nivel !== "ml";
  const naAberta = noNivel ? (mlPorGarrafa * Number(nivel)) / 4 : lerQuantidade(ml);
  if (naAberta === null || naAberta > mlPorGarrafa) {
    return null;
  }

  return {
    quantidade,
    aberta: noNivel ? { quartos: Number(nivel) } : { ml: naAberta },
    totalMl: Number((quantidade * mlPorGarrafa + naAberta).toFixed(5)),
  };
}

const semAcento = (texto: string) => texto.normalize("NFD").replace(/\p{M}/gu, "").toLowerCase();

export function naSituacao(insumo: Insumo, situacao: Situacao): boolean {
  if (situacao === "inativos") {
    return !insumo.ativo;
  }

  return insumo.ativo && (situacao === "ativos" || !insumo.controlaEstoque);
}

export function filtrar(insumos: readonly Insumo[], busca: string, situacao: Situacao, categoria: string): Insumo[] {
  const termo = semAcento(busca.trim());
  return insumos.filter(
    (i) =>
      naSituacao(i, situacao) &&
      (categoria === "" || i.categoria === categoria) &&
      (termo === "" || semAcento(i.nome).includes(termo) || i.codigoDeBarras === termo),
  );
}

export type Movimento = components["schemas"]["MovimentoDeEstoqueDto"];

export const TIPOS: Record<string, string> = {
  "entrada-manual": "Entrada manual",
  "entrada-compra": "Compra",
  estorno: "Estorno",
  "saida-venda": "Venda",
  "saida-cortesia": "Cortesia",
  "saida-brinde": "Brinde",
  "ajuste-inventario": "Ajuste de inventário",
  "transferencia-saida": "Transferência (saiu)",
  "transferencia-entrada": "Transferência (entrou)",
  "saida-perda": "Perda",
  "saida-consumo": "Consumo interno",
};

export const MOTIVOS_DE_ENTRADA = ["Compra sem nota", "Doação", "Devolução ao estoque", "Outro"];

/** A balance or a change, which may be negative; `comMais` marks what came in. */
export function comSinal(naBase: number, unidadeBase: string, comMais = false): string {
  const sinal = naBase < 0 ? "−" : comMais && naBase > 0 ? "+" : "";
  return `${sinal}${quantidade(Math.abs(naBase), unidadeBase)}`;
}

export const emEstoque = (insumo: Insumo) => comSinal(Number(insumo.saldo?.quantidade ?? 0), insumo.unidadeBase);
