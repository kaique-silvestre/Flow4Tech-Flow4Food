import { Button, EmptyState, Icon, Skeleton } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { Link, Outlet, useNavigate } from "@tanstack/react-router";
import { useEffect } from "react";
import { useAdministrador } from "./administrador";
import { sair, useSessao } from "./api";
import { nomeDoPerfil } from "./features/administradores/perfis";
import { menuFiltrado } from "./menu";

function iniciais(nome: string): string {
  return nome
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((p) => p.charAt(0).toLocaleUpperCase("pt-BR"))
    .join("");
}

/** The environment pill: Production is drawn the same way always, so the Control Tower is never mistaken for the customers' app. */
const AMBIENTES: Record<string, string> = {
  producao: "Produção",
  homologacao: "Homologação",
  desenvolvimento: "Desenvolvimento",
};

function nomeDoAmbiente(ambiente: string): string {
  return AMBIENTES[ambiente.toLowerCase()] ?? ambiente;
}

export function Shell() {
  const administrador = useAdministrador();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const sessao = useSessao();
  const dados = administrador.data;

  // A session that ends while a screen is open (renewal refused, another tab signed out) sends the person back to the sign-in.
  useEffect(() => {
    if (sessao.status === "anonima") {
      void navigate({ to: "/entrar" });
    } else if (sessao.status === "ativa" && sessao.deveTrocarSenha) {
      void navigate({ to: "/nova-senha" });
    }
  }, [sessao, navigate]);

  const menu = dados ? menuFiltrado(dados.permissoes) : [];

  async function aoSair() {
    await sair();
    queryClient.clear();
    await navigate({ to: "/entrar" });
  }

  return (
    <div className="ct-app">
      <aside className="ct-lateral">
        <div className="ct-marca-lateral">
          <span className="ct-marca-selo" aria-hidden="true">
            <Icon name="menu-configuracoes" size={18} />
          </span>
          <span>
            <b>Control Tower</b>
            <small>Flow4Tech · plataforma</small>
          </span>
        </div>
        <nav aria-label="Menu da plataforma" className="ct-menu">
          {dados === undefined ? (
            <Skeleton rows={4} label="Carregando o menu" />
          ) : (
            menu.map((g) => (
              <div key={g.grupo} className="ct-grupo">
                <div className="ct-grupo-nome">{g.grupo}</div>
                {g.telas.map((t) => (
                  <Link key={t.id} to={t.caminho} className="ct-item" activeProps={{ "aria-current": "page" }}>
                    <Icon name={t.icone} size={18} />
                    <span>{t.titulo}</span>
                  </Link>
                ))}
              </div>
            ))
          )}
        </nav>
        {dados ? (
          <div className="ct-eu">
            <span className="ct-avatar" aria-hidden="true">
              {iniciais(dados.nome)}
            </span>
            <span className="ct-eu-texto">
              <b>{dados.nome}</b>
              <small>{nomeDoPerfil(dados.perfil)}</small>
            </span>
            <Button variant="ghost" size="sm" iconOnly aria-label="Sair" onClick={() => void aoSair()}>
              <Icon name="logout" size={18} />
            </Button>
          </div>
        ) : null}
      </aside>
      <div className="ct-principal">
        <header className="ct-topo">
          <span className="ct-topo-espaco" />
          <span className="ct-pilula ct-pilula-ambiente" title="Todas as ações valem para a produção">
            <i aria-hidden="true" />
            {dados ? nomeDoAmbiente(dados.ambiente) : "Produção"}
          </span>
          {dados ? (
            <span
              className="ct-pilula ct-pilula-ip"
              title="A API só aceita a Control Tower de endereços da lista permitida"
            >
              <i aria-hidden="true" />
              IP permitido · {dados.ip}
            </span>
          ) : null}
        </header>
        <nav className="ct-migalhas" aria-label="Você está em">
          <ol>
            <li>Control Tower</li>
          </ol>
        </nav>
        <main className="ct-conteudo" id="conteudo" tabIndex={-1}>
          {administrador.isError ? (
            <EmptyState
              title="Não foi possível carregar a Control Tower"
              action={<Button onClick={() => void administrador.refetch()}>Tentar novamente</Button>}
            >
              Confira a conexão e tente de novo.
            </EmptyState>
          ) : (
            <Outlet />
          )}
        </main>
      </div>
    </div>
  );
}
