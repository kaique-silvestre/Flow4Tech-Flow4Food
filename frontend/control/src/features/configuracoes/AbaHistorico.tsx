import { Button, EmptyState, LogItem, LogList, SectionCard, Skeleton, Tag } from "@flow4tech/design-system";
import type { VersaoDoHistorico } from "./api";
import { ROTULOS } from "./rotulos";

export const quando = (iso: string) =>
  new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" });

/** Every save is a version, with who saved it and why; any earlier version can be restored (which makes a new version that copies it). */
export function AbaHistorico({
  versoes,
  carregando,
  falhou,
  tentar,
  vigente,
  podeRestaurar,
  aoRestaurar,
}: {
  versoes: VersaoDoHistorico[] | undefined;
  carregando: boolean;
  falhou: boolean;
  tentar: () => void;
  vigente: number;
  podeRestaurar: boolean;
  aoRestaurar: (versao: VersaoDoHistorico) => void;
}) {
  if (carregando) {
    return <Skeleton rows={3} label="Carregando o histórico" />;
  }

  if (falhou || versoes === undefined) {
    return (
      <EmptyState
        title="Não foi possível carregar o histórico"
        action={<Button onClick={tentar}>Tentar novamente</Button>}
      >
        As versões continuam guardadas.
      </EmptyState>
    );
  }

  return (
    <SectionCard title="Versões da configuração" description="Cada salvamento é uma versão, com autor e motivo.">
      {versoes.length === 0 ? (
        <p className="ct-nota">Sem alterações: valem os padrões e a lista de IP da configuração do servidor.</p>
      ) : (
        <LogList label="Versões">
          {versoes.map((v) => (
            <LogItem
              key={v.versao}
              title={
                <>
                  Versão {v.versao} {v.versao === vigente ? <Tag tone="accent">vigente</Tag> : null}
                </>
              }
              detail={
                <>
                  {v.administradorNome} · {quando(v.criadaEm)}
                  <br />
                  Motivo: {v.motivo}
                  {v.restauraVersao ? (
                    <>
                      <br />
                      Restaura a versão {v.restauraVersao}
                    </>
                  ) : null}
                  {v.alterados.length > 0 ? (
                    <>
                      <br />
                      Mudou: {v.alterados.map((c) => ROTULOS[c] ?? c).join("; ")}
                    </>
                  ) : null}
                </>
              }
              end={
                podeRestaurar && v.versao !== vigente ? (
                  <Button
                    size="sm"
                    variant="secondary"
                    aria-label={`Restaurar a versão ${v.versao}`}
                    onClick={() => aoRestaurar(v)}
                  >
                    Restaurar
                  </Button>
                ) : null
              }
            />
          ))}
        </LogList>
      )}
    </SectionCard>
  );
}
