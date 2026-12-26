import {
  Button,
  Chip,
  EmptyState,
  Icon,
  Kbd,
  Notice,
  SearchField,
  SegmentedControl,
  Select,
  Skeleton,
  useFaixa,
} from "@flow4tech/design-system";
import { getRouteApi, useNavigate } from "@tanstack/react-router";
import { type RefObject, useEffect, useState } from "react";
import { useCentral } from "../../central/consultas";
import { FiltrosPopover } from "../../central/FiltrosPopover";
import {
  type FiltrosDaCentral,
  haFiltro,
  juntarGarcons,
  lerFiltros,
  type OpcaoDeGarcom,
  paraBusca,
  paraConsulta,
  textoDoTotal,
} from "../../central/filtros";
import { type Selo, useResumoDaCozinha } from "../../cozinha/resumo";
import { TituloDaTela } from "../../pagina/titulo";
import { useContextoDaSessao } from "../../sessao/contexto";
import { usePermissoes } from "../../sessao/permissoes";
import { useAgora } from "../agora";
import type { useComandas } from "../consultas";
import { EstornoDaComanda } from "../EstornoAtalho";
import { NovaComandaSheet } from "../NovaComandaSheet";
import type { Comanda, Mesa } from "../tipos";
import { Cartoes } from "./Cartoes";
import { useItensDasComandas } from "./itens";
import { NovaComandaJanela } from "./NovaComandaJanela";
import { useFixadas, useOrdemDaTabela, useOrdemDosCartoes } from "./preferencias";
import { Resumo } from "./Resumo";
import {
  type FiltroNaWeb,
  filtrarNaWeb,
  ORDENS,
  type Ordem,
  ordenarCartoes,
  ordenarPor,
  ordenarTabela,
} from "./regras";
import { Tabela } from "./Tabela";
import "./comandas-web.css";

const rota = getRouteApi("/app/lista");

const FILTROS: readonly { valor: FiltroNaWeb; rotulo: string }[] = [
  { valor: "todas", rotulo: "Todas" },
  { valor: "abertas", rotulo: "Abertas" },
  { valor: "aguardando", rotulo: "Aguardando" },
  { valor: "alerta", rotulo: "Em alerta" },
];

const NOME_DA_ORDEM: Record<Ordem, string> = {
  recentes: "Mais recentes",
  antigas: "Mais antigas",
  valor: "Maior valor",
  tempo: "Mais tempo aberta",
  cozinha: "Cozinha primeiro",
};

const SEM_SELOS: ReadonlyMap<string, Selo> = new Map();

const VISTAS = [
  { value: "cartoes", label: "Cartões" },
  { value: "tabela", label: "Tabela" },
] as const;

const SEM_FILTROS = { garcom: "", mesa: "", tempo: "", numero: "" };

/** "3 de 17 comandas"; when the server capped the filtered rows, its own sentence says so. */
function contagem(mostradas: number, todas: number, cortadas: { total: number; vieram: number } | null): string {
  if (cortadas && cortadas.vieram < cortadas.total) {
    return textoDoTotal(cortadas.total, cortadas.vieram);
  }

  return `${mostradas} de ${todas} ${todas === 1 ? "comanda" : "comandas"}`;
}

interface Props {
  comandas: ReturnType<typeof useComandas>;
  busca: string;
  onBusca: (busca: string) => void;
  campoDeBusca: RefObject<HTMLInputElement | null>;
  /** With a comanda open in the tablet panel the page header gives up its room: the buttons come to the top of the list. The computer window keeps the header. */
  comandaAberta: boolean;
  nova: { open: boolean; onOpenChange: (open: boolean) => void; mesas: Mesa[]; comandas: Comanda[] };
}

/**
 * The comandas screen of the tablet and the computer: header, four indicators, cards or table, status chips, order, search, and the server filters (waiter, table, time open, number) behind
 * "Filtros", kept in the address. It replaces the old central de comandas. Reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web and #m=web&view=table.
 */
export function ComandasWeb({ comandas, busca, onBusca, campoDeBusca, comandaAberta, nova }: Props) {
  const permissoes = usePermissoes();
  const computador = useFaixa() === "computador";
  const unidade = useContextoDaSessao()?.unidade;
  const agora = useAgora();
  const navigate = useNavigate();
  const filtros = lerFiltros(rota.useSearch());
  const filtrando = haFiltro(filtros);
  const filtradas = useCentral(
    paraConsulta(filtros),
    permissoes.carregado && permissoes.pode("comanda:ver") && filtrando,
  );
  const fonte = filtrando ? filtradas : comandas;
  const base = filtrando ? filtradas.data?.comandas : comandas.data;
  const [filtro, setFiltro] = useState<FiltroNaWeb>("todas");
  const [ordemEscolhida, setOrdem] = useOrdemDosCartoes();
  const cozinha = useResumoDaCozinha();
  const selos = cozinha?.comandas ?? SEM_SELOS;
  // "Cozinha primeiro" only exists where the kitchen does; a choice remembered from another unit waits for it.
  const ordens = ORDENS.filter((o) => o !== "cozinha" || cozinha !== null);
  const ordem = ordens.includes(ordemEscolhida) ? ordemEscolhida : "recentes";
  const [ordemDaTabela, setOrdemDaTabela] = useOrdemDaTabela();
  const [fixadas, alternarFixada] = useFixadas();
  const [estornando, setEstornando] = useState<Comanda | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);
  const [garcons, setGarcons] = useState<OpcaoDeGarcom[]>([]);
  const todas = comandas.data;
  const itens = useItensDasComandas(todas);
  useEffect(() => {
    setGarcons((antes) => juntarGarcons(antes, [...(todas ?? []), ...(base ?? [])], filtros.garcom));
  }, [todas, base, filtros.garcom]);

  const podeAbrir = permissoes.pode("comanda:abrir");
  const mudar = (parcial: Partial<FiltrosDaCentral>) =>
    void navigate({ to: ".", search: paraBusca({ ...filtros, ...parcial }), replace: true });
  // The refund has a limit; /sessao/permissoes lists it for whoever holds any rule of it, and the server decides each refund by its value.
  const estornar = permissoes.pode("pagamento:estornar")
    ? (comanda: Comanda) => {
        setAviso(null);
        setEstornando(comanda);
      }
    : undefined;
  const filtrada = filtrarNaWeb(base ?? [], filtro, busca, agora);
  const lista =
    filtros.vista === "tabela"
      ? ordenarTabela(filtrada, ordemDaTabela, fixadas, itens)
      : ordenarCartoes(filtrada, ordem, fixadas, selos);

  const semCabecalho = comandaAberta && !computador;
  const acoes = (
    <>
      <FiltrosPopover
        filtros={filtros}
        garcons={garcons}
        mesas={permissoes.pode("mesa:ver") ? nova.mesas : []}
        onMudar={mudar}
      />
      {podeAbrir ? (
        <Button onClick={() => nova.onOpenChange(true)}>
          Nova comanda
          {computador ? <Kbd aria-hidden="true">N</Kbd> : null}
        </Button>
      ) : null}
    </>
  );

  function corpo() {
    if (base === undefined) {
      return fonte.isError ? null : <Skeleton variant="card" rows={8} label="Carregando comandas" />;
    }

    if (base.length === 0) {
      return filtrando ? (
        <EmptyState
          title="Nenhuma comanda aberta com estes filtros."
          action={
            <Button variant="secondary" onClick={() => mudar(SEM_FILTROS)}>
              Limpar filtros
            </Button>
          }
        />
      ) : (
        // No second "Nova comanda" here: the one in the header stays the single one of the screen.
        <EmptyState title="Nenhuma comanda aberta. Toque em Nova comanda.">
          {computador ? (
            <>
              Tecle <Kbd>N</Kbd> e digite o número da mesa ou um nome.
            </>
          ) : (
            "Digite o número da mesa ou um nome."
          )}
        </EmptyState>
      );
    }

    if (lista.length === 0) {
      return (
        <EmptyState
          title="Nada encontrado"
          action={
            <Button
              variant="secondary"
              onClick={() => {
                onBusca("");
                setFiltro("todas");
                if (filtrando) {
                  mudar(SEM_FILTROS);
                }
              }}
            >
              Limpar filtros
            </Button>
          }
        >
          Nenhuma comanda corresponde à busca ou ao filtro atual.
        </EmptyState>
      );
    }

    return filtros.vista === "tabela" ? (
      <Tabela
        comandas={lista}
        agora={agora}
        itens={itens}
        ordem={ordemDaTabela}
        onOrdenar={(coluna) => setOrdemDaTabela(ordenarPor(ordemDaTabela, coluna))}
        onEstornar={estornar}
      />
    ) : (
      <Cartoes
        comandas={lista}
        agora={agora}
        itens={itens}
        selos={selos}
        fixadas={fixadas}
        onFixar={alternarFixada}
        onEstornar={estornar}
        podeFechar={permissoes.pode("comanda:fechar") && permissoes.pode("comanda:receber-pagamento")}
      />
    );
  }

  return (
    <div className="cw">
      <TituloDaTela title="Comandas" subtitle={unidade} actions={semCabecalho ? undefined : acoes} />
      <div className="cw-corpo" data-painel={semCabecalho || undefined}>
        {semCabecalho ? <div className="cw-acoes">{acoes}</div> : null}
        {aviso ? <Notice tone="info">{aviso}</Notice> : null}
        {fonte.isError && base === undefined ? (
          <Notice
            tone="error"
            action={
              <Button variant="secondary" onClick={() => void fonte.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            Não foi possível carregar as comandas.
          </Notice>
        ) : null}

        {todas ? <Resumo comandas={todas} agora={agora} /> : null}

        <div className="cw-barra">
          <SegmentedControl
            label="Visualização"
            options={VISTAS}
            value={filtros.vista}
            onChange={(vista) => mudar({ vista })}
          />
          <div className="cw-chips" role="group" aria-label="Filtrar comandas">
            {FILTROS.map((f) => (
              <Chip key={f.valor} selected={f.valor === filtro} onClick={() => setFiltro(f.valor)}>
                {f.rotulo}
              </Chip>
            ))}
          </div>
          <SearchField
            ref={campoDeBusca}
            className="cw-busca"
            label="Buscar comanda"
            placeholder="Buscar comanda"
            value={busca}
            onChange={(e) => onBusca(e.target.value)}
          />
          <div className="cw-fim">
            {filtros.vista === "cartoes" ? (
              <div className="cw-ordem">
                <span aria-hidden="true">Ordenar</span>
                <Select
                  label="Ordenar comandas"
                  hideLabel
                  size="sm"
                  value={ordem}
                  onChange={(e) => setOrdem(e.target.value as Ordem)}
                >
                  {ordens.map((o) => (
                    <option key={o} value={o}>
                      {NOME_DA_ORDEM[o]}
                    </option>
                  ))}
                </Select>
              </div>
            ) : null}
            <p className="cw-contagem" role="status">
              {base && todas
                ? contagem(
                    lista.length,
                    todas.length,
                    filtrando && filtradas.data
                      ? { total: filtradas.data.total, vieram: filtradas.data.comandas.length }
                      : null,
                  )
                : ""}
            </p>
          </div>
        </div>

        {corpo()}
      </div>

      <NovaComandaSheet {...nova} Janela={computador ? NovaComandaJanela : undefined} />
      {estornando ? (
        <EstornoDaComanda
          comanda={estornando}
          onFechar={() => setEstornando(null)}
          onEstornado={(texto) => {
            setEstornando(null);
            setAviso(texto);
          }}
        />
      ) : null}
    </div>
  );
}
