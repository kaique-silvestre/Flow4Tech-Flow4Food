import { type KeyboardEvent, type ReactNode, useEffect, useLayoutEffect, useRef, useState } from "react";
import { createPortal } from "react-dom";
import { Button, type ButtonProps } from "./Button";
import { Icon, type IconName } from "./Icon";

export interface MenuItem {
  label: string;
  onSelect: () => void;
  icon?: IconName;
  /** What cannot be undone: written in the error color. */
  danger?: boolean;
  disabled?: boolean;
  /** Draws a rule above this item. */
  separated?: boolean;
}

export interface MenuProps {
  /** The accessible name of the button and of the menu ("Mais ações da comanda #7"). */
  label: string;
  items: readonly MenuItem[];
  /** What the button draws; without it, the three dots. */
  children?: ReactNode;
  variant?: ButtonProps["variant"];
}

const FOLGA = 4;
const MARGEM = 8;

/** Under the button and aligned to its right edge; above it when there is no room below; never off the screen. */
function posicionar(menu: HTMLElement, botao: DOMRect) {
  const { offsetWidth: largura, offsetHeight: altura } = menu;
  const abaixo = botao.bottom + FOLGA;
  const cabeAbaixo = abaixo + altura <= window.innerHeight - MARGEM;
  menu.style.top = `${cabeAbaixo ? abaixo : Math.max(MARGEM, botao.top - FOLGA - altura)}px`;
  menu.style.left = `${Math.max(MARGEM, Math.min(botao.right - largura, window.innerWidth - largura - MARGEM))}px`;
}

/**
 * A button and its list of actions (WAI-ARIA menu button): arrows, Home and End move, Escape and a choice close it and give the focus back to the button.
 * Rendered in a portal, inside the window it was opened from when there is one, so the focus trap of that window keeps it reachable.
 */
export function Menu({ label, items, children, variant = "ghost" }: MenuProps) {
  const [aberto, setAberto] = useState<"inicio" | "fim" | null>(null);
  const botao = useRef<HTMLButtonElement>(null);
  const menu = useRef<HTMLDivElement>(null);

  const opcoes = () => [...(menu.current?.querySelectorAll<HTMLButtonElement>("button:not(:disabled)") ?? [])];
  const fechar = () => {
    setAberto(null);
    botao.current?.focus();
  };

  useLayoutEffect(() => {
    if (aberto && menu.current && botao.current) {
      posicionar(menu.current, botao.current.getBoundingClientRect());
      const lista = menu.current.querySelectorAll<HTMLButtonElement>("button:not(:disabled)");
      lista[aberto === "inicio" ? 0 : lista.length - 1]?.focus();
    }
  }, [aberto]);

  useEffect(() => {
    if (!aberto) {
      return;
    }

    const fora = (evento: Event) => {
      // A resize comes from the window, which is not a node: it is outside too.
      const alvo = evento.target instanceof Node ? evento.target : null;
      if (!menu.current?.contains(alvo) && !botao.current?.contains(alvo)) {
        setAberto(null);
      }
    };
    // The menu stays where it was put: once the page moves under it, it closes.
    document.addEventListener("pointerdown", fora, true);
    window.addEventListener("scroll", fora, true);
    window.addEventListener("resize", fora);
    return () => {
      document.removeEventListener("pointerdown", fora, true);
      window.removeEventListener("scroll", fora, true);
      window.removeEventListener("resize", fora);
    };
  }, [aberto]);

  function teclas(evento: KeyboardEvent) {
    const lista = opcoes();
    const atual = lista.indexOf(document.activeElement as HTMLButtonElement);
    const destino = {
      ArrowDown: (atual + 1) % lista.length,
      ArrowUp: (atual - 1 + lista.length) % lista.length,
      Home: 0,
      End: lista.length - 1,
    }[evento.key];
    if (destino !== undefined) {
      evento.preventDefault();
      lista[destino]?.focus();
    } else if (evento.key === "Escape") {
      evento.preventDefault();
      evento.stopPropagation();
      fechar();
    } else if (evento.key === "Tab") {
      // The browser moves on from the button, not from the end of the document where the portal lives.
      fechar();
    }
  }

  return (
    <>
      <Button
        ref={botao}
        variant={variant}
        size="sm"
        iconOnly={!children}
        aria-label={label}
        aria-haspopup="menu"
        aria-expanded={aberto !== null}
        onClick={() => setAberto(aberto ? null : "inicio")}
        onKeyDown={(evento) => {
          if (evento.key === "ArrowDown" || evento.key === "ArrowUp") {
            evento.preventDefault();
            setAberto(evento.key === "ArrowDown" ? "inicio" : "fim");
          }
        }}
      >
        {children ?? <Icon name="kebab" size={16} />}
      </Button>
      {aberto
        ? createPortal(
            <div ref={menu} className="f4-menu" role="menu" aria-label={label} tabIndex={-1} onKeyDown={teclas}>
              {items.map((item) => (
                <div key={item.label} role="none">
                  {item.separated ? <hr /> : null}
                  <button
                    type="button"
                    role="menuitem"
                    tabIndex={-1}
                    disabled={item.disabled}
                    data-danger={item.danger || undefined}
                    onClick={() => {
                      // The focus goes back first: a window the action opens remembers the button as its opener.
                      fechar();
                      item.onSelect();
                    }}
                  >
                    {item.icon ? <Icon name={item.icon} size={16} /> : null}
                    {item.label}
                  </button>
                </div>
              ))}
            </div>,
            botao.current?.closest('[role="dialog"]') ?? document.body,
          )
        : null}
    </>
  );
}
