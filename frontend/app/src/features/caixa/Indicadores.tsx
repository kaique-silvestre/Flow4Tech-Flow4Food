import { formatBRL, StatCard, StatGrid } from "@flow4tech/design-system";
import { useAgora } from "../comandas/agora";
import { useContextoDaSessao } from "../sessao/contexto";
import { esperadoDaGaveta, type Resumo } from "./logica";
import { desde, tempoDoTurno } from "./tempo";

/** The four numbers of the open shift. While the count is blind nothing that tells the expected cash is drawn. */
export function Indicadores({ resumo }: { resumo: Resumo }) {
  const agora = useAgora();
  const unidade = useContextoDaSessao()?.unidade;
  const esperado = esperadoDaGaveta(resumo);
  const turno = resumo.turno;
  return (
    <StatGrid label="Resumo do seu turno">
      <StatCard
        label="Dinheiro na gaveta"
        value={esperado === null ? "Oculto" : formatBRL(esperado)}
        note={
          esperado === null
            ? "Conferência cega: o valor esperado aparece depois que você enviar a contagem."
            : `Fundo ${formatBRL(turno.fundoCentavos)} + entradas − saídas. O fundo não é venda.`
        }
      />
      {esperado === null ? (
        <StatCard
          label="Fundo de troco"
          value={formatBRL(turno.fundoCentavos)}
          note="Já estava na gaveta: não é venda."
        />
      ) : (
        <StatCard
          label="Recebido em dinheiro"
          value={formatBRL(turno.recebidoDinheiroCentavos)}
          note="Sem o fundo de troco, antes de estornos."
        />
      )}
      <StatCard
        label="Sangrias"
        value={`${resumo.sangriasCentavos > 0 ? "−" : ""}${formatBRL(resumo.sangriasCentavos)}`}
        note={`Suprimentos: +${formatBRL(resumo.suprimentosCentavos)}`}
      />
      <StatCard
        label="Aberto há"
        value={tempoDoTurno(turno.abertoEm, agora)}
        note={`desde ${desde(turno.abertoEm, agora)}${unidade ? ` · ${unidade}` : ""}`}
      />
    </StatGrid>
  );
}
