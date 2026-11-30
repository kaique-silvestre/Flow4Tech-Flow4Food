import { Button, Icon, Select, TextField } from "@flow4tech/design-system";
import { type FocusEvent, type KeyboardEvent, useLayoutEffect, useRef, useState } from "react";
import type { Mesa } from "../comandas/tipos";
import { type FiltrosDaCentral, type OpcaoDeGarcom, paraConsulta, soDigitos } from "./filtros";

interface Props {
  filtros: FiltrosDaCentral;
  garcons: readonly OpcaoDeGarcom[];
  /** Empty hides the table field. */
  mesas: readonly Mesa[];
  onMudar: (parcial: Partial<FiltrosDaCentral>) => void;
}

/**
 * "Filtros": the server filters of the comandas screen (waiter, table, minimum time open, number) in a small window under the button, with the count of the ones in use on it. A select applies at
 * once; a typed field applies on Enter or when it is left. Escape or leaving the window closes it.
 */
export function FiltrosPopover({ filtros, garcons, mesas, onMudar }: Props) {
  const [aberto, definir] = useState(false);
  const botao = useRef<HTMLButtonElement>(null);
  const painel = useRef<HTMLDivElement>(null);
  const ativos = Object.keys(paraConsulta(filtros)).length;

  useLayoutEffect(() => {
    if (aberto) {
      painel.current?.querySelector<HTMLElement>("select, input")?.focus();
    }
  }, [aberto]);

  // The focus goes back first: leaving a typed field is what applies it.
  const fechar = () => {
    botao.current?.focus();
    definir(false);
  };

  // Leaving both the button and the window closes it.
  const aoSair = (e: FocusEvent) => {
    if (e.relatedTarget !== botao.current && !painel.current?.contains(e.relatedTarget)) {
      definir(false);
    }
  };
  const aoTeclar = (e: KeyboardEvent) => {
    if (aberto && e.key === "Escape") {
      e.preventDefault();
      e.stopPropagation();
      fechar();
    }
  };

  return (
    <div className="cw-filtros">
      <Button
        ref={botao}
        variant="secondary"
        aria-haspopup="dialog"
        aria-expanded={aberto}
        onBlur={aoSair}
        onKeyDown={aoTeclar}
        // Pressing the button never takes the focus out of the window by itself (it would close and open again).
        onMouseDown={(e) => e.preventDefault()}
        onClick={() => (aberto ? fechar() : definir(true))}
      >
        <Icon name="filter" size={15} />
        Filtros
        {ativos > 0 ? (
          <span className="cw-filtros-ativos f4-num">
            {` ${ativos}`}
            <span className="f4-visually-hidden">{ativos === 1 ? " ativo" : " ativos"}</span>
          </span>
        ) : null}
      </Button>
      {aberto ? (
        <div
          ref={painel}
          className="cw-popover"
          role="dialog"
          aria-label="Filtros"
          tabIndex={-1}
          onBlur={aoSair}
          onKeyDown={aoTeclar}
        >
          <form
            aria-label="Filtros da central"
            onSubmit={(e) => {
              e.preventDefault();
              const dado = new FormData(e.currentTarget);
              onMudar({ tempo: soDigitos(String(dado.get("tempo"))), numero: soDigitos(String(dado.get("numero"))) });
            }}
          >
            <Select label="Garçom" value={filtros.garcom} onChange={(e) => onMudar({ garcom: e.target.value })}>
              <option value="">Todos</option>
              {garcons.map((g) => (
                <option key={g.id} value={g.id}>
                  {g.nome}
                </option>
              ))}
            </Select>
            {mesas.length > 0 ? (
              <Select label="Mesa" value={filtros.mesa} onChange={(e) => onMudar({ mesa: e.target.value })}>
                <option value="">Todas</option>
                {mesas.map((m) => (
                  <option key={m.id} value={m.id}>
                    {m.identificacao}
                  </option>
                ))}
              </Select>
            ) : null}
            {/* The typed fields keep their own text while the window is open: remounting them on each change would drop the focus. */}
            <TextField
              name="tempo"
              label="Aberta há (min)"
              inputMode="numeric"
              autoComplete="off"
              defaultValue={filtros.tempo}
              onBlur={(e) => onMudar({ tempo: soDigitos(e.target.value) })}
            />
            <TextField
              name="numero"
              label="Número"
              inputMode="numeric"
              autoComplete="off"
              defaultValue={filtros.numero}
              onBlur={(e) => onMudar({ numero: soDigitos(e.target.value) })}
            />
            <button type="submit" className="f4-visually-hidden" tabIndex={-1}>
              Filtrar
            </button>
          </form>
          {ativos > 0 ? (
            <Button
              variant="ghost"
              size="sm"
              onClick={() => {
                onMudar({ garcom: "", mesa: "", tempo: "", numero: "" });
                fechar();
              }}
            >
              Limpar
            </Button>
          ) : null}
        </div>
      ) : null}
    </div>
  );
}
