import type { components } from "@flow4tech/api-client";

/** Pure rules of the DRE tab: the lines of the statement, the comparison with the previous period, and what an absent cost field means. */

export type Dre = components["schemas"]["DreDto"];
export type PeriodoDoDre = components["schemas"]["PeriodoDoDreDto"];

/** Why a figure is not shown: the caller may not see costs, or the cost of the period is incomplete. Never drawn as zero. */
export type Ausencia = "sem-permissao" | "custo-incompleto";

export type LinhaDoDre = {
  chave: string;
  rotulo: string;
  /** A subtotal or total of the statement: drawn heavier. */
  total: boolean;
  /** An item under a group (a deduction or an expense category): drawn indented. */
  recuo: boolean;
  /** A deduction or cost: a rise is bad news. */
  custo: boolean;
  atual: number | Ausencia;
  anterior: number | Ausencia;
  /** The same period a year ago; absent when the server did not send it. */
  anoAnterior: number | Ausencia;
  /** The CMV of an incomplete period is shown, but said to be partial. */
  parcial: boolean;
};

export type Estado = "vazio" | "completo" | "custo-oculto" | "custo-incompleto";

const numero = (v: number | string) => Number(v);

/** The server leaves the cost fields OUT when the caller may not see costs: that is the only signal (the contract types them as nullable). */
const custoOculto = (p: PeriodoDoDre) => p.custoCompleto == null && p.cmvCentavos == null;
const custoIncompleto = (p: PeriodoDoDre) => p.custoCompleto === false;

/** A period with no revenue, no refund and no paid expense: one empty state, never a summary of zeros. */
function periodoSemMovimento(p: PeriodoDoDre): boolean {
  return (
    numero(p.receitaBrutaCentavos) === 0 &&
    numero(p.estornosCentavos) === 0 &&
    numero(p.despesasCentavos) === 0 &&
    numero(p.comandasFechadas) === 0 &&
    p.despesas.length === 0
  );
}

export function estadoDoDre(d: Dre): Estado {
  if (periodoSemMovimento(d.atual)) {
    return "vazio";
  }

  if (custoOculto(d.atual)) {
    return "custo-oculto";
  }

  return custoIncompleto(d.atual) || custoIncompleto(d.anterior) ? "custo-incompleto" : "completo";
}

function valorOuAusencia(valor: number | string | null | undefined, p: PeriodoDoDre): number | Ausencia {
  if (valor != null) {
    return numero(valor);
  }

  return custoOculto(p) ? "sem-permissao" : "custo-incompleto";
}

/** The statement top to bottom. Without the right to see costs the cost lines are left out altogether (the screen says so in words). */
export function linhasDoDre(d: Dre): LinhaDoDre[] {
  const { atual: a, anterior: b } = d;
  const comCustos = !custoOculto(a);
  const linha = (
    chave: string,
    rotulo: string,
    atual: number | Ausencia,
    anterior: number | Ausencia,
    opcoes: Partial<Pick<LinhaDoDre, "total" | "recuo" | "custo" | "parcial">> = {},
  ): LinhaDoDre => ({
    chave,
    rotulo,
    atual,
    anterior,
    anoAnterior: "sem-permissao",
    total: opcoes.total ?? false,
    recuo: opcoes.recuo ?? false,
    custo: opcoes.custo ?? false,
    parcial: opcoes.parcial ?? false,
  });

  const categorias = new Map<string, { nome: string; atual: number; anterior: number }>();
  for (const [lado, periodo] of [
    ["atual", a],
    ["anterior", b],
  ] as const) {
    for (const x of periodo.despesas) {
      const existente = categorias.get(x.categoriaId) ?? { nome: x.categoria, atual: 0, anterior: 0 };
      existente[lado] = numero(x.totalCentavos);
      categorias.set(x.categoriaId, existente);
    }
  }

  const despesas = [...categorias.entries()]
    .sort(([, x], [, y]) => y.atual - x.atual || y.anterior - x.anterior || x.nome.localeCompare(y.nome, "pt-BR"))
    .map(([id, c]) => linha(`despesa-${id}`, c.nome, c.atual, c.anterior, { recuo: true, custo: true }));

  const linhas = [
    linha("bruta", "Receita bruta", numero(a.receitaBrutaCentavos), numero(b.receitaBrutaCentavos)),
    linha("estornos", "(−) Estornos", numero(a.estornosCentavos), numero(b.estornosCentavos), {
      recuo: true,
      custo: true,
    }),
    linha("liquida", "Receita líquida", numero(a.receitaLiquidaCentavos), numero(b.receitaLiquidaCentavos), {
      total: true,
    }),
    ...(comCustos
      ? [
          linha(
            "cmv",
            "(−) CMV, custo dos insumos vendidos",
            valorOuAusencia(a.cmvCentavos, a),
            valorOuAusencia(b.cmvCentavos, b),
            {
              recuo: true,
              custo: true,
              parcial: custoIncompleto(a),
            },
          ),
          linha(
            "lucro",
            "Lucro bruto",
            valorOuAusencia(a.lucroBrutoCentavos, a),
            valorOuAusencia(b.lucroBrutoCentavos, b),
            {
              total: true,
            },
          ),
        ]
      : []),
    ...despesas,
    linha("despesas", "Despesas pagas", numero(a.despesasCentavos), numero(b.despesasCentavos), {
      total: true,
      custo: true,
    }),
    ...(comCustos
      ? [
          linha(
            "resultado",
            "Resultado do período",
            valorOuAusencia(a.resultadoCentavos, a),
            valorOuAusencia(b.resultadoCentavos, b),
            {
              total: true,
            },
          ),
        ]
      : []),
  ];
  return linhas.map((l) => ({ ...l, anoAnterior: anoAnteriorDaLinha(l, d.anoAnterior) }));
}

/** The same line a year ago, from the same period fields; "—" (shown as hidden/absent) when the server sent none. */
function anoAnteriorDaLinha(l: LinhaDoDre, p: PeriodoDoDre | undefined): number | Ausencia {
  if (!p) {
    return "sem-permissao";
  }

  const mapa: Record<string, number | string | null | undefined> = {
    bruta: p.receitaBrutaCentavos,
    estornos: p.estornosCentavos,
    liquida: p.receitaLiquidaCentavos,
    cmv: p.cmvCentavos,
    lucro: p.lucroBrutoCentavos,
    despesas: p.despesasCentavos,
    resultado: p.resultadoCentavos,
  };
  if (l.chave.startsWith("despesa-")) {
    const x = p.despesas.find((e) => `despesa-${e.categoriaId}` === l.chave);
    return x ? numero(x.totalCentavos) : 0;
  }

  const v = mapa[l.chave];
  return v == null ? valorOuAusencia(null, p) : numero(v);
}
const ausencia = (v: number | Ausencia): v is Ausencia => typeof v === "string";

export type Variacao = { texto: string; sentido: "melhor" | "pior" | "igual" | null };

/** Change against the previous period, in words and sign. No base (zero before, or a figure not shown) is "—", never an invented percentage. */
export function variacao(atual: number | Ausencia, anterior: number | Ausencia, custo: boolean): Variacao {
  if (ausencia(atual) || ausencia(anterior) || anterior === 0) {
    return { texto: "—", sentido: null };
  }

  const pontos = ((atual - anterior) / Math.abs(anterior)) * 100;
  if (Math.abs(pontos) < 0.05) {
    return { texto: "0,0%", sentido: "igual" };
  }

  const texto = `${pontos > 0 ? "+" : "−"}${Math.abs(pontos).toFixed(1).replace(".", ",")}%`;
  const subiu = pontos > 0;
  return { texto, sentido: subiu === custo ? "pior" : "melhor" };
}

/** A part of the net revenue as "12,3%"; "—" when there is no revenue to divide by or the figure is not shown. */
export function parteDaReceita(valor: number | Ausencia, receitaLiquida: number): string {
  if (ausencia(valor) || receitaLiquida <= 0) {
    return "—";
  }

  return `${((valor / receitaLiquida) * 100).toFixed(1).replace(".", ",")}%`;
}

export const rotuloDaAusencia = (a: Ausencia) => (a === "sem-permissao" ? "Oculto" : "Custo incompleto");

export { ausencia as ehAusencia };
