import { Notice, useFaixa } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useParams } from "@tanstack/react-router";
import { useEffect, useRef, useState } from "react";
import { type EdicaoDaFila, enfileirarEdicao, useFila } from "../fila/fila";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { ReciboDaComanda } from "./ComprovanteView";
import { type Produto, useCategorias, useFavoritos, useFrequentes, useProdutos } from "./cardapio";
import { Barra } from "./comanda/Barra";
import { Cabecalho } from "./comanda/Cabecalho";
import { CarregandoComanda, ComandaForaDaLista, ErroDaComanda, SemPermissaoDeComandas } from "./comanda/Estados";
import { FolhasDosItens, Itens, useEdicaoDeItens } from "./comanda/Itens";
import { acoesDoMenuDaComanda, FolhasDoMenu, useMenuDaComanda } from "./comanda/MenuDaComanda";
import { DesfazerRodada, FolhasDaRodada, useRodada } from "./comanda/Rodada";
import { useComandas } from "./consultas";
import { AbaConta } from "./conta/AbaConta";
import { DescontoSheet } from "./DescontoSheet";
import { DividirSheet } from "./DividirSheet";
import { type ErroDeApi, useConta, useItens, useRegrasDeDesconto } from "./dadosDaComanda";
import { ACOES_DE_DESCONTO, type PedidoDeDesconto, textoDaFalha } from "./desconto";
import { EstornoSheet } from "./EstornoSheet";
import { ESTORNO_SEM_CONEXAO } from "./estorno";
import { FecharContaSheet } from "./FecharConta";
import { bloqueioDaOperacao } from "./movimento";
import { Picker } from "./Picker";
import { PreContaSheet } from "./PreContaSheet";
import { previaDaRepeticao } from "./repetir";
import { definirQuantidade, type ItemDaConta, totalEmPreparo, ultimaRodada, unidades } from "./rodada";
import { nomeExibido } from "./tipos";
import { UltimaVezCard } from "./UltimaVezCard";
import { uuidv7 } from "./uuid";

/**
 * The comanda screen (docs/design/refs/salao/02.png, 03.png, 07.png): the bill on top, the picker below, the staged round with steppers, the round bar, the send sheet, the 8-second undo
 * and the cancel of an item. Every write carries the comanda version the screen last saw; a stale one is told and refreshed without losing what is staged.
 */
export function ComandaPage() {
  const { comandaId } = useParams({ from: "/app/lista/salao/comanda/$comandaId" });
  const queryClient = useQueryClient();
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("comanda:ver");
  const lancar = permissoes.pode("comanda:lancar-item");
  const regras = useRegrasDeDesconto(pode);
  const comandas = useComandas(pode);
  const conta = useConta(comandaId, pode);
  const itens = useItens(comandaId, pode);
  const produtos = useProdutos(pode && lancar);
  const categorias = useCategorias(pode && lancar);
  const frequentes = useFrequentes(pode && lancar);
  const favoritos = useFavoritos(pode && lancar);
  const faixa = useFaixa();

  const [aviso, setAviso] = useState<string | null>(null);
  const [folhaFechar, setFolhaFechar] = useState(false);
  const [folhaPreConta, setFolhaPreConta] = useState(false);
  const [reciboAberto, setReciboAberto] = useState(false);
  const [alvoDoDesconto, setAlvoDoDesconto] = useState<{ item: ItemDaConta | null } | null>(null);
  const [aplicandoDesconto, setAplicandoDesconto] = useState(false);
  const [erroDoDesconto, setErroDoDesconto] = useState<string | undefined>(undefined);
  const [folhaEstorno, setFolhaEstorno] = useState(false);
  const { acoes: filaAgora } = useFila();
  const versao = useRef(0);

  // The version the next write carries: the highest the screen knows (what the server says, or what the last write answered).
  useEffect(() => {
    if (conta.data) {
      versao.current = Math.max(versao.current, conta.data.versao);
    }
  }, [conta.data]);
  const comanda = comandas.data?.find((c) => c.id === comandaId);

  async function atualizarDados() {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ["comanda", comandaId] }),
      queryClient.invalidateQueries({ queryKey: ["comandas"] }),
    ]);
  }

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
    onDesconto: () => {
      setErroDoDesconto(undefined);
      setAlvoDoDesconto({ item: null });
    },
    onEstorno: () => setFolhaEstorno(true),
  });
  const { emPreparo } = rodada;

  function descontarItem(item: ItemDaConta) {
    setErroDoDesconto(undefined);
    setAlvoDoDesconto({ item });
  }

  /** Discount, courtesy and gift need the server now (the engine decides the limit with the server's numbers): never queued, and a refusal does not say what the limit is. */
  async function aplicarDesconto(pedido: PedidoDeDesconto) {
    setErroDoDesconto(undefined);
    setAplicandoDesconto(true);
    try {
      const params = { path: { comandaId } };
      const resultado =
        pedido.acao === "desconto"
          ? await api.POST("/comandas/{comandaId}/descontos", {
              params,
              body: {
                versao: versao.current,
                itemId: pedido.itemId,
                percentual: pedido.forma === "percentual" ? pedido.percentual : null,
                valorCentavos: pedido.forma === "valor" ? pedido.valorCentavos : null,
                motivo: pedido.motivo,
              },
            })
          : await api.POST(
              pedido.acao === "cortesia"
                ? "/comandas/{comandaId}/itens/{itemId}/cortesia"
                : "/comandas/{comandaId}/itens/{itemId}/brinde",
              {
                params: { path: { comandaId, itemId: pedido.itemId } },
                body: { versao: versao.current, motivo: pedido.motivo },
              },
            );
      const { data, response, error } = resultado;
      if (data) {
        versao.current = Math.max(versao.current, Number(data.conta.versao));
        setAlvoDoDesconto(null);
        await atualizarDados();
        return;
      }

      const falha = error as ErroDeApi;
      if (response.status === 409 && falha?.codigo === "versao-desatualizada") {
        if (typeof falha.versaoAtual === "number") {
          versao.current = Math.max(versao.current, falha.versaoAtual);
        }

        await atualizarDados();
      } else if (response.status === 409 && falha?.codigo === "comanda-nao-aberta") {
        setAlvoDoDesconto(null);
        await atualizarDados();
        return;
      }

      setErroDoDesconto(textoDaFalha(response.status, falha?.codigo));
    } catch {
      setErroDoDesconto("Sem conexão. Desconto, cortesia e brinde precisam do servidor.");
    } finally {
      setAplicandoDesconto(false);
    }
  }

  if (permissoes.carregado && !permissoes.pode("comanda:ver")) {
    return <SemPermissaoDeComandas />;
  }

  // A closed comanda (just closed here, or reached by link) shows its receipt to whoever may reissue it; the server decides (403/404/409) and the screen words each refusal.
  const podeRecibo = permissoes.pode("comanda:reimprimir");
  const saiuDaLista = comandas.data !== undefined && !comandas.data.some((c) => c.id === comandaId);
  if (podeRecibo && !folhaFechar && (reciboAberto || saiuDaLista || conta.data?.estado === "fechada")) {
    return (
      <ReciboDaComanda
        comandaId={comandaId}
        nome={comandas.data?.find((c) => c.id === comandaId)?.identificacao ?? ""}
      />
    );
  }

  if (comandas.data === undefined || conta.data === undefined || itens.data === undefined) {
    if (!(comandas.isError || conta.isError || itens.isError)) {
      return <CarregandoComanda />;
    }
  }

  // Offline the screen keeps what it already loaded: an error is shown only when there is nothing to show.
  if (
    (comandas.isError && comandas.data === undefined) ||
    (conta.isError && conta.data === undefined) ||
    (itens.isError && itens.data === undefined)
  ) {
    return <ErroDaComanda onTentarDeNovo={() => void atualizarDados()} />;
  }

  if (!comanda || conta.data === undefined || itens.data === undefined) {
    return <ComandaForaDaLista />;
  }

  const lancados = itens.data.filter((i) => i.estado === "lancado");
  const podeCancelar = permissoes.pode("comanda:cancelar-item");
  const podeAlterarItem = permissoes.pode("comanda:alterar-item");
  const comandaAberta = conta.data.estado === "aberta";
  // Discount, courtesy and gift have a LIMIT, so /sessao/permissoes does not list them; GET /sessao/regras-de-desconto says only whether the caller has ANY rule for each (never the limit). The
  // server still refuses a value beyond the limit (403, "sem permissão para este valor").
  const acoesDeDesconto = ACOES_DE_DESCONTO.filter((a) => regras[a]);
  const acoesDoMenu = acoesDoMenuDaComanda(permissoes.pode, comandaAberta, regras.desconto);
  const podeDesfazer = permissoes.pode("comanda:desfazer-rodada");
  const podeFechar = permissoes.pode("comanda:fechar") && permissoes.pode("comanda:receber-pagamento");
  const ultima = ultimaRodada(itens.data);
  const temUltima = ultima !== null;
  const previa = previaDaRepeticao(ultima ?? [], produtos.data ?? []);
  const filaDaComanda = filaAgora.some((a) => a.comandaId === comandaId && a.estado !== "falhou");
  const faltaUnidades = unidades(emPreparo);
  // Transfer, separate, merge and split need the server now (never queued): no signal, or an earlier action of this comanda still waiting in the queue, blocks them.
  const bloqueioDoMovimento = (oQue: string) => bloqueioDaOperacao(navigator.onLine, filaDaComanda, oQue);
  const outrasComandas = (comandas.data ?? []).filter((c) => c.id !== comandaId && c.estado === "aberta");

  return (
    <section className="comanda" aria-labelledby="comanda-titulo">
      <Cabecalho
        comanda={comanda}
        totalCentavos={conta.data.totalCentavos}
        onMais={acoesDoMenu.length > 0 ? () => menu.setFolhaMenu(true) : undefined}
      />

      {aviso ? <Notice tone="info">{aviso}</Notice> : null}

      <Itens
        lancados={lancados}
        emPreparo={emPreparo}
        conta={conta.data}
        comandaAberta={comandaAberta}
        podeAlterarItem={podeAlterarItem}
        podeCancelar={podeCancelar}
        comAcoesDeDesconto={acoesDeDesconto.length > 0}
        onDesconto={descontarItem}
        onAlterar={edicaoDeItens.setItemParaAlterar}
        onCancelar={edicaoDeItens.setParaCancelar}
        onQuantidade={(chave, q) => rodada.setEmPreparo((atual) => definirQuantidade(atual, chave, q))}
        onAjustar={rodada.ajustar}
      />
      <AbaConta comandaId={comandaId} />

      {lancar ? (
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
          onAdicionar={(produto: Produto, quantidade?: number) => void rodada.aoAdicionar(produto, quantidade)}
          lancamentoRapido={faixa === "computador"}
          onOpcoes={rodada.aoAbrirOpcoes}
          carregando={produtos.isPending || categorias.isPending}
          erro={produtos.isError || categorias.isError}
          onTentarDeNovo={() => {
            void produtos.refetch();
            void categorias.refetch();
          }}
        />
      ) : null}

      <Barra
        comandaAberta={comandaAberta}
        contaPedida={Boolean(comanda.contaPedidaEm)}
        podeFechar={podeFechar}
        lancar={lancar}
        faltaUnidades={faltaUnidades}
        totalEmPreparoCentavos={totalEmPreparo(emPreparo)}
        temUltima={temUltima}
        filaDaComanda={filaDaComanda}
        comCardapio={Boolean(produtos.data)}
        onPreConta={() => setFolhaPreConta(true)}
        onFechar={() => setFolhaFechar(true)}
        onEnviar={() => rodada.setFolhaEnviar(true)}
        onRepetir={rodada.abrirRepetir}
      />

      <PreContaSheet
        open={folhaPreConta}
        onOpenChange={setFolhaPreConta}
        comandaId={comandaId}
        nome={nomeExibido(comanda)}
        podePedir={permissoes.pode("comanda:ver")}
        contaPedidaEm={comanda.contaPedidaEm}
      />

      <DesfazerRodada rodada={rodada} pode={podeDesfazer} />

      {podeFechar ? (
        <FecharContaSheet
          open={folhaFechar}
          onOpenChange={setFolhaFechar}
          comandaId={comandaId}
          nome={nomeExibido(comanda)}
          conta={conta.data}
          itens={lancados}
          versao={versao}
          onAtualizar={atualizarDados}
          {...(podeRecibo
            ? {
                onVerRecibo: () => {
                  setReciboAberto(true);
                  void queryClient.invalidateQueries({ queryKey: ["comandas"] });
                },
              }
            : {})}
        />
      ) : null}
      <FolhasDaRodada rodada={rodada} previa={previa} />
      <FolhasDoMenu
        menu={menu}
        acoes={acoesDoMenu}
        comanda={comanda}
        lancados={lancados}
        outrasComandas={outrasComandas}
        pode={permissoes.pode}
        versao={versao}
        filaDaComanda={filaDaComanda}
        bloqueioDoMovimento={bloqueioDoMovimento}
        atualizarDados={atualizarDados}
        editar={editar}
      />
      <DescontoSheet
        alvo={alvoDoDesconto}
        onOpenChange={(aberto) => {
          if (!aberto) {
            setAlvoDoDesconto(null);
            setErroDoDesconto(undefined);
          }
        }}
        conta={conta.data}
        acoes={alvoDoDesconto?.item ? acoesDeDesconto : ["desconto"]}
        bloqueio={
          !navigator.onLine
            ? "Sem conexão. Desconto, cortesia e brinde precisam do servidor e não ficam na fila."
            : filaDaComanda
              ? "Há ações desta comanda na fila. Aplique depois que forem enviadas."
              : null
        }
        enviando={aplicandoDesconto}
        erro={erroDoDesconto}
        onAplicar={(pedido) => void aplicarDesconto(pedido)}
      />
      {permissoes.pode("comanda:dividir") ? (
        <DividirSheet
          open={menu.folhaMovimento === "dividir"}
          onOpenChange={(aberto) => {
            if (!aberto) {
              menu.setFolhaMovimento(null);
            }
          }}
          comandaId={comandaId}
          nome={nomeExibido(comanda)}
          conta={conta.data}
          itens={lancados}
          versao={versao}
          bloqueio={bloqueioDoMovimento("Dividir a conta")}
          onAtualizar={atualizarDados}
        />
      ) : null}
      {permissoes.pode("pagamento:ver") ? (
        <EstornoSheet
          open={folhaEstorno}
          onOpenChange={setFolhaEstorno}
          comandaId={comandaId}
          bloqueio={navigator.onLine ? null : ESTORNO_SEM_CONEXAO}
          onEstornado={() => {
            setAviso("Estorno feito.");
            void atualizarDados();
          }}
        />
      ) : null}
      <FolhasDosItens edicao={edicaoDeItens} editar={editar} />
    </section>
  );
}
