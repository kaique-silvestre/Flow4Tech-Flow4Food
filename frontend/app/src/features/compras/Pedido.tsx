import { MoneyField, Select, Textarea, TextField } from "@flow4tech/design-system";
import { useRef, useState } from "react";
import { uuidv7 } from "../comandas/uuid";
import { type Insumo, lerQuantidade } from "../estoque/logica";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { type Compra, diaNoCampo, type Fornecedor, type ItemAPedir, nome } from "./formatos";
import { Janela } from "./Janela";
import { LINHA, type Linha, Linhas } from "./Linhas";

const naCaixa = (valor: number | string | null) => String(valor ?? "").replace(".", ",");

/** Writes a new order to a supplier or changes one that has not arrived (F4-0368). Saving keeps a draft: sending it is another step. */
export function Pedido({
  compra,
  fornecedorId: doFornecedor = "",
  itens = [],
  fornecedores,
  insumos,
  onFechar,
  onFeito,
}: {
  /** The order to change; without it, a new one. */
  compra?: Compra;
  /** A new order can start from what is below the minimum. */
  fornecedorId?: string;
  itens?: readonly ItemAPedir[];
  fornecedores: readonly Fornecedor[];
  insumos: readonly Insumo[];
  onFechar: () => void;
  onFeito: (compra: Compra) => void;
}) {
  const permissoes = usePermissoes();
  const entregaDe = (id: string) => fornecedores.find((f) => f.id === id)?.proximoPedido?.entregaEm ?? "";
  const [fornecedorId, setFornecedorId] = useState(compra?.fornecedorId ?? doFornecedor);
  const [previsto, setPrevisto] = useState(compra ? diaNoCampo(compra.previstoPara) : entregaDe(doFornecedor));
  const [vence, setVence] = useState(compra?.venceEm ?? "");
  const [observacao, setObservacao] = useState(compra?.observacao ?? "");
  const [linhas, setLinhas] = useState<Linha[]>(() => {
    const iniciais = compra
      ? compra.itens.map((i) => ({
          insumoId: i.insumoId,
          quantia: naCaixa(i.quantidade),
          medida: i.medida ?? i.unidadeBase,
          valor: i.semPreco ? "" : String(i.valorTotalCentavos ?? ""),
        }))
      : itens.map((i) => ({
          insumoId: i.insumoId,
          quantia: naCaixa(i.quantidade),
          medida: i.medida ?? i.unidadeBase,
          valor: "",
        }));
    return (iniciais.length > 0 ? iniciais : [LINHA]).map((l, n) => ({ ...l, chave: n }));
  });
  // The same key while nothing typed changes, so trying again after a lost answer never orders twice.
  const chave = useRef(uuidv7());
  const mudando =
    <T,>(mudar: (valor: T) => void) =>
    (valor: T) => {
      chave.current = uuidv7();
      mudar(valor);
    };

  function enviar() {
    const lidos = linhas.map((l) => ({
      insumoId: l.insumoId,
      quantidade: lerQuantidade(l.quantia),
      medida: l.medida,
      valorTotalCentavos: l.valor === "" ? null : Number(l.valor),
    }));
    if (!fornecedorId || lidos.some((i) => !i.insumoId || i.quantidade === null)) {
      return "Escolha o fornecedor e preencha insumo e quantidade de cada linha.";
    }

    const conteudo = {
      itens: lidos as { insumoId: string; quantidade: number; medida: string; valorTotalCentavos: number | null }[],
      // A day is enough for an order; noon is the same day wherever it is read in the country.
      previstoPara: previsto ? new Date(`${previsto}T12:00`).toISOString() : null,
      venceEm: vence || null,
      observacao: observacao.trim() || null,
    };
    return compra
      ? api.PUT("/compras/{id}/pedido", {
          params: { path: { id: compra.id } },
          body: { ...conteudo, versao: Number(compra.versao) },
        })
      : api.POST("/compras/pedidos", { body: { ...conteudo, fornecedorId, chave: chave.current } });
  }

  return (
    <Janela
      titulo={compra ? `Editar ${nome(compra).toLowerCase()}` : "Novo pedido"}
      acao="Salvar rascunho"
      onFechar={onFechar}
      onFeito={onFeito}
      enviar={enviar}
    >
      <p>
        {compra?.situacao === "aguardando"
          ? "O fornecedor já tem este pedido. Se você mudar, ele volta a rascunho para ser enviado de novo."
          : "Confira o que pedir. Nada vai ao fornecedor ao salvar."}
      </p>
      {compra ? null : (
        <Select
          label="Fornecedor"
          value={fornecedorId}
          onChange={(e) => {
            mudando(setFornecedorId)(e.target.value);
            setPrevisto(entregaDe(e.target.value));
          }}
        >
          <option value="">Escolha</option>
          {fornecedores
            .filter((f) => f.ativo)
            .map((f) => (
              <option key={f.id} value={f.id}>
                {f.nome}
              </option>
            ))}
        </Select>
      )}
      <TextField
        label="Entrega prevista (opcional)"
        type="date"
        value={previsto}
        onChange={(e) => mudando(setPrevisto)(e.target.value)}
      />
      <Linhas
        linhas={linhas}
        insumos={insumos}
        fornecidos={fornecedores.find((f) => f.id === fornecedorId)?.insumoIds ?? []}
        // The value was of the quantity it was read with: without one, the server uses the last price.
        mudar={mudando((novas: Linha[]) =>
          setLinhas(
            novas.map((l) => {
              const antes = linhas.find((x) => x.chave === l.chave);
              return antes && antes !== l ? { ...l, valor: "" } : l;
            }),
          ),
        )}
      />
      <details className="est-mais">
        <summary>Mais opções</summary>
        <div className="est-campos">
          <Textarea
            label="Observação"
            hint="O fornecedor lê no PDF do pedido."
            rows={3}
            maxLength={500}
            value={observacao}
            onChange={(e) => mudando(setObservacao)(e.target.value)}
          />
          <TextField label="Vencimento" type="date" value={vence} onChange={(e) => mudando(setVence)(e.target.value)} />
          {permissoes.pode("compra:ver-precos")
            ? linhas.map((l, n) => (
                <MoneyField
                  key={l.chave}
                  label={`Valor do item ${n + 1}`}
                  hint={`${insumos.find((i) => i.id === l.insumoId)?.nome ?? "Sem insumo"}. Vazio: vale o último preço pago.`}
                  digits={l.valor}
                  onDigitsChange={(valor) =>
                    mudando(setLinhas)(linhas.map((x) => (x.chave === l.chave ? { ...x, valor } : x)))
                  }
                />
              ))
            : null}
        </div>
      </details>
    </Janela>
  );
}
