import type { components } from "@flow4tech/api-client";
import {
  type Column,
  EmptyState,
  formatBRL,
  Notice,
  Select,
  StatCard,
  StatGrid,
  ToneBadge,
} from "@flow4tech/design-system";
import { useState } from "react";
import { Consulta, Quadro } from "./AbasDeFechamento";
import { useCmvTeoricoXReal, useContagensAprovadas } from "./dados";

type Insumo = components["schemas"]["InsumoNoCmvReal"];
type Categoria = components["schemas"]["CategoriaNoCmvReal"];

const dinheiro = (centavos: number | string | null) => (centavos === null ? "—" : formatBRL(Number(centavos)));
const quantidade = (valor: number | string | null, unidade: string | null) =>
  valor === null
    ? "—"
    : `${new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 3 }).format(Number(valor))} ${unidade ?? ""}`.trim();
const dia = (iso: string) =>
  new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit", year: "2-digit" }).format(new Date(iso));

/** Theoretical x real cost per supply between two approved counts; a supply with no count at an end says so. */
export function AbaCustos({ lista }: { lista: boolean }) {
  const contagens = useContagensAprovadas(true);
  const [inicial, setInicial] = useState("");
  const [final, setFinal] = useState("");
  const aprovadas = contagens.data ?? [];
  const inicialEscolhida = inicial || (aprovadas[0]?.id ?? "");
  const cmv = useCmvTeoricoXReal(inicialEscolhida, final, inicialEscolhida !== "");

  const opcoes = aprovadas.map((c) => (
    <option key={c.id} value={c.id}>
      {dia(c.abertaEm)}
    </option>
  ));

  return (
    <Consulta
      consulta={contagens}
      carregando="Carregando as contagens"
      falha="Não foi possível carregar as contagens."
      forma={{ cartoes: 4, quadros: 2 }}
    >
      {() =>
        aprovadas.length === 0 ? (
          <EmptyState title="Nenhuma contagem aprovada.">
            O comparativo precisa de ao menos uma contagem de estoque aprovada.
          </EmptyState>
        ) : (
          <>
            <div className="relatorios-filtros-vendas" role="group" aria-label="Contagens do comparativo">
              <Select label="Contagem inicial" value={inicialEscolhida} onChange={(e) => setInicial(e.target.value)}>
                {opcoes}
              </Select>
              <Select label="Contagem final" value={final} onChange={(e) => setFinal(e.target.value)}>
                <option value="">Hoje</option>
                {aprovadas
                  .filter((c) => c.id !== inicialEscolhida)
                  .map((c) => (
                    <option key={c.id} value={c.id}>
                      {dia(c.abertaEm)}
                    </option>
                  ))}
              </Select>
            </div>
            <Consulta
              consulta={cmv}
              carregando="Carregando o CMV teórico e real"
              falha="Não foi possível carregar o CMV teórico e real."
            >
              {(r) =>
                r.insumos.length === 0 ? (
                  <EmptyState title="Nenhum insumo neste intervalo.">
                    Escolha outro par de contagens para comparar.
                  </EmptyState>
                ) : (
                  <>
                    <StatGrid label="Resumo do CMV teórico e real">
                      <StatCard
                        label="Teórico"
                        value={dinheiro(r.teoricoCentavos)}
                        note="Pelas saídas de venda, cortesia e brinde."
                      />
                      <StatCard
                        label="Real"
                        value={dinheiro(r.realCentavos)}
                        note="Saldo inicial + entradas − saldo contado."
                      />
                      <StatCard
                        label="Perdas"
                        value={dinheiro(r.perdasCentavos)}
                        note="Perdas e consumo interno registrados."
                      />
                      <StatCard
                        label="Não explicada"
                        value={dinheiro(r.naoExplicadaCentavos)}
                        note="Real − teórico − perdas."
                        tone={Number(r.naoExplicadaCentavos) === 0 ? undefined : "alert"}
                      />
                    </StatGrid>
                    {r.insumos.some((i) => i.semContagem) ? (
                      <Notice tone="info">Insumos sem contagem nas pontas não entram nos totais.</Notice>
                    ) : null}
                    <Quadro<Categoria>
                      titulo="Por categoria"
                      descricao="Resumo por categoria de insumo."
                      lista={lista}
                      linhas={r.categorias}
                      chave={(c) => c.categoria}
                      colunas={colunasDeCategoria}
                      item={(c) => ({
                        titulo: c.categoria,
                        detalhe: `Teórico ${dinheiro(c.teoricoCentavos)} · real ${dinheiro(c.realCentavos)} · perdas ${dinheiro(c.perdasCentavos)}`,
                        fim: <b className="f4-num">{dinheiro(c.naoExplicadaCentavos)}</b>,
                      })}
                    />
                    <Quadro<Insumo>
                      titulo="Por insumo"
                      descricao="Quantidade e valor, teórico contra real."
                      lista={lista}
                      linhas={r.insumos}
                      chave={(i) => i.insumoId}
                      colunas={colunasDeInsumo}
                      item={(i) => ({
                        titulo: i.nome,
                        detalhe: i.semContagem
                          ? "Sem contagem"
                          : `Teórico ${quantidade(i.teoricoQuantidade, i.unidadeBase)} · real ${quantidade(i.realQuantidade, i.unidadeBase)} · perdas ${quantidade(i.perdasQuantidade, i.unidadeBase)}`,
                        fim: i.semContagem ? (
                          <ToneBadge tone="neutral">Sem contagem</ToneBadge>
                        ) : (
                          <b className="f4-num">{dinheiro(i.naoExplicadaCentavos)}</b>
                        ),
                      })}
                    />
                  </>
                )
              }
            </Consulta>
          </>
        )
      }
    </Consulta>
  );
}

const colunasDeCategoria: readonly Column<Categoria>[] = [
  { key: "categoria", header: "Categoria", cell: (c) => <b>{c.categoria}</b> },
  { key: "insumos", header: "Insumos", align: "end", cell: (c) => <span className="f4-num">{Number(c.insumos)}</span> },
  {
    key: "teorico",
    header: "Teórico",
    align: "end",
    cell: (c) => <span className="f4-num">{dinheiro(c.teoricoCentavos)}</span>,
  },
  {
    key: "real",
    header: "Real",
    align: "end",
    cell: (c) => <span className="f4-num">{dinheiro(c.realCentavos)}</span>,
  },
  {
    key: "perdas",
    header: "Perdas",
    align: "end",
    cell: (c) => <span className="f4-num">{dinheiro(c.perdasCentavos)}</span>,
  },
  {
    key: "nao",
    header: "Não explicada",
    align: "end",
    cell: (c) => <span className="f4-num">{dinheiro(c.naoExplicadaCentavos)}</span>,
  },
];

const colunasDeInsumo: readonly Column<Insumo>[] = [
  { key: "insumo", header: "Insumo", cell: (i) => <b>{i.nome}</b> },
  { key: "categoria", header: "Categoria", cell: (i) => i.categoria },
  {
    key: "teorico",
    header: "Teórico",
    align: "end",
    cell: (i) => (
      <span className="f4-num">
        {i.semContagem ? "—" : `${quantidade(i.teoricoQuantidade, i.unidadeBase)} · ${dinheiro(i.teoricoCentavos)}`}
      </span>
    ),
  },
  {
    key: "real",
    header: "Real",
    align: "end",
    cell: (i) => (
      <span className="f4-num">
        {i.semContagem ? "—" : `${quantidade(i.realQuantidade, i.unidadeBase)} · ${dinheiro(i.realCentavos)}`}
      </span>
    ),
  },
  {
    key: "perdas",
    header: "Perdas",
    align: "end",
    cell: (i) => (
      <span className="f4-num">
        {i.semContagem ? "—" : `${quantidade(i.perdasQuantidade, i.unidadeBase)} · ${dinheiro(i.perdasCentavos)}`}
      </span>
    ),
  },
  {
    key: "nao",
    header: "Não explicada",
    align: "end",
    cell: (i) =>
      i.semContagem ? (
        <ToneBadge tone="neutral">Sem contagem</ToneBadge>
      ) : (
        <span className="f4-num">
          {quantidade(i.naoExplicadaQuantidade, i.unidadeBase)} · {dinheiro(i.naoExplicadaCentavos)}
        </span>
      ),
  },
];
