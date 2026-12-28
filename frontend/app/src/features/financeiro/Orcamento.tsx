import {
  Button,
  EmptyState,
  formatBRL,
  MoneyField,
  Notice,
  Skeleton,
  StatCard,
  StatGrid,
  ToneBadge,
  Toolbar,
} from "@flow4tech/design-system";
import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { Janela } from "./Janela";
import { hojeIso } from "./logica";
import {
  type CategoriaDoOrcamento,
  fraseDoMes,
  mudancasDoOrcamento,
  nomeDoMes,
  type OrcamentoDoMes,
  outroMes,
  situacaoDoOrcamento,
  temOrcamento,
} from "./orcamento";

const brl = (centavos: number | string | null | undefined) => formatBRL(Number(centavos ?? 0));

/** Every category of the month in one window: what is typed is the ceiling, an empty field is no budget. */
function DefinirOrcamento({ orcamento, onFechar }: { orcamento: OrcamentoDoMes; onFechar: () => void }) {
  const [digitado, setDigitado] = useState<Record<string, string>>({});
  const categorias = orcamento.categorias.filter((c) => c.ativa || temOrcamento(c));
  return (
    <Janela
      titulo={`Orçamento de ${nomeDoMes(orcamento.mes)}`}
      descricao="Quanto cada categoria pode gastar no mês. Deixe vazio o que não quer acompanhar."
      acao="Salvar orçamento"
      onFechar={onFechar}
      enviar={() => {
        const itens = mudancasDoOrcamento(categorias, digitado);
        return itens.length === 0
          ? "Nada mudou. Preencha uma categoria ou cancele."
          : api.PUT("/financeiro/orcamento", { body: { mes: orcamento.mes, itens } });
      }}
    >
      <div className="cdp-campos">
        {categorias.map((c) => (
          <MoneyField
            key={c.categoriaId}
            label={c.categoria}
            hint={Number(c.gastoCentavos) > 0 ? `Gasto no mês: ${brl(c.gastoCentavos)}` : undefined}
            digits={digitado[c.categoriaId] ?? (c.orcadoCentavos == null ? "" : String(c.orcadoCentavos))}
            onDigitsChange={(digitos) => setDigitado({ ...digitado, [c.categoriaId]: digitos })}
          />
        ))}
      </div>
    </Janela>
  );
}

function ComOrcamento({ categorias }: { categorias: readonly CategoriaDoOrcamento[] }) {
  return (
    <ul className="cdp-lista" aria-label="Categorias com orçamento">
      {categorias.map((c) => {
        const { tom, texto } = situacaoDoOrcamento(c);
        return (
          <li key={c.categoriaId} className="cdp-linha">
            <div className="cdp-topo">
              <span>{c.categoria}</span>
              <ToneBadge tone={tom}>{texto}</ToneBadge>
            </div>
            <div className="fin-barra" data-tom={tom} aria-hidden="true">
              <span style={{ width: `${Math.min(100, Number(c.percentual))}%` }} />
            </div>
            <small className="cdp-nota f4-num">
              {brl(c.gastoCentavos)} de {brl(c.orcadoCentavos)} ({c.percentual}%)
            </small>
          </li>
        );
      })}
    </ul>
  );
}

/** Budget by expense category of the unit, month by month (F4-0370): the answer in a sentence, then each category against its ceiling. */
export function Orcamento() {
  const permissoes = usePermissoes();
  const cache = useQueryClient();
  const [mes, setMes] = useState(() => `${hojeIso().slice(0, 7)}-01`);
  const [definindo, setDefinindo] = useState(false);
  const [copia, setCopia] = useState<{ copiando?: boolean; feita?: string; falha?: string }>({});
  const consulta = useQuery({
    queryKey: ["financeiro", "orcamento", mes],
    placeholderData: keepPreviousData,
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/orcamento", { params: { query: { mes } } });
      if (!data) {
        throw new Error("orcamento");
      }

      return data;
    },
  });

  const irPara = (quantos: number) => {
    setCopia({});
    setMes(outroMes(mes, quantos));
  };

  async function copiar() {
    setCopia({ copiando: true });
    try {
      const { data } = await api.POST("/financeiro/orcamento/copia", { body: { mes } });
      if (data) {
        const n = Number(data.copiadas);
        await cache.invalidateQueries({ queryKey: ["financeiro", "orcamento"] });
        setCopia({ feita: `${n === 1 ? "1 categoria copiada" : `${n} categorias copiadas`} do mês anterior.` });
        return;
      }
    } catch {
      // Said below, like a refusal.
    }

    setCopia({ falha: "Não foi possível copiar. Tente de novo." });
  }

  const o = consulta.data;
  // The previous month stays drawn while the next one loads, but it takes no change.
  const pronto = o !== undefined && !consulta.isPlaceholderData;
  const gerencia = permissoes.pode("orcamento:gerenciar");
  const copiaveis = Number(o?.copiaveisDoMesAnterior ?? 0);
  const com = o?.categorias.filter(temOrcamento) ?? [];
  const sem = o?.categorias.filter((c) => !temOrcamento(c) && Number(c.gastoCentavos) > 0) ?? [];
  const falta = Number(o?.faltaCentavos ?? 0);
  const frase = o ? fraseDoMes(o) : undefined;
  return (
    <>
      <Toolbar>
        <fieldset className="fin-mes" aria-label="Mês do orçamento">
          <Button variant="secondary" size="sm" aria-label="Mês anterior" onClick={() => irPara(-1)}>
            ‹
          </Button>
          <strong aria-live="polite">{nomeDoMes(mes)}</strong>
          <Button variant="secondary" size="sm" aria-label="Próximo mês" onClick={() => irPara(1)}>
            ›
          </Button>
        </fieldset>
        {gerencia && pronto ? (
          <>
            {copiaveis > 0 ? (
              <Button variant="secondary" loading={copia.copiando === true} onClick={() => void copiar()}>
                Copiar do mês anterior
              </Button>
            ) : null}
            <Button onClick={() => setDefinindo(true)}>
              {com.length > 0 ? "Mudar orçamento" : "Definir orçamento"}
            </Button>
          </>
        ) : null}
      </Toolbar>
      {copia.falha ? (
        <p role="alert" className="f4-field-error">
          {copia.falha}
        </p>
      ) : null}
      {copia.feita ? <p role="status">{copia.feita}</p> : null}

      {consulta.isPending ? (
        <Skeleton rows={6} label="Carregando o orçamento" />
      ) : !o || !frase ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar o orçamento.
        </Notice>
      ) : (
        <div className="fin-orcamento" aria-busy={!pronto}>
          <Notice tone={frase.tom}>{frase.texto}</Notice>
          {com.length > 0 ? (
            <>
              <StatGrid label="Resumo do orçamento">
                <StatCard
                  label={falta < 0 ? "Passou do total" : "Ainda pode gastar"}
                  value={brl(Math.abs(falta))}
                  tone={falta < 0 ? "alert" : undefined}
                />
                <StatCard label="Orçado" value={brl(o.orcadoCentavos)} />
                <StatCard label="Já gasto" value={brl(o.gastoComOrcamentoCentavos)} />
              </StatGrid>
              <ComOrcamento categorias={com} />
            </>
          ) : null}
          {sem.length > 0 ? (
            <section aria-labelledby="fin-sem-orcamento">
              <h3 id="fin-sem-orcamento">Gastos sem orçamento</h3>
              <ul className="cdp-lista" aria-labelledby="fin-sem-orcamento">
                {sem.map((c) => (
                  <li key={c.categoriaId} className="cdp-linha">
                    <div className="cdp-topo">
                      <span>{c.categoria}</span>
                      <span className="f4-num">{brl(c.gastoCentavos)}</span>
                    </div>
                  </li>
                ))}
              </ul>
            </section>
          ) : null}
          {com.length === 0 && sem.length === 0 ? (
            <EmptyState title="Nenhum gasto neste mês">
              As contas do mês aparecem aqui assim que forem lançadas.
            </EmptyState>
          ) : null}
          <p className="cdp-nota">Conta tudo o que é do mês, pago ou não. A compra de mercadoria fica fora.</p>
        </div>
      )}
      {definindo && o && pronto ? <DefinirOrcamento orcamento={o} onFechar={() => setDefinindo(false)} /> : null}
    </>
  );
}
