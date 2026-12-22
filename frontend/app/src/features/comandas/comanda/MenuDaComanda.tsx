import { Button, Icon } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useEffect, useId, useRef, useState } from "react";
import type { EdicaoDaFila } from "../../fila/fila";
import { api } from "../../sessao/sessao";
import type { ErroDeApi } from "../dadosDaComanda";
import { CancelarComandaSheet, DadosDaComandaSheet, TrocarGarcomSheet } from "../EdicaoSheets";
import { useGarcons } from "../historico";
import { JuntarSheet, TransferirSheet } from "../MovimentoSheets";
import type { CodigoDeMotivo, ItemDaConta } from "../rodada";
import { type Comanda, nomeExibido } from "../tipos";

export type AcaoDoMenu =
  | "desconto"
  | "transferir"
  | "separar"
  | "juntar"
  | "dividir"
  | "estornar"
  | "renomear"
  | "dados"
  | "garcom"
  | "historico"
  | "cancelar";

const ROTULOS: Record<AcaoDoMenu, string> = {
  desconto: "Desconto na comanda",
  transferir: "Transferir itens",
  separar: "Separar itens",
  juntar: "Juntar comandas",
  dividir: "Dividir a conta",
  estornar: "Estornar pagamento",
  renomear: "Renomear comanda",
  dados: "Pessoas e observação",
  garcom: "Trocar de garçom",
  historico: "Histórico",
  cancelar: "Cancelar comanda",
};

const DA_CONTA: ReadonlySet<AcaoDoMenu> = new Set([
  "desconto",
  "transferir",
  "separar",
  "juntar",
  "dividir",
  "estornar",
]);

/**
 * "Mais" and its floating list (prototype `.menu`), one button per action the caller may do (the server still decides each one). Arrows, Home and End move; Escape, a choice, a press outside or
 * leaving it close it, and a choice or Escape give the focus back to "Mais" first, so what the action opens returns there.
 */
export function BotaoDoMenu({
  acoes,
  onEscolher,
}: {
  acoes: readonly AcaoDoMenu[];
  onEscolher: (acao: AcaoDoMenu) => void;
}) {
  const [aberto, setAberto] = useState(false);
  const raiz = useRef<HTMLDivElement>(null);
  const botao = useRef<HTMLButtonElement>(null);
  const id = useId();

  function fechar() {
    setAberto(false);
    botao.current?.focus();
  }

  useEffect(() => {
    if (!aberto) {
      return;
    }

    const itens = () => [...(raiz.current?.querySelectorAll<HTMLButtonElement>("li button") ?? [])];
    const dentro = (evento: Event) => raiz.current?.contains(evento.target as Node) ?? false;
    const tecla = (evento: KeyboardEvent) => {
      if (!dentro(evento)) {
        return;
      }

      const lista = itens();
      const atual = lista.indexOf(document.activeElement as HTMLButtonElement);
      const destino = {
        ArrowDown: (atual + 1) % lista.length,
        ArrowUp: (Math.max(atual, 0) - 1 + lista.length) % lista.length,
        Home: 0,
        End: lista.length - 1,
      }[evento.key];
      if (destino !== undefined) {
        evento.preventDefault();
        lista[destino]?.focus();
      } else if (evento.key === "Escape") {
        // Capture on the window: the comanda window around the menu never sees the key.
        evento.preventDefault();
        evento.stopPropagation();
        setAberto(false);
        botao.current?.focus();
      }
    };
    const fora = (evento: Event) => {
      if (!dentro(evento)) {
        setAberto(false);
      }
    };
    itens()[0]?.focus();
    window.addEventListener("keydown", tecla, true);
    document.addEventListener("pointerdown", fora, true);
    document.addEventListener("focusin", fora);
    return () => {
      window.removeEventListener("keydown", tecla, true);
      document.removeEventListener("pointerdown", fora, true);
      document.removeEventListener("focusin", fora);
    };
  }, [aberto]);

  return (
    <div ref={raiz} className="co-menu">
      <Button
        ref={botao}
        variant="secondary"
        size="sm"
        iconOnly
        aria-label="Mais"
        aria-expanded={aberto}
        aria-controls={aberto ? id : undefined}
        onClick={() => setAberto(!aberto)}
      >
        <Icon name="more" size={18} />
      </Button>
      {aberto ? (
        <ul id={id} className="f4-menu" aria-label="Ações da comanda">
          {acoes.map((acao, i) => {
            const anterior = acoes[i - 1];
            const separa =
              anterior !== undefined && (acao === "cancelar" || (DA_CONTA.has(anterior) && !DA_CONTA.has(acao)));
            return (
              <li key={acao} data-separa={separa || undefined}>
                <button
                  type="button"
                  data-danger={acao === "cancelar" || undefined}
                  onClick={() => {
                    fechar();
                    onEscolher(acao);
                  }}
                >
                  {ROTULOS[acao]}
                </button>
              </li>
            );
          })}
        </ul>
      ) : null}
    </div>
  );
}

/** What the menu of the comanda offers to this person, in order. Discount depends on having a rule for it; the moves need an open bill. */
export function acoesDoMenuDaComanda(
  pode: (permissao: string) => boolean,
  comandaAberta: boolean,
  comDesconto: boolean,
): AcaoDoMenu[] {
  return (
    [
      ["desconto", "comanda:ver"],
      ["transferir", "comanda:transferir-item"],
      ["separar", "comanda:transferir-item"],
      ["juntar", "comanda:juntar"],
      ["dividir", "comanda:dividir"],
      ["estornar", "pagamento:estornar"],
      ["renomear", "comanda:renomear"],
      ["dados", "comanda:alterar-dados"],
      ["garcom", "comanda:trocar-garcom"],
      ["historico", "comanda:ver-historico"],
      ["cancelar", "comanda:cancelar"],
    ] as const
  )
    .filter(([acao, permissao]) =>
      acao === "desconto"
        ? comandaAberta && comDesconto
        : acao === "transferir" || acao === "separar" || acao === "juntar" || acao === "dividir"
          ? comandaAberta && pode(permissao)
          : pode(permissao),
    )
    .map(([acao]) => acao);
}

interface Argumentos {
  comandaId: string;
  /** This person sees comandas. */
  pode: boolean;
  podeTrocarGarcom: boolean;
  versao: { current: number };
  atualizarDados: () => Promise<void>;
  setAviso: (aviso: string | null) => void;
  /** The two actions whose sheets belong to the bill. */
  onDesconto: () => void;
  onEstorno: () => void;
}

/** Which sheet the menu of the comanda opened, and the writes that only it starts. */
export function useMenuDaComanda({
  comandaId,
  pode,
  podeTrocarGarcom,
  versao,
  atualizarDados,
  setAviso,
  onDesconto,
  onEstorno,
}: Argumentos) {
  const queryClient = useQueryClient();
  const navegar = useNavigate();
  const [folhaMovimento, setFolhaMovimento] = useState<"transferir" | "separar" | "juntar" | "dividir" | null>(null);
  const [folhaNome, setFolhaNome] = useState(false);
  const [folhaDados, setFolhaDados] = useState(false);
  const [folhaGarcom, setFolhaGarcom] = useState(false);
  const [folhaHistorico, setFolhaHistorico] = useState(false);
  const [folhaCancelarComanda, setFolhaCancelarComanda] = useState(false);
  const [cancelandoComanda, setCancelandoComanda] = useState(false);
  const [erroCancelarComanda, setErroCancelarComanda] = useState<string | undefined>(undefined);
  const garcons = useGarcons(pode && folhaGarcom && podeTrocarGarcom);

  function aoEscolherNoMenu(acao: AcaoDoMenu) {
    setAviso(null);
    if (acao === "desconto") {
      onDesconto();
    } else if (acao === "transferir" || acao === "separar" || acao === "juntar" || acao === "dividir") {
      setFolhaMovimento(acao);
    } else if (acao === "estornar") {
      onEstorno();
    } else if (acao === "renomear") {
      setFolhaNome(true);
    } else if (acao === "dados") {
      setFolhaDados(true);
    } else if (acao === "garcom") {
      setFolhaGarcom(true);
    } else if (acao === "historico") {
      setFolhaHistorico(true);
    } else {
      setErroCancelarComanda(undefined);
      setFolhaCancelarComanda(true);
    }
  }

  /** A transfer, separation or merge went through: the sheet closes, the tables may have changed state, and the screen says what happened. */
  function terminouMovimento(mensagem: string) {
    setFolhaMovimento(null);
    void queryClient.invalidateQueries({ queryKey: ["mesas"] });
    setAviso(mensagem);
  }

  /** Cancelling the whole comanda needs the server now (it is never queued): the answer decides what the screen does next. */
  async function cancelarComanda(motivo: CodigoDeMotivo, texto: string) {
    setErroCancelarComanda(undefined);
    setCancelandoComanda(true);
    try {
      const { data, response, error } = await api.POST("/comandas/{comandaId}/cancelar", {
        params: { path: { comandaId } },
        body: { versao: versao.current, motivo, texto: texto === "" ? null : texto },
      });
      if (data) {
        setFolhaCancelarComanda(false);
        await queryClient.invalidateQueries({ queryKey: ["comandas"] });
        void queryClient.invalidateQueries({ queryKey: ["mesas"] });
        await navegar({ to: "/salao", search: true });
        return;
      }

      const codigo = (error as ErroDeApi)?.codigo;
      if (response.status === 409 && codigo === "versao-desatualizada") {
        if (typeof (error as ErroDeApi)?.versaoAtual === "number") {
          versao.current = Math.max(versao.current, Number((error as ErroDeApi)?.versaoAtual));
        }

        await atualizarDados();
        setErroCancelarComanda("Esta comanda foi alterada em outro aparelho. Atualizamos; confira e tente de novo.");
      } else if (response.status === 409 && codigo === "com-pagamentos") {
        setErroCancelarComanda("Esta comanda já tem pagamento e não pode ser cancelada.");
      } else if (response.status === 409 && codigo === "comanda-nao-aberta") {
        setFolhaCancelarComanda(false);
        await atualizarDados();
      } else if (response.status === 403) {
        setErroCancelarComanda("Você não tem permissão para cancelar comandas.");
      } else {
        setErroCancelarComanda("Não foi possível cancelar a comanda. Tente de novo.");
      }
    } catch {
      setErroCancelarComanda("Sem conexão. Cancelar a comanda precisa do servidor.");
    } finally {
      setCancelandoComanda(false);
    }
  }

  return {
    aoEscolherNoMenu,
    folhaMovimento,
    setFolhaMovimento,
    terminouMovimento,
    folhaNome,
    setFolhaNome,
    folhaDados,
    setFolhaDados,
    folhaGarcom,
    setFolhaGarcom,
    garcons,
    folhaHistorico,
    setFolhaHistorico,
    folhaCancelarComanda,
    setFolhaCancelarComanda,
    cancelandoComanda,
    erroCancelarComanda,
    cancelarComanda,
  };
}

/** Cancelling the whole comanda: on the computer it is a box on top of the bill, where this is drawn; elsewhere a sheet. */
export function CancelamentoDaComanda({
  menu,
  comanda,
  filaDaComanda,
}: {
  menu: ReturnType<typeof useMenuDaComanda>;
  comanda: Comanda;
  /** An earlier action of this comanda is still waiting in the queue. */
  filaDaComanda: boolean;
}) {
  return (
    <CancelarComandaSheet
      open={menu.folhaCancelarComanda}
      onOpenChange={menu.setFolhaCancelarComanda}
      numeroTexto={comanda.numeroTexto}
      bloqueio={
        !navigator.onLine
          ? "Sem conexão. Cancelar a comanda precisa do servidor."
          : filaDaComanda
            ? "Há ações desta comanda na fila. Cancele depois que forem enviadas."
            : null
      }
      enviando={menu.cancelandoComanda}
      erro={menu.erroCancelarComanda}
      onCancelar={(motivo, texto) => void menu.cancelarComanda(motivo, texto)}
    />
  );
}

interface FolhasProps {
  menu: ReturnType<typeof useMenuDaComanda>;
  comanda: Comanda;
  lancados: ItemDaConta[];
  outrasComandas: Comanda[];
  pode: (permissao: string) => boolean;
  versao: { current: number };
  /** Why a move cannot go now, in words, or null. */
  bloqueioDoMovimento: (oQue: string) => string | null;
  atualizarDados: () => Promise<void>;
  editar: (edicao: EdicaoDaFila, titulo: string, detalhe: string) => void;
}

/** The windows the menu opens, except the ones of the bill (split, discount, refund) and what is drawn in the bill (cancel, history). */
export function FolhasDoMenu({
  menu,
  comanda,
  lancados,
  outrasComandas,
  pode,
  versao,
  bloqueioDoMovimento,
  atualizarDados,
  editar,
}: FolhasProps) {
  const {
    folhaMovimento,
    setFolhaMovimento,
    terminouMovimento,
    folhaDados,
    setFolhaDados,
    folhaGarcom,
    setFolhaGarcom,
    garcons,
  } = menu;
  const comandaId = comanda.id;
  return (
    <>
      <DadosDaComandaSheet
        open={folhaDados}
        onOpenChange={setFolhaDados}
        comanda={comanda}
        onSalvar={(pessoas, observacao) => {
          editar(
            { tipo: "dados", pessoas, observacao },
            "Pessoas e observação",
            pessoas === null ? "Sem número de pessoas" : `${pessoas} pessoas`,
          );
          setFolhaDados(false);
        }}
      />
      <TrocarGarcomSheet
        open={folhaGarcom}
        onOpenChange={setFolhaGarcom}
        garcomAtualId={comanda.garcomId}
        garcons={{
          carregando: garcons.isPending && !garcons.isError,
          erro: garcons.isError,
          dados: garcons.data,
          recarregar: () => void garcons.refetch(),
        }}
        onTrocar={(garcomId) => {
          editar(
            { tipo: "garcom", garcomId },
            "Trocar garçom",
            garcons.data?.find((g) => g.id === garcomId)?.nome ?? "",
          );
          setFolhaGarcom(false);
        }}
      />
      {pode("comanda:transferir-item") ? (
        <TransferirSheet
          open={folhaMovimento === "transferir" || folhaMovimento === "separar"}
          onOpenChange={(aberto) => {
            if (!aberto) {
              setFolhaMovimento(null);
            }
          }}
          modo={folhaMovimento === "separar" ? "separar" : "transferir"}
          comandaId={comandaId}
          nome={nomeExibido(comanda)}
          versao={versao}
          itens={lancados}
          outras={outrasComandas}
          bloqueio={bloqueioDoMovimento(folhaMovimento === "separar" ? "Separar itens" : "Transferir itens")}
          onAtualizar={atualizarDados}
          onFeito={terminouMovimento}
        />
      ) : null}
      {pode("comanda:juntar") ? (
        <JuntarSheet
          open={folhaMovimento === "juntar"}
          onOpenChange={(aberto) => {
            if (!aberto) {
              setFolhaMovimento(null);
            }
          }}
          comandaId={comandaId}
          nome={nomeExibido(comanda)}
          versao={versao}
          outras={outrasComandas}
          bloqueio={bloqueioDoMovimento("Juntar comandas")}
          onAtualizar={atualizarDados}
          onFeito={terminouMovimento}
        />
      ) : null}
    </>
  );
}
