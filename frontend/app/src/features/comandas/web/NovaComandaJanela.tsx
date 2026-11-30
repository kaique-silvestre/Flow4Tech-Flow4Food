import { BottomSheet, Chip } from "@flow4tech/design-system";
import { useId } from "react";
import type { PropsDaJanela } from "../NovaComandaSheet";
import { nomeExibido } from "../tipos";

const PARA_LANCAR = "abre para lançar os itens.";

/** What Enter will do with what is in the field, said while the person types. */
function dica({ usaMesas, livres, texto, mesaEscolhida, mesaDigitada }: PropsDaJanela): string {
  if (mesaEscolhida) {
    return `${nomeExibido(porMesa(mesaEscolhida))} escolhida. A seta ${PARA_LANCAR}`;
  }

  const valor = texto.trim();
  if (valor === "") {
    if (!usaMesas) {
      return "Digite um nome ou número. Enter abre a comanda para lançar os itens.";
    }

    const comeco = livres.length > 0 ? "Toque numa mesa livre, ou digite" : "Digite";
    return `${comeco} o número ou o nome. Enter abre a comanda para lançar os itens.`;
  }

  if (!/^\d+$/.test(valor)) {
    return `Enter cria ${valor} e ${PARA_LANCAR}`;
  }

  if (!usaMesas) {
    return `Enter cria Comanda ${valor} e ${PARA_LANCAR}`;
  }

  if (!mesaDigitada) {
    return `Não há mesa com o número ${valor}.`;
  }

  if (mesaDigitada.status === "livre") {
    return `Enter cria Mesa ${valor} e ${PARA_LANCAR}`;
  }

  const estado = mesaDigitada.status === "reservada" ? "está reservada" : "já está ocupada";
  return `Mesa ${valor} ${estado}. Enter pergunta antes de abrir.`;
}

const porMesa = (mesa: { id: string; identificacao: string }) => ({
  mesaId: mesa.id,
  identificacao: mesa.identificacao,
});

/** The computer's new comanda (prototype `.qp`): a window near the top with one field already focused, what Enter will do, and the free tables. */
export function NovaComandaJanela(props: PropsDaJanela) {
  const { usaMesas, livres, texto, mesaEscolhida, podeConfirmar, enviando } = props;
  const id = useId();
  return (
    <BottomSheet
      open={props.open}
      onOpenChange={props.onOpenChange}
      janela
      title="Nova comanda"
      error={props.erro}
      loading={enviando}
    >
      <form
        className="nova-janela"
        onSubmit={(e) => {
          e.preventDefault();
          if (podeConfirmar && !enviando) {
            props.onConfirmar();
          }
        }}
      >
        <div className="nova-campo">
          <svg viewBox="0 0 16 16" aria-hidden="true">
            <path d="M8 3v10M3 8h10" />
          </svg>
          <label htmlFor={`${id}-campo`} className="f4-visually-hidden">
            {usaMesas ? "Mesa ou nome" : "Número ou nome"}
          </label>
          <input
            id={`${id}-campo`}
            value={texto}
            maxLength={40}
            autoComplete="off"
            spellCheck={false}
            placeholder={usaMesas ? "Número da mesa ou nome: 7 ou Dona Maria" : "Nome ou número da comanda: Dona Maria"}
            aria-describedby={`${id}-dica`}
            onChange={(e) => props.onTexto(e.target.value)}
          />
          <button type="submit" aria-label="OK" aria-busy={enviando || undefined} disabled={!podeConfirmar || enviando}>
            {enviando ? (
              <span className="f4-spinner" aria-hidden="true" />
            ) : (
              <svg viewBox="0 0 16 16" aria-hidden="true">
                <path d="M8 13V3M3.5 7.5 8 3l4.5 4.5" />
              </svg>
            )}
          </button>
        </div>
        <p id={`${id}-dica`} className="nova-dica" aria-live="polite">
          {dica(props)}
        </p>
      </form>
      {livres.length > 0 ? (
        <div className="nova-livres" role="group" aria-label="Mesas livres">
          <span aria-hidden="true">Mesas livres</span>
          {livres.map((mesa) => (
            <Chip
              key={mesa.id}
              selected={mesaEscolhida?.id === mesa.id}
              aria-label={`${nomeExibido(porMesa(mesa))}${mesa.capacidade ? `, ${mesa.capacidade} lugares` : ""}`}
              onClick={() => props.onMesa(mesa.id)}
            >
              {mesa.identificacao}
              {mesa.capacidade ? <small>{mesa.capacidade}</small> : null}
            </Chip>
          ))}
        </div>
      ) : null}
    </BottomSheet>
  );
}
