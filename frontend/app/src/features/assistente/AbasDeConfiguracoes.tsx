import { Link } from "@tanstack/react-router";
import { useFuncionalidades } from "../sessao/funcionalidades";
import { usePermissoes } from "../sessao/permissoes";
import "./assistente.css";

export const CONFIGURAR_CHAVE = "ia:configurar-chave";
export const CONFIGURAR_LIMITES = "ia:configurar-limites";
export const VER_CONSUMO = "ia:ver-consumo";

/** Which subjects of the settings this person has. The assistant is born off, so its tab waits for the answer. */
export function useAbasDeConfiguracoes() {
  const permissoes = usePermissoes();
  const funcionalidades = useFuncionalidades();
  return {
    horario: permissoes.pode("organizacao:configurar"),
    assistente:
      [CONFIGURAR_CHAVE, CONFIGURAR_LIMITES, VER_CONSUMO].some((p) => permissoes.pode(p)) &&
      funcionalidades.ligadaComCerteza("assistente"),
  };
}

/** The subjects of the settings, only when there is more than one: with a single one the screen speaks for itself. */
export function AbasDeConfiguracoes() {
  const abas = useAbasDeConfiguracoes();
  return abas.horario && abas.assistente ? (
    <nav className="f4-tablist" aria-label="Configurações">
      {(
        [
          ["/gestao/agenda", "Horário de funcionamento"],
          ["/gestao/agenda/assistente", "Assistente de IA"],
        ] as const
      ).map(([to, nome]) => (
        <Link
          key={to}
          to={to}
          className="f4-tab"
          activeOptions={{ exact: true }}
          activeProps={{ "data-state": "active" }}
        >
          {nome}
        </Link>
      ))}
    </nav>
  ) : null;
}
