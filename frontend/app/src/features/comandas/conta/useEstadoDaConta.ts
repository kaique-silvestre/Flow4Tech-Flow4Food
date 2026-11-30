import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "../../sessao/sessao";
import { type ErroDeApi, useRegrasDeDesconto } from "../dadosDaComanda";
import { ACOES_DE_DESCONTO, type PedidoDeDesconto, textoDaFalha } from "../desconto";
import type { ItemDaConta } from "../rodada";

interface Argumentos {
  comandaId: string;
  /** This person sees comandas. */
  pode: boolean;
  versao: { current: number };
  atualizarDados: () => Promise<void>;
}

/** What is open on the bill of one comanda (discount, refund, closing, pre-bill, receipt) and the write of a discount. The split is the menu's state and is added by the screen. */
export function useEstadoDaConta({ comandaId, pode, versao, atualizarDados }: Argumentos) {
  const queryClient = useQueryClient();
  const regras = useRegrasDeDesconto(pode);
  const [fechando, setFechando] = useState(false);
  const [preConta, setPreConta] = useState(false);
  const [recibo, setRecibo] = useState(false);
  const [alvo, setAlvo] = useState<{ item: ItemDaConta | null } | null>(null);
  const [aplicando, setAplicando] = useState(false);
  const [erro, setErro] = useState<string | undefined>(undefined);
  const [estornando, setEstornando] = useState(false);

  /** Discount, courtesy and gift need the server now (the engine decides the limit with the server's numbers): never queued, and a refusal does not say what the limit is. */
  async function aplicar(pedido: PedidoDeDesconto) {
    setErro(undefined);
    setAplicando(true);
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
        setAlvo(null);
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
        setAlvo(null);
        await atualizarDados();
        return;
      }

      setErro(textoDaFalha(response.status, falha?.codigo));
    } catch {
      setErro("Sem conexão. Desconto, cortesia e brinde precisam do servidor.");
    } finally {
      setAplicando(false);
    }
  }

  return {
    /** The bill is being closed (the close sheet is open): the screen must stay, even when the live list already dropped the comanda. */
    fechamento: { aberto: fechando, setAberto: setFechando },
    preConta: { aberta: preConta, setAberta: setPreConta },
    recibo: {
      aberto: recibo,
      abrir: () => {
        setRecibo(true);
        void queryClient.invalidateQueries({ queryKey: ["comandas"] });
      },
    },
    desconto: {
      /** What this person has some rule for; empty hides every discount action. */
      acoes: ACOES_DE_DESCONTO.filter((a) => regras[a]),
      temDesconto: regras.desconto,
      alvo,
      enviando: aplicando,
      erro,
      /** On one item, or on the whole comanda (null). */
      abrir: (item: ItemDaConta | null) => {
        setErro(undefined);
        setAlvo({ item });
      },
      fechar: () => {
        setAlvo(null);
        setErro(undefined);
      },
      aplicar,
    },
    estorno: { aberto: estornando, setAberto: setEstornando },
  };
}

/** The whole state of the bill the "Conta" tab and the sheets read: what `useEstadoDaConta` holds plus the split, which the menu of the comanda opens. */
export type EstadoDaConta = ReturnType<typeof useEstadoDaConta> & {
  divisao: { aberta: boolean; abrir: () => void; fechar: () => void };
};
