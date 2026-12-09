import { Button, Icon, Tag } from "@flow4tech/design-system";
import {
  diaPorExtenso,
  diasDaJanela,
  type Entrada,
  horario,
  type Janela,
  NOME_DA_SITUACAO,
  porDia,
  rotuloDoTipo,
  situacao,
  situacaoDoSistema,
} from "./logica";

interface Props {
  janela: Janela;
  hoje: string;
  ocorrencias: readonly Entrada[];
  /** Week and day draw every day of the window; the list only the days that have something. */
  todosOsDias: boolean;
  /** The week: seven columns when the container has room (it decides in CSS), else the days stacked like the day and the list. */
  semana: boolean;
  unidades: ReadonlyMap<string, string>;
  podeMarcar: (o: Entrada) => boolean;
  marcando: string | null;
  onAbrir: (o: Entrada) => void;
  onMarcar: (o: Entrada) => void;
}

const chaveDaOcorrencia = (o: Entrada) => `${o.itemId}-${o.dataOriginal}`;

function onde(o: Entrada, unidades: ReadonlyMap<string, string>): string {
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
                    <li
                      key={chaveDaOcorrencia(o)}
                      className="cal-linha"
                      data-situacao={estado ?? undefined}
                      data-sistema={o.sistema ? "" : undefined}
                    >
                      <button
                        type="button"
                        className="cal-linha-abrir"
                        style={{ "--cor": o.cor ?? "var(--f4-accent)" } as React.CSSProperties}
                        onClick={() => onAbrir(o)}
                      >
                        <span className="cal-hora f4-num">{horario(o)}</span>
                        <span className="cal-corpo">
                          <strong>
                            {o.sistema ? (
                              <span className="cal-chip-icone" aria-hidden="true">
                                <Icon name={o.tipo === "pagamento" ? "wallet" : "menu-compras"} />
                              </span>
                            ) : null}
                            {o.titulo}
                          </strong>
                          <small>
                            {o.sistema
                              ? `${rotuloDoTipo(o)} · Do sistema`
                              : `${rotuloDoTipo(o)}${o.recorrente ? " · Repete" : ""} · ${onde(o, unidades)}`}
                          </small>
                        </span>
                        {o.sistema ? (
                          <span className="cal-situacao" data-situacao={o.sistema.situacao}>
                            {situacaoDoSistema(o.sistema)}
                          </span>
                        ) : estado ? (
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
