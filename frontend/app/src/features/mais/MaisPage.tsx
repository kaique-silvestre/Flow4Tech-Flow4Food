import { Icon, type IconName } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useFuncionalidades } from "../sessao/funcionalidades";
import { usePermissoes } from "../sessao/permissoes";
import { AgoraNaCozinha } from "./AgoraNaCozinha";
import { podeAbrir, telasDoMais } from "./telas";
import { useSair } from "./useSair";
import "./mais.css";

function Conteudo({ icone, rotulo }: { icone: IconName; rotulo: string }) {
  return (
    <>
      <Icon name={icone} size={22} />
      <span>{rotulo}</span>
    </>
  );
}

/** The phone's "Mais" tab: the screens that do not fit the tab bar (absent, not disabled, for who may not use them) and signing out. Prototype `#m=mobile&tab=more`. */
export function MaisPage() {
  const permissoes = usePermissoes();
  const funcionalidades = useFuncionalidades();
  const sair = useSair();
  const telas = Object.values(telasDoMais).filter(
    (tela) =>
      podeAbrir(tela, permissoes.pode) && (!("funcionalidade" in tela) || funcionalidades.ligada(tela.funcionalidade)),
  );
  return (
    <>
      <AgoraNaCozinha />
      <ul className="mais-lista">
        {telas.map((tela) => (
          <li key={tela.to}>
            <Link to={tela.to} className="mais-linha">
              <Conteudo icone={tela.iconeNoCelular} rotulo={tela.label} />
              <span className="mais-seta">
                <Icon name="chevron" size={18} />
              </span>
            </Link>
          </li>
        ))}
        <li>
          <button type="button" className="mais-linha" onClick={sair}>
            <Conteudo icone="logout" rotulo="Sair" />
          </button>
        </li>
      </ul>
    </>
  );
}
