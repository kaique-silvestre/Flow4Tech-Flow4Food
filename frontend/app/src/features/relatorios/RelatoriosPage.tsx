import type { components } from "@flow4tech/api-client";
import {
  BottomSheet,
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  LogItem,
  LogList,
  Notice,
  Pagination,
  SectionCard,
  SegmentedControl,
  Select,
  Skeleton,
  StatCard,
  StatGrid,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  TextField,
  ToneBadge,
  useFaixa,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { getRouteApi, Link } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { useFuncionalidades } from "../sessao/funcionalidades";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { AbaCardapio } from "./AbaCardapio";
import { AbaCustos } from "./AbaCustos";
import { AbaDre } from "./AbaDre";
import { AbaEventos } from "./AbaEventos";
import { AbaPeriodoLongo } from "./AbaPeriodoLongo";
import { AbaCaixa, AbaCmv, AbaPerdas } from "./AbasDeFechamento";
import { AbaGarcom, AbaPico, AbaProdutos, BarraDeVendas } from "./AbasDeVendas";
import { AbaTempos } from "./AbaTempos";
import { AbaUnidades } from "./AbaUnidades";
import { AbaArquivo, OfertaDeRestauracao } from "./ArquivoDosMeses";
import {
  DRE_PADRAO,
  type OpcoesDoDre,
  Recusado,
  useCategoriasDoFiltro,
  useCmvPorProduto,
  useDre,
  useEngenhariaDeCardapio,
  useFechamentoDeCaixa,
  useHistorico,
  useNomesDasContas,
  usePerdasECortesias,
  usePicoDeVendas,
  useVendasDoDia,
  useVendasPorGarcom,
  useVendasPorProduto,
} from "./dados";
import { PERMISSAO_DE_RESTAURAR } from "./dadosDoArquivo";
import { ExportarVendasDoPeriodo } from "./ExportarVendasDoPeriodo";
import {
  buscaDeRelatorios,
  dataCurta,
  diaSemMovimento,
  ESTADOS,
  estadoConhecido,
  filtrosLigados,
  intervaloDoPeriodo,
  nomeDoOperador,
  PERIODOS,
  type Periodo,
  porcento,
  ROTULO_DO_ESTADO,
  rotuloDoMetodo,
  SEM_FILTROS,
  TAMANHO_DA_PAGINA,
  TOM_DO_ESTADO,
} from "./logica";
import { OrigemDoNumero } from "./OrigemDoNumero";
import { VendasDoSistemaAntigo } from "./VendasDoSistemaAntigo";
import "./relatorios.css";

const rota = getRouteApi("/app/gestao/relatorios");
const SEM_PERMISSAO = "Você não tem permissão para ver os relatórios.";
type Aba =
  | "vendas"
  | "garcom"
  | "produtos"
  | "pico"
  | "caixa"
  | "perdas"
  | "tempos"
  | "cmv"
  | "custos"
  | "dre"
  | "cardapio"
  | "eventos"
  | "periodo"
  | "unidades"
  | "arquivo";

type Vendas = components["schemas"]["VendasDoDiaDto"];
type Comanda = components["schemas"]["ComandaDoHistoricoDto"];

const ROTULO_DA_ABA: Record<Aba, string> = {
  vendas: "Vendas",
  garcom: "Por garçom",
  produtos: "Produtos",
  pico: "Pico de vendas",
  caixa: "Caixa",
  perdas: "Perdas e cortesias",
  tempos: "Tempos da cozinha",
  cmv: "CMV por produto",
  custos: "CMV teórico × real",
  dre: "DRE",
  cardapio: "Engenharia de cardápio",
  eventos: "Eventos",
  periodo: "Período longo",
  unidades: "Comparativo de unidades",
  arquivo: "Meses arquivados",
};

const dinheiro = (centavos: number | string) => formatBRL(Number(centavos));
const hora = (instante: string | null) =>
  instante ? new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" }).format(new Date(instante)) : "—";

/** The shape of what is coming: four cards, two cards side by side, then the table. */
function EsqueletoDoRelatorio() {
  return (
    <div className="relatorios-esqueleto" role="status" aria-label="Carregando as vendas">
      <div className="relatorios-esqueleto-cartoes">
        {[0, 1, 2, 3].map((i) => (
          <span key={i} className="relatorios-bloco" style={{ height: 88 }} />
        ))}
      </div>
      <div className="relatorios-duas">
        <span className="relatorios-bloco" style={{ height: 180 }} />
        <span className="relatorios-bloco" style={{ height: 180 }} />
      </div>
      <span className="relatorios-bloco" style={{ height: 240 }} />
    </div>
  );
}

function Indicadores({ vendas }: { vendas: Vendas }) {
  const t = vendas.totais;
  return (
    <StatGrid label="Resumo do dia">
      <StatCard
        label="Vendas líquidas"
        value={dinheiro(t.liquidoCentavos)}
        note={`${dinheiro(t.aplicadoCentavos)} recebidos − ${dinheiro(t.estornadoCentavos)} estornados`}
      />
      <StatCard
        label="Comandas fechadas"
        value={Number(t.comandasFechadas)}
        note={`${Number(t.comandasCanceladas)} ${Number(t.comandasCanceladas) === 1 ? "cancelada" : "canceladas"}`}
      />
      <StatCard
        label="Ticket médio"
        value={t.ticketMedioCentavos === null ? "—" : dinheiro(t.ticketMedioCentavos)}
        note={t.ticketMedioCentavos === null ? "Nenhuma comanda fechada no dia." : "Venda líquida por comanda fechada."}
      />
      <StatCard
        label="Gorjetas"
        value={dinheiro(t.gorjetaCentavos)}
        note={`${Number(t.pagamentos)} ${Number(t.pagamentos) === 1 ? "pagamento" : "pagamentos"}, ${Number(t.estornos)} ${Number(t.estornos) === 1 ? "estorno" : "estornos"}`}
      />
    </StatGrid>
  );
}

/** Each method with its net amount and a bar of its share of the day. */
function FormasDePagamento({ vendas }: { vendas: Vendas }) {
  const total = vendas.porMetodo.reduce((soma, m) => soma + Math.max(0, Number(m.liquidoCentavos)), 0);
  return (
    <SectionCard title="Formas de pagamento" description="Valor líquido de cada forma no dia.">
      {vendas.porMetodo.length === 0 ? (
        <p className="relatorios-nota">
          {vendas.legado
            ? "Este dia veio do sistema antigo, sem pagamentos individuais. As formas de pagamento estão no quadro do dia importado."
            : "Nenhum pagamento neste dia."}
        </p>
      ) : (
        <ul className="relatorios-metodos">
          {vendas.porMetodo.map((m) => (
            <li key={m.metodo}>
              <div className="relatorios-metodo-linha">
                <span>{rotuloDoMetodo(m.metodo)}</span>
                <b className="f4-num">{dinheiro(m.liquidoCentavos)}</b>
              </div>
              <div className="relatorios-barra" aria-hidden="true">
                <div style={{ width: `${porcento(Number(m.liquidoCentavos), total)}%` }} />
              </div>
              <span className="relatorios-nota f4-num">
                {Number(m.pagamentos)} {Number(m.pagamentos) === 1 ? "pagamento" : "pagamentos"}
                {Number(m.estornos) > 0
                  ? ` · ${Number(m.estornos)} estornado${Number(m.estornos) === 1 ? "" : "s"}`
                  : ""}
              </span>
            </li>
          ))}
        </ul>
      )}
    </SectionCard>
  );
}

function PorOperador({ vendas, nomes }: { vendas: Vendas; nomes: ReadonlyMap<string, string> }) {
  return (
    <SectionCard title="Por operador" description="Quem registrou os pagamentos e os estornos.">
      {vendas.porOperador.length === 0 ? (
        <p className="relatorios-nota">
          {vendas.legado
            ? "Este dia veio do sistema antigo, sem pagamentos individuais nem operadores."
            : "Nenhum operador registrou pagamentos neste dia."}
        </p>
      ) : (
        <LogList label="Vendas por operador">
          {vendas.porOperador.map((o) => (
            <LogItem
              key={o.operadorId}
              title={nomeDoOperador(o.operadorId, nomes)}
              detail={`${Number(o.pagamentos)} ${Number(o.pagamentos) === 1 ? "pagamento" : "pagamentos"} · ${Number(o.estornos)} ${Number(o.estornos) === 1 ? "estorno" : "estornos"}`}
              end={<b className="f4-num">{dinheiro(o.liquidoCentavos)}</b>}
            />
          ))}
        </LogList>
      )}
    </SectionCard>
  );
}

const estadoDe = (c: Comanda) => (estadoConhecido(c.estado) ? c.estado : "fechada");
const metodosDe = (c: Comanda) => c.metodos.map(rotuloDoMetodo).join(", ") || "—";

function Selo({ comanda }: { comanda: Comanda }) {
  const estado = estadoDe(comanda);
  return <ToneBadge tone={TOM_DO_ESTADO[estado]}>{ROTULO_DO_ESTADO[estado]}</ToneBadge>;
}

function ListaDoHistorico({
  comandas,
  nomes,
  celular,
}: {
  comandas: readonly Comanda[];
  nomes: ReadonlyMap<string, string>;
  celular: boolean;
}) {
  if (celular) {
    return (
      <LogList label="Comandas do dia">
        {comandas.map((c) => (
          <LogItem
            key={c.comandaId}
            title={
              <>
                Comanda {Number(c.numero)} <Selo comanda={c} />
              </>
            }
            detail={`${hora(c.encerradaEm ?? c.abertaEm)} · ${nomeDoOperador(c.encerradaPor ?? c.garcomId, nomes)} · ${metodosDe(c)}`}
            end={<b className="f4-num">{c.totalCentavos === null ? "—" : dinheiro(c.totalCentavos)}</b>}
          />
        ))}
      </LogList>
    );
  }

  const colunas: Column<Comanda>[] = [
    { key: "numero", header: "Comanda", cell: (c) => <b className="f4-num">{Number(c.numero)}</b> },
    { key: "estado", header: "Situação", cell: (c) => <Selo comanda={c} /> },
    { key: "hora", header: "Hora", cell: (c) => <span className="f4-num">{hora(c.encerradaEm ?? c.abertaEm)}</span> },
    { key: "garcom", header: "Garçom", cell: (c) => nomeDoOperador(c.garcomId, nomes) },
    {
      key: "encerrada",
      header: "Encerrada por",
      cell: (c) => (c.encerradaPor ? nomeDoOperador(c.encerradaPor, nomes) : "—"),
    },
    { key: "metodos", header: "Formas", cell: metodosDe },
    {
      key: "total",
      header: "Total",
      align: "end",
      cell: (c) => <span className="f4-num">{c.totalCentavos === null ? "—" : dinheiro(c.totalCentavos)}</span>,
    },
  ];
  return <DataTable caption="Comandas do dia" columns={colunas} rows={comandas} rowKey={(c) => c.comandaId} />;
}

/**
 * Reports at /gestao/relatorios, first slice: the sales of one operating day (read model) and the history of its comandas with filters.
 * Prototype: `screen=relatorios` (tab Vendas): header, summary cards, "Formas de pagamento" and the per-person table; the history list follows the phone and desk list pattern.
 */
export function RelatoriosPage() {
  const permissoes = usePermissoes();
  const areas = useFuncionalidades();
  const faixa = useFaixa();
  const celular = faixa === "celular";
  const unidade = useContextoDaSessao()?.unidade;
  const { dia, pedido, mes, aba: abaDoEndereco } = rota.useSearch();
  const navigate = rota.useNavigate();
  const queryClient = useQueryClient();
  const podeVer = permissoes.carregado && permissoes.pode("relatorio:ver-vendas");
  const podeCaixa = permissoes.carregado && permissoes.pode("relatorio:ver-caixa");
  const podePerdas = permissoes.carregado && permissoes.pode("relatorio:ver-perdas");
  const podeCustos = permissoes.pode("relatorio:ver-custos");
  const podeDre = permissoes.carregado && permissoes.pode("financeiro:ver-dre");
  const abas = (
    [
      podeVer && "vendas",
      podeVer && "garcom",
      podeVer && "produtos",
      podeVer && "pico",
      podeCaixa && "caixa",
      podePerdas && "perdas",
      permissoes.pode("relatorio:ver-cozinha") && "tempos",
      podeVer && "cmv",
      podeVer && podeCustos && "custos",
      podeDre && "dre",
      podeVer && podeCustos && "cardapio",
      areas.ligadaComCerteza("resultado-de-evento") && permissoes.pode("evento:ver-resultado") && "eventos",
      podeVer && "periodo",
      permissoes.pode("relatorio:ver-todas-unidades") && "unidades",
      permissoes.pode(PERMISSAO_DE_RESTAURAR) && "arquivo",
    ] as const
  ).filter((a): a is Aba => a !== false);
  const [abaEscolhida, setAbaEscolhida] = useState<Aba>(pedido || mes ? "periodo" : "vendas");
  // The address opens a report also when the screen is already open on another one.
  useEffect(() => {
    if (abaDoEndereco) {
      setAbaEscolhida(abaDoEndereco);
    }
  }, [abaDoEndereco]);
  const aba = abas.includes(abaEscolhida) ? abaEscolhida : (abas[0] ?? "vendas");
  const podeExportar = permissoes.pode("relatorio:exportar");
  const [filtrosDeVendas, setFiltrosDeVendas] = useState(SEM_FILTROS);
  const [periodo, setPeriodo] = useState<Periodo>("hoje");
  const intervalo = intervaloDoPeriodo(periodo, new Date());
  const podeReconstruir = permissoes.pode("relatorio:reconstruir");
  const podeImportar = permissoes.pode("relatorio:importar-historico");
  const [digitado, setDigitado] = useState(dia ?? "");
  const [operadorId, setOperadorId] = useState("");
  const [metodo, setMetodo] = useState("");
  const [estado, setEstado] = useState("");
  const [pagina, setPagina] = useState(1);
  const [confirmando, setConfirmando] = useState(false);
  const [refazendo, setRefazendo] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);

  const vendas = useVendasDoDia(dia, podeVer);
  const historico = useHistorico({ dia, operadorId, metodo, estado, pagina, tamanho: TAMANHO_DA_PAGINA }, podeVer);
  const caixa = useFechamentoDeCaixa(intervalo, podeCaixa && aba === "caixa");
  const perdas = usePerdasECortesias(intervalo, podePerdas && aba === "perdas");
  const cmv = useCmvPorProduto(intervalo, podeVer && aba === "cmv");
  const [opcoesDoDre, setOpcoesDoDre] = useState<OpcoesDoDre>(DRE_PADRAO);
  const podeTodasUnidades = permissoes.pode("relatorio:ver-todas-unidades");
  const dre = useDre(intervalo, opcoesDoDre, podeDre && aba === "dre");
  const cardapio = useEngenhariaDeCardapio(intervalo, podeCustos && aba === "cardapio");
  const contas = useNomesDasContas(abas.length > 0);
  const nomes = contas.data ?? new Map<string, string>();
  const porGarcom = useVendasPorGarcom(intervalo, filtrosDeVendas, podeVer && aba === "garcom");
  const porProduto = useVendasPorProduto(intervalo, filtrosDeVendas, podeVer && aba === "produtos");
  const pico = usePicoDeVendas(intervalo, filtrosDeVendas, podeVer && aba === "pico");
  const emVendas = aba === "garcom" || aba === "produtos" || aba === "pico";
  const categorias = useCategoriasDoFiltro(podeVer && emVendas);
  const filtradoDeVendas = filtrosLigados(filtrosDeVendas) > 0;
  const limparFiltros = () => setFiltrosDeVendas((f) => ({ ...SEM_FILTROS, ordem: f.ordem }));

  useEffect(() => {
    setDigitado(dia ?? "");
  }, [dia]);

  if (permissoes.carregado && abas.length === 0) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  function irPara(outro: string | undefined) {
    setPagina(1);
    setOperadorId("");
    setMetodo("");
    setEstado("");
    setAviso(null);
    void navigate({ search: outro ? { dia: outro } : {}, replace: true });
  }

  async function reconstruir() {
    setRefazendo(true);
    setFalha(null);
    try {
      const { data } = await api.POST("/relatorios/reconstruir");
      if (data) {
        await queryClient.invalidateQueries({ queryKey: ["relatorios"] });
        setConfirmando(false);
        const ignorados = Number(data.ignorados);
        setAviso(
          `Números refeitos a partir de ${Number(data.eventos)} ${Number(data.eventos) === 1 ? "evento" : "eventos"}.${ignorados > 0 ? ` ${ignorados} ${ignorados === 1 ? "estorno sem pagamento foi ignorado" : "estornos sem pagamento foram ignorados"}.` : ""}`,
        );
      } else {
        setFalha("Não foi possível refazer os números. Tente de novo.");
      }
    } catch {
      setFalha("Sem conexão. Tente de novo quando a rede voltar.");
    } finally {
      setRefazendo(false);
    }
  }

  const diaNaTela = dia ? dataCurta(dia) : vendas.data ? dataCurta(vendas.data.dia) : "hoje";
  const comandas = historico.data?.comandas ?? [];
  const total = Number(historico.data?.total ?? 0);
  const filtrado = operadorId !== "" || metodo !== "" || estado !== "";
  // With a filter on, "empty" is about the filter; the day is empty only when the history agrees (it can hold an open comanda).
  const semMovimento =
    vendas.data !== undefined &&
    diaSemMovimento(vendas.data) &&
    vendas.data.legado === null &&
    !vendas.data.origem?.incluiLegado &&
    !filtrado &&
    historico.data !== undefined &&
    total === 0;
  // A day that looks empty is confirmed by the history before it is called empty: no flash of a summary of zeros.
  const esperando =
    vendas.isPending || (vendas.data !== undefined && diaSemMovimento(vendas.data) && !filtrado && historico.isPending);
  const mudou = (definir: (v: string) => void) => (e: { target: { value: string } }) => {
    definir(e.target.value);
    setPagina(1);
  };

  const comUnidade = (texto: string) => (celular || !unidade ? texto : `${texto} · ${unidade}`);
  const subtitulo =
    aba === "vendas"
      ? `${comUnidade("Vendas do dia")} · ${diaNaTela}`
      : comUnidade(
          {
            garcom: "Vendas por garçom",
            produtos: "Produtos mais vendidos",
            pico: "Pico de vendas",
            caixa: "Fechamento de caixa",
            perdas: "Perdas e cortesias",
            tempos: "Tempos da cozinha",
            cmv: "CMV por produto",
            custos: "CMV teórico × real por insumo",
            dre: "DRE gerencial",
            cardapio: "Engenharia de cardápio",
            eventos: "Ranking de eventos",
            periodo: "Período longo",
            unidades: "Comparativo de unidades",
            arquivo: "Meses arquivados",
          }[aba],
        );
  const barraDeVendas = (relatorio: "vendas-por-garcom" | "vendas-por-produto" | "pico-de-vendas") => (
    <BarraDeVendas
      periodo={periodo}
      onPeriodo={setPeriodo}
      intervalo={intervalo}
      filtros={filtrosDeVendas}
      onFiltros={setFiltrosDeVendas}
      garcons={nomes}
      categorias={{ carregando: categorias.isPending, lista: categorias.data ?? null }}
      relatorio={relatorio}
      podeExportar={podeExportar}
      semDados={
        relatorio === "vendas-por-garcom"
          ? porGarcom.data === undefined ||
            (Number(porGarcom.data.comandas) === 0 && porGarcom.data.garcons.length === 0)
          : relatorio === "vendas-por-produto"
            ? porProduto.data === undefined || porProduto.data.produtos.length === 0
            : pico.data === undefined || Number(pico.data.comandas) === 0 || pico.data.pico === null
      }
      comOrdem={relatorio === "vendas-por-produto"}
    />
  );
  const barraDePeriodo = (
    <div className="relatorios-periodo">
      <SegmentedControl label="Período" options={PERIODOS} value={periodo} onChange={setPeriodo} />
    </div>
  );

  return (
    <section className="relatorios" aria-labelledby="relatorios-titulo">
      <TituloDaTela
        titleId="relatorios-titulo"
        title="Relatórios"
        subtitle={subtitulo}
        actions={
          podeReconstruir || (podeImportar && !celular) ? (
            <>
              {podeImportar && !celular ? (
                <Link to="/gestao/relatorios/importar-historico" className="f4-btn" data-variant="secondary">
                  Importar histórico
                </Link>
              ) : null}
              {podeReconstruir ? (
                <Button
                  variant="secondary"
                  onClick={() => {
                    setFalha(null);
                    setConfirmando(true);
                  }}
                >
                  Refazer números
                </Button>
              ) : null}
            </>
          ) : undefined
        }
      />

      {permissoes.carregado ? null : <EsqueletoDoRelatorio />}

      <Tabs
        value={aba}
        onValueChange={(v) => {
          setAbaEscolhida(v as Aba);
          if (abaDoEndereco) {
            void navigate({ search: ({ aba: _, ...resto }) => resto, replace: true });
          }
        }}
        className="relatorios-abas"
      >
        {abas.length > 1 ? (
          <TabList aria-label="Relatórios">
            {abas.map((a) => (
              <Tab key={a} value={a}>
                {ROTULO_DA_ABA[a]}
              </Tab>
            ))}
          </TabList>
        ) : null}

        <TabPanel value="periodo" className="relatorios-painel">
          <AbaPeriodoLongo pedidoInicial={pedido} mesInicial={mes} />
        </TabPanel>

        <TabPanel value="unidades" className="relatorios-painel">
          <AbaUnidades />
        </TabPanel>

        <TabPanel value="arquivo" className="relatorios-painel">
          <AbaArquivo />
        </TabPanel>

        <TabPanel value="vendas" className="relatorios-painel">
          {vendas.error instanceof Recusado || historico.error instanceof Recusado ? (
            <Notice tone="info">{SEM_PERMISSAO}</Notice>
          ) : (
            <>
              <div className="relatorios-dia">
                <Chip selected={dia === undefined} onClick={() => irPara(undefined)}>
                  Hoje
                </Chip>
                <TextField
                  label="Outro dia"
                  type="date"
                  lang="pt-BR"
                  value={digitado}
                  onChange={(e) => {
                    setDigitado(e.target.value);
                    const valido = buscaDeRelatorios({ dia: e.target.value }).dia;
                    if (valido) {
                      irPara(valido);
                    }
                  }}
                />
              </div>

              {podeExportar ? <ExportarVendasDoPeriodo key={dia ?? "hoje"} dia={dia} /> : null}

              {aviso ? <Notice tone="info">{aviso}</Notice> : null}

              {vendas.data ? <OfertaDeRestauracao de={vendas.data.dia} ate={vendas.data.dia} /> : null}

              {esperando ? <EsqueletoDoRelatorio /> : null}

              {vendas.isError ? (
                <Notice
                  tone="error"
                  action={
                    <Button variant="secondary" onClick={() => void vendas.refetch()}>
                      Tentar novamente
                    </Button>
                  }
                >
                  Não foi possível carregar as vendas.
                </Notice>
              ) : null}

              {vendas.data && semMovimento ? (
                <EmptyState title="Nenhuma venda neste dia.">
                  {dia
                    ? "Não houve pagamentos nem comandas encerradas nesta data."
                    : "Os números aparecem quando a primeira comanda for paga."}
                </EmptyState>
              ) : null}

              {vendas.data && !semMovimento && !esperando ? (
                <>
                  {vendas.data.fechado ? (
                    <Notice tone="info">
                      Dia fechado: estes números não mudam mais. Um estorno aparece no dia em que acontece.
                    </Notice>
                  ) : null}
                  <OrigemDoNumero atual={vendas.data.origem} umDia />
                  <Indicadores vendas={vendas.data} />
                  {vendas.data.legado ? <VendasDoSistemaAntigo legado={vendas.data.legado} /> : null}
                  <div className="relatorios-duas">
                    <FormasDePagamento vendas={vendas.data} />
                    <PorOperador vendas={vendas.data} nomes={nomes} />
                  </div>

                  <SectionCard title="Comandas do dia" description="As mais recentes primeiro.">
                    <div className="relatorios-filtros">
                      <Select label="Operador" value={operadorId} onChange={mudou(setOperadorId)}>
                        <option value="">Todos</option>
                        {vendas.data.porOperador.map((o) => (
                          <option key={o.operadorId} value={o.operadorId}>
                            {nomeDoOperador(o.operadorId, nomes)}
                          </option>
                        ))}
                      </Select>
                      <Select label="Forma de pagamento" value={metodo} onChange={mudou(setMetodo)}>
                        <option value="">Todas</option>
                        {vendas.data.porMetodo.map((m) => (
                          <option key={m.metodo} value={m.metodo}>
                            {rotuloDoMetodo(m.metodo)}
                          </option>
                        ))}
                      </Select>
                      <Select label="Situação" value={estado} onChange={mudou(setEstado)}>
                        <option value="">Todas</option>
                        {ESTADOS.map((e) => (
                          <option key={e} value={e}>
                            {ROTULO_DO_ESTADO[e]}
                          </option>
                        ))}
                      </Select>
                    </div>

                    {historico.data ? <OrigemDoNumero atual={historico.data.origem} umDia /> : null}
                    {historico.isPending ? <Skeleton rows={3} label="Carregando as comandas" /> : null}
                    {historico.isError ? (
                      <Notice
                        tone="error"
                        action={
                          <Button variant="secondary" onClick={() => void historico.refetch()}>
                            Tentar novamente
                          </Button>
                        }
                      >
                        Não foi possível carregar as comandas.
                      </Notice>
                    ) : null}
                    {historico.data && comandas.length === 0 ? (
                      <EmptyState
                        title={filtrado ? "Nenhuma comanda com esses filtros." : "Nenhuma comanda neste dia."}
                      />
                    ) : null}
                    {comandas.length > 0 ? (
                      <>
                        <ListaDoHistorico comandas={comandas} nomes={nomes} celular={celular} />
                        {celular ? (
                          <nav className="relatorios-pager" aria-label="Páginas das comandas">
                            <Button
                              variant="secondary"
                              size="sm"
                              disabled={pagina <= 1}
                              onClick={() => setPagina(pagina - 1)}
                            >
                              Anterior
                            </Button>
                            <span className="relatorios-nota f4-num" aria-live="polite">
                              {pagina} de {Math.max(1, Math.ceil(total / TAMANHO_DA_PAGINA))}
                            </span>
                            <Button
                              variant="secondary"
                              size="sm"
                              disabled={pagina >= Math.ceil(total / TAMANHO_DA_PAGINA)}
                              onClick={() => setPagina(pagina + 1)}
                            >
                              Próxima
                            </Button>
                          </nav>
                        ) : (
                          <Pagination
                            page={pagina}
                            pageSize={TAMANHO_DA_PAGINA}
                            total={total}
                            onPageChange={setPagina}
                            label="Páginas das comandas"
                          />
                        )}
                      </>
                    ) : null}
                  </SectionCard>
                </>
              ) : null}
            </>
          )}
        </TabPanel>

        <TabPanel value="garcom" className="relatorios-painel">
          {barraDeVendas("vendas-por-garcom")}
          <AbaGarcom
            consulta={porGarcom}
            nomes={nomes}
            lista={faixa !== "computador"}
            filtrado={filtradoDeVendas}
            limpar={limparFiltros}
          />
        </TabPanel>

        <TabPanel value="produtos" className="relatorios-painel">
          {barraDeVendas("vendas-por-produto")}
          <AbaProdutos
            consulta={porProduto}
            lista={faixa !== "computador"}
            filtrado={filtradoDeVendas}
            limpar={limparFiltros}
          />
        </TabPanel>

        <TabPanel value="pico" className="relatorios-painel">
          {barraDeVendas("pico-de-vendas")}
          <AbaPico consulta={pico} filtrado={filtradoDeVendas} limpar={limparFiltros} />
        </TabPanel>

        <TabPanel value="caixa" className="relatorios-painel">
          {barraDePeriodo}
          <AbaCaixa consulta={caixa} nomes={nomes} lista={faixa !== "computador"} />
        </TabPanel>

        <TabPanel value="perdas" className="relatorios-painel">
          {barraDePeriodo}
          <AbaPerdas consulta={perdas} nomes={nomes} lista={faixa !== "computador"} verCustos={podeCustos} />
        </TabPanel>

        <TabPanel value="tempos" className="relatorios-painel">
          <AbaTempos lista={faixa !== "computador"} podeExportar={podeExportar} />
        </TabPanel>

        <TabPanel value="cmv" className="relatorios-painel">
          {barraDePeriodo}
          <AbaCmv consulta={cmv} lista={faixa !== "computador"} verCustos={podeCustos} />
        </TabPanel>

        <TabPanel value="custos" className="relatorios-painel">
          <AbaCustos lista={faixa !== "computador"} />
        </TabPanel>

        <TabPanel value="dre" className="relatorios-painel">
          {barraDePeriodo}
          <AbaDre
            consulta={dre}
            lista={faixa !== "computador"}
            intervalo={intervalo}
            opcoes={opcoesDoDre}
            aoMudar={setOpcoesDoDre}
            podeUnidades={podeTodasUnidades}
          />
        </TabPanel>
        <TabPanel value="cardapio" className="relatorios-painel">
          {barraDePeriodo}
          <AbaCardapio consulta={cardapio} lista={faixa !== "computador"} />
        </TabPanel>

        <TabPanel value="eventos" className="relatorios-painel">
          <AbaEventos lista={faixa !== "computador"} podeExportar={podeExportar} />
        </TabPanel>
      </Tabs>

      {podeImportar && celular ? (
        <p className="relatorios-importar">
          <Link to="/gestao/relatorios/importar-historico">Importar histórico</Link>
        </p>
      ) : null}

      <BottomSheet
        open={confirmando}
        onOpenChange={(aberta) => {
          if (!aberta && !refazendo) {
            setConfirmando(false);
            setFalha(null);
          }
        }}
        title="Refazer os números"
        trail={["Relatórios", "Refazer os números"]}
        description="Os números dos relatórios são calculados de novo a partir de tudo o que aconteceu no salão. Pode levar alguns instantes; as vendas e o caixa não são alterados."
        error={falha ?? undefined}
        loading={refazendo}
        footer={
          <>
            <Button variant="secondary" disabled={refazendo} onClick={() => setConfirmando(false)}>
              Voltar
            </Button>
            <Button loading={refazendo} onClick={() => void reconstruir()}>
              Refazer números
            </Button>
          </>
        }
      />
    </section>
  );
}
