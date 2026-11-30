import { useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useState } from "react";
import type { EdicaoDaFila } from "../../fila/fila";
import { api } from "../../sessao/sessao";
import type { ErroDeApi } from "../dadosDaComanda";
import {
  type AcaoDoMenu,
  CancelarComandaSheet,
  DadosDaComandaSheet,
  MenuDaComandaSheet,
  RenomearSheet,
  TrocarGarcomSheet,
} from "../EdicaoSheets";
import { useGarcons } from "../historico";
import { JuntarSheet, TransferirSheet } from "../MovimentoSheets";
import type { CodigoDeMotivo, ItemDaConta } from "../rodada";
import { type Comanda, nomeExibido } from "../tipos";
import { HistoricoDaComanda } from "./Historico";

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
      ["estornar", "pagamento:ver"],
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
  const [folhaMenu, setFolhaMenu] = useState(false);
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
    setFolhaMenu(false);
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
    folhaMenu,
    setFolhaMenu,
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

interface FolhasProps {
  menu: ReturnType<typeof useMenuDaComanda>;
  acoes: AcaoDoMenu[];
  comanda: Comanda;
  lancados: ItemDaConta[];
  outrasComandas: Comanda[];
  pode: (permissao: string) => boolean;
  versao: { current: number };
  /** An earlier action of this comanda is still waiting in the queue. */
  filaDaComanda: boolean;
  /** Why a move cannot go now, in words, or null. */
  bloqueioDoMovimento: (oQue: string) => string | null;
  atualizarDados: () => Promise<void>;
  editar: (edicao: EdicaoDaFila, titulo: string, detalhe: string) => void;
}

/** The menu of the comanda and the sheets it opens, except the ones of the bill (split, discount, refund). */
export function FolhasDoMenu({
  menu,
  acoes,
  comanda,
  lancados,
  outrasComandas,
  pode,
  versao,
  filaDaComanda,
  bloqueioDoMovimento,
  atualizarDados,
  editar,
}: FolhasProps) {
  const {
    folhaMenu,
    setFolhaMenu,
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
  } = menu;
  const comandaId = comanda.id;
  return (
    <>
      <MenuDaComandaSheet open={folhaMenu} onOpenChange={setFolhaMenu} acoes={acoes} onEscolher={aoEscolherNoMenu} />
      <RenomearSheet
        open={folhaNome}
        onOpenChange={setFolhaNome}
        comanda={comanda}
        onSalvar={(identificacao) => {
          editar({ tipo: "nome", identificacao }, "Renomear", identificacao);
          setFolhaNome(false);
        }}
      />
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
      <HistoricoDaComanda
        comandaId={comandaId}
        open={folhaHistorico}
        onOpenChange={setFolhaHistorico}
        pode={pode("comanda:ver") && pode("comanda:ver-historico")}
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
      <CancelarComandaSheet
        open={folhaCancelarComanda}
        onOpenChange={setFolhaCancelarComanda}
        numeroTexto={comanda.numeroTexto}
        bloqueio={
          !navigator.onLine
            ? "Sem conexão. Cancelar a comanda precisa do servidor."
            : filaDaComanda
              ? "Há ações desta comanda na fila. Cancele depois que forem enviadas."
              : null
        }
        enviando={cancelandoComanda}
        erro={erroCancelarComanda}
        onCancelar={(motivo, texto) => void cancelarComanda(motivo, texto)}
      />
    </>
  );
}
