import type { components } from "@flow4tech/api-client";
import {
  Button,
  EmptyState,
  formatBRL,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  TextField,
  type Tone,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import type { Insumo } from "../estoque/logica";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { data } from "./formatos";
import { Janela } from "./Janela";

const soData = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short" });
const porcento = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 1, signDisplay: "exceptZero" });
const preco = (centavos: number | string, por: string) => `${formatBRL(Number(centavos))}/${por}`;

function Variacao({ valor, limite }: { valor: number; limite: number }) {
  const tom: Tone = valor > limite ? "alert" : valor > 0 ? "warning" : valor < 0 ? "success" : "neutral";
  return <ToneBadge tone={tom}>{valor === 0 ? "Estável" : `${porcento.format(valor)}%`}</ToneBadge>;
}

function MudarLimite({ atual, onFechar }: { atual: number; onFechar: () => void }) {
  const [valor, setValor] = useState(String(atual));
  return (
    <Janela
      titulo="Avisar aumento de preço"
      acao="Salvar"
      onFechar={onFechar}
      enviar={() => {
        const limpo = valor.trim();
        return /^\d{1,3}$/.test(limpo) && Number(limpo) >= 1 && Number(limpo) <= 100
          ? api.PUT("/configuracoes/{chave}", {
              params: { path: { chave: "compras.aumento-percentual" } },
              body: { camada: "unidade", valor: limpo, travado: null, vigenteAPartirDe: null, motivo: null },
            })
          : "Informe um número de 1 a 100.";
      }}
    >
      <TextField
        label="Avisar quando subir mais de (%)"
        hint="Sobre a média das compras anteriores do mesmo fornecedor. Vale para esta unidade."
        inputMode="numeric"
        value={valor}
        onChange={(e) => setValor(e.target.value)}
      />
    </Janela>
  );
}

/** What rose, who sells cheaper and what was paid for each received line (the unit of the session). */
export function Precos({
  fornecedores,
  insumos,
}: {
  fornecedores: readonly components["schemas"]["FornecedorDto"][];
  insumos: readonly Insumo[];
}) {
  const permissoes = usePermissoes();
  const [insumoId, setInsumoId] = useState("");
  const [fornecedorId, setFornecedorId] = useState("");
  const [mudando, setMudando] = useState(false);
  const escolheu = insumoId !== "" || fornecedorId !== "";
  const aumentos = useQuery({
    queryKey: ["compras", "precos", "aumentos"],
    queryFn: async () => {
      const { data } = await api.GET("/compras/precos/aumentos");
      if (!data) {
        throw new Error("aumentos");
      }

      return data;
    },
  });
  const ranking = useQuery({
    queryKey: ["compras", "precos", "ranking", insumoId],
    enabled: insumoId !== "",
    queryFn: async () => {
      const { data } = await api.GET("/compras/precos/ranking", { params: { query: { insumoId } } });
      if (!data) {
        throw new Error("ranking");
      }

      return data;
    },
  });
  const precos = useQuery({
    queryKey: ["compras", "precos", insumoId, fornecedorId],
    enabled: escolheu,
    queryFn: async () => {
      const { data } = await api.GET("/compras/precos", {
        params: { query: { ...(insumoId && { insumoId }), ...(fornecedorId && { fornecedorId }) } },
      });
      if (!data) {
        throw new Error("precos");
      }

      return data;
    },
  });

  if (aumentos.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void aumentos.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar os preços.
      </Notice>
    );
  }

  if (!aumentos.data) {
    return <Skeleton rows={4} label="Carregando os preços" />;
  }

  const { itens } = aumentos.data;
  const limite = Number(aumentos.data.limitePercentual);
  const quantos = new Set(itens.map((a) => a.insumoId)).size;
  return (
    <>
      <SectionCard
        title={
          quantos === 0
            ? "Nenhum insumo ficou mais caro"
            : quantos === 1
              ? "1 insumo ficou mais caro"
              : `${quantos} insumos ficaram mais caros`
        }
        description={`Último preço mais de ${limite}% acima da média das compras anteriores do mesmo fornecedor.`}
        actions={
          permissoes.pode("organizacao:configurar") ? (
            <Button variant="ghost" size="sm" onClick={() => setMudando(true)}>
              Mudar limite
            </Button>
          ) : null
        }
      >
        {itens.length > 0 ? (
          <LogList label="Insumos que ficaram mais caros">
            {itens.map((a) => (
              <LogItem
                key={`${a.insumoId} ${a.fornecedorId}`}
                title={
                  <button
                    type="button"
                    className="cdp-nome est-linha"
                    aria-label={`Comparar fornecedores de ${a.insumo}`}
                    onClick={() => setInsumoId(a.insumoId)}
                  >
                    {a.insumo}
                  </button>
                }
                detail={`${a.fornecedor} · média ${preco(a.mediaCentavos, a.por)}, agora ${preco(a.ultimoCentavos, a.por)}`}
                end={<Variacao valor={Number(a.variacaoPercentual)} limite={limite} />}
              />
            ))}
          </LogList>
        ) : null}
      </SectionCard>

      <SectionCard title="Quem vende mais barato" description="Pelo último preço de cada fornecedor.">
        <Select label="Insumo" value={insumoId} onChange={(e) => setInsumoId(e.target.value)}>
          <option value="">Escolha</option>
          {insumos.map((i) => (
            <option key={i.id} value={i.id}>
              {i.nome}
            </option>
          ))}
        </Select>
        {insumoId === "" ? null : ranking.isError ? (
          <Notice tone="error">Não foi possível comparar os fornecedores.</Notice>
        ) : !ranking.data ? (
          <Skeleton rows={2} label="Comparando os fornecedores" />
        ) : ranking.data.length === 0 ? (
          <p className="cdp-nota">Nenhum fornecedor ativo vendeu este insumo ainda.</p>
        ) : (
          <LogList label="Fornecedores, do mais barato ao mais caro">
            {ranking.data.map((f) => (
              <LogItem
                key={f.fornecedorId}
                title={
                  <>
                    {f.fornecedor} {f.melhorPreco ? <ToneBadge tone="success">Melhor preço</ToneBadge> : null}
                  </>
                }
                detail={`${Number(f.compras) === 1 ? "1 compra" : `${f.compras} compras`} · última em ${soData.format(new Date(f.quando))} · menor já pago ${preco(f.menorCentavos, f.por)}`}
                end={
                  <span className="est-fim">
                    {f.variacaoPercentual === null ? null : (
                      <Variacao valor={Number(f.variacaoPercentual)} limite={limite} />
                    )}
                    <b className="f4-num">{preco(f.ultimoCentavos, f.por)}</b>
                  </span>
                }
              />
            ))}
          </LogList>
        )}
      </SectionCard>

      <SectionCard title="Histórico de preços">
        <Select label="Fornecedor" value={fornecedorId} onChange={(e) => setFornecedorId(e.target.value)}>
          <option value="">Todos</option>
          {fornecedores.map((f) => (
            <option key={f.id} value={f.id}>
              {f.nome}
            </option>
          ))}
        </Select>
        {!escolheu ? (
          <p className="cdp-nota">Escolha um insumo ou um fornecedor para ver o que já foi pago.</p>
        ) : precos.isError ? (
          <Notice tone="error">Não foi possível carregar os preços.</Notice>
        ) : !precos.data ? (
          <Skeleton rows={3} label="Carregando o histórico" />
        ) : precos.data.length === 0 ? (
          <EmptyState title="Nada recebido ainda">Sem compras recebidas para esta escolha.</EmptyState>
        ) : (
          <LogList label="Histórico de preços">
            {precos.data.map((p, n) => (
              <LogItem
                // The list is read again as a whole, never reordered in place.
                // biome-ignore lint/suspicious/noArrayIndexKey: a purchase may have the same item twice
                key={n}
                title={`${p.insumo} · ${p.fornecedor}`}
                detail={`Compra #${p.numero} · ${data.format(new Date(p.quando))}`}
                end={<span className="f4-num">{preco(p.precoCentavos, p.por)}</span>}
              />
            ))}
          </LogList>
        )}
      </SectionCard>
      {mudando ? <MudarLimite atual={limite} onFechar={() => setMudando(false)} /> : null}
    </>
  );
}
