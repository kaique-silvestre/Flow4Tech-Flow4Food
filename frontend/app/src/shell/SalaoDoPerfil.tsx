import { Navigate, useRouterState } from "@tanstack/react-router";
import { SalaoLayout } from "../features/comandas/Dividido";
import { useFuncionalidades } from "../features/sessao/funcionalidades";
import { usePermissoes } from "../features/sessao/permissoes";
import { abas, abasVisiveis } from "./abas";

/**
 * The layout of /salao and /salao/comanda/:id, with the landing of whoever may not see comandas: the address "/salao" is where everyone arrives, so a profile without `comanda:ver`
 * (stock keeper, finance) is sent to the first screen its menu holds instead of meeting a missing-permission notice. A comanda address opened by hand keeps the notice.
 */
export function SalaoDoPerfil() {
  const permissoes = usePermissoes();
  const funcionalidades = useFuncionalidades();
  const caminho = useRouterState({ select: (s) => s.location.pathname });
  if (permissoes.carregado && !permissoes.pode("comanda:ver") && caminho === "/salao") {
    const primeira = abasVisiveis(
      abas,
      permissoes.pode,
      false,
      undefined,
      funcionalidades.ligada,
      funcionalidades.ligadaComCerteza,
    ).find((aba) => aba.to !== "/salao");
    if (primeira) {
      return <Navigate to={primeira.to} replace />;
    }
  }

  return <SalaoLayout />;
}
