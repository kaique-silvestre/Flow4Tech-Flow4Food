import { Avatar, Icon, Menu } from "@flow4tech/design-system";
import { useSair } from "../features/mais/useSair";
import type { ContextoDaSessao } from "../features/sessao/contexto";

/** The top of the side menu: company and unit of the session; a button when there is another unit to go to. While the server has not named them, the product's name holds the place. */
export function Organizacao({
  contexto,
  onTrocar,
}: {
  contexto: ContextoDaSessao | undefined;
  onTrocar: (() => void) | undefined;
}) {
  const nome = contexto?.organizacao ?? "Flow4Tech Salão";
  const conteudo = (
    <>
      {/* The initial is drawn by CSS: as text it would be a visible word the button's name does not have (WCAG 2.5.3). */}
      <span className="app-org-marca" aria-hidden="true" data-inicial={[...nome][0]?.toLocaleUpperCase("pt-BR")} />
      <span className="app-org-nomes">
        <b>{nome}</b> {contexto ? <span>{contexto.unidade}</span> : null}
      </span>
    </>
  );
  return contexto && onTrocar ? (
    <button
      type="button"
      className="app-org"
      title={`${contexto.organizacao} · ${contexto.unidade}`}
      onClick={onTrocar}
    >
      {conteudo}
      <span className="f4-visually-hidden">: trocar unidade</span>
      <Icon name="chevron-down" size={16} />
    </button>
  ) : (
    <div className="app-org" title={contexto ? `${contexto.organizacao} · ${contexto.unidade}` : undefined}>
      {conteudo}
    </div>
  );
}

/** The end of the top bar, in sight on any scroll: who is signed in, and the way out. */
export function Usuario({ nome }: { nome: string | undefined }) {
  const sair = useSair();
  return (
    <div className="app-usuario">
      {/* Over the button, not inside it: its initials are not part of the button's name. */}
      <Avatar name={nome ?? "?"} />
      <Menu
        label={nome ? `${nome}: sua conta` : "Sua conta"}
        items={[{ label: "Sair", icon: "logout", onSelect: sair }]}
      >
        <span className="app-usuario-nome">{nome ?? "Sua conta"}</span>
      </Menu>
    </div>
  );
}
