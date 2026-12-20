import type { components } from "@flow4tech/api-client";
import {
  Button,
  EmptyState,
  formatBRL,
  Notice,
  SectionCard,
  Select,
  StatCard,
  StatGrid,
  ToneBadge,
} from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { num } from "../dashboard/logica";
import { useOnline } from "../fila/conexao";
import { TituloDaTela } from "../pagina/titulo";
import { cmvEmPorcento, mudancaEmPalavras, rotuloDoMetodo, veredictoDaDiferenca } from "../relatorios/logica";
import { OrigemDoNumero } from "../relatorios/OrigemDoNumero";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { Recusado, useResumoDoDia } from "./resumoDados";
import { CONTRA_A_MEDIA, CONTRA_A_SEMANA_PASSADA, geradoEmFrase, opcoesDeDias, secoesPresentes } from "./resumoLogica";
import "./resumo.css";

type Resumo = components["schemas"]["ResumoDoDia"];
type Comparativo = components["schemas"]["ComparativoDoResumo"];

const SEM_PERMISSAO = "Você não tem permissão para ver o resumo do dia.";
const dinheiro = (centavos: number | string | null | undefined) => formatBRL(num(centavos));

export function EsqueletoDoResumo() {
  return (
    <div className="res-esqueleto" role="status" aria-label="Carregando o resumo do dia" aria-busy="true">
      <span className="f4-skeleton res-esq-faixa" aria-hidden="true" />
      <span className="f4-skeleton res-esq-bloco" aria-hidden="true" />
      <span className="f4-skeleton res-esq-bloco" aria-hidden="true" />
    </div>
  );
}

function Comparacao({
  titulo,
  contra,
  base,
}: {
  titulo: string;
  contra: typeof CONTRA_A_SEMANA_PASSADA | typeof CONTRA_A_MEDIA;
  base: Comparativo;
}) {
  return (
    <div className="res-comparacao">
      <h4 className="res-sub">{titulo}</h4>
      <dl className="res-pares">
        <div>
          <dt>Vendas líquidas</dt>
          <dd className="f4-num">{dinheiro(base.liquidoCentavos)}</dd>
        </div>
        <div>
          <dt>Comandas</dt>
          <dd className="f4-num">{num(base.comandas)}</dd>
        </div>
        <div>
          <dt>Ticket médio</dt>
          <dd className="f4-num">{base.ticketMedioCentavos == null ? "—" : dinheiro(base.ticketMedioCentavos)}</dd>
        </div>
      </dl>
      <p className="res-nota">{mudancaEmPalavras(base.variacaoDoLiquidoPontosBase, contra)}</p>
    </div>
  );
}

function Vendas({ vendas }: { vendas: NonNullable<Resumo["vendas"]> }) {
  const semVenda = num(vendas.comandas) === 0 && num(vendas.liquidoCentavos) === 0;
  return (
    <SectionCard title="Vendas" description="Comandas fechadas no dia, sem os estornos.">
      <StatGrid label="Números do dia">
        <StatCard label="Vendas líquidas" value={dinheiro(vendas.liquidoCentavos)} />
        <StatCard label="Comandas" value={num(vendas.comandas)} />
        <StatCard
          label="Ticket médio"
          value={vendas.ticketMedioCentavos == null ? "—" : dinheiro(vendas.ticketMedioCentavos)}
        />
      </StatGrid>
      {semVenda ? <p className="res-nota">Nenhuma venda neste dia.</p> : null}
      <div className="res-comparacoes">
        <Comparacao
          titulo="Mesmo dia da semana passada"
          contra={CONTRA_A_SEMANA_PASSADA}
          base={vendas.semanaAnterior}
        />
        <Comparacao
          titulo="Média das quatro semanas anteriores"
          contra={CONTRA_A_MEDIA}
          base={vendas.mediaDeQuatroSemanas}
        />
      </div>
    </SectionCard>
  );
}

function Formas({ formas }: { formas: NonNullable<Resumo["formasDePagamento"]> }) {
  const maior = Math.max(1, ...formas.map((f) => num(f.liquidoCentavos)));
  return (
    <SectionCard title="Formas de pagamento" description="Valor líquido de cada forma no dia.">
      {formas.length === 0 ? (
        <p className="res-nota">Nenhum pagamento neste dia.</p>
      ) : (
        <ul className="res-barras" aria-label="Formas de pagamento">
          {formas.map((f) => (
            <li key={f.metodo}>
              <div className="res-barra-linha">
                <span className="res-barra-nome">{rotuloDoMetodo(f.metodo)}</span>
                <b className="f4-num">{dinheiro(f.liquidoCentavos)}</b>
              </div>
              <div className="res-barra" aria-hidden="true">
                <div style={{ width: `${Math.max(2, Math.round((num(f.liquidoCentavos) / maior) * 100))}%` }} />
              </div>
              <span className="res-nota">
                {num(f.pagamentos)} {num(f.pagamentos) === 1 ? "pagamento" : "pagamentos"}
              </span>
            </li>
          ))}
        </ul>
      )}
    </SectionCard>
  );
}

function Custo({ cmv }: { cmv: NonNullable<Resumo["cmv"]> }) {
  return (
    <SectionCard title="Custo e CMV" description="O custo do que foi vendido no dia.">
      <dl className="res-pares">
        <div>
          <dt>Custo das vendas</dt>
          <dd className="f4-num">{dinheiro(cmv.custoCentavos)}</dd>
        </div>
        {cmv.cmvPontosBase != null ? (
          <div>
            <dt>CMV</dt>
            <dd className="f4-num">{cmvEmPorcento(cmv.cmvPontosBase)}</dd>
          </div>
        ) : null}
        {cmv.cmvDaSemanaAnteriorPontosBase != null ? (
          <div>
            <dt>CMV na semana passada</dt>
            <dd className="f4-num">{cmvEmPorcento(cmv.cmvDaSemanaAnteriorPontosBase)}</dd>
          </div>
        ) : null}
      </dl>
      {cmv.custoCompleto ? null : (
        <Notice tone="info">Custo incompleto: há produto vendido sem ficha técnica, então o CMV não aparece.</Notice>
      )}
    </SectionCard>
  );
}

function Caixa({ caixa }: { caixa: NonNullable<Resumo["caixa"]> }) {
  const turnos = num(caixa.turnos);
  const veredito = veredictoDaDiferenca(caixa.diferencaCentavos);
  const aAprovar = num(caixa.diferencasAAprovar);
  return (
    <SectionCard title="Caixa" description="Os turnos fechados no dia.">
      {turnos === 0 ? (
        <p className="res-nota">Nenhum turno de caixa foi fechado neste dia.</p>
      ) : (
        <>
          <dl className="res-pares">
            <div>
              <dt>Turnos fechados</dt>
              <dd className="f4-num">{turnos}</dd>
            </div>
            <div>
              <dt>Esperado em dinheiro</dt>
              <dd className="f4-num">{dinheiro(caixa.esperadoCentavos)}</dd>
            </div>
            <div>
              <dt>Contado</dt>
              <dd className="f4-num">{dinheiro(caixa.contadoCentavos)}</dd>
            </div>
            <div>
              <dt>Diferença</dt>
              <dd className="res-diferenca">
                <span className="f4-num">{dinheiro(caixa.diferencaCentavos)}</span>
                <ToneBadge tone={veredito.tom}>{veredito.rotulo}</ToneBadge>
              </dd>
            </div>
          </dl>
          {aAprovar > 0 ? (
            <Notice tone="warning">
              {aAprovar === 1
                ? "1 diferença de caixa aguarda aprovação."
                : `${aAprovar} diferenças de caixa aguardam aprovação.`}
            </Notice>
          ) : null}
        </>
      )}
    </SectionCard>
  );
}

function Estoque({ estoque }: { estoque: NonNullable<Resumo["estoque"]> }) {
  const total = num(estoque.total);
  const faltam = total - estoque.itens.length;
  return (
    <SectionCard
      title="Estoque crítico"
      description="Como estava na hora em que o resumo foi feito."
      actions={
        <Link to="/gestao/estoque" className="f4-btn res-ir" data-variant="secondary" data-size="sm">
          Abrir estoque
        </Link>
      }
    >
      {total === 0 ? (
        <p className="res-em-dia">
          <ToneBadge tone="success">Em dia</ToneBadge>
          <span>Nenhum insumo em alerta.</span>
        </p>
      ) : (
        <>
          <ul className="res-lista">
            {estoque.itens.map((i, n) => (
              // The server names the item only; two items may share a name.
              // biome-ignore lint/suspicious/noArrayIndexKey: the list is read-only and ordered by the server
              <li key={`${n}-${i.nome}`}>
                <span className="res-lista-texto">
                  <b>{i.nome}</b>
                  <small className="res-nota">
                    {num(i.disponivel)} {i.unidadeBase} em estoque · mínimo {num(i.limite)}
                  </small>
                </span>
                <ToneBadge tone={num(i.disponivel) <= 0 ? "alert" : "warning"}>
                  {num(i.disponivel) <= 0 ? "Zerado" : "Baixo"}
                </ToneBadge>
              </li>
            ))}
          </ul>
          {faltam > 0 ? (
            <p className="res-nota">
              {faltam === 1 ? "E mais 1 insumo em alerta." : `E mais ${faltam} insumos em alerta.`}
            </p>
          ) : null}
        </>
      )}
    </SectionCard>
  );
}

/**
 * The day summary of the unit at /gestao/resumo-do-dia: what the job made when the operating day closed (sales against the same weekday last week and the four-week average, payment methods, cash, critical stock and, with the right to see costs, the CMV).
 * The server sends only the sections the reader chose and may see: an absent section is "not for you", never drawn as zero. The days that have a summary are listed in a selector (the newest by default).
 */
export function ResumoDoDiaPage() {
  const permissoes = usePermissoes();
  const contexto = useContextoDaSessao();
  const online = useOnline();
  const [dia, setDia] = useState<string | undefined>(undefined);
  const ver = permissoes.carregado && permissoes.pode("relatorio:ver-resumo-do-dia");
  const configura = permissoes.carregado && permissoes.pode("relatorio:configurar-resumo-do-dia");
  const consulta = useResumoDoDia(dia, ver);
  const dados = consulta.data;
  const resumo = dados?.resumo ?? null;
  const subtitulo = resumo
    ? `${contexto ? `${contexto.unidade} · ` : ""}gerado em ${geradoEmFrase(resumo.geradoEm)}`
    : contexto?.unidade;

  const cabecalho = (
    <TituloDaTela
      titleId="resumo-titulo"
      title="Resumo do dia"
      subtitle={subtitulo}
      actions={
        configura ? (
          <Link to="/gestao/resumo-do-dia/destinatarios" className="f4-btn res-ir" data-variant="secondary">
            Quem recebe
          </Link>
        ) : undefined
      }
    />
  );

  if (!permissoes.carregado) {
    return (
      <section className="res" aria-labelledby="resumo-titulo">
        {cabecalho}
        <EsqueletoDoResumo />
      </section>
    );
  }

  if (!ver || consulta.error instanceof Recusado) {
    return (
      <section className="res" aria-labelledby="resumo-titulo">
        {cabecalho}
        <div className="res-recusa">
          <Notice
            tone="info"
            action={
              <Link to="/salao" className="f4-btn res-ir" data-variant="secondary" data-size="sm">
                Voltar ao salão
              </Link>
            }
          >
            {SEM_PERMISSAO}
          </Notice>
        </div>
      </section>
    );
  }

  const presentes = resumo ? secoesPresentes(resumo) : [];

  return (
    <section className="res" aria-labelledby="resumo-titulo">
      {cabecalho}

      {consulta.isPending ? <EsqueletoDoResumo /> : null}

      {consulta.isError ? (
        // One notice: offline says so (and that the summary comes back with the connection), online says the load failed.
        <Notice
          tone={online ? "error" : "info"}
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          {online
            ? "Não foi possível carregar o resumo do dia."
            : "Sem conexão. O resumo do dia aparece quando a conexão voltar."}
        </Notice>
      ) : null}

      {dados?.semResumo ? (
        <EmptyState
          title="Este dia não tem resumo."
          action={
            <Button variant="secondary" onClick={() => setDia(undefined)}>
              Ver o resumo mais recente
            </Button>
          }
        >
          O resumo é feito quando o dia fecha, e só para dias em que houve venda.
        </EmptyState>
      ) : null}

      {dados && !dados.semResumo && !resumo ? (
        <EmptyState title="Ainda não há resumo do dia.">
          O primeiro resumo aparece na manhã depois de um dia com vendas. Ele chega aqui e, para quem escolheu, por
          e-mail.
        </EmptyState>
      ) : null}

      {dados && resumo ? (
        <>
          {dados.dias.length > 1 ? (
            <div className="res-dia">
              <Select
                label="Dia do resumo"
                value={dia ?? dados.dias[0] ?? ""}
                onChange={(e) => setDia(e.target.value === dados.dias[0] ? undefined : e.target.value)}
              >
                {opcoesDeDias(dados.dias).map((o) => (
                  <option key={o.valor} value={o.valor}>
                    {o.texto}
                  </option>
                ))}
              </Select>
            </div>
          ) : null}

          {dados.semResumo ? null : <OrigemDoNumero atual={dados.origem} />}

          {presentes.length === 0 ? (
            <EmptyState title="Este resumo não tem nenhuma seção para você.">
              {configura
                ? "As seções são escolhidas por pessoa, em Quem recebe."
                : "Quem configura o resumo pode escolher as seções que aparecem para você."}
            </EmptyState>
          ) : (
            <div className="res-secoes">
              {resumo.vendas != null ? <Vendas vendas={resumo.vendas} /> : null}
              {resumo.formasDePagamento != null ? <Formas formas={resumo.formasDePagamento} /> : null}
              {resumo.cmv != null ? <Custo cmv={resumo.cmv} /> : null}
              {resumo.caixa != null ? <Caixa caixa={resumo.caixa} /> : null}
              {resumo.estoque != null ? <Estoque estoque={resumo.estoque} /> : null}
            </div>
          )}
        </>
      ) : null}
    </section>
  );
}
