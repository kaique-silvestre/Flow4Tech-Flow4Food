import { Button, formatBRL, Kbd, Stepper, UndoToast } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useId, useMemo, useRef, useState } from "react";
import { enfileirarRepeticao, enfileirarRodada, temAcaoViva } from "../../fila/fila";
import { api } from "../../sessao/sessao";
import { buscarGruposDoProduto, chaveDosGrupos, GRUPOS_STALE_MS, type GrupoDeOpcao, type Produto } from "../cardapio";
import { useUltimaVez } from "../consultas";
import type { ErroDeApi } from "../dadosDaComanda";
import { EnviarRodadaSheet, RepetirRodadaSheet } from "../Folhas";
import { type EscolhaDoItem, ItemSheet } from "../ItemSheet";
import { exigeEscolha, resumoDasOpcoes } from "../opcoes";
import { lerIgnorados, type PreviaDaRepeticao, textoDosIgnorados, textoSemEstoque } from "../repetir";
import {
  adicionarConfigurado,
  DURACAO_DO_DESFAZER_MS,
  definirQuantidade,
  type ItemEmPreparo,
  paraItensDaRodada,
  precoUnitario,
  retirarEnviados,
  substituirItem,
  totalEmPreparo,
  unidades,
} from "../rodada";
import type { Comanda } from "../tipos";
import { uuidv7 } from "../uuid";
import { AvisoDaRepeticao, BotaoRepetir, type Repeticao } from "./Barra";

const SEM_CONEXAO_NA_FILA =
  "Sem conexão com o servidor. A rodada ficou na fila e será enviada quando der. Nada se perde.";
const ATRAS_DA_FILA =
  "Há ações desta comanda esperando na fila. A rodada entrou atrás delas e será enviada em ordem. Nada se perde.";
const REPETICAO_NA_FILA =
  "Sem conexão com o servidor. A repetição ficou na fila e será enviada quando der. Nada se perde.";

/** What a round that went to the queue says. While the banner of the shell is on the screen it already says so, and these are not repeated under it. */
export const AVISOS_DA_FILA: ReadonlySet<string> = new Set([SEM_CONEXAO_NA_FILA, ATRAS_DA_FILA, REPETICAO_NA_FILA]);

/** The item sheet in use: a product being added, or a staged line being adjusted. */
interface FolhaDoItem {
  produto: Produto;
  grupos: GrupoDeOpcao[];
  /** Present when adjusting a staged line. */
  edicao?: { chave: string; escolha: EscolhaDoItem };
  /** The quantity typed in the quick launch ("3 chope") for a product that needs a choice: the sheet starts with it. */
  quantidade?: number;
  /** Changes per opening, so the sheet starts clean. */
  numero: number;
}

interface Desfazer {
  rodadaId: string;
  /** How long is left of the window, counted from the moment the request left (the server counts from a later instant, so the screen never offers more than the server allows). */
  duracaoMs: number;
}

interface Argumentos {
  comandaId: string;
  comanda: Comanda | undefined;
  /** This person sees comandas and launches items. */
  pode: boolean;
  lancar: boolean;
  podeVerMesa: boolean;
  produtos: Produto[] | undefined;
  versao: { current: number };
  atualizarDados: () => Promise<void>;
  setAviso: (aviso: string | null) => void;
}

/** The round being staged and what takes it to the server: choosing items, sending, undoing, repeating the last one and the last visit of the table. */
export function useRodada({
  comandaId,
  comanda,
  pode,
  lancar,
  podeVerMesa,
  produtos,
  versao,
  atualizarDados,
  setAviso,
}: Argumentos) {
  const queryClient = useQueryClient();
  const [emPreparo, setEmPreparo] = useState<ItemEmPreparo[]>([]);
  const [folhaDoItem, setFolhaDoItem] = useState<FolhaDoItem | null>(null);
  const [folhaEnviar, setFolhaEnviar] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const [erroEnviar, setErroEnviar] = useState<string | undefined>(undefined);
  const [desfazer, setDesfazer] = useState<Desfazer | null>(null);
  const [desfazendo, setDesfazendo] = useState(false);
  const [folhaRepetir, setFolhaRepetir] = useState(false);
  const [repetindo, setRepetindo] = useState(false);
  const [erroRepetir, setErroRepetir] = useState<string | undefined>(undefined);
  const [ultimaVezUsada, setUltimaVezUsada] = useState(false);
  const rodadaEmEnvio = useRef<string | null>(null);
  const rodadaRepetida = useRef<string | null>(null);
  const emVoo = useRef(false);
  const aberturas = useRef(0);

  const quantidades = useMemo(() => {
    const mapa = new Map<string, number>();
    for (const i of emPreparo) {
      mapa.set(i.produto.id, (mapa.get(i.produto.id) ?? 0) + i.quantidade);
    }

    return mapa;
  }, [emPreparo]);

  // The add-on groups of every product are read in the background as soon as the menu is here, a few at a time, so a tap (even offline later) finds them in the cache and a product
  // without options still goes in with one tap. A failed read is retried by the tap itself.
  const idsDoCardapio = useMemo(() => (produtos ?? []).filter((p) => !p.indisponivel).map((p) => p.id), [produtos]);
  useEffect(() => {
    if (!lancar) {
      return;
    }

    let cancelado = false;
    void (async () => {
      for (let i = 0; i < idsDoCardapio.length && !cancelado; i += 4) {
        await Promise.all(
          idsDoCardapio.slice(i, i + 4).map((id) =>
            queryClient.prefetchQuery({
              queryKey: chaveDosGrupos(id),
              queryFn: () => buscarGruposDoProduto(id),
              staleTime: GRUPOS_STALE_MS,
            }),
          ),
        );
      }
    })();
    return () => {
      cancelado = true;
    };
  }, [idsDoCardapio, lancar, queryClient]);
  const ultimaVez = useUltimaVez(comanda?.mesaId ?? null, pode && lancar && podeVerMesa);

  /** The round cannot go now (no signal, a server hiccup): it waits in the visible queue under the same id and goes out in order when it can. */
  function guardarNaFila(rodadaId: string, atrasoDaFila = false) {
    const total = totalEmPreparo(emPreparo);
    enfileirarRodada({
      rodadaId,
      comandaId,
      itens: paraItensDaRodada(emPreparo),
      titulo: `Rodada · ${comanda?.numeroTexto ?? ""}`.trim(),
      detalhe: `${unidades(emPreparo)} ${unidades(emPreparo) === 1 ? "item" : "itens"} · ${formatBRL(total)}`,
    });
    rodadaEmEnvio.current = null;
    // The closure holds the round as it left; what was staged after that stays.
    setEmPreparo((atual) => retirarEnviados(atual, emPreparo));
    setFolhaEnviar(false);
    setAviso(atrasoDaFila ? ATRAS_DA_FILA : SEM_CONEXAO_NA_FILA);
  }

  /** What did not go is told in the send sheet, also when the round left without it (Enter on the computer). */
  function falhar(texto: string) {
    setErroEnviar(texto);
    setFolhaEnviar(true);
  }

  async function enviar() {
    // One send at a time: a held or repeated Enter does not start a second request.
    if (emVoo.current) {
      return;
    }

    setErroEnviar(undefined);
    setAviso(null);
    setEnviando(true);
    // The id of the round is made once and kept until the server accepts it: a retry after a lost answer is a repeat, never a second round.
    rodadaEmEnvio.current ??= uuidv7();
    const rodadaId = rodadaEmEnvio.current;
    const inicio = Date.now();
    // With an earlier action of this comanda still waiting in the queue, a new round goes behind it even with signal: it must not overtake it.
    if (temAcaoViva(comandaId)) {
      guardarNaFila(rodadaId, navigator.onLine);
      setEnviando(false);
      return;
    }

    if (!navigator.onLine) {
      guardarNaFila(rodadaId);
      setEnviando(false);
      return;
    }

    emVoo.current = true;
    try {
      const { data, response, error } = await api.POST("/comandas/{comandaId}/rodadas", {
        params: { path: { comandaId } },
        body: {
          rodadaId,
          versao: versao.current,
          itens: paraItensDaRodada(emPreparo),
        },
      });
      if (data) {
        versao.current = Number(data.comandaVersao);
        rodadaEmEnvio.current = null;
        setEmPreparo((atual) => retirarEnviados(atual, emPreparo));
        setFolhaEnviar(false);
        setDesfazer({ rodadaId, duracaoMs: Math.max(0, DURACAO_DO_DESFAZER_MS - (Date.now() - inicio)) });
        await atualizarDados();
        void queryClient.invalidateQueries({ queryKey: ["cardapio", "frequentes"] });
        return;
      }

      const codigo = (error as ErroDeApi)?.codigo;
      if (response.status === 409 && codigo === "versao-desatualizada") {
        // Another device changed the comanda: the screen refreshes and the staged round stays; nothing was written.
        setFolhaEnviar(false);
        await atualizarDados();
        setAviso(
          "Esta comanda foi alterada em outro aparelho. Atualizamos a conta; confira e toque em Enviar de novo.",
        );
      } else if (response.status === 409 && codigo === "sem-estoque") {
        falhar(textoSemEstoque((error as ErroDeApi)?.semEstoque));
      } else if (response.status === 409 && codigo === "produto-inativo") {
        falhar("Um dos itens não está mais disponível. Volte e retire-o da rodada.");
      } else if (response.status === 409 && codigo === "comanda-nao-aberta") {
        falhar("Esta comanda não está mais aberta. A rodada não foi enviada.");
      } else if (codigo === "opcao-invalida" || codigo === "opcao-inativa") {
        // The add-ons changed on the server (or a required group was left empty): the cached groups are dropped so the next tap reads them fresh.
        void queryClient.invalidateQueries({ queryKey: ["cardapio", "produto"] });
        falhar("Os adicionais de um item mudaram. Volte, ajuste o item e envie de novo.");
      } else if (response.status === 403) {
        falhar("Você não tem permissão para lançar itens.");
      } else if (response.status >= 500 || response.status === 408 || response.status === 429) {
        guardarNaFila(rodadaId);
      } else {
        falhar("Não foi possível enviar. Confira os itens e tente de novo.");
      }
    } catch {
      guardarNaFila(rodadaId);
    } finally {
      emVoo.current = false;
      setEnviando(false);
    }
  }

  /** "Descartar": the staged round is dropped; nothing of it was sent. */
  function descartar() {
    rodadaEmEnvio.current = null;
    setErroEnviar(undefined);
    setEmPreparo([]);
  }

  async function desfazerRodada(tentativa = 0) {
    if (!desfazer) {
      return;
    }

    setDesfazendo(true);
    setAviso(null);
    try {
      const { data, response, error } = await api.POST("/comandas/{comandaId}/rodadas/{rodadaId}/desfazer", {
        params: { path: { comandaId, rodadaId: desfazer.rodadaId } },
        body: { versao: versao.current },
      });
      if (data) {
        versao.current = Number(data.comandaVersao);
        setDesfazer(null);
        await atualizarDados();
        setAviso("Rodada desfeita. Os itens saíram da conta.");
        return;
      }

      const codigo = (error as ErroDeApi)?.codigo;
      if (response.status === 409 && codigo === "versao-desatualizada" && tentativa === 0) {
        const atual = (error as ErroDeApi)?.versaoAtual;
        if (typeof atual === "number") {
          versao.current = Math.max(versao.current, atual);
          await desfazerRodada(1);
          return;
        }
      }

      setDesfazer(null);
      setAviso(
        codigo === "janela-expirada" ? "Passou o prazo para desfazer a rodada." : "Não foi possível desfazer a rodada.",
      );
    } catch {
      setAviso("Sem conexão. Não foi possível desfazer a rodada.");
    } finally {
      setDesfazendo(false);
    }
  }

  /** One tap on + : a product with nothing to choose goes straight into the round; a required group opens the item sheet. Groups come from the cache, so the common case never waits. */
  async function aoAdicionar(produto: Produto, quantidade = 1) {
    setAviso(null);
    let grupos = queryClient.getQueryData<GrupoDeOpcao[]>(chaveDosGrupos(produto.id));
    if (grupos === undefined) {
      try {
        grupos = await buscarGruposDoProduto(produto.id);
        queryClient.setQueryData(chaveDosGrupos(produto.id), grupos, { updatedAt: Date.now() - GRUPOS_STALE_MS / 2 });
      } catch {
        // No signal and the groups never came: working offline must not stop, so the product goes in plain and the waiter is told. If a required group was missed the server refuses the round
        // and the queue shows it as not sent (the waiter then adjusts the item), never as a silent loss.
        setAviso(
          `Sem sinal para ver as opções de ${produto.nome}. Entrou sem adicionais: confira se ele tem opção obrigatória. Se tiver, o envio será recusado e a rodada continua aqui para você corrigir.`,
        );
        setEmPreparo((atual) => adicionarConfigurado(atual, { produto, quantidade, opcoes: [], observacao: null }));
        return;
      }
    }

    if (exigeEscolha(grupos)) {
      abrirFolha(produto, grupos, undefined, quantidade);
      return;
    }

    setEmPreparo((atual) => adicionarConfigurado(atual, { produto, quantidade, opcoes: [], observacao: null }));
  }

  function abrirFolha(produto: Produto, grupos: GrupoDeOpcao[], edicao?: FolhaDoItem["edicao"], quantidade?: number) {
    aberturas.current += 1;
    setFolhaDoItem({
      produto,
      grupos,
      numero: aberturas.current,
      ...(edicao ? { edicao } : {}),
      ...(quantidade ? { quantidade } : {}),
    });
  }

  function aoAbrirOpcoes(produto: Produto) {
    const grupos = queryClient.getQueryData<GrupoDeOpcao[]>(chaveDosGrupos(produto.id)) ?? [];
    abrirFolha(produto, grupos);
  }

  function ajustar(item: ItemEmPreparo) {
    const grupos = queryClient.getQueryData<GrupoDeOpcao[]>(chaveDosGrupos(item.produto.id)) ?? [];
    abrirFolha(item.produto, grupos, {
      chave: item.chave,
      escolha: { opcoes: item.opcoes, observacao: item.observacao, quantidade: item.quantidade },
    });
  }

  function confirmarItem(escolha: EscolhaDoItem) {
    if (!folhaDoItem) {
      return;
    }

    const { produto, edicao } = folhaDoItem;
    setEmPreparo((atual) =>
      edicao
        ? substituirItem(atual, edicao.chave, { produto, ...escolha })
        : adicionarConfigurado(atual, { produto, ...escolha }),
    );
    setFolhaDoItem(null);
  }

  function abrirRepetir() {
    setErroRepetir(undefined);
    setAviso(null);
    setFolhaRepetir(true);
  }

  /** The repeat could not go now: it waits in the visible queue under the same round id and goes out in order. */
  function guardarRepeticaoNaFila(rodadaId: string, quantos: number) {
    enfileirarRepeticao({
      rodadaId,
      comandaId,
      titulo: `Repetir rodada · ${comanda?.numeroTexto ?? ""}`.trim(),
      detalhe: `${quantos} ${quantos === 1 ? "item" : "itens"} da última rodada`,
    });
    rodadaRepetida.current = null;
    setFolhaRepetir(false);
    setAviso(REPETICAO_NA_FILA);
  }

  /** "Repetir agora": the server builds the new round from the last one (prices of now) and tells what it left out. */
  async function repetirRodada(quantos: number) {
    setErroRepetir(undefined);
    setAviso(null);
    rodadaRepetida.current ??= uuidv7();
    const rodadaId = rodadaRepetida.current;
    if (!navigator.onLine) {
      guardarRepeticaoNaFila(rodadaId, quantos);
      return;
    }

    setRepetindo(true);
    const inicio = Date.now();
    try {
      const { data, response, error } = await api.POST("/comandas/{comandaId}/rodadas/repetir", {
        params: { path: { comandaId } },
        body: { rodadaId, versao: versao.current },
      });
      if (data) {
        versao.current = Number(data.rodada.comandaVersao);
        rodadaRepetida.current = null;
        setFolhaRepetir(false);
        setDesfazer({
          rodadaId: data.rodada.id,
          duracaoMs: Math.max(0, DURACAO_DO_DESFAZER_MS - (Date.now() - inicio)),
        });
        const fora = textoDosIgnorados(lerIgnorados(data.ignorados));
        if (fora !== "") {
          setAviso(fora);
        }

        await atualizarDados();
        void queryClient.invalidateQueries({ queryKey: ["cardapio", "frequentes"] });
        void queryClient.invalidateQueries({ queryKey: ["cardapio", "favoritos"] });
        return;
      }

      const falha = error as ErroDeApi;
      const codigo = falha?.codigo;
      const fora = textoDosIgnorados(lerIgnorados(falha?.ignorados));
      rodadaRepetida.current = null;
      if (response.status === 409 && codigo === "versao-desatualizada") {
        if (typeof falha?.versaoAtual === "number") {
          versao.current = Math.max(versao.current, falha.versaoAtual);
        }

        await atualizarDados();
        setErroRepetir(
          "Esta comanda foi alterada em outro aparelho. Atualizamos a conta; confira e toque em Repetir agora de novo.",
        );
      } else if (response.status === 409 && codigo === "sem-estoque") {
        setErroRepetir(textoSemEstoque(falha?.semEstoque));
      } else if (response.status === 409 && codigo === "nada-para-repetir") {
        setErroRepetir(`Nenhum item da última rodada está disponível agora.${fora === "" ? "" : ` ${fora}`}`);
      } else if (response.status === 409 && codigo === "sem-rodada-anterior") {
        setErroRepetir("Esta comanda ainda não tem rodada para repetir.");
      } else if (response.status === 409 && codigo === "comanda-nao-aberta") {
        setErroRepetir("Esta comanda não está mais aberta. A rodada não foi enviada.");
      } else if (response.status === 403) {
        setErroRepetir("Você não tem permissão para lançar itens.");
      } else if (response.status >= 500 || response.status === 408 || response.status === 429) {
        guardarRepeticaoNaFila(rodadaId, quantos);
      } else {
        setErroRepetir("Não foi possível repetir a rodada. Tente de novo.");
      }
    } catch {
      guardarRepeticaoNaFila(rodadaId, quantos);
    } finally {
      setRepetindo(false);
    }
  }

  /** "Adicionar tudo" of the last-time card: the items of that bill come into the staged round (add-ons and notes included); what is "acabou" now is named, never dropped silently. */
  function adicionarUltimaVez() {
    const tinha = ultimaVez.data;
    if (!tinha || !produtos) {
      return;
    }

    let proximo: ItemEmPreparo[] = [...emPreparo];
    const fora: string[] = [];
    for (const item of tinha.itens) {
      const produto = produtos.find((p) => p.id === item.produtoId);
      if (!produto || produto.indisponivel) {
        fora.push(`${item.quantidade}× ${item.produtoNome}`);
        continue;
      }

      proximo = adicionarConfigurado(proximo, {
        produto,
        quantidade: item.quantidade,
        opcoes: item.opcoes,
        observacao: item.observacao,
      });
    }

    setEmPreparo(proximo);
    setUltimaVezUsada(true);
    setAviso(fora.length > 0 ? `Não entraram (acabou ou saiu do cardápio): ${fora.join("; ")}.` : null);
  }

  return {
    emPreparo,
    setEmPreparo,
    quantidades,
    folhaDoItem,
    setFolhaDoItem,
    folhaEnviar,
    setFolhaEnviar,
    enviando,
    erroEnviar,
    enviar,
    descartar,
    desfazer,
    setDesfazer,
    desfazendo,
    desfazerRodada,
    folhaRepetir,
    setFolhaRepetir,
    repetindo,
    erroRepetir,
    abrirRepetir,
    repetirRodada,
    ultimaVez: ultimaVezUsada ? undefined : ultimaVez.data,
    adicionarUltimaVez,
    aoAdicionar,
    aoAbrirOpcoes,
    ajustar,
    confirmarItem,
  };
}

type EstadoDaRodada = ReturnType<typeof useRodada>;

/** The few seconds in which a sent round can still be taken back. */
export function DesfazerRodada({ rodada, pode }: { rodada: EstadoDaRodada; pode: boolean }) {
  const { desfazer, setDesfazer, desfazendo, desfazerRodada } = rodada;
  return (
    <>
      {desfazer && pode ? (
        <UndoToast
          key={desfazer.rodadaId}
          message="Rodada enviada"
          durationMs={desfazer.duracaoMs}
          loading={desfazendo}
          onUndo={() => void desfazerRodada()}
          onExpire={() => setDesfazer(null)}
        />
      ) : null}
    </>
  );
}

/** A staged line: quantity, name (a tap opens the item sheet), the − and + and the price. */
function LinhaEmPreparo({
  item,
  rodada,
  computador,
}: {
  item: ItemEmPreparo;
  rodada: EstadoDaRodada;
  computador: boolean;
}) {
  const detalhe = [resumoDasOpcoes(item.opcoes), item.observacao].filter(Boolean).join(" · ");
  const idDoDetalhe = `detalhe-${useId()}`;
  const preco = <span className="f4-row-price f4-num">{formatBRL(precoUnitario(item) * item.quantidade)}</span>;
  return (
    <li className="f4-row rodada-linha">
      <span className="f4-row-qty f4-num">{item.quantidade}×</span>
      <span className="f4-row-name">
        {/* The button is the name, stretched over the whole cell: its accessible name holds its visible text, and the add-ons and the note describe it. */}
        <button
          type="button"
          className="rodada-ajustar"
          aria-label={`Ajustar ${item.produto.nome}`}
          aria-describedby={idDoDetalhe}
          onClick={() => rodada.ajustar(item)}
        >
          {item.produto.nome}
        </button>
        <small id={idDoDetalhe}>
          {detalhe}
          {computador || !detalhe ? <u>{detalhe ? " · " : ""}Ajustar</u> : null}
        </small>
      </span>
      {computador ? preco : null}
      <Stepper
        label={item.produto.nome}
        value={item.quantidade}
        min={0}
        onChange={(q) => rodada.setEmPreparo((atual) => definirQuantidade(atual, item.chave, q))}
      />
      {computador ? null : preco}
    </li>
  );
}

function naoEnviados(quantos: number): string {
  return `${quantos} ${quantos === 1 ? "item não enviado" : "itens não enviados"}`;
}

/** Phone and tablet: the round being staged, on top of the bill. */
export function RodadaNova({ rodada }: { rodada: EstadoDaRodada }) {
  return rodada.emPreparo.length === 0 ? null : (
    <div className="rodada-nova">
      <div className="comanda-secao">
        <h3>Nova rodada · não enviada</h3>
      </div>
      <ul className="conta-itens" aria-label="Nova rodada">
        {rodada.emPreparo.map((i) => (
          <LinhaEmPreparo key={i.chave} item={i} rodada={rodada} computador={false} />
        ))}
      </ul>
    </div>
  );
}

/** Computer: the "Para enviar" card on top of the bill, or what to do while there is nothing to send. Reference: prototipos/index.html#m=web&open=3. */
export function RodadaPendente({ rodada, repeticao }: { rodada: EstadoDaRodada; repeticao: Repeticao | undefined }) {
  const { emPreparo, enviando } = rodada;
  const quantos = unidades(emPreparo);
  if (quantos === 0) {
    return (
      <div className="pendente pendente-vazia">
        <p>
          <strong>Nada para enviar</strong>
        </p>
        <p>
          Escolha no cardápio ao lado ou digite, por exemplo <Kbd>3 chope</Kbd> e <Kbd>Enter</Kbd>.
        </p>
        {repeticao ? (
          <>
            <BotaoRepetir {...repeticao} size="sm" variant="secondary" />
            {repeticao.filaDaComanda ? <AvisoDaRepeticao /> : null}
          </>
        ) : null}
      </div>
    );
  }

  return (
    <section className="pendente" aria-label="Rodada não enviada">
      <p className="pendente-titulo">Para enviar · {naoEnviados(quantos)}</p>
      <ul className="conta-itens" aria-label="Nova rodada">
        {emPreparo.map((i) => (
          <LinhaEmPreparo key={i.chave} item={i} rodada={rodada} computador />
        ))}
      </ul>
      <div className="pendente-pe">
        <Button className="pendente-enviar" loading={enviando} onClick={() => rodada.setFolhaEnviar(true)}>
          Enviar {quantos} {quantos === 1 ? "item" : "itens"} · {formatBRL(totalEmPreparo(emPreparo))}
        </Button>
        <Button variant="ghost" size="sm" disabled={enviando} onClick={rodada.descartar}>
          Descartar
        </Button>
        <p>
          Com a busca vazia, <Kbd>Enter</Kbd> envia.
        </p>
      </div>
    </section>
  );
}

export function FolhasDaRodada({
  rodada,
  previa,
  nome,
}: {
  rodada: EstadoDaRodada;
  previa: PreviaDaRepeticao;
  /** What the floor calls the comanda (the trail of the send sheet). */
  nome: string;
}) {
  const {
    emPreparo,
    folhaDoItem,
    setFolhaDoItem,
    folhaEnviar,
    setFolhaEnviar,
    enviando,
    erroEnviar,
    enviar,
    folhaRepetir,
    setFolhaRepetir,
    repetindo,
    erroRepetir,
    repetirRodada,
    confirmarItem,
  } = rodada;
  return (
    <>
      {folhaDoItem ? (
        <ItemSheet
          key={folhaDoItem.numero}
          open
          onOpenChange={(aberto) => {
            if (!aberto) {
              setFolhaDoItem(null);
            }
          }}
          produto={folhaDoItem.produto}
          grupos={folhaDoItem.grupos}
          inicial={folhaDoItem.edicao?.escolha}
          quantidadeInicial={folhaDoItem.quantidade}
          onConfirmar={confirmarItem}
        />
      ) : null}
      <EnviarRodadaSheet
        nome={nome}
        open={folhaEnviar}
        onOpenChange={setFolhaEnviar}
        itens={emPreparo}
        enviando={enviando}
        erro={erroEnviar}
        onEnviar={() => void enviar()}
      />
      <RepetirRodadaSheet
        open={folhaRepetir}
        onOpenChange={setFolhaRepetir}
        previa={previa}
        enviando={repetindo}
        erro={erroRepetir}
        onRepetir={() => void repetirRodada(previa.entram.length)}
      />
    </>
  );
}
