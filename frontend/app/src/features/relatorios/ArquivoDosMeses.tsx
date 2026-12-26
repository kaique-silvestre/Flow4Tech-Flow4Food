import {
  Button,
  EmptyState,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Skeleton,
  ToneBadge,
} from "@flow4tech/design-system";
import { usePermissoes } from "../sessao/permissoes";
import { Recusado } from "./dados";
import {
  MESES_POR_PEDIDO,
  type MesArquivado,
  mesesDoIntervalo,
  nomeDoMes,
  PERMISSAO_DE_RESTAURAR,
  podePedir,
  useMesesArquivados,
  usePedirRestauracao,
} from "./dadosDoArquivo";

const SEM_PERMISSAO = "Você não tem permissão para restaurar meses arquivados.";
const PEDIDA = "A restauração roda em segundo plano. Você recebe um aviso no sino quando terminar.";

const dia = (iso: string | null) => (iso === null ? "" : new Date(iso).toLocaleDateString("pt-BR"));

const SITUACOES = {
  arquivado: { nome: "Arquivado", tom: "neutral" },
  pedida: { nome: "Pedido", tom: "warning" },
  restaurada: { nome: "Restaurado", tom: "success" },
  falhou: { nome: "Recusado", tom: "alert" },
} as const;

function detalhe(m: MesArquivado): string {
  switch (m.situacao) {
    case "pedida":
      return `Pedido em ${dia(m.pedidaEm)}. ${PEDIDA}`;
    case "restaurada":
      return `Restaurado até ${dia(m.expiraEm)}. Depois dessa data o mês é arquivado de novo.`;
    case "falhou":
      return "O arquivo guardado não confere com o registro. Nada foi alterado.";
    default:
      return "O detalhe deste mês está fora do sistema.";
  }
}

/** The archived months of the organization: the state of each and the request to bring one back. Rendered only with the permission. */
export function AbaArquivo() {
  const meses = useMesesArquivados(true);
  const pedir = usePedirRestauracao();

  if (meses.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  return (
    <SectionCard
      title="Meses arquivados"
      description="O detalhe antigo sai do sistema e fica guardado. Restaurar traz o mês de volta por 30 dias."
    >
      {pedir.isError ? <Notice tone="error">{pedir.error.message}</Notice> : null}
      {meses.isPending ? <Skeleton rows={3} label="Carregando os meses arquivados" /> : null}
      {meses.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void meses.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar os meses arquivados.
        </Notice>
      ) : null}
      {meses.data?.length === 0 ? (
        <EmptyState title="Nenhum mês arquivado.">Todo o detalhe das vendas ainda está no sistema.</EmptyState>
      ) : null}
      {meses.data && meses.data.length > 0 ? (
        <LogList label="Meses arquivados">
          {meses.data.map((m) => {
            const situacao = SITUACOES[m.situacao as keyof typeof SITUACOES] ?? SITUACOES.arquivado;
            return (
              <LogItem
                key={m.mes}
                title={
                  <>
                    {nomeDoMes(m.mes)} <ToneBadge tone={situacao.tom}>{situacao.nome}</ToneBadge>
                  </>
                }
                detail={detalhe(m)}
                end={
                  podePedir(m) ? (
                    <Button
                      size="sm"
                      variant="secondary"
                      aria-label={`Pedir restauração de ${nomeDoMes(m.mes)}`}
                      loading={pedir.isPending && pedir.variables.includes(m.mes)}
                      disabled={pedir.isPending}
                      onClick={() => pedir.mutate([m.mes])}
                    >
                      Pedir restauração
                    </Button>
                  ) : undefined
                }
              />
            );
          })}
        </LogList>
      ) : null}
    </SectionCard>
  );
}

/** On a report: the months of its period that are archived, with the same request. Nothing for who may not restore. */
export function OfertaDeRestauracao({ de, ate }: { de: string; ate: string }) {
  const permissoes = usePermissoes();
  const meses = useMesesArquivados(permissoes.pode(PERMISSAO_DE_RESTAURAR));
  const pedir = usePedirRestauracao();
  const doPeriodo = new Set(mesesDoIntervalo(de, ate));
  const afetados = (meses.data ?? []).filter((m) => doPeriodo.has(m.mes) && m.situacao !== "restaurada");
  if (afetados.length === 0) {
    return null;
  }

  const aPedir = afetados
    .filter(podePedir)
    .map((m) => m.mes)
    .sort()
    .slice(0, MESES_POR_PEDIDO);
  const primeiro = afetados.at(-1)?.mes ?? "";
  const ultimo = afetados.at(0)?.mes ?? "";
  const quais =
    primeiro === ultimo
      ? nomeDoMes(primeiro)
      : `${afetados.length} meses, de ${nomeDoMes(primeiro)} a ${nomeDoMes(ultimo)},`;
  return (
    <>
      <Notice
        tone="info"
        action={
          aPedir.length > 0 ? (
            <Button size="sm" variant="secondary" loading={pedir.isPending} onClick={() => pedir.mutate(aPedir)}>
              {afetados.length > MESES_POR_PEDIDO ? `Pedir restauração de ${aPedir.length} meses` : "Pedir restauração"}
            </Button>
          ) : undefined
        }
      >
        {aPedir.length > 0
          ? `O detalhe de ${quais} está arquivado. Peça a restauração para ver as comandas.`
          : `A restauração de ${quais} foi pedida. ${PEDIDA}`}
      </Notice>
      {pedir.isError ? <Notice tone="error">{pedir.error.message}</Notice> : null}
    </>
  );
}
