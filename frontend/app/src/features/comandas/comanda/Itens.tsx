import { formatBRL, ItemRow, Stepper, ToneBadge } from "@flow4tech/design-system";
import { useState } from "react";
import { type EdicaoDaFila, enfileirarCancelamento, temAcaoViva } from "../../fila/fila";
import { api } from "../../sessao/sessao";
import type { ErroDeApi } from "../dadosDaComanda";
import { AlterarItemSheet } from "../EdicaoSheets";
import { CancelarItemSheet } from "../Folhas";
import { resumoDasOpcoes } from "../opcoes";
import {
  type CodigoDeMotivo,
  type ContaDaComanda,
  type ItemDaConta,
  type ItemEmPreparo,
  precoUnitario,
} from "../rodada";
import type { Comanda } from "../tipos";
import { uuidv7 } from "../uuid";

/** A line charged zero because it is a courtesy or a gift. */
function ehDeCortesia(item: ItemDaConta): boolean {
  return item.tipo === "cortesia" || item.tipo === "brinde";
}

interface ItensProps {
  lancados: readonly ItemDaConta[];
  emPreparo: readonly ItemEmPreparo[];
  conta: ContaDaComanda;
  comandaAberta: boolean;
  podeAlterarItem: boolean;
  podeCancelar: boolean;
  /** This person has some rule of discount, courtesy or gift. */
  comAcoesDeDesconto: boolean;
  onDesconto: (item: ItemDaConta) => void;
  onAlterar: (item: ItemDaConta) => void;
  onCancelar: (item: ItemDaConta) => void;
  onQuantidade: (chave: string, quantidade: number) => void;
  onAjustar: (item: ItemEmPreparo) => void;
}

/** The bill: the launched items, the ones not sent yet, the discount and the service charge. */
export function Itens({
  lancados,
  emPreparo,
  conta,
  comandaAberta,
  podeAlterarItem,
  podeCancelar,
  comAcoesDeDesconto,
  onDesconto,
  onAlterar,
  onCancelar,
  onQuantidade,
  onAjustar,
}: ItensProps) {
  return (
    <div className="comanda-conta">
      {lancados.length === 0 && emPreparo.length === 0 ? (
        <p className="comandas-vazio">Nenhum item ainda. Escolha abaixo.</p>
      ) : null}
      <ul className="conta-itens" aria-label="Itens da conta">
        {lancados.map((i) => (
          <ItemRow
            key={i.id}
            quantity={i.quantidade}
            name={i.produtoNome}
            modifier={
              [i.tipo === "normal" ? "" : i.motivoDoTipo, resumoDasOpcoes(i.opcoes), i.observacao]
                .filter(Boolean)
                .join(" · ") || undefined
            }
            priceCents={ehDeCortesia(i) ? 0 : i.unitarioCentavos}
            promotion={
              i.promocao && !ehDeCortesia(i)
                ? {
                    name: i.promocao.nome,
                    // The bill never takes more than the line (a quantity lowered after the launch keeps the recorded amount).
                    discountCents: Math.min(i.promocao.descontoCentavos, i.unitarioCentavos * i.quantidade),
                  }
                : undefined
            }
            action={
              podeAlterarItem || podeCancelar || (comandaAberta && comAcoesDeDesconto) || ehDeCortesia(i) ? (
                <>
                  {ehDeCortesia(i) ? (
                    <span className="conta-tipo">
                      <ToneBadge tone="warning">{i.tipo === "brinde" ? "Brinde" : "Cortesia"}</ToneBadge>
                    </span>
                  ) : null}
                  {comandaAberta && !ehDeCortesia(i) && comAcoesDeDesconto ? (
                    <button
                      type="button"
                      className="f4-row-action"
                      aria-label={`Desconto em ${i.produtoNome}`}
                      onClick={() => onDesconto(i)}
                    >
                      Desconto
                    </button>
                  ) : null}
                  {podeAlterarItem ? (
                    <button
                      type="button"
                      className="f4-row-action"
                      aria-label={`Alterar ${i.produtoNome}`}
                      onClick={() => onAlterar(i)}
                    >
                      Alterar
                    </button>
                  ) : null}
                  {podeCancelar ? (
                    <button
                      type="button"
                      className="f4-row-action"
                      aria-label={`Cancelar ${i.produtoNome}`}
                      onClick={() => onCancelar(i)}
                    >
                      Cancelar
                    </button>
                  ) : null}
                </>
              ) : undefined
            }
          />
        ))}
        {emPreparo.map((i) => (
          <ItemRow
            key={`preparo-${i.chave}`}
            quantity={i.quantidade}
            name={i.produto.nome}
            modifier={["Não enviado", resumoDasOpcoes(i.opcoes), i.observacao].filter(Boolean).join(" · ")}
            priceCents={precoUnitario(i)}
            action={
              <>
                <Stepper
                  label={i.produto.nome}
                  value={i.quantidade}
                  min={0}
                  onChange={(q) => onQuantidade(i.chave, q)}
                />
                <button
                  type="button"
                  className="f4-row-action"
                  aria-label={`Ajustar ${i.produto.nome}`}
                  onClick={() => onAjustar(i)}
                >
                  Ajustar
                </button>
              </>
            }
          />
        ))}
      </ul>
      {(conta.descontoCentavos ?? 0) > 0 ? (
        <p className="conta-taxa f4-num" role="group" aria-label="Desconto da conta">
          Desconto <span>−{formatBRL(conta.descontoCentavos ?? 0)}</span>
        </p>
      ) : null}
      {conta.taxaServicoCentavos > 0 ? (
        <p className="conta-taxa f4-num">
          Serviço <span>{formatBRL(conta.taxaServicoCentavos)}</span>
        </p>
      ) : null}
    </div>
  );
}

interface ArgumentosDosItens {
  comandaId: string;
  comanda: Comanda | undefined;
  versao: { current: number };
  atualizarDados: () => Promise<void>;
  setAviso: (aviso: string | null) => void;
}

/** The change and the cancel of one launched item: which one is open and what the server answered. */
export function useEdicaoDeItens({ comandaId, comanda, versao, atualizarDados, setAviso }: ArgumentosDosItens) {
  const [itemParaAlterar, setItemParaAlterar] = useState<ItemDaConta | null>(null);
  const [paraCancelar, setParaCancelar] = useState<ItemDaConta | null>(null);
  const [cancelando, setCancelando] = useState(false);
  const [erroCancelar, setErroCancelar] = useState<string | undefined>(undefined);

  async function cancelarItem(item: ItemDaConta, motivo: CodigoDeMotivo, texto: string) {
    setErroCancelar(undefined);
    // With an earlier action of this comanda still waiting in the queue, the cancel goes behind it (it could otherwise reach the server first).
    if (temAcaoViva(comandaId)) {
      enfileirarCancelamento({
        acaoId: uuidv7(),
        comandaId,
        itemId: item.id,
        motivo,
        texto: texto === "" ? null : texto,
        titulo: `Cancelar item · ${comanda?.numeroTexto ?? ""}`.trim(),
        detalhe: `${item.produtoNome} · ${item.quantidade}`,
      });
      setParaCancelar(null);
      setAviso("Há ações desta comanda esperando na fila. O cancelamento entrou atrás delas e será enviado em ordem.");
      return;
    }

    setCancelando(true);
    try {
      const { data, response, error } = await api.POST("/comandas/{comandaId}/itens/{itemId}/cancelar", {
        params: { path: { comandaId, itemId: item.id } },
        body: { versao: versao.current, motivo, texto: texto === "" ? null : texto },
      });
      if (data) {
        versao.current = Number(data.comandaVersao);
        setParaCancelar(null);
        await atualizarDados();
        return;
      }

      const codigo = (error as ErroDeApi)?.codigo;
      if (response.status === 409 && codigo === "versao-desatualizada") {
        await atualizarDados();
        setErroCancelar("Esta comanda foi alterada em outro aparelho. Atualizamos; tente de novo.");
      } else if (response.status === 409 && codigo === "valor-ja-recebido") {
        setErroCancelar("Este item já foi pago na conta e não pode ser cancelado.");
      } else if (response.status === 409 && codigo === "item-ja-cancelado") {
        setParaCancelar(null);
        await atualizarDados();
      } else if (response.status === 403) {
        setErroCancelar("Você não tem permissão para cancelar itens.");
      } else {
        setErroCancelar("Não foi possível cancelar o item. Tente de novo.");
      }
    } catch {
      setErroCancelar("Sem conexão. Tente de novo.");
    } finally {
      setCancelando(false);
    }
  }

  return {
    itemParaAlterar,
    setItemParaAlterar,
    paraCancelar,
    setParaCancelar,
    cancelando,
    erroCancelar,
    setErroCancelar,
    cancelarItem,
  };
}

interface FolhasDosItensProps {
  edicao: ReturnType<typeof useEdicaoDeItens>;
  editar: (edicao: EdicaoDaFila, titulo: string, detalhe: string) => void;
}

export function FolhasDosItens({ edicao, editar }: FolhasDosItensProps) {
  const {
    itemParaAlterar,
    setItemParaAlterar,
    paraCancelar,
    setParaCancelar,
    cancelando,
    erroCancelar,
    setErroCancelar,
    cancelarItem,
  } = edicao;
  return (
    <>
      <AlterarItemSheet
        item={itemParaAlterar}
        onOpenChange={(aberto) => {
          if (!aberto) {
            setItemParaAlterar(null);
          }
        }}
        onSalvar={(quantidade, observacao) => {
          if (itemParaAlterar) {
            editar(
              { tipo: "item", itemId: itemParaAlterar.id, quantidade, observacao },
              "Alterar item",
              `${itemParaAlterar.produtoNome} · ${quantidade}`,
            );
          }

          setItemParaAlterar(null);
        }}
      />
      <CancelarItemSheet
        item={paraCancelar}
        onOpenChange={(aberto) => {
          if (!aberto) {
            setParaCancelar(null);
            setErroCancelar(undefined);
          }
        }}
        enviando={cancelando}
        erro={erroCancelar}
        onCancelar={(motivo, texto) => paraCancelar && void cancelarItem(paraCancelar, motivo, texto)}
      />
    </>
  );
}
