import type { components } from "@flow4tech/api-client";
import { Checkbox, Select, Switch, TextField } from "@flow4tech/design-system";
import { useId } from "react";

export type RotinaNoFormulario = components["schemas"]["RotinaDoFornecedorDto"];

export const SEM_ROTINA: RotinaNoFormulario = {
  diasDeEntrega: [],
  horarioLimite: null,
  antecedenciaDias: 1,
  condicaoDePagamento: null,
  mostraPrecosNoPedido: false,
};

/** Monday first, as the week is read here; the number is the one of the server (0 Sunday). */
const DIAS = [
  [1, "seg"],
  [2, "ter"],
  [3, "qua"],
  [4, "qui"],
  [5, "sex"],
  [6, "sáb"],
  [0, "dom"],
] as const;

const ANTECEDENCIAS = [0, 1, 2, 3, 4, 5, 6, 7];

/** The delivery routine and the payment terms of a supplier: optional, so closed until someone wants it. */
export function CamposDaRotina({
  rotina,
  mudar,
}: {
  rotina: RotinaNoFormulario;
  mudar: (mudanca: Partial<RotinaNoFormulario>) => void;
}) {
  const id = useId();
  const dias = rotina.diasDeEntrega.map(Number);
  const antecedencia = Number(rotina.antecedenciaDias);
  // One set elsewhere (up to 30 days) is still shown and kept.
  const opcoes = ANTECEDENCIAS.includes(antecedencia) ? ANTECEDENCIAS : [...ANTECEDENCIAS, antecedencia];
  return (
    <details className="est-mais">
      <summary>Entrega e pagamento (opcional)</summary>
      <div className="est-campos">
        <fieldset className="est-campos" aria-describedby={`${id}-dica`}>
          <legend className="est-titulo">Dias de entrega</legend>
          <div className="est-dias">
            {DIAS.map(([dia, nome]) => (
              <Checkbox
                key={dia}
                label={nome}
                checked={dias.includes(dia)}
                onChange={(e) =>
                  mudar({ diasDeEntrega: e.target.checked ? [...dias, dia] : dias.filter((d) => d !== dia) })
                }
              />
            ))}
          </div>
          <p id={`${id}-dica`} className="f4-field-hint">
            Com os dias marcados, o sistema diz até quando pedir.
          </p>
        </fieldset>
        <div className="cdp-campos">
          <Select
            label="Pedir com antecedência"
            value={String(antecedencia)}
            onChange={(e) => mudar({ antecedenciaDias: Number(e.target.value) })}
          >
            {opcoes.map((n) => (
              <option key={n} value={n}>
                {n === 0 ? "No dia da entrega" : n === 1 ? "1 dia antes" : `${n} dias antes`}
              </option>
            ))}
          </Select>
          <TextField
            label="Horário limite"
            hint="Vazio: o dia todo"
            type="time"
            value={rotina.horarioLimite ?? ""}
            onChange={(e) => mudar({ horarioLimite: e.target.value || null })}
          />
          <TextField
            label="Condição de pagamento"
            hint="Ex.: boleto em 28 dias"
            value={rotina.condicaoDePagamento ?? ""}
            maxLength={80}
            onChange={(e) => mudar({ condicaoDePagamento: e.target.value || null })}
          />
        </div>
        <Switch
          label="Mostrar preços no pedido"
          checked={rotina.mostraPrecosNoPedido}
          onCheckedChange={(mostraPrecosNoPedido) => mudar({ mostraPrecosNoPedido })}
        />
      </div>
    </details>
  );
}
