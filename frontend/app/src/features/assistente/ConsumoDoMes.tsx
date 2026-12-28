import { Button, Notice, SectionCard } from "@flow4tech/design-system";
import { emPerguntas, emTokens, lerConsumo, nomeDoMes, useConsumo } from "./consumo";

/** How much the house used the assistant this month (F4-0375): one sentence, the bar of the ceiling, and who used it. */
export function ConsumoDoMes({ ligado }: { ligado: boolean }) {
  const { data: consumo, isError, refetch } = useConsumo(true);
  if (isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar o uso do mês.
      </Notice>
    );
  }

  if (!consumo || (!ligado && Number(consumo.tokens) === 0)) {
    return null;
  }

  const { frase, percentual, tom } = lerConsumo(consumo);
  const variasUnidades = new Set(consumo.pessoas.map((p) => p.unidade)).size > 1;
  return (
    <SectionCard title={`Uso em ${nomeDoMes(consumo.mes)}`} description={tom === "success" ? frase : undefined}>
      {tom === "success" ? null : <Notice tone={tom === "alert" ? "error" : "warning"}>{frase}</Notice>}
      {percentual === null ? null : (
        <div>
          <div className="ia-barra" data-tom={tom} aria-hidden="true">
            <span style={{ width: `${percentual}%` }} />
          </div>
          <small className="ia-nota f4-num">
            {emTokens(consumo.tokens)} de {emTokens(consumo.tetoMensal ?? 0)}
          </small>
        </div>
      )}
      {consumo.pessoas.length > 0 ? (
        <ul className="ia-pessoas" aria-label="Uso por pessoa">
          {consumo.pessoas.map((p) => (
            <li key={`${p.pessoa} ${p.unidade} ${p.tokens}`}>
              <span>
                {p.pessoa}
                {variasUnidades ? <small className="ia-nota"> · {p.unidade}</small> : null}
              </span>
              <span className="f4-num">
                {emPerguntas(p.mensagens)}
                <small className="ia-nota"> · {emTokens(p.tokens)}</small>
              </span>
            </li>
          ))}
        </ul>
      ) : null}
    </SectionCard>
  );
}
