import type { components } from "@flow4tech/api-client";
import {
  Button,
  Chip,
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
import { api } from "../sessao/sessao";
import { useContasFinanceiras } from "./ContasFinanceiras";
import { Janela } from "./Janela";
import { dia, hojeIso } from "./logica";

type Item = components["schemas"]["ItemAReceberDto"];

const SITUACOES = [
  ["prevista", "A vencer"],
  ["atrasada", "Atrasadas"],
  ["recebida", "Recebidas"],
  ["cancelada", "Canceladas"],
] as const;
const ORIGENS: Record<string, string> = { repasse: "Repasse", avulsa: "Avulsa", fiado: "Fiado" };

function NovaAvulsa({ onFechar }: { onFechar: () => void }) {
  // The screen's own list holds the expense categories only; the revenue ones are asked for here.
  const consulta = useQuery({
    queryKey: ["financeiro", "categorias", "receita"],
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/categorias", { params: { query: { tipo: "receita" } } });
      if (!data) {
        throw new Error("categorias");
      }

      return data;
    },
  });
  const receitas = (consulta.data ?? []).filter((c) => c.ativo && c.tipo === "receita");
  const [descricao, setDescricao] = useState("");
  const [valor, setValor] = useState("");
  const [vence, setVence] = useState(hojeIso());
  const [categoriaId, setCategoriaId] = useState("");
  return (
    <Janela
      titulo="Nova conta a receber"
      descricao="Uma receita combinada que ainda não entrou: aluguel de espaço, evento, patrocínio."
      acao="Criar conta"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => {
        if (!descricao.trim()) {
          return "Descreva a conta.";
        }

        if (!(Number(valor) > 0)) {
          return "Informe o valor.";
        }

        if (!categoriaId) {
          return "Escolha a categoria de receita.";
        }

        return api.POST("/financeiro/contas-a-receber/avulsas", {
          body: {
            descricao: descricao.trim(),
            valorCentavos: Number(valor),
            venceEm: vence,
            categoriaDeReceitaId: categoriaId,
          },
        });
      }}
    >
      <TextField label="Descrição" value={descricao} onChange={(e) => setDescricao(e.target.value)} />
      <MoneyField label="Valor" digits={valor} onDigitsChange={setValor} />
      <TextField label="Vence em" type="date" lang="pt-BR" value={vence} onChange={(e) => setVence(e.target.value)} />
      <Select label="Categoria de receita" value={categoriaId} onChange={(e) => setCategoriaId(e.target.value)}>
        <option value="">Escolha</option>
        {receitas.map((c) => (
          <option key={c.id} value={c.id}>
            {c.nome}
          </option>
        ))}
      </Select>
      {consulta.isError ? <Notice tone="error">Não foi possível carregar as categorias de receita.</Notice> : null}
    </Janela>
  );
}

const CHAVE_PRAZO = "fiado.prazo-dias";

function PrazoPadrao({ onFechar }: { onFechar: () => void }) {
  const consulta = useQuery({
    queryKey: ["financeiro", "receber", "prazo-padrao"],
    gcTime: 0,
    queryFn: async () => {
      const { data } = await api.GET("/configuracoes");
      const opcao = data?.find((c) => c.chave === CHAVE_PRAZO);
      if (!opcao) {
        throw new Error("configuracao");
      }

      return opcao.valor;
    },
  });
  const [digitado, setDigitado] = useState<string>();
  const valor = digitado ?? consulta.data ?? "";
  return (
    <Janela
      titulo="Prazo padrão do fiado"
      descricao="Dias para o cliente pagar uma venda fiada nova. Cada cliente pode ter um prazo próprio."
      acao="Salvar prazo"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => {
        const dias = Number(valor);
        if (consulta.data === undefined || !Number.isInteger(dias) || dias < 1 || dias > 365) {
          return "Informe de 1 a 365 dias.";
        }

        return api.PUT("/configuracoes/{chave}", {
          params: { path: { chave: CHAVE_PRAZO } },
          body: { camada: "organizacao", valor: String(dias), travado: null, vigenteAPartirDe: null, motivo: null },
        });
      }}
    >
      {consulta.isError ? <Notice tone="error">Não foi possível carregar o prazo.</Notice> : null}
      <TextField
        label="Prazo em dias"
        type="number"
        inputMode="numeric"
        value={valor}
        disabled={consulta.data === undefined}
        onChange={(e) => setDigitado(e.target.value)}
      />
    </Janela>
  );
}

function ReceberAvulsa({ item, onFechar }: { item: Item; onFechar: () => void }) {
  const contas = useContasFinanceiras();
  const saldo = Number(item.saldoCentavos);
  const [valor, setValor] = useState(String(saldo));
  const [destino, setDestino] = useState("");
  const [data, setData] = useState(hojeIso());
  const ativas = (contas.data ?? []).filter((c) => c.ativa);
  const conta = destino || ativas[0]?.id || "";
  return (
    <Janela
      titulo={`Receber: ${item.descricao}`}
      descricao={`Saldo ${formatBRL(saldo)}. Receber menos que o saldo deixa a conta aberta com o resto.`}
      acao="Receber"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => {
        const centavos = Number(valor);
        if (!(centavos > 0) || centavos > saldo) {
          return "Informe um valor de até o saldo.";
        }

        if (!conta) {
          return "Escolha a conta de destino.";
        }

        return api.POST("/financeiro/contas-a-receber/avulsas/{id}/recebimentos", {
          params: { path: { id: item.id } },
          body: { valorCentavos: centavos, contaFinanceiraId: conta, recebidoEm: data },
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
    </Janela>
  );
}

function CancelarAvulsa({ item, onFechar }: { item: Item; onFechar: () => void }) {
  const [motivo, setMotivo] = useState("");
  return (
    <Janela
      titulo={`Cancelar: ${item.descricao}`}
      descricao="O que já foi recebido continua lançado. O saldo restante deixa de ser esperado."
      acao="Cancelar conta"
      perigo
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => {
        if (!motivo.trim()) {
          return "Diga o motivo do cancelamento.";
        }

        return api.POST("/financeiro/contas-a-receber/avulsas/{id}/cancelamento", {
          params: { path: { id: item.id } },
          body: { motivo: motivo.trim() },
        });
      }}
    >
      <TextField label="Motivo" value={motivo} onChange={(e) => setMotivo(e.target.value)} />
    </Janela>
  );
}

/** Every receivable (card transfers, one-off, store credit) in one list with totals by situation; filters by situation, origin and due date. */
export function ReceberTodas({ podeCriar, podeReceber }: { podeCriar: boolean; podeReceber: boolean }) {
  const [situacao, setSituacao] = useState("");
  const [origem, setOrigem] = useState("");
  const [de, setDe] = useState("");
  const [ate, setAte] = useState("");
  const [janela, setJanela] = useState<{ tipo: "nova" | "prazo" } | { tipo: "receber" | "cancelar"; item: Item }>();
  const consulta = useQuery({
    queryKey: ["financeiro", "receber", "todas", situacao, origem, de, ate],
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/contas-a-receber/todas", {
        params: {
          query: {
            ...(situacao ? { situacao } : {}),
            ...(origem ? { origem } : {}),
            ...(de ? { de } : {}),
            ...(ate ? { ate } : {}),
          },
        },
      });
      if (!data) {
        throw new Error("todas");
      }

      return data;
    },
  });
  const fechar = () => setJanela(undefined);
  const totais = new Map((consulta.data?.totais ?? []).map((t) => [t.situacao, t]));
  return (
    <section className="fin-conta" aria-label="Contas a receber">
      <div className="cdp-acoes fin-conta-acoes">
        {SITUACOES.map(([chave, nome]) => (
          <Chip
            key={chave}
            selected={situacao === chave}
            count={Number(totais.get(chave)?.quantidade ?? 0)}
            onClick={() => setSituacao(situacao === chave ? "" : chave)}
          >
            {nome}
          </Chip>
        ))}
        {podeCriar ? (
          <Button size="sm" onClick={() => setJanela({ tipo: "nova" })}>
            Nova conta a receber
          </Button>
        ) : null}
        {podeCriar ? (
          <Button size="sm" variant="secondary" onClick={() => setJanela({ tipo: "prazo" })}>
            Prazo padrão do fiado
          </Button>
        ) : null}
      </div>
      <div className="cdp-acoes fin-conta-acoes">
        <Select label="Origem" value={origem} onChange={(e) => setOrigem(e.target.value)}>
          <option value="">Todas</option>
          {Object.entries(ORIGENS).map(([chave, nome]) => (
            <option key={chave} value={chave}>
              {nome}
            </option>
          ))}
        </Select>
        <TextField label="Vence de" type="date" lang="pt-BR" value={de} onChange={(e) => setDe(e.target.value)} />
        <TextField label="Vence até" type="date" lang="pt-BR" value={ate} onChange={(e) => setAte(e.target.value)} />
      </div>
      {consulta.isPending ? <Skeleton rows={3} label="Carregando as contas a receber" /> : null}
      {consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as contas a receber.
        </Notice>
      ) : null}
      {consulta.data ? (
        <>
          <p className="f4-num">
            Saldo:{" "}
            {SITUACOES.filter(([chave]) => totais.has(chave))
              .map(([chave, nome]) => `${nome} ${formatBRL(Number(totais.get(chave)?.saldoCentavos ?? 0))}`)
              .join(" · ") || "Sem totais"}
          </p>
          {consulta.data.itensCortados ? (
            <Notice tone="info">
              A lista mostra só parte das contas, começando pelas que faltam receber. Os totais contam todas. Use os
              filtros para achar as outras.
            </Notice>
          ) : null}
          {consulta.data.itens.length === 0 ? (
            <EmptyState title="Nenhuma conta a receber">Nada encontrado com estes filtros.</EmptyState>
          ) : (
            <ul className="cdp-lista" aria-label="Todas as contas a receber">
              {consulta.data.itens.map((i) => {
                const atraso = Number(i.diasDeAtraso);
                const avulsaAberta = i.origem === "avulsa" && (i.situacao === "prevista" || i.situacao === "atrasada");
                return (
                  <li key={`${i.origem}|${i.id}`} className="cdp-linha">
                    <div className="cdp-topo fin-conta">
                      <span>
                        {i.descricao}
                        {i.clienteNome ? <small>{i.clienteNome}</small> : null}
                      </span>
                      <Tag>{ORIGENS[i.origem] ?? i.origem}</Tag>
                      <Tag>{dia(i.venceEm)}</Tag>
                      {atraso > 0 ? <Tag>{atraso === 1 ? "1 dia de atraso" : `${atraso} dias de atraso`}</Tag> : null}
                      <span>{SITUACOES.find(([c]) => c === i.situacao)?.[1].replace(/s$/, "") ?? i.situacao}</span>
                      <strong className="f4-num fin-conta-saldo">{formatBRL(Number(i.saldoCentavos))}</strong>
                      {avulsaAberta && (podeReceber || podeCriar) ? (
                        <span className="cdp-acoes fin-conta-acoes">
                          {podeReceber ? (
                            <Button
                              variant="secondary"
                              size="sm"
                              aria-label={`Receber ${i.descricao}`}
                              onClick={() => setJanela({ tipo: "receber", item: i })}
                            >
                              Receber
                            </Button>
                          ) : null}
                          {podeCriar ? (
                            <Button
                              variant="secondary"
                              size="sm"
                              aria-label={`Cancelar ${i.descricao}`}
                              onClick={() => setJanela({ tipo: "cancelar", item: i })}
                            >
                              Cancelar
                            </Button>
                          ) : null}
                        </span>
                      ) : null}
                    </div>
                  </li>
                );
              })}
            </ul>
          )}
        </>
      ) : null}
      {janela?.tipo === "nova" ? <NovaAvulsa onFechar={fechar} /> : null}
      {janela?.tipo === "prazo" ? <PrazoPadrao onFechar={fechar} /> : null}
      {janela?.tipo === "receber" ? <ReceberAvulsa item={janela.item} onFechar={fechar} /> : null}
      {janela?.tipo === "cancelar" ? <CancelarAvulsa item={janela.item} onFechar={fechar} /> : null}
    </section>
  );
}
