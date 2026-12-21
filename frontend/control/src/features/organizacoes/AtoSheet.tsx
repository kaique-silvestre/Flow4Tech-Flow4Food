import { BottomSheet, Button, Textarea } from "@flow4tech/design-system";
import { type FormEvent, type ReactNode, useState } from "react";
import type { Recusa, Resultado } from "./api";
import { mensagemDaRecusa } from "./texto";

interface Props<T> {
  aberta: boolean;
  aoFechar: () => void;
  titulo: string;
  descricao?: string;
  /** The words of the confirming button. */
  confirmar: string;
  perigo?: boolean;
  /** The reason is asked by the server for every act but a reactivation. */
  motivoObrigatorio?: boolean;
  /** Fields of the act, above the reason. */
  campos?: ReactNode;
  /** True when what the person typed may be sent (the fields of the act). */
  valido?: boolean;
  /** Sends the act with the reason; the screen decides what a success does. */
  enviar: (motivo: string) => Promise<Resultado<T>>;
  aoConcluir: (valor: T) => void;
}

function falha(r: Exclude<Resultado<unknown>, { tipo: "ok" }>): string {
  switch (r.tipo) {
    case "recusada": {
      const recusa: Recusa = r.recusa;
      return mensagemDaRecusa(recusa.codigo, recusa.usadas, recusa.limite);
    }
    case "invalida":
      return "Confira os campos e o motivo.";
    case "sem-permissao":
      return "Seu perfil não pode fazer este ato.";
    case "nao-encontrada":
      return "Esta organização não está mais ao seu alcance.";
    case "indisponivel":
      return "Este servidor não tem a credencial de operação da Control Tower.";
    default:
      return "Não foi possível concluir. Tente de novo.";
  }
}

/** The window of an act on an organization: its fields, the reason (kept in the platform trail) and the answer of the server shown in the window, nothing lost on a refusal. */
export function AtoSheet<T>({
  aberta,
  aoFechar,
  titulo,
  descricao,
  confirmar,
  perigo = false,
  motivoObrigatorio = true,
  campos,
  valido = true,
  enviar,
  aoConcluir,
}: Props<T>) {
  const [motivo, setMotivo] = useState("");
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | undefined>();

  function fechar() {
    setMotivo("");
    setErro(undefined);
    aoFechar();
  }

  async function submeter(evento: FormEvent) {
    evento.preventDefault();
    if (!valido || (motivoObrigatorio && motivo.trim() === "")) {
      setErro(
        motivoObrigatorio && motivo.trim() === "" ? "Diga o motivo: ele fica no histórico." : "Confira os campos.",
      );
      return;
    }

    setEnviando(true);
    setErro(undefined);
    const r = await enviar(motivo.trim());
    setEnviando(false);
    if (r.tipo === "ok") {
      setMotivo("");
      aoConcluir(r.valor);
    } else {
      setErro(falha(r));
    }
  }

  return (
    <BottomSheet
      open={aberta}
      onOpenChange={(aberto) => {
        if (!aberto) {
          fechar();
        }
      }}
      title={titulo}
      description={descricao}
      janela
      loading={enviando}
      error={erro}
      footer={
        <>
          <Button variant="secondary" onClick={fechar}>
            Cancelar
          </Button>
          <Button type="submit" form="ato-da-organizacao" variant={perigo ? "danger" : "primary"} loading={enviando}>
            {confirmar}
          </Button>
        </>
      }
    >
      <form id="ato-da-organizacao" onSubmit={(e) => void submeter(e)} className="ct-formulario">
        {campos}
        <Textarea
          label={motivoObrigatorio ? "Motivo" : "Motivo (opcional)"}
          hint="Fica no histórico da organização e na auditoria da plataforma."
          value={motivo}
          onChange={(e) => setMotivo(e.target.value)}
          maxLength={500}
          rows={3}
        />
      </form>
    </BottomSheet>
  );
}
