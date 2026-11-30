import { Button, RoundBar } from "@flow4tech/design-system";

interface Props {
  comandaAberta: boolean;
  contaPedida: boolean;
  podeFechar: boolean;
  lancar: boolean;
  /** Units staged and not sent: with any, closing waits and the bar offers to send them. */
  faltaUnidades: number;
  totalEmPreparoCentavos: number;
  temUltima: boolean;
  filaDaComanda: boolean;
  /** The menu is loaded: repeating needs it. */
  comCardapio: boolean;
  onPreConta: () => void;
  onFechar: () => void;
  onEnviar: () => void;
  onRepetir: () => void;
}

/** The foot of the comanda: pre-bill, closing, and the round bar or "repeat the last round". */
export function Barra({
  comandaAberta,
  contaPedida,
  podeFechar,
  lancar,
  faltaUnidades,
  totalEmPreparoCentavos,
  temUltima,
  filaDaComanda,
  comCardapio,
  onPreConta,
  onFechar,
  onEnviar,
  onRepetir,
}: Props) {
  return (
    <>
      {comandaAberta && faltaUnidades === 0 ? (
        <div className="comanda-fechar">
          <Button variant="secondary" onClick={onPreConta}>
            {contaPedida ? "Ver pré-conta · conta pedida" : "Ver pré-conta"}
          </Button>
        </div>
      ) : null}

      {podeFechar && faltaUnidades === 0 ? (
        <div className="comanda-fechar">
          <Button variant="secondary" onClick={onFechar}>
            Fechar conta
          </Button>
        </div>
      ) : null}

      {lancar ? (
        <div className="comanda-barra">
          {faltaUnidades > 0 ? (
            <RoundBar
              itens={faltaUnidades}
              totalCentavos={totalEmPreparoCentavos}
              action={<Button onClick={onEnviar}>Enviar</Button>}
            />
          ) : temUltima ? (
            <>
              {filaDaComanda ? (
                <p className="comanda-barra-aviso">Há ações desta comanda na fila. Repita depois que forem enviadas.</p>
              ) : null}
              <Button className="entry-submit" onClick={onRepetir} disabled={!comCardapio || filaDaComanda}>
                Repetir última rodada
              </Button>
            </>
          ) : null}
        </div>
      ) : null}
    </>
  );
}
