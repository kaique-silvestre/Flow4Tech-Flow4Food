import { Notice, useFaixa } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useNavigate, useParams, useRouterState } from "@tanstack/react-router";
import { type ReactNode, useEffect, useRef, useState } from "react";
import { useOnline } from "../fila/conexao";
import { type EdicaoDaFila, enfileirarEdicao, useFila } from "../fila/fila";
import { usePermissoes } from "../sessao/permissoes";
import { ReciboDaComanda } from "./ComprovanteView";
import { type Produto, useCategorias, useFavoritos, useFrequentes, useProdutos } from "./cardapio";
import { Barra, type Repeticao } from "./comanda/Barra";
import { Cabecalho } from "./comanda/Cabecalho";
import { Cliente, VincularCliente } from "./comanda/Cliente";
import { CarregandoComanda, ComandaForaDaLista, ErroDaComanda, SemPermissaoDeComandas } from "./comanda/Estados";
import { HistoricoDaComanda } from "./comanda/Historico";
import { FolhasDosItens, Itens, useEdicaoDeItens } from "./comanda/Itens";
import {
  acoesDoMenuDaComanda,
  BotaoDoMenu,
  CancelamentoDaComanda,
  FolhasDoMenu,
  useMenuDaComanda,
} from "./comanda/MenuDaComanda";
import { Moldura } from "./comanda/Moldura";
import {
  AVISOS_DA_FILA,
  DesfazerRodada,
  FolhasDaRodada,
  RodadaNova,
  RodadaPendente,
  useRodada,
} from "./comanda/Rodada";
import { useComandas } from "./consultas";
import { AbaConta, type ContextoDaConta } from "./conta/AbaConta";
import type { AcoesDoCabecalho } from "./conta/CabecalhoDaConta";
import { FolhasDaConta } from "./conta/FolhasDaConta";
import { type EstadoDaConta, useEstadoDaConta } from "./conta/useEstadoDaConta";
import { useConta, useItens } from "./dadosDaComanda";
import { NomeDaComanda } from "./Folhas";
import { bloqueioDaOperacao } from "./movimento";
import { Picker } from "./Picker";
import { QuantidadeSheet } from "./QuantidadeSheet";
import { previaDaRepeticao } from "./repetir";
import { totalEmPreparo, ultimaRodada, unidades } from "./rodada";
import { nomeExibido } from "./tipos";
import { UltimaVezCard } from "./UltimaVezCard";
import { uuidv7 } from "./uuid";

export function ComandaPage() {
  const { comandaId } = useParams({ from: "/app/lista/salao/comanda/$comandaId" });
  // Each comanda has its own screen state: the staged round, the version of the writes and the open sheets never pass on to another one (the tablet switches bills without leaving the screen).
  return <TelaDaComanda key={comandaId} comandaId={comandaId} />;
}

/**
 * The comanda screen (prototipos/index.html#m=web&open=3 and #m=mobile&c=12): on the computer a window with the round and the bill beside the menu; on the phone and the tablet the bill on top,
 * the menu below and the round bar at the foot. The staged round, the send sheet, the 8-second undo and the cancel of an item. Every write carries the comanda version the screen last saw;
 * a stale one is told and refreshed without losing what is staged.
 */
function TelaDaComanda({ comandaId }: { comandaId: string }) {
  const queryClient = useQueryClient();
  const navegar = useNavigate();
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("comanda:ver");
  const lancar = permissoes.pode("comanda:lancar-item");
  const comandas = useComandas(pode);
  const conta = useConta(comandaId, pode);
  const itens = useItens(comandaId, pode);
  const produtos = useProdutos(pode && lancar);
  const categorias = useCategorias(pode && lancar);
  const frequentes = useFrequentes(pode && lancar);
  const favoritos = useFavoritos(pode && lancar);
  const faixa = useFaixa();
  const computador = faixa === "computador";
  const online = useOnline();

  const [aviso, setAviso] = useState<string | null>(null);
  const [paraQuantos, setParaQuantos] = useState<Produto | null>(null);
  const [escolhendoCliente, setEscolhendoCliente] = useState(false);
  const { acoes: filaAgora } = useFila();
  const versao = useRef(0);

  // The version the next write carries: the highest the screen knows (what the server says, or what the last write answered).
  useEffect(() => {
    if (conta.data) {
      versao.current = Math.max(versao.current, conta.data.versao);
    }
  }, [conta.data]);

  async function atualizarDados() {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ["comanda", comandaId] }),
      queryClient.invalidateQueries({ queryKey: ["comandas"] }),
    ]);
  }

  const estadoDaConta = useEstadoDaConta({ comandaId, pode, versao, atualizarDados });
  // While the bill is being closed the live list may drop the comanda before the person has read the answer: the screen (and its sheet) stays on what it last saw.
  const naLista = comandas.data?.find((c) => c.id === comandaId);
  const ultimaVista = useRef(naLista);
  if (naLista) {
    ultimaVista.current = naLista;
  }

  const fechando = estadoDaConta.fechamento.aberto;
  const comanda = naLista ?? (fechando && ultimaVista.current?.id === comandaId ? ultimaVista.current : undefined);

  /** An edit of the comanda always goes through the visible queue: it is sent at once with signal, waits in order behind earlier actions and without signal, and never overtakes them. */
  function editar(edicao: EdicaoDaFila, titulo: string, detalhe: string) {
    enfileirarEdicao({
      acaoId: uuidv7(),
      comandaId,
      edicao,
      titulo: `${titulo} · ${comanda?.numeroTexto ?? ""}`.trim(),
      detalhe,
    });
  }

  const rodada = useRodada({
    comandaId,
    comanda,
    pode,
    lancar,
    podeVerMesa: permissoes.pode("mesa:ver"),
    produtos: produtos.data,
    versao,
    atualizarDados,
    setAviso,
  });
  const edicaoDeItens = useEdicaoDeItens({ comandaId, comanda, versao, atualizarDados, setAviso });
  const menu = useMenuDaComanda({
    comandaId,
    pode,
    podeTrocarGarcom: permissoes.pode("comanda:trocar-garcom"),
    versao,
    atualizarDados,
    setAviso,
    onDesconto: () => estadoDaConta.desconto.abrir(null),
    onEstorno: () => estadoDaConta.estorno.setAberto(true),
  });
  const estado: EstadoDaConta = {
    ...estadoDaConta,
    divisao: {
      aberta: menu.folhaMovimento === "dividir",
      abrir: () => menu.setFolhaMovimento("dividir"),
      fechar: () => menu.setFolhaMovimento(null),
    },
  };
  const { emPreparo } = rodada;
  const sair = () => void navegar({ to: "/salao", search: true });
  const moldura = { faixa, pendente: emPreparo.length > 0, onFechar: sair };
  const podeFechar = permissoes.pode("comanda:fechar") && permissoes.pode("comanda:receber-pagamento");

  // "Fechar conta" of a card of the list: once the bill is on the screen the closing sheet opens, if the header would offer it. The request is consumed, so a reload or "back" does not repeat it.
  const pediramFechar = useRouterState({ select: (s) => s.location.state.fecharConta === true });
  const naTela = permissoes.carregado && Boolean(comanda && conta.data && itens.data);
  const abrirFechamento = estadoDaConta.fechamento.setAberto;
  const podeFecharAgora = podeFechar && emPreparo.length === 0;
  useEffect(() => {
    if (!pediramFechar || !naTela) {
      return;
    }

    void navegar({ to: ".", search: true, replace: true });
    if (podeFecharAgora) {
      abrirFechamento(true);
    }
  }, [pediramFechar, naTela, podeFecharAgora, abrirFechamento, navegar]);
  /** Whatever is on the screen instead of the comanda: nothing in it can be lost by closing. */
  const solta = (conteudo: ReactNode) => (
    <Moldura {...moldura} pendente={false} solta>
      {conteudo}
    </Moldura>
  );

  if (permissoes.carregado && !permissoes.pode("comanda:ver")) {
    return solta(<SemPermissaoDeComandas />);
  }

  // A closed comanda (just closed here, or reached by link) shows its receipt to whoever may reissue it; the server decides (403/404/409) and the screen words each refusal.
  const podeRecibo = permissoes.pode("comanda:reimprimir");
  const saiuDaLista = comandas.data !== undefined && naLista === undefined;
  if (podeRecibo && !fechando && (estado.recibo.aberto || saiuDaLista || conta.data?.estado === "fechada")) {
    return solta(<ReciboDaComanda comandaId={comandaId} nome={naLista?.identificacao ?? ""} />);
  }

  if (comandas.data === undefined || conta.data === undefined || itens.data === undefined) {
    if (!(comandas.isError || conta.isError || itens.isError)) {
      return solta(<CarregandoComanda />);
    }
  }

  // Offline the screen keeps what it already loaded: an error is shown only when there is nothing to show.
  if (
    (comandas.isError && comandas.data === undefined) ||
    (conta.isError && conta.data === undefined) ||
    (itens.isError && itens.data === undefined)
  ) {
    return solta(<ErroDaComanda onTentarDeNovo={() => void atualizarDados()} />);
  }

  if (!comanda || conta.data === undefined || itens.data === undefined) {
    return solta(<ComandaForaDaLista />);
  }

  const lancados = itens.data.filter((i) => i.estado === "lancado");
  const comandaAberta = conta.data.estado === "aberta";
  const acoesDoMenu = acoesDoMenuDaComanda(permissoes.pode, comandaAberta, estado.desconto.temDesconto);
  const ultima = ultimaRodada(itens.data);
  const previa = previaDaRepeticao(ultima ?? [], produtos.data ?? []);
  const filaDaComanda = filaAgora.some((a) => a.comandaId === comandaId && a.estado !== "falhou");
  const faltaUnidades = unidades(emPreparo);
  // Transfer, separate, merge and split need the server now (never queued): no signal, or an earlier action of this comanda still waiting in the queue, blocks them.
  const bloqueioDoMovimento = (oQue: string) => bloqueioDaOperacao(navigator.onLine, filaDaComanda, oQue);
  const outrasComandas = (comandas.data ?? []).filter((c) => c.id !== comandaId && c.estado === "aberta");
  // A staged round waits: closing, the pre-bill and repeating come back once it is sent or dropped.
  const semRodadaEmPreparo = faltaUnidades === 0;
  const onPreConta = comandaAberta && semRodadaEmPreparo ? () => estado.preConta.setAberta(true) : undefined;
  const onFechar = podeFechar && semRodadaEmPreparo ? () => estado.fechamento.setAberto(true) : undefined;
  const repeticao: Repeticao | undefined =
    lancar && ultima !== null && semRodadaEmPreparo
      ? { onRepetir: rodada.abrirRepetir, filaDaComanda, comCardapio: Boolean(produtos.data) }
      : undefined;
  // The banner of the shell already says a round is in the queue; the computer window covers it, so there the screen keeps saying it.
  const bannerNaTela = !computador && (!online || filaAgora.length > 0);
  const doCliente = { comanda, versao, atualizarDados, setAviso, pode: permissoes.pode };
  // The header of the computer's bill. What belongs to the comanda behind it closes the bill, takes the focus to the same control there (so closing what opens gives it back) and opens it.
  function nosItens(acao: "renomear" | "historico" | "cancelar" | "cliente", abrir: () => void) {
    estadoDaConta.fechamento.setAberto(false);
    // After the bill left the page: while it is there it holds the focus.
    window.setTimeout(() => {
      document.querySelector<HTMLElement>(`.comanda [data-acao="${acao}"]`)?.focus();
      abrir();
    });
  }
  const seOferece = (acao: "renomear" | "historico" | "cancelar", abrir: () => void) =>
    acoesDoMenu.includes(acao) ? () => nosItens(acao, abrir) : undefined;
  const cabecalhoDaConta: AcoesDoCabecalho = {
    cliente: permissoes.pode("cliente:ver")
      ? (ocupado) => (
          <Cliente
            {...doCliente}
            aberta={comandaAberta}
            escolhendo={false}
            onEscolher={() => nosItens("cliente", () => setEscolhendoCliente(true))}
            naConta={{ ocupado }}
          />
        )
      : undefined,
    onRenomear: seOferece("renomear", () => menu.aoEscolherNoMenu("renomear")),
    onHistorico: seOferece("historico", () => menu.setFolhaHistorico(true)),
    onCancelar: seOferece("cancelar", () => menu.aoEscolherNoMenu("cancelar")),
    onSair: () => {
      estadoDaConta.fechamento.setAberto(false);
      sair();
    },
  };
  const contexto: ContextoDaConta = {
    comanda,
    conta: conta.data,
    itens: lancados,
    versao,
    atualizarDados,
    setAviso,
    pode: permissoes.pode,
    filaDaComanda,
    estado,
  };

  return (
    <Moldura {...moldura}>
      <NomeDaComanda value={nomeExibido(comanda)}>
        <section className="comanda" data-faixa={faixa} aria-labelledby="comanda-titulo">
          <Cabecalho
            faixa={faixa}
            comanda={comanda}
            consumoCentavos={conta.data.consumoCentavos}
            totalCentavos={conta.data.totalCentavos}
            paraEnviar={faltaUnidades}
            cliente={
              permissoes.pode("cliente:ver") ? (
                <Cliente
                  {...doCliente}
                  aberta={comandaAberta}
                  escolhendo={escolhendoCliente}
                  onEscolher={setEscolhendoCliente}
                />
              ) : null
            }
            renomear={
              acoesDoMenu.includes("renomear")
                ? {
                    aberta: menu.folhaNome,
                    onAbrir: () => menu.aoEscolherNoMenu("renomear"),
                    onFechar: () => menu.setFolhaNome(false),
                    onSalvar: (identificacao) => {
                      editar({ tipo: "nome", identificacao }, "Renomear", identificacao);
                      menu.setFolhaNome(false);
                    },
                  }
                : undefined
            }
            historico={
              acoesDoMenu.includes("historico")
                ? { aberto: menu.folhaHistorico, alternar: () => menu.setFolhaHistorico(!menu.folhaHistorico) }
                : undefined
            }
            onPreConta={onPreConta}
            onFechar={onFechar}
            onCancelar={acoesDoMenu.includes("cancelar") ? () => menu.aoEscolherNoMenu("cancelar") : undefined}
            menu={
              acoesDoMenu.length > 0 ? <BotaoDoMenu acoes={acoesDoMenu} onEscolher={menu.aoEscolherNoMenu} /> : null
            }
            onSair={sair}
          />

          <AbaConta {...contexto}>
            <div className="comanda-corpo">
              <div className="comanda-itens">
                {aviso && !(bannerNaTela && AVISOS_DA_FILA.has(aviso)) ? <Notice tone="info">{aviso}</Notice> : null}
                {escolhendoCliente ? (
                  <VincularCliente {...doCliente} onFechar={() => setEscolhendoCliente(false)} />
                ) : null}
                <CancelamentoDaComanda menu={menu} comanda={comanda} filaDaComanda={filaDaComanda} />
                {!computador ? (
                  <RodadaNova rodada={rodada} />
                ) : lancar && (comandaAberta || !semRodadaEmPreparo) ? (
                  <RodadaPendente rodada={rodada} repeticao={repeticao} />
                ) : null}
                <Itens
                  computador={computador}
                  lancados={lancados}
                  vazia={lancados.length === 0 && semRodadaEmPreparo}
                  conta={conta.data}
                  codigos={new Map((produtos.data ?? []).map((p) => [p.id, p.codigo]))}
                  comandaAberta={comandaAberta}
                  podeAlterarItem={permissoes.pode("comanda:alterar-item")}
                  podeCancelar={permissoes.pode("comanda:cancelar-item")}
                  comAcoesDeDesconto={estado.desconto.acoes.length > 0}
                  onDesconto={estado.desconto.abrir}
                  onAlterar={edicaoDeItens.setItemParaAlterar}
                  onCancelar={edicaoDeItens.abrirCancelamento}
                  onPreConta={computador ? undefined : onPreConta}
                  contaPedida={Boolean(comanda.contaPedidaEm)}
                />
                <FolhasDosItens edicao={edicaoDeItens} editar={editar} />
                <HistoricoDaComanda
                  comandaId={comandaId}
                  open={menu.folhaHistorico}
                  onOpenChange={menu.setFolhaHistorico}
                  pode={permissoes.pode("comanda:ver") && permissoes.pode("comanda:ver-historico")}
                />
              </div>

              {lancar ? (
                <div className="comanda-lancar">
                  <Picker
                    produtos={produtos.data ?? []}
                    favoritos={favoritos.data ?? []}
                    frequentes={frequentes.data ?? []}
                    topo={
                      rodada.ultimaVez ? (
                        <UltimaVezCard
                          ultimaVez={rodada.ultimaVez}
                          agora={Date.now()}
                          onAdicionarTudo={rodada.adicionarUltimaVez}
                        />
                      ) : undefined
                    }
                    categorias={categorias.data ?? []}
                    quantidades={rodada.quantidades}
                    onAdicionar={(produto, quantidade) => void rodada.aoAdicionar(produto, quantidade)}
                    computador={computador}
                    onEnviar={semRodadaEmPreparo ? undefined : () => void rodada.enviar()}
                    onOpcoes={rodada.aoAbrirOpcoes}
                    onQuantidade={setParaQuantos}
                    carregando={produtos.isPending || categorias.isPending}
                    erro={produtos.isError || categorias.isError}
                    onTentarDeNovo={() => {
                      void produtos.refetch();
                      void categorias.refetch();
                    }}
                  />
                </div>
              ) : null}
            </div>
          </AbaConta>

          {/* Before the bar: on the tablet the undo sits right above it. */}
          <DesfazerRodada rodada={rodada} pode={permissoes.pode("comanda:desfazer-rodada")} />
          {computador ? null : (
            <Barra
              faltaUnidades={faltaUnidades}
              totalEmPreparoCentavos={totalEmPreparo(emPreparo)}
              repeticao={repeticao}
              onFechar={onFechar}
              onEnviar={() => rodada.setFolhaEnviar(true)}
            />
          )}

          <FolhasDaConta {...contexto} cabecalho={cabecalhoDaConta} />
          <FolhasDaRodada rodada={rodada} previa={previa} nome={nomeExibido(comanda)} />
          {paraQuantos ? (
            <QuantidadeSheet
              produto={paraQuantos}
              comanda={nomeExibido(comanda)}
              onFechar={() => setParaQuantos(null)}
              onEscolher={(quantidade) => {
                setParaQuantos(null);
                void rodada.aoAdicionar(paraQuantos, quantidade);
              }}
            />
          ) : null}
          <FolhasDoMenu
            menu={menu}
            comanda={comanda}
            lancados={lancados}
            outrasComandas={outrasComandas}
            pode={permissoes.pode}
            versao={versao}
            bloqueioDoMovimento={bloqueioDoMovimento}
            atualizarDados={atualizarDados}
            editar={editar}
          />
        </section>
      </NomeDaComanda>
    </Moldura>
  );
}
