import { Button, Tag } from "@flow4tech/design-system";
import {
  diaPorExtenso,
  diasDaJanela,
  ehTarefa,
  horario,
  type Janela,
  NOME_DA_SITUACAO,
  type Ocorrencia,
  porDia,
  situacao,
} from "./logica";

interface Props {
  janela: Janela;
  hoje: string;
  ocorrencias: readonly Ocorrencia[];
  /** Week and day draw every day of the window; the list only the days that have something. */
  todosOsDias: boolean;
  /** The week: seven columns when the container has room (it decides in CSS), else the days stacked like the day and the list. */
  semana: boolean;
  unidades: ReadonlyMap<string, string>;
  podeMarcar: (o: Ocorrencia) => boolean;
  marcando: string | null;
  onAbrir: (o: Ocorrencia) => void;
  onMarcar: (o: Ocorrencia) => void;
}

const chaveDaOcorrencia = (o: Ocorrencia) => `${o.itemId}-${o.dataOriginal}`;

function onde(o: Ocorrencia, unidades: ReadonlyMap<string, string>): string {
  return o.unidadeId === null ? "Toda a organização" : (unidades.get(o.unidadeId) ?? "Esta unidade");
}

/** Week, day and list: the days in order, each with its items as rows (prototype `.cal-ag`). A row opens the item; a task has its own button to tick it. */
export function VisaoDeDias({
  janela,
  hoje,
  ocorrencias,
  todosOsDias,
  semana,
  unidades,
  podeMarcar,
  marcando,
  onAbrir,
  onMarcar,
}: Props) {
  const dias = porDia(ocorrencias);
  const lista = todosOsDias ? diasDaJanela(janela) : [...dias.keys()].sort();
  return (
    <div className="cal-dias" data-semana={semana || undefined}>
      {lista.map((dia) => {
        const itens = dias.get(dia) ?? [];
        const id = `cal-dia-${dia}`;
        return (
          <section key={dia} className="cal-dia-bloco" aria-labelledby={id} data-hoje={dia === hoje || undefined}>
            <h3 id={id}>
              <span className="cal-dia-nome">{diaPorExtenso(dia)}</span>
              {dia === hoje ? <Tag tone="accent">Hoje</Tag> : null}
            </h3>
            {itens.length === 0 ? (
              <p className="cal-nada">Nada marcado.</p>
            ) : (
              <ul className="cal-linhas">
                {itens.map((o) => {
                  const estado = situacao(o);
                  return (
                    <li key={chaveDaOcorrencia(o)} className="cal-linha" data-situacao={estado ?? undefined}>
                      <button
                        type="button"
                        className="cal-linha-abrir"
                        style={{ "--cor": o.cor ?? "var(--f4-accent)" } as React.CSSProperties}
                        onClick={() => onAbrir(o)}
                      >
                        <span className="cal-hora f4-num">{horario(o)}</span>
                        <span className="cal-corpo">
                          <strong>{o.titulo}</strong>
                          <small>
                            {`${ehTarefa(o) ? "Tarefa" : "Evento"}${o.recorrente ? " · Repete" : ""} · ${onde(o, unidades)}`}
                          </small>
                        </span>
                        {estado ? (
                          <span className="cal-situacao" data-situacao={estado}>
                            {NOME_DA_SITUACAO[estado]}
                          </span>
                        ) : null}
                      </button>
                      {podeMarcar(o) ? (
                        <Button
                          variant="secondary"
                          size="sm"
                          loading={marcando === chaveDaOcorrencia(o)}
                          aria-label={`${o.concluida ? "Reabrir" : "Concluir"} ${o.titulo}`}
                          onClick={() => onMarcar(o)}
                        >
                          {o.concluida ? "Reabrir" : "Concluir"}
                        </Button>
                      ) : null}
                    </li>
                  );
                })}
              </ul>
            )}
          </section>
        );
      })}
    </div>
  );
}
