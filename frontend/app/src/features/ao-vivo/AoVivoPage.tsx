import {
  Button,
  EmptyState,
  formatBRL,
  Notice,
  SectionCard,
  SegmentedControl,
  StatCard,
  StatGrid,
  ToneBadge,
  useFaixa,
} from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { useUnidades } from "../../shell/unidade";
import { useNomesDasContas } from "../dashboard/dados";
import { dataLonga, duracao, num, pontosBaseEmPorcento } from "../dashboard/logica";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { type Painel, Recusado, useFluxoDoPainel, usePainelAoVivo } from "./dados";
import { conexaoEmPalavras, horaDeLeitura, itemCritico, secoesDoPainel, valorDoAtalho } from "./logica";
import "./ao-vivo.css";

const SEM_PERMISSAO = "Você não tem permissão para ver o painel ao vivo.";
const dinheiro = (centavos: number | string | null | undefined) => formatBRL(num(centavos));
const pluralizar = (n: number, um: string, varios: string) => `${n} ${n === 1 ? um : varios}`;
const dataEHora = (instante: string) =>
  new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" }).format(
    new Date(instante),
  );

function Atalho({ para, children }: { para: string | null | undefined; children: string }) {
  const destino = valorDoAtalho(para);
  return destino ? (
    <Link to={destino} className="f4-btn av-ir" data-variant="secondary">
      {children}
    </Link>
  ) : null;
}

/** The shape of what is coming, at the width of the loaded screen. */
function EsqueletoDoPainel() {
  return (
    <div className="av-esqueleto" role="status" aria-label="Carregando o painel ao vivo" aria-busy="true">
      {[0, 1, 2].map((i) => (
        <span key={i} className="f4-skeleton av-esq-bloco" aria-hidden="true" />
      ))}
    </div>
  );
}

function Faturamento({ dados }: { dados: NonNullable<Painel["faturamento"]> }) {
  const horaCentavos = num(dados.horaCentavos);
  const comandasDaHora = num(dados.comandasDaHora);
  return (
    <SectionCard title="Faturamento" description="Hoje e nesta hora usam bases diferentes: não somam nem se comparam.">
      <StatGrid label="Faturamento de hoje e da hora">
        <StatCard label="Recebido hoje" value={dinheiro(dados.diaCentavos)} note="Dinheiro recebido, já sem estornos" />
        <StatCard
          label="Contas fechadas nesta hora"
          value={dinheiro(horaCentavos)}
          note={`${pluralizar(comandasDaHora, "conta fechada", "contas fechadas")} nesta hora, pelo total da conta`}
        />
        {dados.ticketMedioCentavos != null ? (
          <StatCard label="Ticket médio" value={dinheiro(dados.ticketMedioCentavos)} note="Por conta fechada hoje" />
        ) : null}
      </StatGrid>
      {dados.custoCentavos != null || dados.cmvPontosBase != null || dados.lucroEstimadoCentavos != null ? (
        <dl className="av-pares">
          {dados.custoCentavos != null ? (
            <div>
              <dt>Custo</dt>
              <dd className="f4-num">{dinheiro(dados.custoCentavos)}</dd>
            </div>
          ) : null}
          {dados.cmvPontosBase != null ? (
            <div>
              <dt>CMV</dt>
              <dd className="f4-num">{pontosBaseEmPorcento(num(dados.cmvPontosBase))}</dd>
            </div>
          ) : null}
          {dados.lucroEstimadoCentavos != null ? (
            <div>
              <dt>Lucro estimado</dt>
              <dd className="f4-num">{dinheiro(dados.lucroEstimadoCentavos)}</dd>
            </div>
          ) : null}
        </dl>
      ) : null}
      {dados.custoCompleto === false ? (
        <Notice tone="info">
          Custo incompleto: há produto vendido sem ficha técnica, então o CMV e o lucro não aparecem.
        </Notice>
      ) : null}
    </SectionCard>
  );
}

function Comandas({ dados, nomes }: { dados: NonNullable<Painel["comandas"]>; nomes: ReadonlyMap<string, string> }) {
  const abertas = num(dados.abertas);
  const paradas = num(dados.paradas);
  return (
    <SectionCard title="Comandas" actions={<Atalho para={dados.atalho}>Abrir comandas</Atalho>}>
      <StatGrid label="Comandas agora">
        <StatCard label="Abertas" value={abertas} note="Neste momento" />
        <StatCard
          label="Paradas"
          value={paradas}
          note="Abertas há 2 horas ou mais"
          tone={paradas > 0 ? "warning" : undefined}
        />
        <StatCard label="Fechadas hoje" value={num(dados.fechadasHoje)} />
      </StatGrid>
      {abertas === 0 ? (
        <p className="av-nota">Nenhuma comanda aberta agora.</p>
      ) : (
        <ul className="av-linhas" aria-label="Comandas abertas há mais tempo">
          {dados.maisAntigas.map((c) => (
            <li key={c.comandaId}>
              <span className="av-linha-nome">Comanda {num(c.numero)}</span>
              <b className="f4-num av-valor">há {duracao(num(c.minutosAberta))}</b>
              <small className="av-nota av-linha-detalhe">
                {c.garcomId ? (nomes.get(c.garcomId) ?? "Garçom") : "Sem garçom"}
              </small>
            </li>
          ))}
        </ul>
      )}
    </SectionCard>
  );
}

function Caixa({ dados }: { dados: NonNullable<Painel["caixa"]> }) {
  const abertos = num(dados.abertos);
  const divergencias = num(dados.divergenciasPendentes);
  return (
    <SectionCard title="Caixa" actions={<Atalho para={dados.atalho}>Abrir caixa</Atalho>}>
      <StatGrid label="Caixa agora">
        <StatCard
          label="Caixas abertos"
          value={abertos}
          note={dados.abertoDesde ? `O mais antigo, desde ${dataEHora(dados.abertoDesde)}` : "Nenhum aberto agora"}
        />
        <StatCard
          label="Divergências pendentes"
          value={divergencias}
          note="Diferenças esperando aprovação"
          tone={divergencias > 0 ? "alert" : undefined}
        />
      </StatGrid>
    </SectionCard>
  );
}

function Estoque({
  dados,
  unidades,
}: {
  dados: NonNullable<Painel["estoque"]>;
  /** Present only in the consolidated view: the same insumo comes once per unit, so each row says its unit by name. */
  unidades?: ReadonlyMap<string, string>;
}) {
  const total = num(dados.total);
  return (
    <SectionCard
      title="Estoque crítico"
      description={
        total === 0 ? undefined : `${pluralizar(total, "insumo zerado ou baixo", "insumos zerados ou baixos")}`
      }
      actions={<Atalho para={dados.atalho}>Abrir estoque</Atalho>}
    >
      {total === 0 ? (
        <p className="av-em-dia">
          <ToneBadge tone="success">Em dia</ToneBadge>
          <span>Nenhum insumo em alerta.</span>
        </p>
      ) : (
        <ul className="av-linhas" aria-label="Insumos em alerta">
          {dados.itens.map((i) => {
            const situacao = itemCritico(num(i.disponivel));
            return (
              <li key={`${i.unidadeId}-${i.insumoId}`}>
                <span className="av-linha-nome">{i.nome}</span>
                <ToneBadge tone={situacao.tom}>{situacao.texto}</ToneBadge>
                <small className="av-nota av-linha-detalhe">
                  {unidades ? `${unidades.get(i.unidadeId) ?? "Outra unidade"} · ` : ""}
                  {num(i.disponivel)} {i.unidadeBase} em estoque · mínimo {num(i.limite)}
                </small>
              </li>
            );
          })}
        </ul>
      )}
    </SectionCard>
  );
}

/**
 * The live panel at /gestao/ao-vivo: how the house is right now, read only. The first picture comes from `GET /relatorios/ao-vivo` and the stream (`/fluxo`) keeps it current. A section that is absent is
 * "not for you" (the caller lacks the permission of what it shows): it is not drawn, never drawn as zero; the cost fields and the shortcuts likewise appear only when the server sent them.
 * Reference: .scratch/S-00-novo-sistema/prototipos/index.html (dashboard cards, `#m=mobile` and `#m=web`).
 */
export function AoVivoPage() {
  const permissoes = usePermissoes();
  const contexto = useContextoDaSessao();
  const celular = useFaixa() === "celular";
  const [todas, definirTodas] = useState(false);
  const ver = permissoes.carregado && permissoes.pode("painel-ao-vivo:ver");
  const podeConsolidar = permissoes.carregado && permissoes.pode("painel-ao-vivo:ver-consolidado");
  const consolidado = podeConsolidar && todas;
  const consulta = usePainelAoVivo(ver, consolidado);
  const fluxo = useFluxoDoPainel(ver, consolidado);
  const painel = consulta.data;
  const nomes = useNomesDasContas(ver && painel?.comandas != null);
  const unidadesDaSessao = useUnidades();
  const nomesDasUnidades = new Map((unidadesDaSessao.data ?? []).map((u) => [u.id, u.nome]));
  const recusado = !ver || consulta.error instanceof Recusado || fluxo.recusado;
  const conexao = conexaoEmPalavras(fluxo.conexao);
  const desatualizado = painel !== undefined && fluxo.conexao !== "ao-vivo" && fluxo.conexao !== "conectando";

  // On the phone the shell already writes the unit under the title: say it once.
  const unidadeNoTitulo = consolidado ? "Todas as unidades" : celular ? "" : (contexto?.unidade ?? "");
  const subtitulo = [unidadeNoTitulo, painel ? dataLonga(painel.hoje) : ""].filter(Boolean).join(" · ");
  const cabecalho = <TituloDaTela titleId="ao-vivo-titulo" title="Painel ao vivo" subtitle={subtitulo || undefined} />;

  if (!permissoes.carregado) {
    return (
      <section className="av" aria-labelledby="ao-vivo-titulo">
        {cabecalho}
        <EsqueletoDoPainel />
      </section>
    );
  }

  if (recusado) {
    return (
      <section className="av" aria-labelledby="ao-vivo-titulo">
        {cabecalho}
        <Notice
          tone="info"
          action={
            <Link to="/salao" className="f4-btn av-ir" data-variant="secondary">
              Ir para as comandas
            </Link>
          }
        >
          {SEM_PERMISSAO}
        </Notice>
      </section>
    );
  }

  const secoes = painel ? secoesDoPainel(painel) : [];
  return (
    <section className="av" aria-labelledby="ao-vivo-titulo">
      {cabecalho}

      <div className="av-barra">
        {painel ? (
          <p className="av-conexao">
            {/* Offline is already said by the app's own banner: one notice per condition. */}
            {fluxo.conexao === "sem-rede" ? null : (
              <span role="status">
                <ToneBadge tone={conexao.tom}>{conexao.texto}</ToneBadge>
              </span>
            )}
            <span className="av-nota">
              {desatualizado ? "Números das" : "Atualizado às"} {horaDeLeitura(new Date(consulta.dataUpdatedAt))}
              {desatualizado ? ", podem estar desatualizados" : ""}
            </span>
          </p>
        ) : null}
        {podeConsolidar ? (
          <SegmentedControl
            label="Unidades"
            options={[
              { value: "unidade", label: "Esta unidade" },
              { value: "todas", label: "Todas as unidades" },
            ]}
            value={todas ? "todas" : "unidade"}
            onChange={(valor) => definirTodas(valor === "todas")}
          />
        ) : null}
      </div>

      {consulta.isPending ? <EsqueletoDoPainel /> : null}

      {consulta.isError ? (
        <Notice
          tone="error"
          action={
            <>
              <Button variant="secondary" onClick={() => void consulta.refetch()}>
                Tentar novamente
              </Button>
              <Link to="/salao" className="f4-btn av-ir" data-variant="secondary">
                Ir para as comandas
              </Link>
            </>
          }
        >
          Não foi possível carregar o painel ao vivo.
        </Notice>
      ) : null}

      {painel && secoes.length === 0 ? (
        <EmptyState title="Nada para mostrar por aqui.">
          Seu perfil pode abrir o painel, mas ainda não tem permissão para nenhuma das suas partes (faturamento,
          comandas, caixa ou estoque). Peça a quem administra os perfis.
        </EmptyState>
      ) : null}

      {painel ? (
        <div className="av-cartoes">
          {painel.faturamento != null ? <Faturamento dados={painel.faturamento} /> : null}
          {painel.comandas != null ? <Comandas dados={painel.comandas} nomes={nomes.data ?? new Map()} /> : null}
          {painel.caixa != null ? <Caixa dados={painel.caixa} /> : null}
          {painel.estoque != null ? (
            <Estoque dados={painel.estoque} {...(consolidado ? { unidades: nomesDasUnidades } : {})} />
          ) : null}
        </div>
      ) : null}
    </section>
  );
}
