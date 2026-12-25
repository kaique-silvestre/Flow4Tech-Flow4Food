import type { components } from "@flow4tech/api-client";
import {
  Button,
  EmptyState,
  formatBRL,
  MoneyField,
  Notice,
  Select,
  Skeleton,
  Tag,
  TextField,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { useContasFinanceiras } from "./ContasFinanceiras";
import { Janela } from "./Janela";
import { dia, hojeIso } from "./logica";
import type { Categoria } from "./NovaConta";
import { ReceberTodas } from "./ReceberTodas";

type Grupo = components["schemas"]["RepasseAgrupadoDto"];

const nomeDaOperadora = (operadora: string) => operadora || "Sem operadora";

function Baixa({
  grupo,
  categorias,
  onFechar,
}: {
  grupo: Grupo;
  categorias: readonly Categoria[];
  onFechar: () => void;
}) {
  const contas = useContasFinanceiras();
  const itens = useQuery({
    queryKey: ["financeiro", "receber", "itens", grupo.operadora, grupo.previstoEm],
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/contas-a-receber", {
        params: {
          query: { situacao: "aberta", operadora: grupo.operadora, de: grupo.previstoEm, ate: grupo.previstoEm },
        },
      });
      if (!data) {
        throw new Error("itens");
      }

      return data.filter((c) => c.operadora === grupo.operadora);
    },
  });
  const previsto = Number(grupo.liquidoCentavos);
  const [valor, setValor] = useState(String(previsto));
  const [destino, setDestino] = useState("");
  const [data, setData] = useState(hojeIso());
  const [categoriaId, setCategoriaId] = useState("");
  const ativas = (contas.data ?? []).filter((c) => c.ativa);
  const conta = destino || ativas[0]?.id || "";
  const diferenca = (Number(valor) || 0) - previsto;
  return (
    <Janela
      titulo={`Baixa do repasse: ${nomeDaOperadora(grupo.operadora)}`}
      descricao={`Previsto para ${dia(grupo.previstoEm)}: ${formatBRL(previsto)} líquido em ${grupo.quantidade} recebíveis. Se o valor recebido for diferente, a diferença vira um lançamento de ajuste.`}
      acao="Dar baixa"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => {
        const centavos = Number(valor);
        if (!itens.data?.length) {
          return "Os recebíveis ainda não carregaram.";
        }

        if (!(centavos > 0)) {
          return "Informe o valor recebido.";
        }

        if (!conta) {
          return "Escolha a conta de destino.";
        }

        if (diferenca !== 0 && !categoriaId) {
          return "Escolha a categoria do ajuste da diferença.";
        }

        return api.POST("/financeiro/contas-a-receber/baixas", {
          body: {
            contasAReceberIds: itens.data.map((c) => c.id),
            valorRecebidoCentavos: centavos,
            contaFinanceiraId: conta,
            recebidoEm: data,
            ...(diferenca !== 0 ? { categoriaDoAjusteId: categoriaId } : {}),
          },
        });
      }}
    >
      <MoneyField label="Valor recebido" digits={valor} onDigitsChange={setValor} />
      <Select label="Conta de destino" value={conta} onChange={(e) => setDestino(e.target.value)}>
        {ativas.map((c) => (
          <option key={c.id} value={c.id}>
            {c.nome}
          </option>
        ))}
      </Select>
      <TextField label="Recebido em" type="date" lang="pt-BR" value={data} onChange={(e) => setData(e.target.value)} />
      {diferenca !== 0 ? (
        <>
          <Notice tone="warning">
            {diferenca < 0 ? "Faltou" : "Sobrou"} {formatBRL(Math.abs(diferenca))} em relação ao previsto.
          </Notice>
          <Select label="Categoria do ajuste" value={categoriaId} onChange={(e) => setCategoriaId(e.target.value)}>
            <option value="">Escolha</option>
            {categorias.map((c) => (
              <option key={c.id} value={c.id}>
                {c.nome}
              </option>
            ))}
          </Select>
        </>
      ) : null}
    </Janela>
  );
}

/** Card and voucher receivables grouped by operator and expected date; the settlement is the "Dar baixa" of a group. */
function Repasses({ categorias }: { categorias: readonly Categoria[] }) {
  const permissoes = usePermissoes();
  const baixa = permissoes.pode("conta-receber:baixar");
  const [aberto, setAberto] = useState<Grupo>();
  const consulta = useQuery({
    queryKey: ["financeiro", "receber", "repasses"],
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/contas-a-receber/repasses");
      if (!data) {
        throw new Error("repasses");
      }

      return data;
    },
  });
  if (consulta.isPending) {
    return <Skeleton rows={4} label="Carregando os repasses" />;
  }

  if (!consulta.data) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar os repasses a receber.
      </Notice>
    );
  }

  if (consulta.data.length === 0) {
    return (
      <EmptyState title="Nenhum repasse a receber">
        Os pagamentos por cartão ou vale aparecem aqui, agrupados por operadora e data prevista.
      </EmptyState>
    );
  }

  return (
    <>
      <ul className="cdp-lista" aria-label="Repasses a receber">
        {consulta.data.map((g) => {
          const nome = nomeDaOperadora(g.operadora);
          return (
            <li key={`${g.operadora}|${g.previstoEm}`} className="cdp-linha">
              <div className="cdp-topo fin-conta">
                <span>{nome}</span>
                <Tag>{dia(g.previstoEm)}</Tag>
                <span>{g.quantidade === 1 ? "1 recebível" : `${g.quantidade} recebíveis`}</span>
                <span className="f4-num">
                  Bruto {formatBRL(Number(g.brutoCentavos))}, taxa {formatBRL(Number(g.taxaCentavos))}
                </span>
                <strong className="f4-num fin-conta-saldo">{formatBRL(Number(g.liquidoCentavos))}</strong>
                {baixa ? (
                  <span className="cdp-acoes fin-conta-acoes">
                    <Button
                      variant="secondary"
                      size="sm"
                      aria-label={`Dar baixa em ${nome} de ${dia(g.previstoEm)}`}
                      onClick={() => setAberto(g)}
                    >
                      Dar baixa
                    </Button>
                  </span>
                ) : null}
              </div>
            </li>
          );
        })}
      </ul>
      {aberto ? <Baixa grupo={aberto} categorias={categorias} onFechar={() => setAberto(undefined)} /> : null}
    </>
  );
}

/** The unified receivables (all origins, with totals and one-off accounts) above the card transfers by operator. */
export function Receber({ categorias }: { categorias: readonly Categoria[] }) {
  const permissoes = usePermissoes();
  return (
    <>
      <ReceberTodas
        categorias={categorias}
        podeCriar={permissoes.pode("conta-receber:criar")}
        podeReceber={permissoes.pode("conta-receber:baixar")}
      />
      <h3>Repasses por operadora</h3>
      <Repasses categorias={categorias} />
    </>
  );
}
