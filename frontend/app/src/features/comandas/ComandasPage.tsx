import {
  Button,
  Chip,
  EmptyState,
  formatBRL,
  Icon,
  Notice,
  SearchField,
  Skeleton,
  StatusBadge,
  useFaixa,
} from "@flow4tech/design-system";
import { Link, useMatch, useNavigate } from "@tanstack/react-router";
import { lazy, Suspense, useEffect, useRef, useState } from "react";
import { useResumoDaCozinha } from "../cozinha/resumo";
import { SeloDaCozinha } from "../cozinha/SeloDaCozinha";
import { useOnline } from "../fila/conexao";
import { usePermissoes } from "../sessao/permissoes";
import { contaDaSessao } from "../sessao/sessao";
import { useAgora } from "./agora";
import { useAtalhosDaTela } from "./atalhos";
import { useComandas, useMesas } from "./consultas";
import { useFluxoDeComandas } from "./fluxo";
import {
  contar,
  type EstadoDaComanda,
  estadoDaComanda,
  type Filtro,
  filtrar,
  filtroInicial,
  filtrosOferecidos,
  minutosAberta,
  quemAtende,
  tempoAberta,
} from "./lista";
import { NovaComandaSheet } from "./NovaComandaSheet";
import { nomeExibido } from "./tipos";

/** Tablet and computer have their own screen and their own download: the waiter's phone never pays for it. */
const ComandasWeb = lazy(() => import("./web/ComandasWeb").then((m) => ({ default: m.ComandasWeb })));

const ROTULO: Record<Filtro, string> = {
  minhas: "Minhas",
  todas: "Todas",
  abertas: "Abertas",
  aguardando: "Aguardando pgto",
};

/** The comanda screen is the waiter's main path and a separate download: it is fetched as soon as the list is on screen (the service worker keeps it for the next time without signal), so opening a comanda waits for nothing. Failing to fetch it is not an error here: opening it will say so. */
function useAquecerComanda() {
  useEffect(() => {
    const timer = window.setTimeout(() => void import("./ComandaPage").catch(() => undefined), 0);
    return () => window.clearTimeout(timer);
  }, []);
}

/**
 * The landing of /salao. Phone: the open comandas of the waiter (all of the unit for who may see others'), with search, filter chips with their tally, a row per comanda (name, value, time open,
 * waiter, state in words) and one accent action: Nova comanda. Tablet and computer: the comandas screen of the web (indicators, filters, cards or table).
 * Reference: .scratch/S-00-novo-sistema/prototipos/index.html (#m=mobile&tab=com, #m=web).
 */
export function ComandasPage() {
  const permissoes = usePermissoes();
  const faixa = useFaixa();
  const celular = faixa === "celular";
  const pode = permissoes.carregado && permissoes.pode("comanda:ver");
  const comandas = useComandas(pode);
  const aoVivoCaiu = useFluxoDeComandas(pode);
  // The new comanda offers the free tables; the web filters also list every table.
  const mesas = useMesas(pode && (permissoes.pode("comanda:abrir") || (!celular && permissoes.pode("mesa:ver"))));
  useAquecerComanda();
  const online = useOnline();
  const [busca, setBusca] = useState("");
  const [nova, setNova] = useState(false);
  const campoDeBusca = useRef<HTMLInputElement>(null);
  const navegar = useNavigate();
  const comandaAberta = useMatch({ from: "/app/lista/salao/comanda/$comandaId", shouldThrow: false }) !== undefined;
  const podeAbrir = permissoes.pode("comanda:abrir");
  // Computer shortcuts of the comandas screen (only here: this component is the screen). The menu one (`[`) is the shell's, handed by context.
  useAtalhosDaTela(faixa, comandaAberta, {
    nova: () => podeAbrir && setNova(true),
    buscar: () => campoDeBusca.current?.focus(),
    fechar: () => void navegar({ to: "/salao", search: true }),
  });

  if (permissoes.carregado && !permissoes.pode("comanda:ver")) {
    return <Notice tone="info">Você não tem permissão para ver as comandas.</Notice>;
  }

  const dadosDaNova = { open: nova, onOpenChange: setNova, mesas: mesas.data ?? [], comandas: comandas.data ?? [] };

  return (
    <section className="comandas" aria-labelledby="comandas-titulo">
      <h2 id="comandas-titulo" className="f4-visually-hidden">
        {permissoes.pode("comanda:ver-comandas-de-outros") ? "Comandas abertas" : "Minhas comandas"}
      </h2>
      {online && aoVivoCaiu ? (
        <Notice tone="info" icon="clock">
          Reconectando ao vivo. A lista continua aqui e se atualiza sozinha.
        </Notice>
      ) : null}

      {celular ? (
        <>
          <ListaNoCelular comandas={comandas} busca={busca} onBusca={setBusca} campoDeBusca={campoDeBusca} />
          {podeAbrir ? (
            <div className="comandas-acao">
              <Button className="lista-nova" onClick={() => setNova(true)}>
                <Icon name="plus" /> Nova comanda
              </Button>
            </div>
          ) : null}
          <NovaComandaSheet {...dadosDaNova} />
        </>
      ) : (
        <Suspense fallback={<Skeleton variant="card" rows={8} label="Carregando comandas" />}>
          <ComandasWeb
            comandas={comandas}
            busca={busca}
            onBusca={setBusca}
            campoDeBusca={campoDeBusca}
            comandaAberta={comandaAberta}
            nova={dadosDaNova}
          />
        </Suspense>
      )}
    </section>
  );
}

/** The state in words with its icon; the phone has room for the short words of "waiting for payment" only, the whole ones stay for who listens. */
function Estado({ estado }: { estado: EstadoDaComanda }) {
  if (estado.status !== "aguardando-pagamento") {
    return <StatusBadge status={estado.status} detail={estado.detalhe} icon />;
  }

  return (
    <span className="f4-badge" data-status={estado.status}>
      <Icon name="clock" size={14} />
      <span aria-hidden="true">Aguardando pgto</span>
      <span className="f4-visually-hidden">Aguardando pagamento</span>
    </span>
  );
}

interface ListaProps {
  comandas: ReturnType<typeof useComandas>;
  busca: string;
  onBusca: (busca: string) => void;
  campoDeBusca: React.RefObject<HTMLInputElement | null>;
}

function ListaNoCelular({ comandas, busca, onBusca, campoDeBusca }: ListaProps) {
  const permissoes = usePermissoes();
  const agora = useAgora();
  const cozinha = useResumoDaCozinha();
  const [escolhido, setEscolhido] = useState<Filtro | null>(null);
  const verTodas = permissoes.pode("comanda:ver-comandas-de-outros");
  const oferecidos = filtrosOferecidos(verTodas);
  const filtro = escolhido !== null && oferecidos.includes(escolhido) ? escolhido : filtroInicial(verTodas);
  const conta = contaDaSessao();
  const quem = { conta, verTodas };
  const todas = comandas.data;
  const lista = filtrar(todas ?? [], filtro, busca, quem, agora);
  const contagem = todas ? contar(todas, quem) : null;

  function corpo() {
    if (todas === undefined) {
      return comandas.isError ? (
        <div role="alert">
          <EmptyState
            plain
            title="Não foi possível carregar as comandas."
            action={<Button onClick={() => void comandas.refetch()}>Tentar novamente</Button>}
          >
            Confira o sinal do Wi-Fi do salão. Nada foi perdido: o que você lançou continua salvo.
          </EmptyState>
        </div>
      ) : (
        <Skeleton rows={7} label="Carregando comandas" />
      );
    }

    if (todas.length === 0) {
      return (
        <EmptyState plain title="Nenhuma comanda aberta. Toque em Nova comanda.">
          Abra a primeira do turno. Leva uns segundos: escolha mesa ou balcão e já lance os itens.
        </EmptyState>
      );
    }

    if (lista.length === 0) {
      return (
        <EmptyState
          plain
          title="Nada por aqui"
          action={
            <Button
              variant="secondary"
              size="sm"
              onClick={() => {
                onBusca("");
                setEscolhido(filtroInicial(verTodas));
              }}
            >
              Ver todas
            </Button>
          }
        >
          {busca.trim() === "" ? "Nenhuma comanda neste filtro." : `Nada com “${busca}”. Tente o número da comanda.`}
        </EmptyState>
      );
    }

    return (
      <ul className="lista-cel" aria-label="Comandas abertas">
        {lista.map((comanda) => {
          const atende = quemAtende(comanda, conta);
          return (
            <li key={comanda.id}>
              <Link to="/salao/comanda/$comandaId" params={{ comandaId: comanda.id }} className="lista-linha">
                <span className="lista-nome">
                  {nomeExibido(comanda)}
                  <span className="f4-visually-hidden"> {comanda.numeroTexto}</span>
                </span>
                <span className="lista-total f4-num">
                  {comanda.consumoCentavos === null ? "" : formatBRL(comanda.consumoCentavos)}
                </span>
                <span className="lista-meta f4-num">
                  {tempoAberta(minutosAberta(comanda, agora))}
                  {atende ? ` · ${atende}` : ""}
                </span>
                <Estado estado={estadoDaComanda(comanda, agora)} />
                <SeloDaCozinha selo={cozinha?.comandas.get(comanda.id)} />
              </Link>
            </li>
          );
        })}
      </ul>
    );
  }

  return (
    <>
      <SearchField
        ref={campoDeBusca}
        className="lista-busca"
        label="Buscar comanda"
        placeholder="Buscar mesa, balcão ou nome"
        value={busca}
        onChange={(e) => onBusca(e.target.value)}
      />
      {/* Which chips there are depends on what the person may see: none until that is known. */}
      {permissoes.carregado ? (
        <div className="lista-chips" role="group" aria-label="Filtrar comandas">
          {oferecidos.map((f) => (
            <Chip
              key={f}
              selected={f === filtro}
              {...(contagem ? { count: contagem[f] } : {})}
              onClick={() => setEscolhido(f)}
            >
              {ROTULO[f]}
            </Chip>
          ))}
        </div>
      ) : null}
      {corpo()}
    </>
  );
}
