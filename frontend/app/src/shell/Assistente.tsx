import { Icon } from "@flow4tech/design-system";
import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { useAssistente } from "../features/assistente/visivel";

// Its own chunk: only who opens the assistant downloads it.
const Conversa = lazy(() => import("../features/assistente/Conversa").then((m) => ({ default: m.Conversa })));

/** The assistant of the tablet and the computer: a button of the top bar and a side panel that stays open while the person goes from screen to screen. */
export function Assistente() {
  const { visto } = useAssistente();
  const [aberto, setAberto] = useState(false);
  const [conversa, setConversa] = useState<string | null>(null);
  const botao = useRef<HTMLButtonElement>(null);
  const painel = useRef<HTMLElement>(null);
  const fechar = () => {
    setAberto(false);
    botao.current?.focus();
  };

  useEffect(() => {
    // Escape closes it only from inside: the screen beside it has its own uses for the key.
    const aoTeclar = (e: KeyboardEvent) => {
      if (e.key === "Escape" && painel.current?.contains(e.target as Node)) {
        setAberto(false);
        botao.current?.focus();
      }
    };
    window.addEventListener("keydown", aoTeclar);
    return () => window.removeEventListener("keydown", aoTeclar);
  }, []);

  return visto === null ? null : (
    <>
      <button
        ref={botao}
        type="button"
        className="avs-sino"
        aria-label="Assistente"
        title="Assistente"
        aria-expanded={aberto}
        onClick={() => setAberto(!aberto)}
      >
        <Icon name="chat" size={20} />
      </button>
      {aberto ? (
        <section ref={painel} className="cv cv-painel" aria-label="Assistente">
          <Suspense fallback={null}>
            <Conversa pronto={visto === "chat"} conversa={conversa} onConversa={setConversa} onFechar={fechar} />
          </Suspense>
        </section>
      ) : null}
    </>
  );
}
