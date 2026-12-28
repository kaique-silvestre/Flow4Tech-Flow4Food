import {
  BottomSheet,
  Button,
  EmptyState,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Skeleton,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type ReactNode, useState } from "react";
import { FornecedorPreferido } from "../estoque/FornecedorPreferido";
import { comSinal, quantidade } from "../estoque/logica";
import type { Permissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { chegaEm, dura, type ItemAPedir as Item, jaPedido, pedirAte, sugestao } from "./formatos";

const insumos = (n: number) => (n === 1 ? "1 insumo" : `${n} insumos`);

function Linha({
  item,
  onEscolher,
  onAbrir,
}: {
  item: Item;
  onEscolher?: (() => void) | undefined;
  /** Opens a draft that already brings the item. */
  onAbrir: (compraId: string) => (() => void) | undefined;
}) {
  const tem = Number(item.disponivel);
  const situacao = [
    tem > 0 ? `Tem ${comSinal(tem, item.unidadeBase)}` : "Acabou",
    `mínimo ${quantidade(Number(item.minimo), item.unidadeBase)}`,
    tem > 0 ? dura(item.duraDias) : null,
  ];
  return (
    <LogItem
      title={item.insumo}
      detail={
        <>
          {situacao.filter(Boolean).join(" · ")}
          {item.aChegar.map((c) => (
            <span key={c.compraId} className="cdp-nota">
              {jaPedido(c, item.unidadeBase, new Date())}
            </span>
          ))}
          {item.aChegar.map((c) => {
            const abrir = c.rascunho ? onAbrir(c.compraId) : undefined;
            return abrir ? (
              <span key={c.compraId} className="cmp-escolher">
                <Button
                  variant="secondary"
                  size="sm"
                  aria-label={`Abrir rascunho #${c.numero} de ${item.insumo}`}
                  onClick={abrir}
                >
                  Abrir rascunho
                </Button>
              </span>
            ) : null;
          })}
          {onEscolher ? (
            <span className="cmp-escolher">
              <Button
                variant="secondary"
                size="sm"
                aria-label={`Escolher fornecedor de ${item.insumo}`}
                onClick={onEscolher}
              >
                Escolher fornecedor
              </Button>
            </span>
          ) : null}
        </>
      }
      end={item.quantidade === null ? null : <strong className="f4-num">{sugestao(item)}</strong>}
    />
  );
}

function Secao({
  titulo,
  descricao,
  prazo,
  itens,
  onEscolher,
  onAbrir,
  children,
}: {
  titulo: string;
  descricao: string;
  prazo?: ReactNode;
  itens: readonly Item[];
  onEscolher?: ((item: Item) => void) | undefined;
  onAbrir: (compraId: string) => (() => void) | undefined;
  /** The main action of the card, after its items. */
  children?: ReactNode;
}) {
  return itens.length === 0 ? null : (
    <SectionCard title={titulo} description={descricao} actions={prazo}>
      <LogList label={titulo}>
        {itens.map((i) => (
          <Linha key={i.insumoId} item={i} onEscolher={onEscolher && (() => onEscolher(i))} onAbrir={onAbrir} />
        ))}
      </LogList>
      {children}
    </SectionCard>
  );
}

/** What is below the minimum in the unit, by supplier, with how much to order and until when (F4-0367, prototype #screen=compras, "A pedir"). */
export function APedir({
  permissoes,
  temFornecedor,
  onNovoFornecedor,
  onPedir,
  onAbrir,
}: {
  permissoes: Permissoes;
  /** Is there an active supplier to choose? */
  temFornecedor: boolean;
  onNovoFornecedor: () => void;
  /** Starts an order with the items of a supplier; absent for who may not write one. */
  onPedir?: ((fornecedorId: string, itens: readonly Item[]) => void) | undefined;
  onAbrir: (compraId: string) => (() => void) | undefined;
}) {
  const [escolhendo, setEscolhendo] = useState<Item>();
  const lista = useQuery({
    queryKey: ["compras", "a-pedir"],
    // Every sale changes it.
    staleTime: 0,
    queryFn: async () => {
      const { data } = await api.GET("/compras/a-pedir");
      if (!data) {
        throw new Error("a-pedir");
      }

      return data;
    },
  });
  if (lista.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void lista.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar o que pedir.
      </Notice>
    );
  }

  if (!lista.data) {
    return <Skeleton rows={4} label="Carregando o que pedir" />;
  }

  const { fornecedores, semFornecedor, jaPedidos } = lista.data;
  const emRascunho = jaPedidos.filter((i) => i.aChegar.some((c) => c.rascunho));
  const total = fornecedores.reduce((n, f) => n + f.itens.length, semFornecedor.length);
  const gerencia = permissoes.pode("fornecedor:gerenciar");
  return (
    <div className="cmp-pedir">
      {total === 0 ? (
        <EmptyState title="Nada a pedir agora">
          {emRascunho.length > 0
            ? "O que está abaixo do mínimo já está num pedido, mas falta enviar os rascunhos abaixo."
            : jaPedidos.length > 0
              ? "O que está abaixo do mínimo já foi pedido."
              : "Nenhum insumo está abaixo do mínimo. O mínimo de cada um fica no Estoque."}
        </EmptyState>
      ) : (
        <p>
          <strong>{insumos(total)} para pedir.</strong> A quantidade já desconta o que está para chegar.
        </p>
      )}
      {fornecedores.map((f) => (
        <Secao
          key={f.fornecedorId}
          titulo={f.fornecedor}
          descricao={f.proximoPedido ? `Para chegar ${chegaEm(f.proximoPedido)}` : "Sem dia fixo de entrega"}
          prazo={
            f.proximoPedido ? (
              <ToneBadge tone={(["alert", "warning"] as const)[Number(f.proximoPedido.emDias)] ?? "neutral"}>
                {pedirAte(f.proximoPedido)}
              </ToneBadge>
            ) : null
          }
          itens={f.itens}
          onAbrir={onAbrir}
        >
          {onPedir ? (
            <div className="cmp-acoes">
              <Button aria-label={`Criar pedido para ${f.fornecedor}`} onClick={() => onPedir(f.fornecedorId, f.itens)}>
                Criar pedido
              </Button>
            </div>
          ) : null}
        </Secao>
      ))}
      <Secao
        titulo="Sem fornecedor"
        descricao="Escolha de quem comprar para o pedido ir ao lugar certo."
        itens={semFornecedor}
        onAbrir={onAbrir}
        onEscolher={gerencia ? (i) => (temFornecedor ? setEscolhendo(i) : onNovoFornecedor()) : undefined}
      />
      <Secao
        titulo="Em rascunho"
        descricao="Falta enviar o pedido ao fornecedor."
        itens={emRascunho}
        onAbrir={onAbrir}
      />
      <Secao
        titulo="Já pedido"
        descricao="Não precisa fazer nada: está para chegar."
        itens={jaPedidos.filter((i) => !emRascunho.includes(i))}
        onAbrir={onAbrir}
      />
      {escolhendo ? (
        <BottomSheet
          open
          onOpenChange={(aberta) => !aberta && setEscolhendo(undefined)}
          title={escolhendo.insumo}
          footer={<Button onClick={() => setEscolhendo(undefined)}>Pronto</Button>}
        >
          <FornecedorPreferido insumoId={escolhendo.insumoId} permissoes={permissoes} />
        </BottomSheet>
      ) : null}
    </div>
  );
}
