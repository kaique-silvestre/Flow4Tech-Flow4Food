import { Icon } from "@flow4tech/design-system";
import { Link, useRouterState } from "@tanstack/react-router";
import { useId } from "react";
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
  const dica = contagem ? `${tab.label}: ${contagem.descricao}` : tab.label;
  return (
    <li>
      <Link
        to={tab.to}
        className="app-tab"
        title={recolhido || contagem ? dica : undefined}
        aria-describedby={contagem ? descricao : undefined}
        activeOptions={{ exact: true, includeSearch: false }}
        aria-current={atual ? "page" : undefined}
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
