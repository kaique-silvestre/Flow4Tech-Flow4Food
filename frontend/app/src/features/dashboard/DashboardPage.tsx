import { Button, EmptyState, Notice, useFaixa } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import type { ReactNode } from "react";
import { usePedidosNaCozinha } from "../cozinha/resumo";
import { TituloDaTela } from "../pagina/titulo";
import { OrigemDoNumero } from "../relatorios/OrigemDoNumero";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { Recusado, useDashboard, useNomesDasContas } from "./dados";
import { dataLonga, prepararPendencias } from "./logica";
import {
  APagar,
  ComandasAbertas,
  Comissoes,
  ComprasAgendadas,
  CortesiasEPerdas,
  EstoqueEmAtencao,
  FormasDePagamento,
  Garcons,
  HistoricoDiario,
  MapaDeCalor,
  Placar,
  PorHora,
  ResumoAnual,
  SaudeDoDia,
  TopProdutos,
} from "./Widgets";
import "./dashboard.css";

const SEM_PERMISSAO = "Você não tem permissão para ver o dashboard.";

/** The shape of what is coming: the to-do card, the four figures and two columns of cards, at the full width the loaded screen takes. */
export function EsqueletoDoDashboard() {
  return (
    <div className="dash-esqueleto" role="status" aria-label="Carregando o dashboard" aria-busy="true">
      <div className="dash-esq-afazer" aria-hidden="true">
        {[0, 1, 2].map((i) => (
          <span key={i} className="f4-skeleton dash-esq-linha" />
        ))}
      </div>
      <span className="f4-skeleton dash-esq-faixa" aria-hidden="true" />
      <div className="dash-colunas" data-colunas="duas" aria-hidden="true">
        <div className="dash-coluna">
          <span className="f4-skeleton dash-esq-grande" />
          <span className="f4-skeleton dash-esq-medio" />
        </div>
        <div className="dash-coluna">
          <span className="f4-skeleton dash-esq-medio" />
          <span className="f4-skeleton dash-esq-grande" />
        </div>
      </div>
    </div>
  );
}

/**
 * The dashboard at /gestao/dashboard: what to do now and how the day and the month are going. One answer from the server: a section that is absent is "not for you" (its widget is off for the caller's profile or they lack the permission
 * of what it shows), so it is simply not drawn, never drawn as zero. The to-do list only holds what the caller may solve, each with the screen where it is solved.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=dashboard.
 */
export function DashboardPage() {
  const permissoes = usePermissoes();
  const contexto = useContextoDaSessao();
  const celular = useFaixa() === "celular";
  const ver = permissoes.carregado && permissoes.pode("dashboard:ver");
  const configura = permissoes.carregado && permissoes.pode("dashboard:configurar");
  const consulta = useDashboard(ver);
  const atrasados = usePedidosNaCozinha()?.atrasados ?? 0;
  const nomes = useNomesDasContas(
    ver && consulta.isSuccess && (consulta.data.comandas != null || consulta.data.garcons != null),
  );
  const mapaDeNomes = nomes.data ?? new Map<string, string>();
  const dados = consulta.data;
  const subtitulo = dados
    ? `${contexto && !celular ? `${contexto.unidade} · ` : ""}${dataLonga(dados.hoje)}`
    : celular
      ? undefined
      : contexto?.unidade;

  const cabecalho = (
    <TituloDaTela
      titleId="dashboard-titulo"
      title="Dashboard"
      subtitle={subtitulo}
      actions={
        configura ? (
          <Link to="/gestao/dashboard/configurar" className="f4-btn dash-ir" data-variant="secondary">
            Configurar widgets
          </Link>
        ) : undefined
      }
    />
  );

  if (!permissoes.carregado) {
    return (
      <section className="dash" aria-labelledby="dashboard-titulo">
        {cabecalho}
        <EsqueletoDoDashboard />
      </section>
    );
  }

  if (!ver || consulta.error instanceof Recusado) {
    return (
      <section className="dash" aria-labelledby="dashboard-titulo">
        {cabecalho}
        <Notice tone="info">{SEM_PERMISSAO}</Notice>
      </section>
    );
  }

  // The late orders come from the kitchen itself, live: the reports do not know them.
  const naCozinha = {
    tipo: "pedidos-atrasados",
    quantidade: atrasados,
    valorCentavos: null,
    rota: "/gestao/cozinha",
    desde: null,
  };
  const pendencias = dados ? prepararPendencias([naCozinha, ...dados.pendencias]) : [];
  const ligados = new Set(dados?.widgets ?? []);
  const nada = dados !== undefined && ligados.size === 0 && pendencias.length === 0;

  // Each widget is drawn only when its section came in the answer; the cards go to the shorter of the two columns, in this order.
  const candidatos: ({ peso: number; no: ReactNode } | null)[] = dados
    ? [
        dados.porHora != null ? { peso: 6, no: <PorHora key="por-hora" pontos={dados.porHora} /> } : null,
        dados.saudeDoDia != null ? { peso: 4, no: <SaudeDoDia key="saude-do-dia" dados={dados.saudeDoDia} /> } : null,
        dados.comandas != null
          ? { peso: 5, no: <ComandasAbertas key="comandas-abertas" dados={dados.comandas} nomes={mapaDeNomes} /> }
          : null,
        dados.garcons != null
          ? { peso: 7, no: <Garcons key="garcons" dados={dados.garcons} nomes={mapaDeNomes} /> }
          : null,
        dados.mapaDeCalor != null
          ? { peso: 8, no: <MapaDeCalor key="mapa-de-calor" pontos={dados.mapaDeCalor} /> }
          : null,
        dados.topProdutos != null
          ? { peso: 5, no: <TopProdutos key="top-produtos" produtos={dados.topProdutos} /> }
          : null,
        dados.estoqueEmAtencao != null
          ? { peso: 4, no: <EstoqueEmAtencao key="estoque-atencao" dados={dados.estoqueEmAtencao} /> }
          : null,
        dados.formasDePagamento != null
          ? { peso: 4, no: <FormasDePagamento key="formas-de-pagamento" metodos={dados.formasDePagamento} /> }
          : null,
        dados.comprasAgendadas != null
          ? { peso: 3, no: <ComprasAgendadas key="compras-agendadas" dados={dados.comprasAgendadas} /> }
          : null,
        dados.historicoDiario != null
          ? { peso: 4, no: <HistoricoDiario key="historico-diario" dias={dados.historicoDiario} /> }
          : null,
        dados.cortesiasEPerdas != null
          ? { peso: 3, no: <CortesiasEPerdas key="cortesias-e-perdas" dados={dados.cortesiasEPerdas} /> }
          : null,
        dados.comissoes != null ? { peso: 2, no: <Comissoes key="comissoes" dados={dados.comissoes} /> } : null,
        dados.resumoAnual != null
          ? { peso: 4, no: <ResumoAnual key="resumo-anual" meses={dados.resumoAnual} /> }
          : null,
      ]
    : [];
  const cartoes = candidatos.filter((c) => c !== null);
  const esquerda: ReactNode[] = [];
  const direita: ReactNode[] = [];
  let alturaEsquerda = 0;
  let alturaDireita = 0;
  for (const c of cartoes) {
    if (alturaEsquerda <= alturaDireita) {
      esquerda.push(c.no);
      alturaEsquerda += c.peso;
    } else {
      direita.push(c.no);
      alturaDireita += c.peso;
    }
  }

  const colunas = esquerda.length > 0 && direita.length > 0 ? "duas" : "uma";

  return (
    <section className="dash" aria-labelledby="dashboard-titulo">
      {cabecalho}

      {consulta.isPending ? <EsqueletoDoDashboard /> : null}

      {consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar o dashboard.
        </Notice>
      ) : null}

      {nada ? (
        <EmptyState title="Nada para mostrar por aqui.">
          {configura
            ? "Nenhum widget está ligado para o seu perfil e não há pendências. Ligue os widgets na configuração."
            : "Nenhum widget está ligado para o seu perfil e não há pendências. Quem configura o dashboard pode ligar os widgets."}
        </EmptyState>
      ) : null}

      {dados && !nada ? (
        <>
          <OrigemDoNumero atual={dados.origem} />
          <APagar pendencias={pendencias} haWidgets={ligados.size > 0} />
          {dados.placar != null ? <Placar dados={dados.placar} /> : null}
          {cartoes.length > 0 ? (
            <div className="dash-colunas" data-colunas={colunas}>
              {esquerda.length > 0 ? <div className="dash-coluna">{esquerda}</div> : null}
              {direita.length > 0 ? <div className="dash-coluna">{direita}</div> : null}
            </div>
          ) : null}
        </>
      ) : null}
    </section>
  );
}
