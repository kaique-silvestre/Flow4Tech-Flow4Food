import { Button, EmptyState, Notice, SegmentedControl, Skeleton, ToneBadge, UndoToast } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { useAgora } from "../comandas/agora";
import { usePreferencia } from "../comandas/web/preferencias";
import { num } from "../dashboard/logica";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { CONFIGURAR_PRACAS } from "./dados";
import { type Toque, useFilaDePreparo, useMudarEtapa, VER_FILA } from "./fila";
import { PedidoNoQuadro } from "./PedidoNoQuadro";
import { atrasado, COLUNAS, colunaDoPedido, type Etapa } from "./quadro";
import "./fila.css";

const TODAS = "todas";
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
  const mudar = useMudarEtapa();
  const relogio = useAgora(10_000);
  const [praca, definirPraca] = usePreferencia("f4t-cozinha-praca", lerPraca);
  const [ocupado, definirOcupado] = useState<string | null>(null);
  const [erro, definirErro] = useState<string | null>(null);
  const [desfazer, definirDesfazer] = useState<{ mensagem: string; toque: Toque; em: number } | null>(null);
  const titulo = (
    <TituloDaTela
      titleId="fila-titulo"
      title="Cozinha e bar"
      subtitle="Pedidos de preparo da unidade, do mais antigo para o mais novo."
      reservaDeFoco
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
  const pedidos = fila.pedidos.filter((p) => escolhida === TODAS || p.pracaId === escolhida);
  const atrasados = pedidos.filter((p) => atrasado(p, agora, alvo)).length;
  const colunas = COLUNAS.map((c) => ({ ...c, pedidos: pedidos.filter((p) => colunaDoPedido(p) === c.etapa) })).filter(
    (c) => !curta || c.etapa !== "em-preparo" || c.pedidos.length > 0,
  );

  async function tocar(toque: Toque, para?: { mensagem: string; etapa: Etapa }) {
    definirOcupado(toque.itemId ?? toque.pedidoId);
    const falha = await mudar(toque);
    definirOcupado(null);
    definirErro(falha);
    definirDesfazer(
      falha === null && para
        ? { mensagem: para.mensagem, toque: { ...toque, acao: "voltar", de: para.etapa }, em: Date.now() }
        : null,
    );
  }

  return (
    <section className="fp" aria-labelledby="fila-titulo">
      {titulo}
      {reconectando ? (
        <Notice tone="warning">Reconectando. A fila pode demorar alguns segundos para atualizar.</Notice>
      ) : null}
      {fila.usaFila ? null : (
        <Notice tone="info">
          A fila de preparo está desligada nesta unidade. Aqui ficam só os pedidos que já estavam nela.
        </Notice>
      )}
      {fila.temMais ? <Notice tone="info">Há pedidos demais na fila: aqui estão os mais antigos.</Notice> : null}
      {erro ? <Notice tone="error">{erro}</Notice> : null}
      <div className="fp-barra">
        {fila.pracas.length > 1 ? (
          <SegmentedControl
            label="Praça"
            value={escolhida}
            onChange={definirPraca}
            options={[
              { value: TODAS, label: `Todas ${fila.pedidos.length}` },
              ...fila.pracas.map((p) => ({
                value: p.id,
                label: `${p.nome} ${fila.pedidos.filter((o) => o.pracaId === p.id).length}`,
              })),
            ]}
          />
        ) : null}
        <p>
          <b className="f4-num">{atrasados}</b> {atrasados === 1 ? "atrasado" : "atrasados"} (mais de {alvo} min)
        </p>
        {pode("cozinha:marcar-preparo") || pode("cozinha:marcar-pronto") ? null : (
          <p>Você acompanha a fila. Quem marca o preparo é a cozinha e o bar.</p>
        )}
      </div>
      <div className="fp-quadro" data-colunas={colunas.length}>
        {colunas.map((c) => (
          <section key={c.etapa} className="fp-coluna" aria-labelledby={`fila-${c.etapa}`}>
            <header>
              <h2 id={`fila-${c.etapa}`}>{c.titulo}</h2>
              <span className="fp-conta f4-num">{c.pedidos.length}</span>
            </header>
            {c.pedidos.length === 0 ? (
              <p className="fp-vazia">{c.vazia}</p>
            ) : (
              <ul>
                {c.pedidos.map((p) => (
                  <PedidoNoQuadro
                    key={p.id}
                    pedido={p}
                    praca={p.pracaId ? nomes.get(p.pracaId) : undefined}
                    agora={agora}
                    atraso={atrasado(p, agora, alvo) ? <ToneBadge tone="alert">Atrasado</ToneBadge> : null}
                    curta={curta}
                    pode={pode}
                    ocupado={ocupado}
                    aoTocar={(toque, para) => void tocar(toque, para)}
                  />
                ))}
              </ul>
            )}
          </section>
        ))}
      </div>
      {desfazer ? (
        <UndoToast
          key={desfazer.em}
          message={desfazer.mensagem}
          durationMs={DESFAZER_MS}
          loading={ocupado !== null}
          onUndo={() => void tocar(desfazer.toque)}
          onExpire={() => definirDesfazer(null)}
        />
      ) : null}
    </section>
  );
}
