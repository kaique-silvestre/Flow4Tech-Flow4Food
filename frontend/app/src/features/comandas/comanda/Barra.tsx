import { Button, Icon, RoundBar } from "@flow4tech/design-system";

/** "Repetir última rodada", when there is one; it waits while an earlier action of this comanda is in the queue and needs the menu loaded. */
export interface Repeticao {
  onRepetir: () => void;
  filaDaComanda: boolean;
  /** The menu is loaded: repeating needs it. */
  comCardapio: boolean;
}

export function BotaoRepetir({
  onRepetir,
  filaDaComanda,
  comCardapio,
  size,
  variant,
}: Repeticao & { size?: "sm"; variant?: "secondary" }) {
  return (
    <Button
      {...(size ? { size } : {})}
      {...(variant ? { variant } : {})}
      onClick={onRepetir}
      disabled={!comCardapio || filaDaComanda}
    >
      <Icon name="undo" size={18} />
      Repetir última rodada
    </Button>
  );
}

export function AvisoDaRepeticao() {
  return <p className="comanda-barra-aviso">Há ações desta comanda na fila. Repita depois que forem enviadas.</p>;
}

interface Props {
  /** Units staged and not sent: with any, the bar offers to send them and nothing else. */
  faltaUnidades: number;
  totalEmPreparoCentavos: number;
  repeticao: Repeticao | undefined;
  onFechar: (() => void) | undefined;
  onEnviar: () => void;
}

/** The foot of the comanda on the phone and the tablet, in three states: a round to send, repeat the last one, or everything sent. Closing the bill sits beside the last two. */
export function Barra({ faltaUnidades, totalEmPreparoCentavos, repeticao, onFechar, onEnviar }: Props) {
  if (faltaUnidades === 0 && !repeticao && !onFechar) {
    return null;
  }

  const fechar = onFechar ? (
    <Button variant="secondary" onClick={onFechar}>
      Fechar conta
    </Button>
  ) : null;
  return (
    <div className="comanda-barra">
      {faltaUnidades === 0 && repeticao?.filaDaComanda ? <AvisoDaRepeticao /> : null}
      <RoundBar
        itens={faltaUnidades}
        totalCentavos={totalEmPreparoCentavos}
        action={<Button onClick={onEnviar}>Enviar</Button>}
        repeat={
          repeticao ? (
            <>
              <BotaoRepetir {...repeticao} />
              {fechar}
            </>
          ) : undefined
        }
        done={fechar}
      />
    </div>
  );
}
