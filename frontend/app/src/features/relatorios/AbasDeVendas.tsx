import type { components } from "@flow4tech/api-client";
import {
  Button,
  EmptyState,
  formatBRL,
  Notice,
  SectionCard,
  SegmentedControl,
  Select,
  StatCard,
  StatGrid,
  Toast,
  ToneBadge,
} from "@flow4tech/design-system";
import type { UseQueryResult } from "@tanstack/react-query";
import { useState } from "react";
import { Consulta, Quadro } from "./AbasDeFechamento";
import { exportarRelatorio, type Intervalo, type RelatorioExportavel } from "./dados";
import {
  chaveDoGarcom,
  chaveDoProduto,
  DIAS_DA_SEMANA,
  type FiltrosDeVendas,
  filtrosLigados,
  horaEmPalavras,
  METODOS,
  nomeDoOperador,
  ORDENS_DOS_PRODUTOS,
  PERIODOS,
  type Periodo,
  periodoEmPalavras,
  pluralizar,
  pontosEmPorcento,
  porcento,
  rotuloDoMetodo,
  SEM_FILTROS,
  variacaoEmPalavras,
  variacaoEmPontos,
} from "./logica";
import { OrigemDoNumero, SeloDeOrigem } from "./OrigemDoNumero";

type PorGarcom = components["schemas"]["VendasPorGarcomDto"];
type VendaDoGarcom = components["schemas"]["VendaDoGarcomDto"];
type PorProduto = components["schemas"]["VendasPorProdutoDto"];
type VendaDoProduto = components["schemas"]["VendaDoProdutoDto"];
type Pico = components["schemas"]["PicoDeVendasDto"];

const dinheiro = (centavos: number | string) => formatBRL(Number(centavos));

interface OpcoesDeCategoria {
  carregando: boolean;
  /** `null`: the menu could not be read (no right, or the request failed). */
  lista: readonly { id: string; nome: string }[] | null;
}

interface BarraProps {
  periodo: Periodo;
  onPeriodo: (p: Periodo) => void;
  intervalo: Intervalo;
  filtros: FiltrosDeVendas;
  onFiltros: (f: FiltrosDeVendas) => void;
  garcons: ReadonlyMap<string, string>;
  categorias: OpcoesDeCategoria;
  relatorio: RelatorioExportavel;
  /** Only with the right `relatorio:exportar`. */
  podeExportar: boolean;
  /** The report on screen has nothing to export (loading, failed or empty). */
  semDados: boolean;
  comOrdem?: boolean;
}

/** The period, the filters of the sales reports and the export, in one block under the tabs. */
export function BarraDeVendas({
  periodo,
  onPeriodo,
  intervalo,
  filtros,
  onFiltros,
  garcons,
  categorias,
  relatorio,
  podeExportar,
  semDados,
  comOrdem = false,
}: BarraProps) {
  const [exportando, setExportando] = useState(false);
  const [aviso, setAviso] = useState<string | null>(null);

  async function exportar() {
    setExportando(true);
    setAviso(null);
    const resultado = await exportarRelatorio(relatorio, intervalo, filtros);
    setExportando(false);
    document.querySelector<HTMLElement>(".relatorios-exportar")?.blur();
    setAviso(
      resultado === "ok"
        ? "Arquivo CSV gerado com o período e os filtros da tela."
        : resultado === "negado"
          ? "Você não tem permissão para exportar este relatório."
          : "Não foi possível exportar. Tente de novo.",
    );
  }

  const motivo = "Não há vendas para exportar neste período.";
  const mudar = (parcial: Partial<FiltrosDeVendas>) => onFiltros({ ...filtros, ...parcial });
  const ligados = filtrosLigados(filtros);
  const semGarcons = garcons.size === 0;
  const semCategorias = categorias.lista === null || categorias.lista.length === 0;
  const pessoas = [...garcons].sort((a, b) => a[1].localeCompare(b[1], "pt-BR"));
  return (
    <div className="relatorios-periodo relatorios-barra-vendas">
      <div className="relatorios-barra-linha">
        <SegmentedControl label="Período" options={PERIODOS} value={periodo} onChange={onPeriodo} />
        {comOrdem ? (
          <SegmentedControl
            label="Ordenar por"
            options={ORDENS_DOS_PRODUTOS}
            value={filtros.ordem}
            onChange={(ordem) => mudar({ ordem })}
          />
        ) : null}
      </div>
      <div className="relatorios-filtros-vendas" role="group" aria-label="Filtros">
        <Select
          label="Garçom"
          value={filtros.garcomId}
          disabled={semGarcons}
          onChange={(e) => mudar({ garcomId: e.target.value })}
        >
          <option value="">{semGarcons ? "Indisponível para o seu perfil" : "Todos"}</option>
          {pessoas.map(([id, nome]) => (
            <option key={id} value={id}>
              {nome}
            </option>
          ))}
        </Select>
        <Select label="Forma de pagamento" value={filtros.metodo} onChange={(e) => mudar({ metodo: e.target.value })}>
          <option value="">Todas</option>
          {METODOS.map((m) => (
            <option key={m} value={m}>
              {rotuloDoMetodo(m)}
            </option>
          ))}
        </Select>
        <Select
          label="Categoria"
          value={filtros.categoriaId}
          disabled={categorias.carregando || semCategorias}
          onChange={(e) => mudar({ categoriaId: e.target.value })}
        >
          <option value="">
            {categorias.carregando ? "Carregando…" : semCategorias ? "Indisponível para o seu perfil" : "Todas"}
          </option>
          {(categorias.lista ?? []).map((c) => (
            <option key={c.id} value={c.id}>
              {c.nome}
            </option>
          ))}
        </Select>
      </div>
      <div className="relatorios-barra-acoes">
        <Button
          className="relatorios-limpar"
          variant="ghost"
          disabled={ligados === 0}
          onClick={() => onFiltros({ ...SEM_FILTROS, ordem: filtros.ordem })}
        >
          {ligados === 0 ? "Limpar filtros" : `Limpar ${pluralizar(ligados, "filtro", "filtros")}`}
        </Button>
        {podeExportar ? (
          <Button
            className="relatorios-exportar"
            variant="secondary"
            loading={exportando}
            disabled={semDados}
            title={semDados ? motivo : undefined}
            aria-describedby={semDados ? "relatorios-exportar-motivo" : undefined}
            onClick={() => void exportar()}
          >
            Exportar CSV
          </Button>
        ) : null}
        {podeExportar && semDados ? (
          <span id="relatorios-exportar-motivo" className="f4-visually-hidden">
            {motivo}
          </span>
        ) : null}
      </div>
      {aviso ? <Toast message={aviso} durationMs={5000} onExpire={() => setAviso(null)} /> : null}
    </div>
  );
}

/** The designed empty state of a sales report: one sentence, and the way out when filters caused it. */
function SemVendas({ filtrado, limpar }: { filtrado: boolean; limpar: () => void }) {
  return (
    <EmptyState
      title={filtrado ? "Nenhuma venda com esses filtros." : "Nenhuma venda neste período."}
      action={
        filtrado ? (
          <Button variant="secondary" onClick={limpar}>
            Limpar filtros
          </Button>
        ) : undefined
      }
    >
      {filtrado
        ? "Tire um filtro ou mude o período para ver mais comandas."
        : "Os números aparecem quando houver comandas fechadas no período. Mude o período para ver outros dias."}
    </EmptyState>
  );
}

interface AbaProps<T> {
  consulta: UseQueryResult<T>;
  lista: boolean;
  filtrado: boolean;
  limpar: () => void;
}

/* ----- Por garçom ----- */

export function AbaGarcom({
  consulta,
  nomes,
  lista,
  filtrado,
  limpar,
}: AbaProps<PorGarcom> & { nomes: ReadonlyMap<string, string> }) {
  return (
    <Consulta
      consulta={consulta}
      forma={{ cartoes: 4, quadros: 1 }}
      carregando="Carregando as vendas por garçom"
      falha="Não foi possível carregar as vendas por garçom."
    >
      {(v) => {
        const comandas = Number(v.comandas);
        const origem = <OrigemDoNumero atual={v.origem} anterior={v.anterior?.origem} />;
        if (comandas === 0 && v.garcons.length === 0) {
          return (
            <>
              {origem}
              <SemVendas filtrado={filtrado} limpar={limpar} />
            </>
          );
        }

        const a = v.anterior;
        const ticketAnterior = Number(a.comandas) > 0 ? Number(a.totalCentavos) / Number(a.comandas) : 0;
        const total = Number(v.totalCentavos);
        const nomeDe = (g: VendaDoGarcom) =>
          g.garcomId === null ? (g.nome ?? "Sem garçom registrado") : nomeDoOperador(g.garcomId, nomes);
        return (
          <>
            {origem}
            <StatGrid label="Resumo das vendas por garçom">
              <StatCard
                label="Vendas"
                value={dinheiro(v.totalCentavos)}
                note={variacaoEmPalavras(a.variacaoDoTotalPontosBase, a)}
              />
              <StatCard
                label="Comandas"
                value={comandas}
                note={variacaoEmPalavras(variacaoEmPontos(comandas, Number(a.comandas)), a)}
              />
              <StatCard
                label="Ticket médio"
                value={v.ticketMedioCentavos === null ? "—" : dinheiro(v.ticketMedioCentavos)}
                note={variacaoEmPalavras(
                  v.ticketMedioCentavos === null
                    ? null
                    : variacaoEmPontos(Number(v.ticketMedioCentavos), ticketAnterior),
                  a,
                )}
              />
              <StatCard
                label="Itens vendidos"
                value={Number(v.itens)}
                note={variacaoEmPalavras(a.variacaoDosItensPontosBase, a)}
              />
            </StatGrid>
            <Quadro<VendaDoGarcom>
              titulo="Vendas por garçom"
              descricao={`${periodoEmPalavras(v.de, v.ate)}, do que mais vendeu para o que menos vendeu.`}
              lista={lista}
              linhas={v.garcons}
              chave={(g) => chaveDoGarcom(g.garcomId, g.nome)}
              colunas={[
                {
                  key: "garcom",
                  header: "Garçom",
                  cell: (g) => (
                    <span className="relatorios-com-selo">
                      <b>{nomeDe(g)}</b>
                      <SeloDeOrigem origem={g.origem} />
                    </span>
                  ),
                },
                {
                  key: "comandas",
                  header: "Comandas",
                  align: "end",
                  cell: (g) => <span className="f4-num">{Number(g.comandas)}</span>,
                },
                {
                  key: "ticket",
                  header: "Ticket médio",
                  align: "end",
                  cell: (g) => (
                    <span className="f4-num">
                      {g.ticketMedioCentavos === null ? "—" : dinheiro(g.ticketMedioCentavos)}
                    </span>
                  ),
                },
                {
                  key: "itens",
                  header: "Itens",
                  align: "end",
                  cell: (g) => <span className="f4-num">{Number(g.itens)}</span>,
                },
                {
                  key: "total",
                  header: "Vendas",
                  align: "end",
                  cell: (g) => <span className="f4-num">{dinheiro(g.totalCentavos)}</span>,
                },
                {
                  key: "parte",
                  header: "% do total",
                  align: "end",
                  cell: (g) => <span className="f4-num">{porcento(Number(g.totalCentavos), total)}%</span>,
                },
              ]}
              item={(g) => ({
                titulo: (
                  <span className="relatorios-com-selo">
                    {nomeDe(g)}
                    <SeloDeOrigem origem={g.origem} />
                  </span>
                ),
                detalhe: `${pluralizar(Number(g.comandas), "comanda", "comandas")} · ${pluralizar(Number(g.itens), "item", "itens")} · ${porcento(Number(g.totalCentavos), total)}% do total`,
                fim: <b className="f4-num">{dinheiro(g.totalCentavos)}</b>,
              })}
            />
          </>
        );
      }}
    </Consulta>
  );
}

/* ----- Produtos ----- */

export function AbaProdutos({ consulta, lista, filtrado, limpar }: AbaProps<PorProduto>) {
  return (
    <Consulta
      consulta={consulta}
      forma={{ cartoes: 3, quadros: 1 }}
      carregando="Carregando as vendas por produto"
      falha="Não foi possível carregar as vendas por produto."
    >
      {(v) => {
        const origem = <OrigemDoNumero atual={v.origem} anterior={v.anterior?.origem} />;
        if (v.produtos.length === 0) {
          return (
            <>
              {origem}
              <SemVendas filtrado={filtrado} limpar={limpar} />
            </>
          );
        }

        const a = v.anterior;
        const totalDeProdutos = Number(v.totalDeProdutos);
        const aviso =
          totalDeProdutos > v.produtos.length
            ? `A lista mostra os ${v.produtos.length} primeiros de ${totalDeProdutos} produtos; os totais cobrem todos.`
            : undefined;
        return (
          <>
            {origem}
            <div className="relatorios-tres">
              <StatGrid label="Resumo das vendas por produto">
                <StatCard
                  label="Receita"
                  value={dinheiro(v.receitaCentavos)}
                  note={variacaoEmPalavras(a.variacaoDaReceitaPontosBase, a)}
                />
                <StatCard
                  label="Unidades vendidas"
                  value={Number(v.quantidade)}
                  note={variacaoEmPalavras(a.variacaoDaQuantidadePontosBase, a)}
                />
                <StatCard label="Produtos diferentes" value={totalDeProdutos} note={periodoEmPalavras(v.de, v.ate)} />
              </StatGrid>
            </div>
            <Quadro<VendaDoProduto>
              titulo="Produtos mais vendidos"
              descricao={`Do que mais vendeu para o que menos vendeu, por ${v.ordem === "receita" ? "receita" : "quantidade"}.`}
              lista={lista}
              linhas={v.produtos}
              chave={(p) => chaveDoProduto(p.produtoId, p.produtoNome)}
              aviso={aviso}
              colunas={[
                {
                  key: "posicao",
                  header: "#",
                  cell: (p) => <span className="f4-num">{v.produtos.indexOf(p) + 1}</span>,
                },
                {
                  key: "produto",
                  header: "Produto",
                  cell: (p) => (
                    <span className="relatorios-com-selo">
                      <b>{p.produtoNome}</b>
                      <SeloDeOrigem origem={p.origem} />
                    </span>
                  ),
                },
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
                {
                  key: "parte",
                  header: "Participação",
                  align: "end",
                  cell: (p) => (
                    <span className="f4-num">
                      {p.participacaoPontosBase === null ? "—" : pontosEmPorcento(p.participacaoPontosBase)}
                    </span>
                  ),
                },
              ]}
              item={(p) => ({
                titulo: (
                  <span className="relatorios-com-selo">
                    {`${v.produtos.indexOf(p) + 1}. ${p.produtoNome}`}
                    <SeloDeOrigem origem={p.origem} />
                  </span>
                ),
                detalhe: `${pluralizar(Number(p.quantidade), "vendido", "vendidos")}${p.participacaoPontosBase === null ? "" : ` · ${pontosEmPorcento(p.participacaoPontosBase)} da receita`}${p.origem === "misto" && Number(p.quantidadeLegado) > 0 ? ` · ${Number(p.quantidadeLegado)} do sistema antigo` : ""}`,
                fim: <b className="f4-num">{dinheiro(p.receitaCentavos)}</b>,
              })}
            />
          </>
        );
      }}
    </Consulta>
  );
}

/* ----- Pico de vendas ----- */

interface LinhaDeBarra {
  chave: string;
  rotulo: string;
  comandas: number;
  total: number;
  maior: boolean;
}

function BarrasDe({ linhas, maximo, rotulo }: { linhas: readonly LinhaDeBarra[]; maximo: number; rotulo: string }) {
  return (
    <ul className="relatorios-metodos" aria-label={rotulo}>
      {linhas.map((l) => (
        <li key={l.chave}>
          <div className="relatorios-metodo-linha">
            <span className="relatorios-metodo-nome">
              {l.rotulo}
              <span className="relatorios-nota f4-num">{pluralizar(l.comandas, "comanda", "comandas")}</span>
              {l.maior ? <ToneBadge tone="success">Mais forte</ToneBadge> : null}
            </span>
            <b className="f4-num">{dinheiro(l.total)}</b>
          </div>
          <div className="relatorios-barra" aria-hidden="true">
            <div style={{ width: `${porcento(l.total, maximo)}%` }} />
          </div>
        </li>
      ))}
    </ul>
  );
}

export function AbaPico({ consulta, filtrado, limpar }: Omit<AbaProps<Pico>, "lista">) {
  return (
    <Consulta
      consulta={consulta}
      forma={{ cartoes: 4, lado: true }}
      carregando="Carregando o pico de vendas"
      falha="Não foi possível carregar o pico de vendas."
    >
      {(v) => {
        const comandas = Number(v.comandas);
        if (comandas === 0 || v.pico === null) {
          return (
            <>
              <OrigemDoNumero atual={v.origem} />
              <SemVendas filtrado={filtrado} limpar={limpar} />
            </>
          );
        }

        const horas = v.porHora.filter((h) => Number(h.comandas) > 0);
        const maiorHora = Math.max(...horas.map((h) => Number(h.totalCentavos)), 0);
        const maiorDia = Math.max(...v.porDiaDaSemana.map((d) => Number(d.totalCentavos)), 0);
        const porHora: LinhaDeBarra[] = horas.map((h) => ({
          chave: String(h.hora),
          rotulo: horaEmPalavras(h.hora),
          comandas: Number(h.comandas),
          total: Number(h.totalCentavos),
          maior: Number(h.totalCentavos) === maiorHora,
        }));
        const porDia: LinhaDeBarra[] = v.porDiaDaSemana
          .filter((d) => Number(d.comandas) > 0)
          .sort((x, y) => Number(x.diaDaSemana) - Number(y.diaDaSemana))
          .map((d) => ({
            chave: String(d.diaDaSemana),
            rotulo: DIAS_DA_SEMANA[Number(d.diaDaSemana)] ?? String(d.diaDaSemana),
            comandas: Number(d.comandas),
            total: Number(d.totalCentavos),
            maior: maiorDia > 0 && Number(d.totalCentavos) === maiorDia,
          }));
        const pico = v.pico;
        const semHorario = Number(v.comandasSemHorario);
        return (
          <>
            <OrigemDoNumero atual={v.origem} />
            <StatGrid label="Resumo do pico de vendas">
              <StatCard
                label="Pico"
                value={`${(DIAS_DA_SEMANA[Number(pico.diaDaSemana)] ?? "").slice(0, 3)}, ${horaEmPalavras(pico.hora)}`}
                note={`${dinheiro(pico.totalCentavos)} em ${pluralizar(Number(pico.comandas), "comanda", "comandas")}.`}
              />
              <StatCard
                label="Hora mais forte"
                value={horaEmPalavras(horas.find((h) => Number(h.totalCentavos) === maiorHora)?.hora ?? pico.hora)}
                note={`${dinheiro(maiorHora)} no período.`}
              />
              <StatCard
                label="Dia mais forte"
                value={(DIAS_DA_SEMANA[Number(porDia.find((d) => d.maior)?.chave ?? pico.diaDaSemana)] ?? "").replace(
                  "-feira",
                  "",
                )}
                note={`${dinheiro(maiorDia)} no período.`}
              />
              <StatCard
                label="Comandas analisadas"
                value={comandas}
                note={
                  semHorario > 0
                    ? `${pluralizar(semHorario, "comanda sem horário registrado", "comandas sem horário registrado")}.`
                    : periodoEmPalavras(v.de, v.ate)
                }
              />
            </StatGrid>
            <div className="relatorios-duas">
              <SectionCard title="Por horário" description="Quanto cada hora do dia vendeu no período.">
                <BarrasDe linhas={porHora} maximo={maiorHora} rotulo="Vendas por horário" />
              </SectionCard>
              <SectionCard title="Por dia da semana" description="O dia conta pelo dia da casa, madrugada inclusa.">
                <BarrasDe linhas={porDia} maximo={maiorDia} rotulo="Vendas por dia da semana" />
              </SectionCard>
            </div>
          </>
        );
      }}
    </Consulta>
  );
}
