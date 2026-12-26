import {
  Button,
  EmptyState,
  Notice,
  SegmentedControl,
  Skeleton,
  ToneBadge,
  UndoToast,
  useFaixa,
} from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { useAgora } from "../comandas/agora";
import { usePreferencia } from "../comandas/web/preferencias";
import { num } from "../dashboard/logica";
import { useOnline, useTelaQuePodeDesatualizar } from "../fila/conexao";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { AlertaDeImpressao } from "./AlertaDeImpressao";
import { CONFIGURAR_PRACAS, useImpressao } from "./dados";
import { useFilaDePreparo, useMudarEtapa, VER_FILA } from "./fila";
import { useMonitor } from "./monitor";
import { NoCelular } from "./NoCelular";
import { PedidoNoQuadro } from "./PedidoNoQuadro";
import { PorComanda } from "./PorComanda";
import { atrasado, COLUNAS, colunaDoPedido, type PedidoDePreparo, type Tocar, type Toque } from "./quadro";
import { paraRecusar, RecusarItem } from "./RecusarItem";
import { useSomDePedidoNovo } from "./som";
import "./fila.css";

const TODAS = "todas";
const VISOES = [
  { value: "quadro", label: "Quadro" },
  { value: "comandas", label: "Por comanda" },
] as const;
const lerVisao = (guardado: unknown) => VISOES.find((v) => v.value === guardado)?.value ?? "quadro";
const lerPraca = (guardado: unknown) => (typeof guardado === "string" ? guardado : TODAS);
/** How long the way back is offered after a touch that has no "Voltar" on the screen. */
const DESFAZER_MS = 8000;

/**
 * Cozinha e bar at /gestao/cozinha: what the unit has to prepare, one column per step, oldest first.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#screen=cozinha (`.sal-board`, `.sal-t`).
 */
export function FilaPage() {
  const permissoes = usePermissoes();
  if (!permissoes.carregado) {
    return <Skeleton variant="card" rows={6} label="Carregando a fila de preparo" />;
  }

  return permissoes.pode(VER_FILA) ? <Fila pode={permissoes.pode} /> : <Notice tone="info">{SEM_PERMISSAO}</Notice>;
}

function Fila({ pode }: { pode: (permissao: string) => boolean }) {
  const unidade = useContextoDaSessao()?.unidade;
  const { data: fila, isError, refetch, reconectando } = useFilaDePreparo(true);
  const celular = useFaixa() === "celular";
  const online = useOnline();
  const mudar = useMudarEtapa(celular);
  // On the phone the touches wait in the queue of the app, and its banner is the one that speaks of the connection.
  useTelaQuePodeDesatualizar(celular ? "Pedidos novos só aparecem quando a conexão voltar." : null);
  const impressao = useImpressao().data;
  const relogio = useAgora(10_000);
  const [praca, definirPraca] = usePreferencia("f4t-cozinha-praca", lerPraca);
  const [visao, definirVisao] = usePreferencia("f4t-cozinha-visao", lerVisao);
  const monitor = useMonitor(!celular);
  const naPraca = (fila?.pedidos ?? []).filter((p) => !fila?.pracas.some((x) => x.id === praca) || p.pracaId === praca);
  const som = useSomDePedidoNovo(
    fila?.pedidos.map((p) => p.id),
    new Set(naPraca.map((p) => p.id)),
  );
  const [ocupado, definirOcupado] = useState<string | null>(null);
  const [erro, definirErro] = useState<string | null>(null);
  const [recusando, definirRecusando] = useState<{ nome: string; itens: ReturnType<typeof paraRecusar> } | null>(null);
  const [desfazer, definirDesfazer] = useState<{ mensagem: string; toques: Toque[]; em: number } | null>(null);
  const titulo = monitor.ligado ? (
    <h1 id="fila-titulo">{unidade ? `${unidade} · Cozinha e bar` : "Cozinha e bar"}</h1>
  ) : (
    <TituloDaTela
      titleId="fila-titulo"
      title="Cozinha e bar"
      subtitle={celular ? undefined : "Pedidos de preparo da unidade, do mais antigo para o mais novo."}
      reservaDeFoco
      actions={
        impressao && impressao.modo !== "nao" && impressao.impressoras.length > 0 ? (
          <Link to="/gestao/cozinha/estacao" className="f4-btn fp-estacao" data-variant="secondary" data-size="sm">
            Estação de impressão
          </Link>
        ) : undefined
      }
    />
  );

  if (!fila) {
    return (
      <>
        {titulo}
        {isError ? (
          <Notice
            tone="error"
            action={
              <Button size="sm" variant="secondary" onClick={() => void refetch()}>
                Tentar de novo
              </Button>
            }
          >
            Não foi possível carregar a fila de preparo.
          </Notice>
        ) : (
          <Skeleton variant="card" rows={6} label="Carregando a fila de preparo" />
        )}
      </>
    );
  }

  // Orders sent before the queue was turned off are still there to finish.
  if (!fila.usaFila && fila.pedidos.length === 0) {
    return (
      <>
        {titulo}
        <EmptyState
          title={`${unidade ?? "Esta unidade"} não usa fila de preparo`}
          action={
            pode(CONFIGURAR_PRACAS) ? (
              <Link to="/gestao/cozinha-e-bar" className="f4-btn" data-variant="secondary">
                Abrir Praças e preparo
              </Link>
            ) : undefined
          }
        >
          Os itens vão direto para a comanda, sem passar pela cozinha ou pelo bar. Dá para ligar nas configurações da
          unidade.
        </EmptyState>
      </>
    );
  }

  const agora = relogio + fila.desvio;
  const alvo = num(fila.tempoAlvoMinutos);
  const curta = fila.etapas === "curta";
  const nomes = new Map(fila.pracas.map((p) => [p.id, p.nome]));
  const escolhida = nomes.has(praca) ? praca : TODAS;
  const atrasados = naPraca.filter((p) => atrasado(p, agora, alvo)).length;
  const colunas = COLUNAS.map((c) => ({ ...c, pedidos: naPraca.filter((p) => colunaDoPedido(p) === c.etapa) })).filter(
    (c) => !curta || c.etapa !== "em-preparo" || c.pedidos.length > 0,
  );

  const tocar: Tocar = async (toques, volta) => {
    let falha: string | null = null;
    for (const toque of toques) {
      definirOcupado(toque.itemId ?? toque.pedidoId);
      falha = await mudar(toque);
      if (falha !== null) {
        break;
      }
    }

    definirOcupado(null);
    definirErro(falha);
    definirDesfazer(falha === null && volta ? { ...volta, em: Date.now() } : null);
  };

  const recusar = (nome: string, pedidos: PedidoDePreparo[]) => definirRecusando({ nome, itens: paraRecusar(pedidos) });
  const opcoesDePraca = [
    { id: TODAS, nome: "Todas", quantos: fila.pedidos.length },
    ...fila.pracas.map((p) => ({ ...p, quantos: fila.pedidos.filter((o) => o.pracaId === p.id).length })),
  ];
  const resumo = (
    <>
      <p>
        <b className="f4-num">{atrasados}</b> {atrasados === 1 ? "atrasado" : "atrasados"} (mais de {alvo} min)
      </p>
      {pode("cozinha:marcar-preparo") || pode("cozinha:marcar-pronto") ? null : (
        <p>Você acompanha a fila. Quem marca o preparo é a cozinha e o bar.</p>
      )}
    </>
  );
  const botaoDoSom = (
    <Button size="sm" variant="secondary" aria-pressed={som.ligado} onClick={som.alternar}>
      {som.ligado ? (som.mudo ? "Toque para ouvir o som" : "Som ligado") : "Som desligado"}
    </Button>
  );
  const desenhar = (p: PedidoDePreparo) => (
    <PedidoNoQuadro
      key={p.id}
      pedido={p}
      praca={p.pracaId ? nomes.get(p.pracaId) : undefined}
      agora={agora}
      atraso={atrasado(p, agora, alvo) ? <ToneBadge tone="alert">Atrasado</ToneBadge> : null}
      curta={curta}
      pode={pode}
      ocupado={ocupado}
      aoTocar={tocar}
      aoRecusar={recusar}
    />
  );

  return (
    <section ref={monitor.ref} className="fp" data-monitor={monitor.ligado || undefined} aria-labelledby="fila-titulo">
      {titulo}
      {reconectando && (online || !celular) ? (
        <Notice tone="warning">Reconectando. A fila pode demorar alguns segundos para atualizar.</Notice>
      ) : null}
      {fila.usaFila ? null : (
        <Notice tone="info">
          A fila de preparo está desligada nesta unidade. Aqui ficam só os pedidos que já estavam nela.
        </Notice>
      )}
      {fila.temMais ? <Notice tone="info">Há pedidos demais na fila: aqui estão os mais antigos.</Notice> : null}
      {erro ? <Notice tone="error">{erro}</Notice> : null}
      <AlertaDeImpressao />
      {celular ? (
        <NoCelular
          pracas={opcoesDePraca}
          praca={escolhida}
          aoEscolherPraca={definirPraca}
          colunas={colunas}
          resumo={resumo}
          som={botaoDoSom}
          desenhar={desenhar}
        />
      ) : (
        <>
          <div className="fp-barra">
            {fila.pracas.length > 1 ? (
              <SegmentedControl
                label="Praça"
                value={escolhida}
                onChange={definirPraca}
                options={opcoesDePraca.map((p) => ({ value: p.id, label: `${p.nome} ${p.quantos}` }))}
              />
            ) : null}
            <SegmentedControl label="Visualização" value={visao} onChange={definirVisao} options={VISOES} />
            {resumo}
            <span className="fp-opcoes">
              {botaoDoSom}
              <Button size="sm" variant="secondary" onClick={monitor.alternar}>
                {monitor.ligado ? "Sair da tela cheia" : "Tela cheia"}
              </Button>
            </span>
          </div>
          {visao === "comandas" ? (
            <PorComanda
              pedidos={naPraca}
              nomes={nomes}
              agora={agora}
              alvo={alvo}
              curta={curta}
              pode={pode}
              ocupado={ocupado}
              aoTocar={tocar}
              aoRecusar={recusar}
            />
          ) : (
            <div className="fp-quadro" data-colunas={colunas.length}>
              {colunas.map((c) => (
                <section key={c.etapa} className="fp-coluna" aria-labelledby={`fila-${c.etapa}`}>
                  <header>
                    <h2 id={`fila-${c.etapa}`}>{c.titulo}</h2>
                    <span className="fp-conta f4-num">{c.pedidos.length}</span>
                  </header>
                  {c.pedidos.length === 0 ? <p className="fp-vazia">{c.vazia}</p> : <ul>{c.pedidos.map(desenhar)}</ul>}
                </section>
              ))}
            </div>
          )}
        </>
      )}
      {recusando ? (
        <RecusarItem
          {...recusando}
          tiraDoCardapio={pode("cardapio:marcar-indisponivel")}
          onFechar={() => definirRecusando(null)}
          aoTocar={tocar}
        />
      ) : null}
      {desfazer ? (
        <UndoToast
          key={desfazer.em}
          message={desfazer.mensagem}
          durationMs={DESFAZER_MS}
          loading={ocupado !== null}
          onUndo={() => void tocar(desfazer.toques)}
          onExpire={() => definirDesfazer(null)}
        />
      ) : null}
    </section>
  );
}
