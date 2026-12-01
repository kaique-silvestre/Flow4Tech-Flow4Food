import { BottomSheet, Button, Notice, Skeleton, useFaixa } from "@flow4tech/design-system";
import { useContext, useEffect, useRef } from "react";
import { NomeDaComanda } from "../Folhas";
import { horaDoEvento, linhaDoHistorico, useHistorico } from "../historico";

interface Props {
  comandaId: string;
  open: boolean;
  onOpenChange: (aberto: boolean) => void;
  /** This person may read the history: it is asked for only while it is on the screen. */
  pode: boolean;
}

/** The timeline, newest first: what happened, the detail worth reading, who and when. States: loading, error with retry, empty. */
function LinhaDoTempo({ historico }: { historico: ReturnType<typeof useHistorico> }) {
  if (historico.isPending && !historico.isError) {
    return <Skeleton rows={4} label="Carregando o histórico" />;
  }

  if (historico.isError && historico.data === undefined) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" size="sm" onClick={() => void historico.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar o histórico.
      </Notice>
    );
  }

  const eventos = historico.data ?? [];
  if (eventos.length === 0) {
    return <p className="comanda-vazio">Nada registrado ainda.</p>;
  }

  const agora = new Date();
  return (
    <ol className="co-tempo" aria-label="Linha do tempo da comanda">
      {[...eventos].reverse().map((e) => {
        const linha = linhaDoHistorico(e);
        return (
          <li key={e.id}>
            <b>{linha.titulo}</b>
            {linha.detalhe ? <span>{linha.detalhe}</span> : null}
            <span className="f4-num">{[e.usuarioNome, horaDoEvento(e.quando, agora)].filter(Boolean).join(" · ")}</span>
          </li>
        );
      })}
    </ol>
  );
}

/** On the computer the history opens under the bill and is brought into view. */
function HistoricoNaConta({ historico }: { historico: ReturnType<typeof useHistorico> }) {
  const secao = useRef<HTMLElement>(null);
  const pronto = !historico.isPending;
  useEffect(() => {
    if (pronto) {
      secao.current?.scrollIntoView?.({ block: "nearest" });
    }
  }, [pronto]);
  return (
    <section ref={secao} className="co-historico" aria-label="Histórico da comanda">
      <h3>Histórico da comanda</h3>
      <LinhaDoTempo historico={historico} />
    </section>
  );
}

/** The history of the comanda: a section under the bill on the computer, a sheet on the phone and the tablet. */
export function HistoricoDaComanda({ comandaId, open, onOpenChange, pode }: Props) {
  const computador = useFaixa() === "computador";
  const nome = useContext(NomeDaComanda);
  const historico = useHistorico(comandaId, open && pode);
  if (computador) {
    return open ? <HistoricoNaConta historico={historico} /> : null;
  }

  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title="Histórico"
      trail={[nome, "Histórico"]}
      footer={
        <Button variant="secondary" onClick={() => onOpenChange(false)}>
          Fechar
        </Button>
      }
    >
      <LinhaDoTempo historico={historico} />
    </BottomSheet>
  );
}
