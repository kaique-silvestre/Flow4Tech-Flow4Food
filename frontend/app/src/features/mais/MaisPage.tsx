import { Icon, type IconName } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useAssistente } from "../assistente/visivel";
import { usePedidosNaCozinha } from "../cozinha/resumo";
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

/** How many orders the kitchen and the bar still have to make ready, live. */
function PedidosNaFila() {
  const quantos = usePedidosNaCozinha()?.naoProntos ?? 0;
  return quantos === 0 ? null : (
    <b className="mais-conta f4-num">
      {quantos}
      <span className="f4-visually-hidden">{quantos === 1 ? " pedido na fila" : " pedidos na fila"}</span>
    </b>
  );
}

/** The phone's "Mais" tab: the screens that do not fit the tab bar (absent, not disabled, for who may not use them) and signing out. Prototype `#m=mobile&tab=more`. */
export function MaisPage() {
  const permissoes = usePermissoes();
  const funcionalidades = useFuncionalidades();
  const sair = useSair();
  const assistente = useAssistente().visto !== null;
  const telas = Object.values(telasDoMais).filter(
    (tela) =>
      podeAbrir(tela, permissoes.pode, funcionalidades.ligadaComCerteza) &&
      (!("funcionalidade" in tela) || funcionalidades.ligada(tela.funcionalidade)),
  );
  return (
    <>
      <AgoraNaCozinha />
      <ul className="mais-lista">
        {telas.map((tela) => (
          <li key={tela.to}>
            <Link to={tela.to} className="mais-linha">
              <Conteudo icone={tela.iconeNoCelular} rotulo={tela.label} />
              {tela.to === telasDoMais.cozinha.to ? <PedidosNaFila /> : null}
              <span className="mais-seta">
                <Icon name="chevron" size={18} />
              </span>
            </Link>
          </li>
        ))}
        {assistente ? (
          <li>
            <Link to="/salao/assistente" className="mais-linha">
              <Conteudo icone="chat" rotulo="Assistente" />
              <span className="mais-seta">
                <Icon name="chevron" size={18} />
              </span>
            </Link>
          </li>
        ) : null}
        <li>
          <button type="button" className="mais-linha" onClick={sair}>
            <Conteudo icone="logout" rotulo="Sair" />
          </button>
        </li>
      </ul>
    </>
  );
}
