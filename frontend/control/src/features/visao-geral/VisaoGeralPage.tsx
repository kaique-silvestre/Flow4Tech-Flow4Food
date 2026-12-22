import {
  Button,
  Chip,
  DataTable,
  EmptyState,
  formatBRL,
  Notice,
  Pagination,
  SearchField,
  Skeleton,
  StatCard,
  StatGrid,
  Tag,
} from "@flow4tech/design-system";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { type Atencao, type Dia, type Filtro, lerVisaoGeral, type Nivel, TAMANHO, type Uso } from "./api";

const SITUACOES: { id: Filtro["situacao"]; rotulo: string }[] = [
  { id: "todas", rotulo: "Todas" },
  { id: "ativa", rotulo: "Ativas" },
  { id: "em_teste", rotulo: "Em teste" },
  { id: "em-atraso", rotulo: "Em atraso" },
  { id: "suspensa", rotulo: "Suspensas" },
  { id: "bloqueada", rotulo: "Bloqueadas" },
  { id: "encerrada", rotulo: "Encerradas" },
];

const PALAVRA: Record<Nivel, string> = { critico: "Crítico", atencao: "Atenção", info: "Informação" };
const SITUACAO: Record<Uso["situacao"], string> = {
  em_teste: "Em teste",
  ativa: "Ativa",
  suspensa: "Suspensa",
  bloqueada: "Bloqueada",
  encerrada: "Encerrada",
};

const numero = new Intl.NumberFormat("pt-BR");
const diaCurto = new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit", timeZone: "UTC" });

function quando(iso: string | null): string {
  return iso === null
    ? "Nunca"
    : new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" }).format(new Date(iso));
}

/** The 14 days as bars. The picture is described in words and the numbers are in the table under it (color is never the only carrier). */
function Grafico({ serie }: { serie: Dia[] }) {
  const maior = Math.max(1, ...serie.map((d) => d.comandas));
  const total = serie.reduce((s, d) => s + d.comandas, 0);
  const largura = 24;
  return (
    <section className="ct-cartao" aria-labelledby="vg-grafico">
      <h2 id="vg-grafico" className="ct-titulo-cartao">
        Comandas nos últimos {serie.length} dias
      </h2>
      <svg
        role="img"
        aria-label={`${numero.format(total)} comandas em ${serie.length} dias; hoje ${serie.at(-1)?.comandas ?? 0}`}
        viewBox={`0 0 ${serie.length * largura} 80`}
        width="100%"
        height="120"
        preserveAspectRatio="none"
      >
        {serie.map((d, i) => {
          const altura = Math.round((d.comandas / maior) * 70);
          return (
            <rect
              key={d.dia}
              x={i * largura + 3}
              y={78 - altura}
              width={largura - 6}
              height={Math.max(altura, 1)}
              fill="currentColor"
              opacity={i === serie.length - 1 ? 1 : 0.55}
            >
              <title>{`${diaCurto.format(new Date(`${d.dia}T00:00:00Z`))}: ${d.comandas}`}</title>
            </rect>
          );
        })}
      </svg>
      <table className="ct-tabela-curta" aria-label="Comandas por dia">
        <thead>
          <tr>
            {serie.map((d) => (
              <th key={d.dia} scope="col">
                {diaCurto.format(new Date(`${d.dia}T00:00:00Z`))}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          <tr>
            {serie.map((d) => (
              <td key={d.dia}>{d.comandas}</td>
            ))}
          </tr>
        </tbody>
      </table>
    </section>
  );
}

function PrecisaDeAtencao({ itens }: { itens: Atencao[] }) {
  return (
    <section className="ct-cartao" aria-labelledby="vg-atencao">
      <h2 id="vg-atencao" className="ct-titulo-cartao">
        Precisa de atenção
      </h2>
      {itens.length === 0 ? (
        <p className="ct-suave">Nada pedindo atenção agora.</p>
      ) : (
        <ul className="ct-lista-atencao">
          {itens.map((i) => (
            <li key={`${i.organizacaoId}-${i.motivo}`}>
              <Tag tone={i.nivel === "info" ? undefined : i.nivel === "critico" ? "warning" : "accent"}>
                {PALAVRA[i.nivel]}
              </Tag>{" "}
              <b>{i.nome}</b>: {i.motivo}
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

const colunas = [
  { key: "nome", header: "Organização", cell: (u: Uso) => <b>{u.nome}</b> },
  { key: "situacao", header: "Situação", cell: (u: Uso) => <Tag>{SITUACAO[u.situacao]}</Tag> },
  { key: "unidades", header: "Unidades", cell: (u: Uso) => numero.format(u.unidades) },
  { key: "usuarios", header: "Usuários ativos", cell: (u: Uso) => numero.format(u.usuarios) },
  { key: "hoje", header: "Comandas hoje", cell: (u: Uso) => numero.format(u.comandasHoje) },
  { key: "periodo", header: "Comandas em 14 dias", cell: (u: Uso) => numero.format(u.comandasNoPeriodo) },
  { key: "acesso", header: "Último acesso", cell: (u: Uso) => quando(u.ultimoAcesso) },
];

export function VisaoGeralPage() {
  const [digitado, setDigitado] = useState("");
  const [filtro, setFiltro] = useState<Filtro>({ busca: "", situacao: "todas", pagina: 1 });
  useEffect(() => {
    const espera = setTimeout(
      () => setFiltro((f) => (f.busca === digitado ? f : { ...f, busca: digitado, pagina: 1 })),
      300,
    );
    return () => clearTimeout(espera);
  }, [digitado]);
  const consulta = useQuery({
    queryKey: ["control", "visao-geral", filtro],
    queryFn: () => lerVisaoGeral(filtro),
    placeholderData: keepPreviousData,
    retry: false,
  });
  const dados = consulta.data;

  if (dados === undefined) {
    return consulta.isError ? (
      <Notice
        tone="error"
        title="Não foi possível carregar a visão geral."
        action={
          <Button size="sm" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        O servidor não respondeu.
      </Notice>
    ) : (
      <Skeleton rows={6} label="Carregando a visão geral" />
    );
  }

  return (
    <div className="ct-pilha">
      <StatGrid label="Números da plataforma">
        <StatCard label="Organizações ativas" value={numero.format(dados.ativas)} />
        <StatCard
          label="Em teste"
          value={dados.emTeste === null ? "—" : numero.format(dados.emTeste)}
          note={`${dados.emTesteAcabando ?? 0} acabam em até 3 dias`}
        />
        {dados.receita ? (
          <StatCard
            label="Receita mensal (MRR)"
            value={formatBRL(dados.receita.mrrEmCentavos)}
            note={
              dados.emAtraso > 0
                ? `${numero.format(dados.emAtraso)} em atraso (${formatBRL(dados.receita.emAtrasoEmCentavos)})`
                : "nada em atraso"
            }
          />
        ) : (
          <StatCard label="Em atraso" value={numero.format(dados.emAtraso)} note="ativas além do vencimento" />
        )}
        <StatCard label="Comandas hoje" value={numero.format(dados.comandasHoje)} />
      </StatGrid>
      <Grafico serie={dados.serie} />
      <PrecisaDeAtencao itens={dados.atencao} />

      <section className="ct-secao" aria-labelledby="vg-uso">
        <h2 id="vg-uso" className="ct-titulo-cartao">
          Uso por organização
        </h2>
        <div className="ct-barra">
          <SearchField
            label="Buscar organização"
            placeholder="Nome da organização"
            value={digitado}
            onChange={(e) => setDigitado(e.target.value)}
          />
        </div>
        <div className="ct-chips" role="group" aria-label="Situação">
          {SITUACOES.map((s) => (
            <Chip
              key={s.id}
              selected={filtro.situacao === s.id}
              onClick={() => setFiltro((f) => ({ ...f, situacao: s.id, pagina: 1 }))}
            >
              {s.rotulo}
            </Chip>
          ))}
        </div>
        <DataTable
          caption="Uso por organização"
          columns={colunas}
          rows={dados.uso}
          rowKey={(u) => u.organizacaoId}
          empty={<EmptyState title="Nada encontrado">Mude a busca ou a situação.</EmptyState>}
          footer={
            <Pagination
              page={filtro.pagina}
              pageSize={TAMANHO}
              total={dados.total}
              onPageChange={(pagina) => setFiltro((f) => ({ ...f, pagina }))}
            />
          }
        />
      </section>
    </div>
  );
}
