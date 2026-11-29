import { BottomSheet, Button, Notice } from "@flow4tech/design-system";
import { type ReactNode, useEffect, useId, useState } from "react";
import { Recusado } from "./consultas";
import { SEM_PERMISSAO } from "./logica";

/** Radix only gives the focus back to its own trigger: these windows are opened by state, so they return it to the button that asked, or to the record behind when that button is gone. */
function useDevolverFoco() {
  const [origem] = useState(() => document.activeElement);
  useEffect(
    () => () => {
      setTimeout(() => {
        const alvo =
          origem instanceof HTMLElement && origem.isConnected
            ? origem
            : document.querySelector<HTMLElement>('[role="dialog"], [data-foco-reserva]');
        alvo?.focus();
      });
    },
    [origem],
  );
}

/**
 * One write to a balance. A refusal stays on the window with everything typed; so does a lost answer, whose message says what sending again does (the id of the request is the caller's, kept for as long
 * as the window is open, so the server answers a repeat instead of writing twice).
 */
export function useEnvio(semResposta: string) {
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<string | undefined>();
  async function enviar(pedido: () => Promise<string | undefined>) {
    setEnviando(true);
    setFalha(undefined);
    try {
      setFalha(await pedido());
    } catch {
      setFalha(semResposta);
    } finally {
      setEnviando(false);
    }
  }

  return { enviando, falha, enviar };
}

/** The small window of a task on a balance: over the record on the computer and the tablet, a bottom sheet on the phone. */
export function Dialogo({
  titulo,
  descricao,
  envio,
  confirmar,
  bloqueado = false,
  onFechar,
  onEnviar,
  children,
}: {
  titulo: string;
  descricao: string;
  envio: ReturnType<typeof useEnvio>;
  confirmar: string;
  bloqueado?: boolean;
  onFechar: () => void;
  onEnviar: () => void;
  children: ReactNode;
}) {
  const id = useId();
  useDevolverFoco();
  const { enviando, falha } = envio;
  return (
    <BottomSheet
      open
      dialogo
      onOpenChange={(aberta) => !aberta && !enviando && onFechar()}
      title={titulo}
      description={descricao}
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" disabled={enviando} onClick={onFechar}>
            Voltar
          </Button>
          <Button type="submit" form={id} loading={enviando} disabled={bloqueado}>
            {confirmar}
          </Button>
        </>
      }
    >
      <form
        id={id}
        className="agenda-form"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          if (!bloqueado && !enviando) {
            onEnviar();
          }
        }}
      >
        {children}
      </form>
    </BottomSheet>
  );
}

/** A balance that did not load: no right to see it, or a failure with a retry. */
export function FalhaDoCredito({ erro, texto, onTentar }: { erro: Error; texto: string; onTentar: () => void }) {
  return erro instanceof Recusado ? (
    <Notice tone="info">{SEM_PERMISSAO}</Notice>
  ) : (
    <Notice
      tone="error"
      action={
        <Button variant="secondary" onClick={onTentar}>
          Tentar novamente
        </Button>
      }
    >
      {texto}
    </Notice>
  );
}
