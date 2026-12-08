import { BottomSheet, Button, type Faixa, Icon, Kbd } from "@flow4tech/design-system";
import { lazy, Suspense, useLayoutEffect, useRef, useState } from "react";
import type { Busca as TipoDaBusca } from "../features/busca/Busca";
import type { Tela } from "../features/busca/regras";
import { atalhoDaTecla } from "../features/comandas/atalhos";

function Indisponivel({ onFechar }: { onFechar: () => void }) {
  return (
    <BottomSheet open onOpenChange={onFechar} title="Busca">
      <p role="alert">Não foi possível abrir a busca. Verifique a conexão e recarregue a página.</p>
    </BottomSheet>
  );
}

// Its own chunk: nobody downloads the search before asking for it.
const Busca = lazy(() =>
  import("../features/busca/Busca").then(
    (m) => ({ default: m.Busca }),
    () => ({ default: Indisponivel as typeof TipoDaBusca }),
  ),
);

/**
 * The global search of the frame: the button of the top bar and Ctrl+K (computer only, like the other shortcuts, and never over an open window).
 * A layout effect, so this listener is on the window before the one of the screen and keeps Ctrl+K from it.
 */
export function BuscaGlobal({
  faixa,
  telas,
  verComandas,
}: {
  faixa: Faixa;
  telas: readonly Tela[];
  verComandas: boolean;
}) {
  const [aberta, setAberta] = useState(false);
  const rotulo = verComandas ? "Buscar tela ou comanda" : "Buscar tela";
  const atual = useRef(faixa);
  atual.current = faixa;

  useLayoutEffect(() => {
    const ouvir = (e: KeyboardEvent) => {
      const atalho = atalhoDaTecla(e, {
        faixa: atual.current,
        emCampo: false,
        dialogoAberto: document.querySelector("[role='dialog']") !== null,
        painelAberto: false,
      });
      if (atalho === "buscar") {
        e.preventDefault();
        e.stopImmediatePropagation();
        setAberta(true);
      }
    };
    window.addEventListener("keydown", ouvir, true);
    return () => window.removeEventListener("keydown", ouvir, true);
  }, []);

  return (
    <>
      {/* Named here too: the narrow tablet draws only the icon. */}
      <Button
        variant="secondary"
        className="app-busca"
        aria-label={faixa === "tablet" ? rotulo : undefined}
        aria-haspopup="dialog"
        onClick={() => setAberta(true)}
      >
        <Icon name="search" size={16} />
        <span className="app-busca-texto">{rotulo}</span>
        {faixa === "computador" ? <Kbd aria-hidden="true">Ctrl K</Kbd> : null}
      </Button>
      {aberta ? (
        <Suspense fallback={null}>
          <Busca telas={telas} verComandas={verComandas} onFechar={() => setAberta(false)} />
        </Suspense>
      ) : null}
    </>
  );
}
