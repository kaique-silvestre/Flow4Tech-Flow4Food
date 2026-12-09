import type { components } from "@flow4tech/api-client";
import {
  type Column,
  DataTable,
  formatBRL,
  KeyValue,
  Notice,
  SectionCard,
  StatCard,
  StatGrid,
  ToneBadge,
} from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import type { ReactNode } from "react";
import {
  DIAS,
  DIAS_CURTOS,
  dataCurta,
  duracao,
  MESES,
  num,
  type PendenciaPronta,
  pontosBaseEmPorcento,
  prepararMapa,
  resumoDasPendencias,
  rotuloDoPagamento,
  variacao,
} from "./logica";

type Secao<K extends keyof components["schemas"]["DashboardDto"]> = NonNullable<
  components["schemas"]["DashboardDto"][K]
>;

const dinheiro = (centavos: number | string | undefined) => formatBRL(num(centavos));
const pluralizar = (n: number, um: string, varios: string) => `${n} ${n === 1 ? um : varios}`;
const dataHora = (instante: string) =>
  new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit" }).format(new Date(instante));

/** A link to a screen of the app: an address the server gave (already checked to be a path of this app). */
function Ir({ para, children, tamanho = "sm" }: { para: string; children: ReactNode; tamanho?: "sm" | "md" }) {
  return (
    <Link to={para} className="f4-btn dash-ir" data-variant="secondary" data-size={tamanho === "sm" ? "sm" : undefined}>
      {children}
    </Link>
  );
}

/** Rows with a label, a bar of the share of the biggest and the value; the figure never breaks in the middle. */
function Barras({
  itens,
  rotulo,
}: {
  itens: readonly { chave: string; rotulo: string; valor: number; texto: string; nota?: string }[];
  rotulo: string;
}) {
  const maior = Math.max(1, ...itens.map((i) => i.valor));
  return (
    <ul className="dash-barras" aria-label={rotulo}>
      {itens.map((i) => (
        <li key={i.chave}>
          <div className="dash-barra-linha">
            <span className="dash-barra-nome">
              {i.rotulo}
              {i.nota ? <small className="dash-nota"> · {i.nota}</small> : null}
            </span>
            <b className="f4-num dash-valor">{i.texto}</b>
          </div>
          <div className="dash-barra" aria-hidden="true">
            <div style={{ width: `${Math.max(2, (Math.max(0, i.valor) / maior) * 100)}%` }} />
          </div>
        </li>
      ))}
    </ul>
  );
}

/** Name and amount pairs: the label wraps, the amount stays whole on its line. */
function Pares({ itens }: { itens: readonly { label: string; value: ReactNode }[] }) {
  return (
    <dl className="dash-pares">
      {itens.map((i) => (
        <div key={i.label}>
          <dt>{i.label}</dt>
          <dd className="f4-num">{i.value}</dd>
        </div>
      ))}
    </dl>
  );
}

/** Two-line rows at every width: the name (cut with an ellipsis, never wrapped) and the amount on one baseline, the detail under the name. */
function Linhas({
  itens,
  rotulo,
}: {
  itens: readonly { chave: string; nome: string; valor: ReactNode; detalhe?: string }[];
  rotulo: string;
}) {
  return (
    <ul className="dash-linhas" aria-label={rotulo}>
      {itens.map((i) => (
        <li key={i.chave}>
          <span className="dash-linha-nome" title={i.nome}>
            {i.nome}
          </span>
          <b className="f4-num dash-valor">{i.valor}</b>
          {i.detalhe ? <small className="dash-nota dash-linha-detalhe">{i.detalhe}</small> : null}
        </li>
      ))}
    </ul>
  );
}

const Vazio = ({ children }: { children: ReactNode }) => <p className="dash-nota dash-vazio">{children}</p>;

export function APagar({ pendencias, haWidgets }: { pendencias: readonly PendenciaPronta[]; haWidgets: boolean }) {
  if (pendencias.length === 0 && !haWidgets) {
    return null;
  }

  return (
    <SectionCard title="A fazer" description={resumoDasPendencias(pendencias.length)}>
      {pendencias.length === 0 ? (
        <p className="dash-tudo-em-dia">
          <ToneBadge tone="success">Em dia</ToneBadge>
          <span>Nada pendente para o seu perfil agora.</span>
        </p>
      ) : (
        <ul className="dash-afazer">
          {pendencias.map((p) => (
            <li key={p.chave}>
              <ToneBadge tone={p.gravidade === "alerta" ? "alert" : "warning"}>
                {p.gravidade === "alerta" ? "Urgente" : "Atenção"}
              </ToneBadge>
              <b className="f4-num dash-qtd">{p.quantidade}</b>
              <span className="dash-afazer-texto">
                {p.texto}
                {p.valorCentavos !== null || p.desde ? (
                  <small className="dash-nota">
                    {[
                      p.valorCentavos !== null ? dinheiro(p.valorCentavos) : null,
                      p.desde ? `desde ${dataHora(p.desde)}` : null,
                    ]
                      .filter(Boolean)
                      .join(" · ")}
                  </small>
                ) : null}
              </span>
              {p.rota ? <Ir para={p.rota}>{p.acao}</Ir> : null}
            </li>
          ))}
        </ul>
      )}
    </SectionCard>
  );
}

export function Placar({ dados }: { dados: Secao<"placar"> }) {
  const hoje = num(dados.hojeCentavos);
  const ontem = num(dados.ontemCentavos);
  const mes = num(dados.mesCentavos);
  const outros = [
    { rotulo: "Ontem", valor: ontem, nota: "Dia fechado" },
    {
      rotulo: "Mês até hoje",
      valor: mes,
      nota: variacao(mes, num(dados.mesAnteriorCentavos), "o mês anterior inteiro") ?? "Do dia 1º até agora",
    },
    { rotulo: "Mês anterior", valor: num(dados.mesAnteriorCentavos), nota: "Mês fechado" },
  ];
  return (
    <section className="dash-placar" aria-label="Faturamento">
      <div className="dash-placar-lider">
        <p className="dash-placar-rotulo">Hoje</p>
        <p className="dash-placar-valor f4-num">{dinheiro(hoje)}</p>
        <p className="dash-nota">{variacao(hoje, ontem, "ontem") ?? "Dia em andamento"}</p>
      </div>
      <dl className="dash-placar-outros">
        {outros.map((o) => (
          <div key={o.rotulo}>
            <dt>{o.rotulo}</dt>
            <dd className="f4-num">{dinheiro(o.valor)}</dd>
            <dd className="dash-nota">{o.nota}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}

export function SaudeDoDia({ dados }: { dados: Secao<"saudeDoDia"> }) {
  const itens: { label: string; value: ReactNode }[] = [
    { label: "Vendas líquidas", value: dinheiro(dados.liquidoCentavos) },
    { label: "Comandas fechadas", value: num(dados.comandasFechadas) },
    { label: "Ticket médio", value: dados.ticketMedioCentavos == null ? "—" : dinheiro(dados.ticketMedioCentavos) },
  ];
  // The cost, the CMV and the profit are absent without the right to see costs: they are left out, never shown as zero.
  if (dados.custoCentavos != null) {
    itens.push({ label: "Custo", value: dinheiro(dados.custoCentavos) });
  }

  if (dados.cmvPontosBase != null) {
    itens.push({ label: "CMV", value: pontosBaseEmPorcento(num(dados.cmvPontosBase)) });
  }

  if (dados.lucroEstimadoCentavos != null) {
    itens.push({ label: "Lucro estimado", value: dinheiro(dados.lucroEstimadoCentavos) });
  }

  return (
    <SectionCard title="Saúde do dia" description="Só o que já foi fechado hoje.">
      <Pares itens={itens} />
      {dados.custoCompleto === false ? (
        <Notice tone="info">
          Custo incompleto: há produto vendido sem ficha técnica, então o CMV e o lucro não aparecem.
        </Notice>
      ) : null}
    </SectionCard>
  );
}

export function ComandasAbertas({ dados, nomes }: { dados: Secao<"comandas">; nomes: ReadonlyMap<string, string> }) {
  const abertas = num(dados.abertas);
  return (
    <SectionCard
      title="Comandas abertas"
      description={`${pluralizar(abertas, "aberta", "abertas")} agora · ${pluralizar(num(dados.fechadasHoje), "fechada", "fechadas")} hoje`}
      actions={<Ir para="/salao">Ver todas</Ir>}
    >
      {abertas === 0 ? (
        <Vazio>Nenhuma comanda aberta agora.</Vazio>
      ) : (
        <Linhas
          rotulo="Comandas abertas há mais tempo"
          itens={dados.maisAntigas.map((c) => ({
            chave: c.comandaId,
            nome: `Comanda ${num(c.numero)}`,
            valor: `há ${duracao(num(c.minutosAberta))}`,
            detalhe: c.garcomId ? (nomes.get(c.garcomId) ?? "Garçom") : "Sem garçom",
          }))}
        />
      )}
    </SectionCard>
  );
}

export function PorHora({ pontos }: { pontos: Secao<"porHora"> }) {
  const itens = pontos.map((p) => ({
    chave: String(num(p.hora)),
    rotulo: `${num(p.hora)}h`,
    valor: num(p.totalCentavos),
    texto: dinheiro(p.totalCentavos),
    nota: pluralizar(num(p.comandas), "comanda", "comandas"),
  }));
  const pico = itens.reduce((m, i) => (i.valor > m.valor ? i : m), itens[0] ?? { rotulo: "", valor: 0 });
  return (
    <SectionCard title="Faturamento por hora" description="Total das comandas fechadas hoje, hora a hora.">
      {itens.length === 0 ? (
        <Vazio>Nenhuma comanda fechada hoje ainda.</Vazio>
      ) : (
        <>
          <Barras itens={itens} rotulo="Faturamento por hora" />
          <p className="dash-nota">
            Pico às <b>{pico.rotulo}</b>.
          </p>
        </>
      )}
    </SectionCard>
  );
}

export function MapaDeCalor({ pontos }: { pontos: Secao<"mapaDeCalor"> }) {
  const mapa = prepararMapa(pontos);
  return (
    <SectionCard
      title="Mapa de calor"
      description="Comandas fechadas por hora (linhas) e dia da semana (colunas). O número é a quantidade; o mais movimentado está destacado."
    >
      {!mapa.maior ? (
        <Vazio>Ainda não há comandas fechadas para montar o mapa.</Vazio>
      ) : (
        <>
          <table className="dash-calor">
            <caption className="f4-visually-hidden">Comandas fechadas por hora e dia da semana</caption>
            <thead>
              <tr>
                <th scope="col">
                  <span className="f4-visually-hidden">Hora</span>
                </th>
                {DIAS_CURTOS.map((d) => (
                  <th key={d} scope="col">
                    {d}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {mapa.horas.map((h, i) => (
                <tr key={h}>
                  <th scope="row" className="f4-num">
                    {h}h
                  </th>
                  {mapa.linhas.map((l) => {
                    const c = l.celulas[i];
                    const pico = c === mapa.maior;
                    return (
                      <td
                        key={l.dia}
                        style={{ "--i": c?.intensidade ?? 0 } as React.CSSProperties}
                        data-pico={pico || undefined}
                        data-vazio={c?.comandas === 0 || undefined}
                      >
                        <span className="f4-num">{c && c.comandas > 0 ? c.comandas : "–"}</span>
                      </td>
                    );
                  })}
                </tr>
              ))}
            </tbody>
          </table>
          <p className="dash-nota">
            Mais movimentado: <b>{DIAS[mapa.maior.dia]}</b>, às <b>{mapa.maior.hora}h</b> (
            {pluralizar(mapa.maior.comandas, "comanda", "comandas")}).
          </p>
        </>
      )}
    </SectionCard>
  );
}

export function FormasDePagamento({ metodos }: { metodos: Secao<"formasDePagamento"> }) {
  const itens = metodos
    .map((m) => ({
      chave: m.metodo,
      rotulo: rotuloDoPagamento(m.metodo),
      valor: num(m.liquidoCentavos),
      texto: dinheiro(m.liquidoCentavos),
    }))
    .filter((i) => i.valor > 0);
  return (
    <SectionCard title="Formas de pagamento" description="Valor líquido de cada forma hoje.">
      {itens.length === 0 ? (
        <Vazio>Nenhum pagamento hoje ainda.</Vazio>
      ) : (
        <Barras itens={itens} rotulo="Formas de pagamento" />
      )}
    </SectionCard>
  );
}

export function Garcons({ dados, nomes }: { dados: Secao<"garcons">; nomes: ReadonlyMap<string, string> }) {
  const lista = (linhas: Secao<"garcons">["doDia"]) =>
    linhas.map((g) => ({
      chave: g.garcomId,
      rotulo: nomes.get(g.garcomId) ?? "Garçom",
      valor: num(g.totalCentavos),
      texto: dinheiro(g.totalCentavos),
      nota: pluralizar(num(g.comandas), "comanda", "comandas"),
    }));
  return (
    <SectionCard title="Garçons" description="Comandas fechadas, por total.">
      <h4 className="dash-sub">Hoje</h4>
      {dados.doDia.length === 0 ? (
        <Vazio>Ninguém fechou comanda hoje ainda.</Vazio>
      ) : (
        <Barras itens={lista(dados.doDia)} rotulo="Garçons hoje" />
      )}
      <h4 className="dash-sub">No mês</h4>
      {dados.topDoMes.length === 0 ? (
        <Vazio>Nenhuma comanda fechada no mês.</Vazio>
      ) : (
        <Barras itens={lista(dados.topDoMes)} rotulo="Garçons no mês" />
      )}
    </SectionCard>
  );
}

export function TopProdutos({ produtos }: { produtos: Secao<"topProdutos"> }) {
  return (
    <SectionCard title="Mais vendidos hoje">
      {produtos.length === 0 ? (
        <Vazio>Nenhum produto vendido hoje ainda.</Vazio>
      ) : (
        <Linhas
          rotulo="Produtos mais vendidos hoje"
          itens={produtos.map((p) => ({
            chave: p.produtoId,
            nome: p.nome,
            valor: dinheiro(p.receitaCentavos),
            detalhe: `${pluralizar(num(p.quantidade), "vendido", "vendidos")}${p.cmvPontosBase == null ? "" : ` · CMV ${pontosBaseEmPorcento(num(p.cmvPontosBase))}`}`,
          }))}
        />
      )}
    </SectionCard>
  );
}

export function EstoqueEmAtencao({ dados }: { dados: Secao<"estoqueEmAtencao"> }) {
  const total = num(dados.total);
  return (
    <SectionCard
      title="Estoque em atenção"
      description={
        total === 0
          ? undefined
          : `${pluralizar(total, "insumo", "insumos")} zerado${total === 1 ? "" : "s"} ou abaixo do mínimo`
      }
      actions={<Ir para="/gestao/estoque">Abrir</Ir>}
    >
      {total === 0 ? (
        <p className="dash-tudo-em-dia">
          <ToneBadge tone="success">Em dia</ToneBadge>
          <span>Nenhum insumo em alerta.</span>
        </p>
      ) : (
        <ul className="dash-lista">
          {dados.itens.map((i) => (
            <li key={i.insumoId}>
              <span className="dash-lista-texto">
                <b>{i.nome}</b>
                <small className="dash-nota">
                  {num(i.disponivel)} {i.unidadeBase} em estoque · mínimo {num(i.limite)}
                </small>
              </span>
              <ToneBadge tone={num(i.disponivel) <= 0 ? "alert" : "warning"}>
                {num(i.disponivel) <= 0 ? "Zerado" : "Baixo"}
              </ToneBadge>
            </li>
          ))}
        </ul>
      )}
    </SectionCard>
  );
}

export function ComprasAgendadas({ dados }: { dados: Secao<"comprasAgendadas"> }) {
  const total = num(dados.total);
  return (
    <SectionCard
      title="Compras agendadas"
      description={total === 0 ? undefined : `${pluralizar(total, "compra prevista", "compras previstas")} para chegar`}
      actions={<Ir para="/gestao/compras">Abrir</Ir>}
    >
      {total === 0 ? (
        <Vazio>Nenhuma compra esperando chegar.</Vazio>
      ) : (
        <ul className="dash-lista">
          {dados.proximas.map((c) => (
            <li key={c.compraId}>
              <span className="dash-lista-texto">
                <b>{`Compra ${num(c.numero)}`}</b>
              </span>
              <span className="f4-num dash-valor">
                {c.previstoPara ? `Prevista para ${dataHora(c.previstoPara)}` : "Sem data prevista"}
              </span>
            </li>
          ))}
        </ul>
      )}
    </SectionCard>
  );
}

export function CortesiasEPerdas({ dados }: { dados: Secao<"cortesiasEPerdas"> }) {
  const itens: { label: string; value: ReactNode }[] = [
    { label: "Cortesias", value: num(dados.cortesias) },
    { label: "Valor das cortesias (a preço de tabela)", value: dinheiro(dados.valorDeTabelaDasCortesiasCentavos) },
    { label: "Perdas", value: num(dados.perdas) },
  ];
  // The value of the losses is a cost: absent without the right to see costs.
  if (dados.valorDasPerdasCentavos != null) {
    itens.push({ label: "Valor das perdas", value: dinheiro(dados.valorDasPerdasCentavos) });
  }

  return (
    <SectionCard title="Cortesias e perdas do mês">
      <Pares itens={itens} />
    </SectionCard>
  );
}

export function Comissoes({ dados }: { dados: Secao<"comissoes"> }) {
  const garcons = num(dados.garcons);
  return (
    <SectionCard title="Comissões em aberto" actions={<Ir para="/gestao/equipe">Abrir</Ir>}>
      <p className="dash-destaque f4-num">{dinheiro(dados.abertaCentavos)}</p>
      <p className="dash-nota">
        {garcons === 0
          ? "Nenhum garçom com comissão a receber."
          : `A pagar para ${pluralizar(garcons, "garçom", "garçons")}.`}
      </p>
    </SectionCard>
  );
}

export function HistoricoDiario({ dias }: { dias: Secao<"historicoDiario"> }) {
  const itens = dias.map((d) => ({
    chave: d.dia,
    rotulo: dataCurta(d.dia),
    valor: num(d.liquidoCentavos),
    texto: dinheiro(d.liquidoCentavos),
  }));
  return (
    <SectionCard title="Últimos dias" description="Faturamento líquido de cada dia com venda.">
      {itens.length === 0 ? (
        <Vazio>Nenhum dia com venda nos últimos dias.</Vazio>
      ) : (
        <Barras itens={itens} rotulo="Faturamento por dia" />
      )}
    </SectionCard>
  );
}

export function ResumoAnual({ meses }: { meses: Secao<"resumoAnual"> }) {
  const itens = meses.map((m) => ({
    chave: String(num(m.mes)),
    rotulo: MESES[num(m.mes) - 1] ?? String(num(m.mes)),
    valor: num(m.liquidoCentavos),
    texto: dinheiro(m.liquidoCentavos),
  }));
  return (
    <SectionCard title="Resumo do ano" description="Faturamento líquido de cada mês.">
      {itens.length === 0 ? (
        <Vazio>Nenhuma venda registrada no ano.</Vazio>
      ) : (
        <Barras itens={itens} rotulo="Faturamento por mês" />
      )}
    </SectionCard>
  );
}
