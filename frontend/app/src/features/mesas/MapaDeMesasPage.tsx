import {
  Button,
  Chip,
  EmptyState,
  Notice,
  Select,
  Skeleton,
  StatCard,
  StatGrid,
  useFaixa,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate } from "@tanstack/react-router";
import { type KeyboardEvent, useEffect, useRef, useState } from "react";
import { useComandas } from "../comandas/consultas";
import { paraComanda } from "../comandas/tipos";
import { useTelaQuePodeDesatualizar } from "../fila/conexao";
import { TituloDaTela } from "../pagina/titulo";
import { useReservas } from "../reservas/consultas";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { useMapaDeMesas } from "./consultas";
import { FolhaDaMesa } from "./FolhaDaMesa";
import { emUso, FILTROS, type FiltroDoMapa, infoDaMesa, lugaresDaMesa, mesaParada, resumoDoSalao } from "./mapa";
import { PainelDaMesa } from "./PainelDaMesa";
import { idDoCartao, TileDeMesa } from "./TileDeMesa";
import { TrocarMesaSheet } from "./TrocarMesaSheet";
import { type MesaDoMapa, nomeDaMesa, semMesas, todasAsMesas } from "./tipos";
import { useTrocaDeMesa } from "./troca";
import "./mesas.css";

function useAgora(intervaloMs = 30_000) {
  const [agora, setAgora] = useState(() => Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => setAgora(Date.now()), intervaloMs);
    return () => window.clearInterval(timer);
  }, [intervaloMs]);
  return agora;
}

/** The move on the map (computer): who is moving, where to, and the way out. It takes the focus when it appears, so the keyboard learns the map changed. */
function FaixaDaTroca({ troca, onCancelar }: { troca: ReturnType<typeof useTrocaDeMesa>; onCancelar: () => void }) {
  const faixa = useRef<HTMLDivElement>(null);
  useEffect(() => {
    faixa.current?.focus();
  }, []);
  const { comanda, atual, destino, outras, enviando, erro, mover } = troca;
  return (
    <div ref={faixa} tabIndex={-1} className="mesas-troca">
      <Notice
        tone="info"
        title={`Trocar a comanda ${comanda?.numeroTexto} de mesa`}
        action={
          <span className="mesa-acoes">
            <Button disabled={destino === undefined} loading={enviando} onClick={() => void mover()}>
              {destino ? `Mover para ${nomeDaMesa(destino)}` : "Mover"}
            </Button>
            <Button variant="secondary" disabled={enviando} onClick={onCancelar}>
              Cancelar
            </Button>
          </span>
        }
      >
        {outras.length === 0
          ? "Não há outra mesa cadastrada nesta unidade."
          : `${atual ? `Está em ${nomeDaMesa(atual)}. ` : ""}Escolha a nova mesa.`}
      </Notice>
      {erro ? <Notice tone="error">{erro}</Notice> : null}
    </div>
  );
}

/**
 * The salon by area (prototype `#m=web&screen=mesas`, `#m=mobile`): indicators, status and area filters and one card per table. A free table opens a comanda on it with one tap; the others show
 * their comandas (open one, move one to another table, open another), in a side panel on the computer and in a sheet below it. Every status carries its word, never only a color. Actions the
 * caller may not do are absent, not disabled: the server still decides each one.
 */
export function MapaDeMesasPage() {
  const permissoes = usePermissoes();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const faixa = useFaixa();
  const celular = faixa === "celular";
  const computador = faixa === "computador";
  const podeVer = permissoes.carregado && permissoes.pode("mesa:ver");
  const podeAbrir = permissoes.pode("comanda:abrir");
  const podeVerComandas = permissoes.pode("comanda:ver");
  const podeTrocar = permissoes.pode("comanda:transferir-mesa") && podeVerComandas;
  const podeVerReservas = permissoes.pode("reserva:ver");
  const mapa = useMapaDeMesas(podeVer);
  // Moving and opening are not queued: without a connection the banner says the map may be old.
  useTelaQuePodeDesatualizar(podeVer ? "O mapa pode estar desatualizado." : null);
  const consultaDeComandas = useComandas(podeVerComandas);
  const comandas = consultaDeComandas.data ?? [];
  const mesas = mapa.data ? todasAsMesas(mapa.data) : [];
  const reservas = useReservas(undefined, podeVerReservas && mesas.some((m) => m.status === "reservada"));
  const agora = useAgora();
  /** The table shown in the panel or the sheet. */
  const [aberta, setAberta] = useState<string | null>(null);
  const [trocando, setTrocando] = useState<string | null>(null);
  const [abrindo, setAbrindo] = useState<string | null>(null);
  const [erro, setErro] = useState<string | undefined>(undefined);
  const [aviso, setAviso] = useState<string | undefined>(undefined);
  const [filtro, setFiltro] = useState<FiltroDoMapa>("");
  const [area, setArea] = useState("");
  const troca = useTrocaDeMesa(comandas.find((c) => c.id === trocando) ?? null, mesas, (comanda, mesa) => {
    setTrocando(null);
    // The panel follows the comanda to its new table; below the computer nothing is left open.
    setAberta(computador ? mesa.id : null);
    setErro(undefined);
    setAviso(`${comanda.numeroTexto} mudou para ${nomeDaMesa(mesa)}.`);
  });

  if (permissoes.carregado && !permissoes.pode("mesa:ver")) {
    return <Notice tone="info">Você não tem permissão para ver as mesas.</Notice>;
  }

  const mesaAberta = mesas.find((m) => m.id === aberta) ?? null;
  // Whoever can press a card needs somewhere to see it: the panel stands for the sheet from the computer up.
  const temPainel = computador && (podeVerComandas || podeVerReservas || podeAbrir);
  const movendo = computador && troca.comanda !== null;

  const grupos = mapa.data
    ? [
        ...mapa.data.areas,
        ...(mapa.data.semArea.length > 0
          ? [
              {
                id: "sem-area",
                nome: mapa.data.areas.length > 0 ? "Outras mesas" : "Todas as mesas",
                mesas: mapa.data.semArea,
              },
            ]
          : []),
      ]
    : [];
  // An area that left the map while chosen counts as "all".
  const areaEscolhida = grupos.some((g) => g.id === area) ? area : "";

  /** The name on the booking that holds a reserved table (the map has only its time). */
  function hospede(mesa: MesaDoMapa): string | undefined {
    if (mesa.status !== "reservada") {
      return undefined;
    }

    return reservas.data?.find(
      (r) =>
        r.estado === "reservada" &&
        r.mesaId === mesa.id &&
        Date.parse(r.horario) === Date.parse(mesa.reservadaPara ?? ""),
    )?.nome;
  }

  async function abrirNaMesa(mesa: MesaDoMapa) {
    setErro(undefined);
    setAviso(undefined);
    setAbrindo(mesa.id);
    try {
      const { data, response } = await api.POST("/comandas", {
        body: { identificacao: null, mesaId: mesa.id, pessoas: null },
      });
      if (data) {
        const comanda = paraComanda(data as unknown as Record<string, unknown>);
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: ["comandas"] }),
          queryClient.invalidateQueries({ queryKey: ["mesas"] }),
        ]);
        setAberta(null);
        await navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: comanda.id } });
      } else if (response.status === 403) {
        setErro("Você não tem permissão para abrir comandas.");
      } else if (response.status === 409) {
        setErro("Esta unidade não usa mesas. Atualizamos a tela.");
        await queryClient.invalidateQueries({ queryKey: ["mesas"] });
      } else {
        setErro("Não foi possível abrir a comanda. Atualizamos a tela, tente de novo.");
        await queryClient.invalidateQueries({ queryKey: ["mesas"] });
      }
    } catch {
      setErro("Sem conexão. Tente de novo quando o sinal voltar.");
    } finally {
      setAbrindo(null);
    }
  }

  /** What a tap on the card does for this person: open a comanda, show the table, or nothing. */
  function acao(mesa: MesaDoMapa) {
    if (movendo) {
      const atual = mesa.id === troca.comanda?.mesaId;
      return {
        texto: atual ? "Mesa atual" : "Escolher para mover",
        escolhida: atual ? undefined : troca.destino?.id === mesa.id,
        desligada: atual || troca.enviando,
        onClick: () => troca.escolher(mesa.id),
      };
    }

    const mostrar = (texto: string) => ({
      texto,
      escolhida: temPainel ? aberta === mesa.id : undefined,
      onClick: () => setAberta((antes) => (computador && antes === mesa.id ? null : mesa.id)),
    });
    switch (mesa.status) {
      case "livre":
        return podeAbrir
          ? { texto: "Abrir comanda", desligada: abrindo !== null, onClick: () => void abrirNaMesa(mesa) }
          : undefined;
      // A reserved table shows itself first: the comanda of the booking is born in Reservas ("Chegou"), not by a tap here.
      case "reservada":
        return podeAbrir || podeVerReservas ? mostrar("Ver reserva") : undefined;
      default:
        return podeVerComandas ? mostrar("Ver comandas") : undefined;
    }
  }

  function trocar(comandaId: string) {
    setAviso(undefined);
    if (!computador) {
      setAberta(null);
    }

    setTrocando(comandaId);
  }

  function aoTeclar(evento: KeyboardEvent) {
    if (evento.key !== "Escape" || !computador) {
      return;
    }

    if (movendo) {
      if (!troca.enviando) {
        setTrocando(null);
      }
    } else if (aberta !== null) {
      document.getElementById(idDoCartao(aberta))?.focus();
      setAberta(null);
    }
  }

  const verReservas = () => {
    setAberta(null);
    void navigate({ to: "/gestao/reservas" });
  };

  const doPainel = {
    comandas,
    agora,
    podeAbrir,
    podeTrocar,
    podeVerReservas,
    onAbrirOutra: (mesa: MesaDoMapa) => void abrirNaMesa(mesa),
    onTrocar: (comanda: { id: string }) => trocar(comanda.id),
    onVerReservas: verReservas,
  };

  return (
    // Escape closes the side panel and the move wherever the focus is inside the screen.
    <section className="mesas" aria-labelledby="mesas-titulo" onKeyDown={aoTeclar}>
      <TituloDaTela
        titleId="mesas-titulo"
        title="Mesas"
        subtitle={celular ? undefined : "Mapa do salão. O status vem das comandas abertas, nada é digitado aqui."}
        actions={
          podeVerReservas ? (
            <Link
              to="/gestao/reservas"
              className="f4-btn mesas-ligacao"
              data-variant="secondary"
              data-size={celular ? "sm" : undefined}
            >
              Ver reservas
            </Link>
          ) : undefined
        }
      />
      {aviso ? <Notice tone="info">{aviso}</Notice> : null}
      {erro ? <Notice tone="error">{erro}</Notice> : null}

      {mapa.isPending ? <Skeleton variant="card" rows={6} label="Carregando mesas" /> : null}

      {mapa.isError && mapa.data === undefined ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void mapa.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as mesas.
        </Notice>
      ) : null}

      {mapa.data && semMesas(mapa.data) ? (
        <EmptyState title="Nenhuma mesa para mostrar.">
          Esta unidade não usa mesas ou ainda não cadastrou nenhuma.
        </EmptyState>
      ) : null}

      {mapa.data && !semMesas(mapa.data) ? (
        <>
          {celular ? null : (
            <StatGrid label="Resumo do salão">
              {resumoDoSalao(mesas).map((indicador) => (
                <StatCard
                  key={indicador.rotulo}
                  label={indicador.rotulo}
                  value={indicador.valor}
                  note={indicador.nota}
                />
              ))}
            </StatGrid>
          )}

          <div className="mesas-barra">
            <div className="mesas-chips" role="group" aria-label="Situação das mesas">
              {FILTROS.map(({ valor, rotulo, curto }) => (
                <Chip
                  key={rotulo}
                  selected={filtro === valor}
                  count={valor ? mesas.filter((m) => m.status === valor).length : mesas.length}
                  onClick={() => setFiltro(valor)}
                >
                  {celular ? (curto ?? rotulo) : rotulo}
                </Chip>
              ))}
            </div>
            {grupos.length < 2 ? null : celular ? (
              <div className="mesas-chips" role="group" aria-label="Área">
                {[{ id: "", nome: "Todas as áreas" }, ...grupos].map((g) => (
                  <Chip key={g.id} selected={areaEscolhida === g.id} onClick={() => setArea(g.id)}>
                    {g.nome}
                  </Chip>
                ))}
              </div>
            ) : (
              <Select label="Área" hideLabel value={areaEscolhida} onChange={(e) => setArea(e.target.value)}>
                <option value="">Todas as áreas</option>
                {grupos.map((g) => (
                  <option key={g.id} value={g.id}>
                    {g.nome}
                  </option>
                ))}
              </Select>
            )}
          </div>
          {/* The filter only quiets the other cards, which a screen reader cannot see: say how many it kept. */}
          <p className="f4-visually-hidden" aria-live="polite">
            {filtro ? `${mesas.filter((m) => m.status === filtro).length} de ${mesas.length} mesas no filtro.` : ""}
          </p>

          {movendo ? (
            <FaixaDaTroca
              troca={troca}
              onCancelar={() => {
                setTrocando(null);
              }}
            />
          ) : null}

          <div className={temPainel ? "mesas-divisao" : undefined}>
            <div className="mesas-areas">
              {grupos
                .filter((g) => !areaEscolhida || g.id === areaEscolhida)
                .map((g) => (
                  <section key={g.id} className="mesas-grupo" aria-labelledby={`mesas-${g.id}`}>
                    <h2 id={`mesas-${g.id}`}>
                      {g.nome}{" "}
                      <small>
                        {g.mesas.filter(emUso).length} de {g.mesas.length} em uso
                      </small>
                    </h2>
                    {g.mesas.length === 0 ? (
                      <p className="mesa-nota">Nenhuma mesa nesta área.</p>
                    ) : (
                      <ul className="mesas-grade" aria-label={g.nome}>
                        {g.mesas.map((mesa) => (
                          <li key={mesa.id}>
                            <TileDeMesa
                              mesa={mesa}
                              lugares={lugaresDaMesa(mesa)}
                              info={infoDaMesa(mesa, comandas, agora, celular, hospede(mesa))}
                              parada={mesaParada(mesa, comandas, agora)}
                              celular={celular}
                              fora={!movendo && filtro !== "" && mesa.status !== filtro}
                              destino={movendo && mesa.id !== troca.comanda?.mesaId}
                              acao={acao(mesa)}
                            />
                          </li>
                        ))}
                      </ul>
                    )}
                  </section>
                ))}
            </div>
            {temPainel ? (
              <PainelDaMesa
                {...doPainel}
                mesa={mesaAberta}
                area={grupos.find((g) => g.mesas.some((m) => m.id === mesaAberta?.id))?.nome ?? ""}
                hospede={mesaAberta ? hospede(mesaAberta) : undefined}
                movendo={movendo}
                onSair={() => setAberta(null)}
              />
            ) : null}
          </div>
        </>
      ) : null}

      {computador ? null : (
        <>
          <FolhaDaMesa
            {...doPainel}
            mesa={troca.comanda ? null : mesaAberta}
            hospede={mesaAberta ? hospede(mesaAberta) : undefined}
            onClose={() => setAberta(null)}
          />
          <TrocarMesaSheet troca={troca} onClose={() => setTrocando(null)} />
        </>
      )}
    </section>
  );
}
