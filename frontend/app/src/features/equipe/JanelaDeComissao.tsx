import { BottomSheet, Button } from "@flow4tech/design-system";
import { type FormEvent, type ReactNode, useEffect, useId, useState } from "react";
import type { Envio } from "./dados";

/**
 * A window of the ledger with one form: one send at a time, the refusal of the server said inside it. `enviar` returns why it was not sent (a text) or the answer of the server;
 * after a refused send the first field drawn invalid (`aria-invalid`) takes the focus.
 */
export function JanelaDeComissao<T>({
  titulo,
  descricao,
  acao,
  perigo = false,
  onFechar,
  onFeito,
  validar,
  enviar,
  children,
}: {
  titulo: string;
  descricao: string;
  acao: string;
  /** The confirming button is the red one (a deletion). */
  perigo?: boolean;
  onFechar: () => void;
  onFeito: (corpo: T | undefined) => void;
  /** Whether the form may go; when not, each wrong field says its own reason (the window adds no second message). */
  validar: () => boolean;
  enviar: () => Promise<Envio<T>>;
  /** The fields; the window disables them while it sends. */
  children: (enviando: boolean) => ReactNode;
}) {
  const id = useId();
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);
  const [recusas, setRecusas] = useState(0);

  useEffect(() => {
    if (recusas > 0) {
      document.querySelector<HTMLElement>(`[id="${id}"] [aria-invalid="true"]`)?.focus();
    }
  }, [recusas, id]);

  async function salvar(evento: FormEvent) {
    evento.preventDefault();
    if (enviando) {
      return;
    }

    if (!validar()) {
      setFalha(undefined);
      setRecusas((n) => n + 1);
      return;
    }

    setFalha(undefined);
    setEnviando(true);
    const resposta = await enviar();
    if (resposta.ok) {
      onFeito(resposta.corpo);
      return;
    }

    setFalha(resposta.mensagem);
    setEnviando(false);
  }

  return (
    <BottomSheet
      open
      size="md"
      onOpenChange={(aberta) => !aberta && onFechar()}
      title={titulo}
      description={descricao}
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={enviando}>
            Cancelar
          </Button>
          <Button type="submit" form={id} variant={perigo ? "danger" : "primary"} loading={enviando}>
            {acao}
          </Button>
        </>
      }
    >
      <form id={id} className="eq-form" onSubmit={(e) => void salvar(e)} noValidate>
        <fieldset disabled={enviando}>{children(enviando)}</fieldset>
      </form>
    </BottomSheet>
  );
}
