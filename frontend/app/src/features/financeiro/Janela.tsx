import { BottomSheet, Button } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { type FormEvent, type ReactNode, useId, useState } from "react";
import { MENSAGENS } from "./logica";

export interface Resposta {
  data?: unknown;
  error?: unknown;
  response: Response;
}

/** A window with a form: one send at a time, the refusal of the server said inside it. */
export function Janela({
  titulo,
  descricao,
  acao,
  perigo = false,
  tamanho = "md",
  recusa = "Você não tem permissão para isso.",
  onFechar,
  onFeito,
  enviar,
  children,
}: {
  titulo: string;
  descricao?: string;
  acao: string;
  /** The confirming button is the red one (a cancellation). */
  perigo?: boolean;
  tamanho?: "sm" | "md" | "lg";
  /** What a 403 means in this window (a limit, for a transfer). */
  recusa?: string;
  onFechar: () => void;
  /** Called after the server accepted, before the window closes. */
  onFeito?: (data: unknown) => void;
  /** Returns why it was not sent, or the answer of the server. */
  enviar: () => string | Promise<Resposta>;
  children: ReactNode;
}) {
  const id = useId();
  const cache = useQueryClient();
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);

  async function salvar(evento: FormEvent) {
    evento.preventDefault();
    if (enviando) {
      return;
    }

    const pedido = enviar();
    if (typeof pedido === "string") {
      setFalha(pedido);
      return;
    }

    setFalha(undefined);
    setEnviando(true);
    try {
      const { data, error, response } = await pedido;
      if (response.ok) {
        await cache.invalidateQueries({ queryKey: ["financeiro"] });
        onFeito?.(data);
        onFechar();
        return;
      }

      const codigo = (error as { codigo?: string } | undefined)?.codigo;
      setFalha(
        response.status === 403
          ? recusa
          : ((codigo && MENSAGENS[codigo]) ?? "Não foi possível registrar. Tente de novo."),
      );
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setEnviando(false);
  }

  return (
    <BottomSheet
      open
      size={tamanho}
      onOpenChange={(aberta) => !aberta && onFechar()}
      title={titulo}
      description={descricao}
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} variant={perigo ? "danger" : "primary"} loading={enviando}>
            {acao}
          </Button>
        </>
      }
    >
      <form id={id} onSubmit={(e) => void salvar(e)} noValidate className="est-campos fin-form">
        {children}
      </form>
    </BottomSheet>
  );
}
