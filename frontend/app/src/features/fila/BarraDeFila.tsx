import { type AcaoDaFila, Button, Notice, QueueList } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useLayoutEffect, useState } from "react";
import { useFraseDeDesatualizacao, useOnline } from "./conexao";
import { type AcaoDaFilaDeRodada, iniciarProcessador, removerAcao, tentarAgora, useFila } from "./fila";

const SEM_CONEXAO = "Sem conexão";
const NADA_SE_PERDE = "Você pode seguir lançando. Nada se perde.";

/** Removing a payment that has not failed for good drops money the waiter took: it asks first. */
function pedeConfirmacao(a: AcaoDaFilaDeRodada): boolean {
  return a.tipo === "pagamento" && a.estado !== "falhou";
}

function situacao(a: AcaoDaFilaDeRodada, online: boolean, agora: number): string {
  if (a.estado === "enviando") {
    return "Enviando";
  }

  if (a.estado === "falhou") {
    return `Não enviada: ${a.motivo ?? "o servidor recusou"}`;
  }

  if (!online) {
    return "Aguardando conexão";
  }

  const espera = Math.ceil((a.proxima - agora) / 1000);
  return espera > 0 ? `${a.motivo ?? "Tentando de novo"} · próxima tentativa em ${espera} s` : (a.motivo ?? "Na fila");
}

/** Publishes the height of the banner on the column of the app (`--app-fila`) while it is on the screen: what sticks below it, the comanda panel, starts after it and ends inside the window. */
function useAlturaDaFaixa() {
  const [faixa, definirFaixa] = useState<HTMLElement | null>(null);
  useLayoutEffect(() => {
    const coluna = faixa?.parentElement;
    if (!faixa || !coluna) {
      return undefined;
    }

    const medir = () => coluna.style.setProperty("--app-fila", `${faixa.getBoundingClientRect().height}px`);
    medir();
    const observador = typeof ResizeObserver === "undefined" ? null : new ResizeObserver(medir);
    observador?.observe(faixa);
    return () => {
      observador?.disconnect();
      coluna.style.removeProperty("--app-fila");
    };
  }, [faixa]);
  return definirFaixa;
}

/**
 * The offline notice and the visible queue (docs/design/refs/salao/12-offline.png, 13-fila.png). The one of the shell also runs the queue: when the signal returns the pending actions go out in
 * order, and the screens that show what they changed are refreshed. `naJanela` is the same banner inside a window that covers the shell (the comanda on the computer): it only shows and
 * handles the queue, since the one behind it keeps running it.
 */
export function BarraDeFila({ naJanela = false }: { naJanela?: boolean }) {
  const queryClient = useQueryClient();
  const online = useOnline();
  const desatualizada = useFraseDeDesatualizacao();
  const semSinal = desatualizada ? `${desatualizada} ${NADA_SE_PERDE}` : NADA_SE_PERDE;
  const { acoes, mensagem } = useFila();
  const [aberta, setAberta] = useState(false);
  const [paraRemover, setParaRemover] = useState<string | null>(null);
  const [recusa, setRecusa] = useState<string | null>(null);
  const [agora, setAgora] = useState(() => Date.now());
  const medirFaixa = useAlturaDaFaixa();

  useEffect(() => {
    if (naJanela) {
      return undefined;
    }

    return iniciarProcessador((acao) => {
      void queryClient.invalidateQueries({ queryKey: ["comanda", acao.comandaId] });
      void queryClient.invalidateQueries({ queryKey: ["comandas"] });
      void queryClient.invalidateQueries({ queryKey: ["mesas"] });
      void queryClient.invalidateQueries({ queryKey: ["caixa"] });
      void queryClient.invalidateQueries({ queryKey: ["cardapio", "frequentes"] });
      void queryClient.invalidateQueries({ queryKey: ["cardapio", "favoritos"] });
    });
  }, [naJanela, queryClient]);

  useEffect(() => {
    if (acoes.length === 0) {
      return undefined;
    }

    const timer = window.setInterval(() => setAgora(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, [acoes.length]);

  const alvo = acoes.find((a) => a.id === paraRemover);

  function aoRemover(id: string) {
    const acao = acoes.find((a) => a.id === id);
    setRecusa(null);
    if (!acao) {
      return;
    }

    if (acao.estado === "enviando") {
      setRecusa("Esta ação está sendo enviada agora. Aguarde.");
    } else if (pedeConfirmacao(acao)) {
      setParaRemover(id);
    } else {
      removerAcao(id);
    }
  }

  function confirmarRemocao() {
    if (alvo && !removerAcao(alvo.id)) {
      setRecusa("Esta ação está sendo enviada agora. Aguarde.");
    }

    setParaRemover(null);
  }

  const itens: AcaoDaFila[] = acoes.map((a) => ({
    id: a.id,
    titulo: a.titulo,
    detalhe: a.detalhe,
    estado: a.estado,
    situacao: situacao(a, online, agora),
  }));
  if (online && acoes.length === 0 && !mensagem) {
    return null;
  }

  const quantas = acoes.length === 1 ? "1 ação pendente" : `${acoes.length} ações pendentes`;

  return (
    // The height is read only by what sits below the banner of the shell.
    <div ref={naJanela ? undefined : medirFaixa} className="fila" role="group" aria-label="Conexão e ações pendentes">
      {/* One banner for the state of the connection: with actions waiting it is also the button that shows them. */}
      {acoes.length > 0 ? (
        <Notice
          tone="warning"
          icon={online ? "clock" : "off"}
          title={online ? undefined : SEM_CONEXAO}
          action={
            <span className="fila-ver" aria-hidden="true">
              {aberta ? "Ocultar" : "Ver"}
            </span>
          }
          expanded={aberta}
          onClick={() => setAberta((v) => !v)}
        >
          {online ? quantas : `${quantas} · ${semSinal}`}
        </Notice>
      ) : null}
      {!online && acoes.length === 0 ? (
        <Notice tone="warning" icon="off" title={SEM_CONEXAO}>
          {semSinal}
        </Notice>
      ) : null}
      {mensagem ? <Notice tone="info">{mensagem.texto}</Notice> : null}
      {acoes.length > 0 ? (
        <>
          {alvo ? (
            <Notice
              tone="warning"
              title="Remover este recebimento?"
              action={
                <>
                  <Button variant="secondary" onClick={() => setParaRemover(null)}>
                    Manter na fila
                  </Button>
                  <Button onClick={confirmarRemocao}>Remover recebimento</Button>
                </>
              }
            >
              {alvo.titulo} · {alvo.detalhe} ainda não foi registrado. Se remover, o dinheiro recebido não entra na
              conta.
            </Notice>
          ) : null}
          {recusa ? <Notice tone="info">{recusa}</Notice> : null}
          {aberta ? <QueueList acoes={itens} onTentar={tentarAgora} onRemover={aoRemover} /> : null}
        </>
      ) : null}
    </div>
  );
}
