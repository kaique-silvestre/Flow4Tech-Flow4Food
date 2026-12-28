import type { components } from "@flow4tech/api-client";
import { formatBRL } from "@flow4tech/design-system";
import type { Tom } from "./logica";

export type OrcamentoDoMes = components["schemas"]["OrcamentoDoMesDto"];
export type CategoriaDoOrcamento = components["schemas"]["CategoriaDoOrcamentoDto"];

/** The month `quantos` away from `mes` (both the first day, yyyy-mm-dd). */
export function outroMes(mes: string, quantos: number): string {
  const [ano = 0, m = 1] = mes.split("-").map(Number);
  return new Date(Date.UTC(ano, m - 1 + quantos, 1)).toISOString().slice(0, 10);
}

/** "dezembro de 2026". */
export const nomeDoMes = (mes: string) =>
  new Intl.DateTimeFormat("pt-BR", { month: "long", year: "numeric", timeZone: "UTC" }).format(
    new Date(`${mes}T00:00:00Z`),
  );

const plural = (n: number, uma: string, varias: string) => `${n} ${n === 1 ? uma : varias}`;

export const temOrcamento = (c: CategoriaDoOrcamento) => c.orcadoCentavos != null;

/** What a category with a budget says in one badge: the word carries the meaning, the tone only helps. */
export function situacaoDoOrcamento(c: CategoriaDoOrcamento): { tom: Tom; texto: string } {
  const falta = Number(c.faltaCentavos ?? 0);
  if (falta < 0) {
    return { tom: "alert", texto: `Passou ${formatBRL(-falta)}` };
  }

  if (falta === 0) {
    return { tom: "warning", texto: "Chegou ao limite" };
  }

  return { tom: Number(c.faixa) >= 80 ? "warning" : "success", texto: `Faltam ${formatBRL(falta)}` };
}

/** The answer of the screen in one sentence. */
export function fraseDoMes(o: OrcamentoDoMes): { tom: "error" | "warning" | "info"; texto: string } {
  const com = o.categorias.filter(temOrcamento);
  if (com.length === 0) {
    return { tom: "info", texto: "Este mês ainda não tem orçamento. Diga quanto cada categoria pode gastar." };
  }

  const passaram = com.filter((c) => Number(c.faltaCentavos) < 0);
  if (passaram.length > 0) {
    return {
      tom: "error",
      texto: `${plural(passaram.length, "categoria passou", "categorias passaram")} do orçamento: ${passaram.map((c) => c.categoria).join(", ")}.`,
    };
  }

  const perto = com.filter((c) => Number(c.faixa) >= 80);
  if (perto.length > 0) {
    return {
      tom: "warning",
      texto: `${plural(perto.length, "categoria está", "categorias estão")} perto do limite: ${perto.map((c) => c.categoria).join(", ")}.`,
    };
  }

  return {
    tom: "info",
    texto: `Tudo dentro do orçamento. Ainda dá para gastar ${formatBRL(Number(o.faltaCentavos))}.`,
  };
}

/** Only what changed goes to the server, so two people filling different categories do not undo each other. An empty field (or zero) is no budget. */
export function mudancasDoOrcamento(
  categorias: readonly CategoriaDoOrcamento[],
  digitado: Readonly<Record<string, string>>,
): { categoriaDeDespesaId: string; valorCentavos: number | null }[] {
  return categorias.flatMap((c) => {
    const texto = digitado[c.categoriaId];
    if (texto === undefined) {
      return [];
    }

    const novo = Number(texto) || null;
    const atual = c.orcadoCentavos == null ? null : Number(c.orcadoCentavos);
    return novo === atual ? [] : [{ categoriaDeDespesaId: c.categoriaId, valorCentavos: novo }];
  });
}
