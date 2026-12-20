import { Button, EmptyState, Skeleton } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import type { ComponentType } from "react";
import { useAdministrador } from "./administrador";
import { AuditoriaPage } from "./features/auditoria/AuditoriaPage";
import { pode, type Tela, telas } from "./menu";

function Permissoes({ de }: { de: Tela }) {
  return de.permissoes.map((p, i) => (
    <span key={p}>
      {i > 0 ? " ou " : null}
      <code>{p}</code>
    </span>
  ));
}

/** The screens that already exist, by id; each draws its own header. The rest are still empty routes. */
const corpos: Partial<Record<string, ComponentType>> = { auditoria: AuditoriaPage };

/** What the person's profile lacks to see this screen, named so they know what to ask for (prototype `noAccess`). */
function SemPermissao({ tela, perfil }: { tela: Tela; perfil: string }) {
  return (
    <section className="ct-vazio" aria-labelledby="ct-sem-permissao">
      <h2 id="ct-sem-permissao" className="ct-titulo-cartao">
        Seu perfil não vê esta tela
      </h2>
      <p>
        Perfil atual: <b>{perfil}</b>. Permissão necessária: <Permissoes de={tela} />.
      </p>
      <Link to="/visao-geral" className="ct-link-botao">
        Voltar à visão geral
      </Link>
    </section>
  );
}

/** Every screen of the menu is, for now, an empty route with the permission it will ask for; the tickets that follow fill them. */
export function TelaPage({ id }: { id: string }) {
  const tela = telas.find((t) => t.id === id);
  const administrador = useAdministrador();
  if (tela === undefined) {
    return null;
  }

  if (administrador.data === undefined) {
    return administrador.isError ? (
      <EmptyState
        title="Não foi possível carregar o seu perfil"
        action={<Button onClick={() => void administrador.refetch()}>Tentar novamente</Button>}
      >
        A Control Tower precisa saber o que o seu perfil pode ver.
      </EmptyState>
    ) : (
      <Skeleton rows={3} label="Carregando" />
    );
  }

  if (!pode(administrador.data.permissoes, tela)) {
    return <SemPermissao tela={tela} perfil={administrador.data.perfil} />;
  }

  const Corpo = corpos[tela.id];
  if (Corpo) {
    return <Corpo />;
  }

  return (
    <>
      <div className="ct-cabeca">
        <h1>{tela.titulo}</h1>
      </div>
      <section className="ct-vazio" aria-label="Em construção">
        <h2 className="ct-titulo-cartao">Em construção</h2>
        <p>
          Esta tela ainda não existe. Permissão exigida: <Permissoes de={tela} />.
        </p>
      </section>
    </>
  );
}
