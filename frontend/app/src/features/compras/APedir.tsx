import type { components } from "@flow4tech/api-client";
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
import { useState } from "react";
import { FornecedorPreferido } from "../estoque/FornecedorPreferido";
import { comSinal, quantidade } from "../estoque/logica";
import type { Permissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { chegaEm, dura, jaPedido, pedirAte, sugestao } from "./formatos";

type Item = components["schemas"]["ItemAPedirDto"];

const insumos = (n: number) => (n === 1 ? "1 insumo" : `${n} insumos`);

function Linha({ item, onEscolher }: { item: Item; onEscolher?: (() => void) | undefined }) {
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

/** What is below the minimum in the unit, by supplier, with how much to order and until when (F4-0367, prototype #screen=compras, "A pedir"). */
export function APedir({
  permissoes,
  temFornecedor,
  onNovoFornecedor,
}: {
  permissoes: Permissoes;
  /** Is there an active supplier to choose? */
  temFornecedor: boolean;
  onNovoFornecedor: () => void;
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
  const total = fornecedores.reduce((n, f) => n + f.itens.length, semFornecedor.length);
  const gerencia = permissoes.pode("fornecedor:gerenciar");
  return (
    <div className="cmp-pedir">
      {total === 0 ? (
        <EmptyState title="Nada a pedir agora">
          {jaPedidos.length > 0
            ? "O que está abaixo do mínimo já foi pedido."
            : "Nenhum insumo está abaixo do mínimo. O mínimo de cada um fica no Estoque."}
        </EmptyState>
      ) : (
        <p>
          <strong>{insumos(total)} para pedir.</strong> A quantidade já desconta o que está para chegar.
        </p>
      )}
      {fornecedores.map((f) => (
        <SectionCard
          key={f.fornecedorId}
          title={f.fornecedor}
          description={f.proximoPedido ? `Para chegar ${chegaEm(f.proximoPedido)}` : "Sem dia fixo de entrega"}
          actions={
            f.proximoPedido ? (
              <ToneBadge tone={(["alert", "warning"] as const)[Number(f.proximoPedido.emDias)] ?? "neutral"}>
                {pedirAte(f.proximoPedido)}
              </ToneBadge>
            ) : null
          }
        >
          <LogList label={`Pedir a ${f.fornecedor}`}>
            {f.itens.map((i) => (
              <Linha key={i.insumoId} item={i} />
            ))}
          </LogList>
        </SectionCard>
      ))}
      {semFornecedor.length > 0 ? (
        <SectionCard title="Sem fornecedor" description="Escolha de quem comprar para o pedido ir ao lugar certo.">
          <LogList label="Sem fornecedor">
            {semFornecedor.map((i) => (
              <Linha
                key={i.insumoId}
                item={i}
                onEscolher={gerencia ? () => (temFornecedor ? setEscolhendo(i) : onNovoFornecedor()) : undefined}
              />
            ))}
          </LogList>
        </SectionCard>
      ) : null}
      {jaPedidos.length > 0 ? (
        <SectionCard title="Já pedido" description="Não precisa fazer nada: está para chegar.">
          <LogList label="Já pedido">
            {jaPedidos.map((i) => (
              <Linha key={i.insumoId} item={i} />
            ))}
          </LogList>
        </SectionCard>
      ) : null}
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
