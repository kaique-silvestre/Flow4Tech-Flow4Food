import { BottomSheet, Button, formatBRL, Notice } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { diaPorExtenso, type Entrada, horario, ORIGENS, rotuloDoTipo, situacaoDoSistema } from "./logica";

interface Props {
  entrada: Entrada;
  onFechar: () => void;
}

/** A thing the system put on the calendar (a bill due, a delivery expected, a notice...): read only, with the way to the screen where it is changed, when there is one. */
export function DetalheDoSistema({ entrada: o, onFechar }: Props) {
  const sistema = o.sistema;
  if (!sistema) {
    return null;
  }

  const origem = ORIGENS[sistema.origem];
  const valor = sistema.valorCentavos === null ? null : Number(sistema.valorCentavos);
  const pago = sistema.pagoCentavos === null ? null : Number(sistema.pagoCentavos);
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      size="md"
      title={o.titulo}
      description={`${rotuloDoTipo(o)} · ${diaPorExtenso(o.data)}`}
      trail={["Calendário", o.titulo]}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Fechar
          </Button>
          {origem ? (
            <Link to={origem.rota} className="f4-btn" data-variant="primary">
              {origem.acao}
            </Link>
          ) : null}
        </>
      }
    >
      <div className="cal-sistema">
        <dl className="cal-ficha">
          <div>
            <dt>Quando</dt>
            <dd>{horario(o)}</dd>
          </div>
          <div>
            <dt>Situação</dt>
            <dd data-situacao={sistema.situacao}>{situacaoDoSistema(sistema)}</dd>
          </div>
          {valor === null ? null : (
            <div>
              <dt>Valor</dt>
              <dd className="f4-num">{formatBRL(valor)}</dd>
            </div>
          )}
          {pago === null || pago === 0 ? null : (
            <div>
              <dt>Já pago</dt>
              <dd className="f4-num">{formatBRL(pago)}</dd>
            </div>
          )}
        </dl>
        <Notice tone="info">
          Este item vem do sistema e só aparece aqui para consulta.
          {origem ? ` Para mudar, use ${origem.acao.replace("Abrir ", "")}.` : ""}
        </Notice>
      </div>
    </BottomSheet>
  );
}
