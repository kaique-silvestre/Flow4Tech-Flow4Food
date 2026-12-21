import { Button, DataTable, EmptyState, Notice, Skeleton, Tag } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useAdministrador } from "../../administrador";
import { type Fila, lerPainel, type Rotina, type SituacaoDaRotina } from "./api";
import { ZonaDeEmergencia } from "./Emergencia";

const PALAVRAS: Record<SituacaoDaRotina, string> = {
  "em-dia": "Em dia",
  atrasada: "Atrasada",
  "com-falhas": "Com falhas",
  integra: "Íntegra",
  violada: "Violada",
  parcial: "Verificação parcial",
  "sem-verificacao": "Sem verificação",
};

const PROBLEMAS = new Set<SituacaoDaRotina>(["atrasada", "com-falhas", "violada"]);

const quando = (iso: string | null) =>
  iso === null
    ? "—"
    : new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" }).format(new Date(iso));

function Situacao({ situacao }: { situacao: SituacaoDaRotina }) {
  return <Tag tone={PROBLEMAS.has(situacao) ? "warning" : undefined}>{PALAVRAS[situacao]}</Tag>;
}

const colunasDaFila = [
  { key: "nome", header: "Organização", cell: (f: Fila) => <b>{f.nome}</b> },
  { key: "pendentes", header: "Pendentes", cell: (f: Fila) => f.pendentes },
  { key: "falhas", header: "Falhas", cell: (f: Fila) => f.falhas },
  { key: "antiga", header: "Mais antigo esperando desde", cell: (f: Fila) => quando(f.maisAntigaEm) },
];

const colunasDasRotinas = [
  { key: "nome", header: "Rotina", cell: (r: Rotina) => <b>{r.nome}</b> },
  { key: "situacao", header: "Situação", cell: (r: Rotina) => <Situacao situacao={r.situacao} /> },
  { key: "detalhe", header: "Detalhe", cell: (r: Rotina) => r.detalhe },
];

export function OperacaoPage() {
  const queryClient = useQueryClient();
  const administrador = useAdministrador();
  const painel = useQuery({
    queryKey: ["control", "operacao"],
    queryFn: lerPainel,
    retry: false,
    refetchInterval: 30_000,
  });
  const dados = painel.data;

  if (dados === undefined) {
    return painel.isError ? (
      <Notice
        tone="error"
        title="Não foi possível carregar a operação."
        action={
          <Button size="sm" onClick={() => void painel.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        O servidor não respondeu.
      </Notice>
    ) : (
      <Skeleton rows={6} label="Carregando a operação" />
    );
  }

  const podeEmergencia = administrador.data?.permissoes.includes("seguranca:emergencia") === true;
  return (
    <>
      <div className="ct-cabeca-acao">
        <p className="ct-suave">Atualiza a cada 30 segundos. Só contagens: nenhum dado de cliente aparece aqui.</p>
        <Button
          variant="secondary"
          loading={painel.isFetching}
          onClick={() => void queryClient.invalidateQueries({ queryKey: ["control", "operacao"] })}
        >
          Atualizar
        </Button>
      </div>

      {dados.auditoria.violacoes.length > 0 ? (
        <Notice tone="error" icon="warn" title="Cadeia de auditoria violada.">
          {dados.auditoria.violacoes.map((v) => `${v.nome} (registro #${v.sequencia})`).join("; ")}. Trate como
          incidente de segurança.
        </Notice>
      ) : null}

      <section className="ct-cartao" aria-labelledby="op-rotinas">
        <h2 id="op-rotinas" className="ct-titulo-cartao">
          Rotinas
        </h2>
        <DataTable
          caption="Rotinas da plataforma"
          columns={colunasDasRotinas}
          rows={dados.rotinas}
          rowKey={(r) => r.chave}
        />
      </section>

      <section className="ct-cartao" aria-labelledby="op-filas">
        <h2 id="op-filas" className="ct-titulo-cartao">
          Fila de eventos <Situacao situacao={dados.situacaoDaFila} />
        </h2>
        <p>
          {dados.pendentes} pendente(s), {dados.falhas} com falha. Mais antigo esperando desde{" "}
          {quando(dados.maisAntigaEm)}.
        </p>
        <DataTable
          caption="Organizações com eventos pendentes ou com falha"
          columns={colunasDaFila}
          rows={dados.filas}
          rowKey={(f) => f.organizacaoId}
          empty={<EmptyState title="Fila vazia">Nenhuma organização com evento pendente ou com falha.</EmptyState>}
        />
      </section>

      {podeEmergencia ? <ZonaDeEmergencia painel={dados} /> : null}
    </>
  );
}
