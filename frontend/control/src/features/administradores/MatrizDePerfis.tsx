import { Button, Notice, Skeleton, Tag } from "@flow4tech/design-system";
import { usePerfis } from "./api";
import { nomeDoPerfil } from "./perfis";

/** Permission x profile (prototype "Perfis e permissões"): A marks an audited act, L a permission with a limit per profile. Read only: the profiles are the factory ones. */
export function MatrizDePerfis() {
  const perfis = usePerfis();
  const matriz = perfis.data;
  if (matriz === undefined) {
    return perfis.isError ? (
      <Notice
        tone="error"
        action={
          <Button size="sm" onClick={() => void perfis.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar os perfis.
      </Notice>
    ) : (
      <Skeleton rows={6} label="Carregando os perfis" />
    );
  }

  return (
    <>
      <div className="ct-tabela">
        <table className="ct-matriz">
          <caption className="f4-visually-hidden">Permissões de cada perfil</caption>
          <thead>
            <tr>
              <th scope="col">Permissão</th>
              {matriz.perfis.map((perfil) => (
                <th key={perfil} scope="col">
                  {nomeDoPerfil(perfil)}
                </th>
              ))}
            </tr>
          </thead>
          <tbody>
            {matriz.permissoes.map((permissao) => (
              <tr key={permissao.nome}>
                <th scope="row">
                  <code>{permissao.nome}</code>
                  {permissao.auditada ? <Tag tone="accent">A</Tag> : null}
                  {permissao.comLimite ? <Tag tone="warning">L</Tag> : null}
                </th>
                {matriz.perfis.map((perfil) => (
                  <td key={perfil}>
                    {permissao.perfis.includes(perfil) ? (
                      <span role="img" aria-label="concede">
                        ●
                      </span>
                    ) : (
                      <span role="img" aria-label="não concede">
                        –
                      </span>
                    )}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <p className="ct-nota">{matriz.permissoes.length} permissões. A = ação auditada. L = com limite por perfil.</p>
    </>
  );
}
