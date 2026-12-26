import { Icon } from "@flow4tech/design-system";
import { Link, useRouterState } from "@tanstack/react-router";
import { useEffect, useId, useReducer, useState } from "react";
import { createPortal } from "react-dom";
import { abaAtiva, GRUPOS, type TabItem } from "./abas";

/** What the menu says beside a screen: how many there are and, when some need attention, a dot. Words in `descricao`, for who does not see the drawing. */
export interface Contagem {
  total: number;
  atencao: boolean;
  descricao: string;
}

function useCaminho() {
  return useRouterState({ select: (s) => s.location.pathname });
}

/** The name of a screen beside its icon on the rail, at once and over everything (prototype `.rtip`): the browser's own `title` comes late and not always. For the eyes only, the link already has the name. */
function DicaDoTrilho({ alvo, texto, onFechar }: { alvo: Element; texto: string; onFechar: () => void }) {
  const [, reposicionar] = useReducer((n: number) => n + 1, 0);
  useEffect(() => {
    const tecla = (evento: KeyboardEvent) => {
      if (evento.key === "Escape") {
        onFechar();
      }
    };
    // Focus may scroll the menu to the item: the name follows it.
    window.addEventListener("scroll", reposicionar, true);
    window.addEventListener("resize", reposicionar);
    document.addEventListener("keydown", tecla);
    return () => {
      window.removeEventListener("scroll", reposicionar, true);
      window.removeEventListener("resize", reposicionar);
      document.removeEventListener("keydown", tecla);
    };
  }, [onFechar]);
  const { right, top, height } = alvo.getBoundingClientRect();
  return createPortal(
    <div className="app-dica" aria-hidden="true" style={{ left: right + 12, top: top + height / 2 }}>
      {texto}
    </div>,
    document.body,
  );
}

function ItemDoMenu({
  tab,
  recolhido,
  atual,
  contagem,
}: {
  tab: TabItem;
  recolhido: boolean;
  atual: boolean;
  contagem: Contagem | undefined;
}) {
  const descricao = useId();
  const [alvo, setAlvo] = useState<Element | null>(null);
  const [fechar] = useState(() => () => setAlvo(null));
  const dica = contagem ? `${tab.label}: ${contagem.descricao}` : tab.label;
  return (
    <li>
      <Link
        to={tab.to}
        className="app-tab"
        title={!recolhido && contagem ? dica : undefined}
        aria-describedby={contagem ? descricao : undefined}
        activeOptions={{ exact: true, includeSearch: false }}
        aria-current={atual ? "page" : undefined}
        onPointerEnter={(evento) => {
          // A finger has no hover: the name would stay on the screen after the tap.
          if (evento.pointerType !== "touch") {
            setAlvo(evento.currentTarget);
          }
        }}
        onPointerLeave={fechar}
        onFocus={(evento) => {
          if (evento.currentTarget.matches(":focus-visible")) {
            setAlvo(evento.currentTarget);
          }
        }}
        onBlur={fechar}
        onClick={fechar}
      >
        <span className="app-tab-icone">
          <Icon name={tab.icone} size={16} />
          {contagem?.atencao ? <span className="app-tab-ponto" aria-hidden="true" /> : null}
        </span>
        <span className="app-tab-rotulo">{tab.label}</span>
        {contagem && contagem.total > 0 ? (
          <span className="app-tab-contagem f4-num" aria-hidden="true">
            {contagem.total}
          </span>
        ) : null}
      </Link>
      {contagem ? (
        <span id={descricao} hidden>
          {contagem.descricao}
        </span>
      ) : null}
      {recolhido && alvo ? <DicaDoTrilho alvo={alvo} texto={dica} onFechar={fechar} /> : null}
    </li>
  );
}

/** The side menu of the tablet and the computer: the screens by group, as a full menu or as the 72px rail. */
export function MenuLateral({
  tabs,
  recolhido,
  contagens,
}: {
  tabs: readonly TabItem[];
  recolhido: boolean;
  contagens: Partial<Record<string, Contagem>>;
}) {
  const caminho = useCaminho();
  const id = useId();
  return (
    <nav
      className="app-lateral-nav"
      aria-label="Seções do salão"
      data-menu={recolhido ? "trilho" : "completo"}
      hidden={tabs.length === 0}
    >
      {GRUPOS.map((grupo) => {
        const doGrupo = tabs.filter((tab) => (tab.grupo ?? "Operação") === grupo);
        return doGrupo.length === 0 ? null : (
          <div key={grupo}>
            <p id={`${id}-${grupo}`} className="app-grupo">
              {grupo}
            </p>
            <ul aria-labelledby={`${id}-${grupo}`}>
              {doGrupo.map((tab) => (
                <ItemDoMenu
                  key={tab.to}
                  tab={tab}
                  recolhido={recolhido}
                  atual={abaAtiva(tab.to, caminho)}
                  contagem={contagens[tab.to]}
                />
              ))}
            </ul>
          </div>
        );
      })}
    </nav>
  );
}

/** The phone's bottom bar: the waiter's tabs and "Mais", which stays current on every screen reached through it. */
export function BarraDeAbas({ tabs }: { tabs: readonly TabItem[] }) {
  const caminho = useCaminho();
  const nenhuma = !tabs.some((tab) => abaAtiva(tab.to, caminho));
  const itens = [
    ...tabs.map((tab) => ({
      to: tab.to,
      label: tab.label,
      icone: tab.iconeNoCelular ?? tab.icone,
      atual: abaAtiva(tab.to, caminho),
    })),
    { to: "/salao/mais", label: "Mais", icone: "more" as const, atual: nenhuma },
  ];
  return (
    <nav className="app-tabbar" aria-label="Seções do salão" data-menu="inferior">
      {itens.map((item) => (
        <Link
          key={item.to}
          to={item.to}
          className="app-tab"
          activeOptions={{ exact: true, includeSearch: false }}
          aria-current={item.atual ? "page" : undefined}
        >
          <Icon name={item.icone} size={24} />
          <span className="app-tab-rotulo">{item.label}</span>
        </Link>
      ))}
    </nav>
  );
}
