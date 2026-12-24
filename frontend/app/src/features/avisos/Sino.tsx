import { Button, EmptyState, Notice, Skeleton, Tab, TabList, TabPanel, Tabs } from "@flow4tech/design-system";
import { useRouter } from "@tanstack/react-router";
import { useEffect, useRef, useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { type Aba, useAvisos, useFluxoDeAvisos, useMarcarLidos } from "./dados";
import { destinoDoAviso, nomeDoSino, rotuloDaGravidade } from "./rotulos";
import "./avisos.css";

const hora = new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit" });

function Lista({ aba }: { aba: Aba }) {
  const consulta = useAvisos(aba, true);
  const marcar = useMarcarLidos();
  const router = useRouter();
  if (consulta.isPending) {
    return <Skeleton rows={3} label="Carregando avisos" />;
  }

  if (consulta.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar os avisos.
      </Notice>
    );
  }

  const itens = consulta.data.itens;
  if (itens.length === 0) {
    return <EmptyState plain title={aba === "acoes" ? "Nenhuma ação pendente" : "Nenhum aviso"} />;
  }

  return (
    <ul className="avs-lista" aria-label={aba === "acoes" ? "Ações" : "Avisos"}>
      {itens.map((a) => (
        <li
          key={a.id}
          className="avs-item"
          data-nao-lida={!a.lida || undefined}
          data-resolvida={a.resolvida || undefined}
        >
          <p className="avs-titulo">{a.titulo}</p>
          <p className="avs-texto">{a.texto}</p>
          <p className="avs-meta">
            <span data-gravidade={a.gravidade}>{rotuloDaGravidade(a.gravidade)}</span>
            {a.resolvida ? " · Resolvida" : null} · {hora.format(new Date(a.criadoEm))}
          </p>
          <span className="avs-acoes">
            {a.link && !a.resolvida ? (
              <Button
                variant="secondary"
                size="sm"
                onClick={() => {
                  if (!a.lida) {
                    marcar.mutate([a.id]);
                  }

                  router.history.push(destinoDoAviso(a.link ?? "/"));
                }}
              >
                Abrir
              </Button>
            ) : null}
            {!a.lida ? (
              <Button variant="secondary" size="sm" onClick={() => marcar.mutate([a.id])}>
                Marcar como lida
              </Button>
            ) : null}
          </span>
        </li>
      ))}
    </ul>
  );
}

/** The bell of the top bar with the Actions waiting (or a dot for unread Notices) and the panel with the tabs Ações and Avisos. Reference: prototipos/index.html (.nbell, .np). */
export function Sino() {
  useFluxoDeAvisos(true);
  const [aberto, setAberto] = useState(false);
  const [aba, setAba] = useState<Aba>("acoes");
  const consulta = useAvisos(aba, true);
  const marcar = useMarcarLidos();
  const router = useRouter();
  const configura = usePermissoes().pode("notificacao:destinatarios-definir");
  const botao = useRef<HTMLButtonElement>(null);
  const acoes = consulta.data?.acoes ?? 0;
  const avisos = consulta.data?.avisos ?? 0;

  useEffect(() => {
    if (!aberto) {
      return;
    }

    const aoTeclar = (e: KeyboardEvent) => {
      if (e.key === "Escape") {
        setAberto(false);
        botao.current?.focus();
      }
    };
    window.addEventListener("keydown", aoTeclar);
    return () => window.removeEventListener("keydown", aoTeclar);
  }, [aberto]);

  return (
    <div className="avs">
      <button
        ref={botao}
        type="button"
        className="avs-sino"
        aria-expanded={aberto}
        aria-controls="avs-painel"
        aria-label={nomeDoSino(acoes, avisos)}
        onClick={() => setAberto((a) => !a)}
      >
        <svg viewBox="0 0 16 16" aria-hidden="true" width="20" height="20">
          <path d="M4 11V7a4 4 0 0 1 8 0v4l1 1.5H3Z" />
          <path d="M6.5 14a1.5 1.5 0 0 0 3 0" />
        </svg>
        {acoes > 0 ? (
          <span className="avs-n" aria-hidden="true">
            {acoes}
          </span>
        ) : avisos > 0 ? (
          <span className="avs-n" data-ponto aria-hidden="true" />
        ) : null}
      </button>
      {aberto ? (
        <section id="avs-painel" className="avs-painel" aria-label="Central de avisos">
          <header className="avs-cab">
            <h2>Avisos</h2>
            {avisos > 0 ? (
              <button type="button" className="avs-todas" onClick={() => marcar.mutate(undefined)}>
                Marcar tudo como lido
              </button>
            ) : null}
          </header>
          <Tabs value={aba} onValueChange={(v) => setAba(v as Aba)}>
            <TabList aria-label="Tipo de aviso">
              <Tab value="acoes">Ações{acoes > 0 ? <span className="avs-c"> {acoes}</span> : null}</Tab>
              <Tab value="avisos">Avisos{avisos > 0 ? <span className="avs-c"> {avisos}</span> : null}</Tab>
            </TabList>
            <TabPanel value="acoes">
              <Lista aba="acoes" />
            </TabPanel>
            <TabPanel value="avisos">
              <Lista aba="avisos" />
            </TabPanel>
          </Tabs>
          {configura ? (
            <footer className="avs-rodape">
              <button
                type="button"
                className="avs-todas"
                onClick={() => {
                  setAberto(false);
                  router.history.push("/gestao/avisos/destinatarios");
                }}
              >
                Quem recebe cada aviso
              </button>
            </footer>
          ) : null}
        </section>
      ) : null}
    </div>
  );
}
