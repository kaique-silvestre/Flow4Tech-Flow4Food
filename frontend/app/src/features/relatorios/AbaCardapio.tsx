import type { components } from "@flow4tech/api-client";
import { EmptyState, formatBRL, StatCard, StatGrid, ToneBadge } from "@flow4tech/design-system";
import type { UseQueryResult } from "@tanstack/react-query";
import { Consulta, Quadro } from "./AbasDeFechamento";
import { periodoEmPalavras, pontosEmPorcento } from "./logica";
import { OrigemDoNumero } from "./OrigemDoNumero";

type Matriz = components["schemas"]["EngenhariaDeCardapioDto"];
type Produto = components["schemas"]["ProdutoDaMatrizDto"];
type SemFicha = components["schemas"]["ProdutoSemFichaDto"];

const dinheiro = (centavos: number | string) => formatBRL(Number(centavos));

export const QUADRANTES = {
  estrela: { rotulo: "Estrela", tom: "success" },
  "vaca-leiteira": { rotulo: "Vaca leiteira", tom: "neutral" },
  abacaxi: { rotulo: "Abacaxi", tom: "warning" },
  cao: { rotulo: "Cão", tom: "alert" },
} as const;

function Quadrante({ chave }: { chave: string }) {
  const q = chave in QUADRANTES ? QUADRANTES[chave as keyof typeof QUADRANTES] : null;
  return <ToneBadge tone={q?.tom ?? "neutral"}>{q?.rotulo ?? chave}</ToneBadge>;
}

/** Menu engineering: popularity x unit margin, one row per product, with the suggested action; products with no complete cost sit apart. */
export function AbaCardapio({ consulta, lista }: { consulta: UseQueryResult<Matriz>; lista: boolean }) {
  return (
    <Consulta
      consulta={consulta}
      carregando="Carregando a engenharia de cardápio"
      falha="Não foi possível carregar a engenharia de cardápio."
    >
      {(m) => {
        if (m.produtos.length === 0 && m.semFicha.length === 0) {
          return (
            <>
              <OrigemDoNumero atual={m.origem} />
              <EmptyState title="Nenhum produto vendido neste período.">
                A matriz aparece quando há comandas fechadas com produtos do cardápio no período.
              </EmptyState>
            </>
          );
        }

        const contar = (q: string) => m.produtos.filter((p) => p.quadrante === q).length;
        return (
          <>
            <OrigemDoNumero atual={m.origem} />
            <StatGrid label="Resumo da engenharia de cardápio">
              <StatCard
                label="Margem média por unidade"
                value={m.margemMediaUnitariaCentavos == null ? "—" : dinheiro(m.margemMediaUnitariaCentavos)}
                note={periodoEmPalavras(m.de, m.ate)}
              />
              <StatCard label="Estrelas" value={contar("estrela")} note="Populares e de margem alta." />
              <StatCard label="Vacas leiteiras" value={contar("vaca-leiteira")} note="Populares, margem baixa." />
              <StatCard label="Abacaxis" value={contar("abacaxi")} note="Pouco pedidos, margem alta." />
              <StatCard label="Cães" value={contar("cao")} note="Pouco pedidos, margem baixa." />
            </StatGrid>
            {m.produtos.length > 0 ? (
              <Quadro<Produto>
                titulo="Popularidade e margem por produto"
                descricao="Do mais vendido para o menos vendido, com a ação sugerida."
                lista={lista}
                linhas={m.produtos}
                chave={(p) => p.produtoId}
                colunas={[
                  { key: "produto", header: "Produto", cell: (p) => <b>{p.produtoNome}</b> },
                  { key: "quadrante", header: "Quadrante", cell: (p) => <Quadrante chave={p.quadrante} /> },
                  {
                    key: "qtd",
                    header: "Vendidos",
                    align: "end",
                    cell: (p) => (
                      <span className="f4-num">
                        {Number(p.quantidade)} ({pontosEmPorcento(p.participacaoPontosBase)})
                      </span>
                    ),
                  },
                  {
                    key: "margem",
                    header: "Margem por unidade",
                    align: "end",
                    cell: (p) => <span className="f4-num">{dinheiro(p.margemUnitariaCentavos)}</span>,
                  },
                  { key: "acao", header: "Ação sugerida", cell: (p) => p.acao },
                ]}
                item={(p) => ({
                  titulo: (
                    <>
                      {p.produtoNome} <Quadrante chave={p.quadrante} />
                    </>
                  ),
                  detalhe: `${Number(p.quantidade)} vendidos · ${p.acao}`,
                  fim: <b className="f4-num">{dinheiro(p.margemUnitariaCentavos)}</b>,
                })}
              />
            ) : null}
            {m.semFicha.length > 0 ? (
              <Quadro<SemFicha>
                titulo="Sem custo completo"
                descricao="Produtos sem ficha técnica ou com custo incompleto ficam fora da matriz: nenhuma margem é estimada."
                lista={lista}
                linhas={m.semFicha}
                chave={(p) => p.produtoId}
                colunas={[
                  { key: "produto", header: "Produto", cell: (p) => <b>{p.produtoNome}</b> },
                  {
                    key: "qtd",
                    header: "Vendidos",
                    align: "end",
                    cell: (p) => <span className="f4-num">{Number(p.quantidade)}</span>,
                  },
                  {
                    key: "receita",
                    header: "Receita",
                    align: "end",
                    cell: (p) => <span className="f4-num">{dinheiro(p.receitaCentavos)}</span>,
                  },
                ]}
                item={(p) => ({
                  titulo: p.produtoNome,
                  detalhe: `${Number(p.quantidade)} vendidos · sem custo completo`,
                  fim: <b className="f4-num">{dinheiro(p.receitaCentavos)}</b>,
                })}
              />
            ) : null}
          </>
        );
      }}
    </Consulta>
  );
}
