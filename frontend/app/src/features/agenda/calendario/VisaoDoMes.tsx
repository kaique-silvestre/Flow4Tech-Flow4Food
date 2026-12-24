import { Icon } from "@flow4tech/design-system";
import { DIAS_DA_SEMANA, diaPorExtenso, diasDaJanela, type Entrada, type Janela, porDia, rotuloDoTipo } from "./logica";

interface Props {
  janela: Janela;
  /** The day the month is about (the days outside it are drawn dimmed). */
  ancora: string;
  hoje: string;
  ocorrencias: readonly Entrada[];
  onAbrir: (o: Entrada) => void;
  onDia: (dia: string) => void;
  /** Items this person may reschedule by dragging (their own); with `onMover` a chip drags onto another day. */
  arrastavel: (o: Entrada) => boolean;
  onMover: (o: Entrada, dia: string) => void;
}

const POR_DIA = 3;

const chave = (o: Entrada) => `${o.itemId}-${o.dataOriginal}`;

/** The month grid (prototype `.cal-m`): up to three items a day as chips, "+N mais" opens the day. Narrow: only dots, the day button carries the count and opens the day. */
export function VisaoDoMes({ janela, ancora, hoje, ocorrencias, onAbrir, onDia, arrastavel, onMover }: Props) {
  const dias = porDia(ocorrencias);
  return (
    <div className="cal-mes">
      <div className="cal-mes-nomes" aria-hidden="true">
        {DIAS_DA_SEMANA.map((d) => (
          <span key={d}>{d}</span>
        ))}
      </div>
      <ol className="cal-mes-grade" aria-label="Dias do mês">
        {diasDaJanela(janela).map((dia) => {
          const itens = dias.get(dia) ?? [];
          const fora = dia.slice(0, 7) !== ancora.slice(0, 7);
          const quantos = itens.length;
          return (
            <li
              key={dia}
              className="cal-celula"
              onDragOver={(e) => e.preventDefault()}
              onDrop={(e) => {
                e.preventDefault();
                const alvo = ocorrencias.find((o) => chave(o) === e.dataTransfer.getData("text/plain"));
                if (alvo && alvo.data !== dia) {
                  onMover(alvo, dia);
                }
              }}
              data-fora={fora || undefined}
              data-hoje={dia === hoje || undefined}
            >
              <button
                type="button"
                className="cal-celula-n f4-num"
                aria-current={dia === hoje ? "date" : undefined}
                aria-label={`${diaPorExtenso(dia)}, ${quantos === 0 ? "nada marcado" : quantos === 1 ? "1 item" : `${quantos} itens`}`}
                onClick={() => onDia(dia)}
              >
                {Number(dia.slice(8))}
              </button>
              {quantos > 0 ? (
                <span className="cal-pontos" aria-hidden="true">
                  {itens.slice(0, 4).map((o) => (
                    <i
                      key={chave(o)}
                      data-forma={o.tipo === "pagamento" ? "quadrado" : o.tipo === "entrega" ? "losango" : "circulo"}
                      style={{ "--cor": o.cor ?? "var(--f4-accent)" } as React.CSSProperties}
                    />
                  ))}
                </span>
              ) : null}
              <ul className="cal-celula-itens">
                {itens.slice(0, POR_DIA).map((o) => (
                  <li key={chave(o)}>
                    <button
                      type="button"
                      className="cal-chip"
                      data-concluida={o.concluida || undefined}
                      data-atrasada={o.atrasada || undefined}
                      data-sistema={o.sistema ? "" : undefined}
                      title={o.titulo}
                      draggable={arrastavel(o) || undefined}
                      onDragStart={(e) => e.dataTransfer.setData("text/plain", chave(o))}
                      style={{ "--cor": o.cor ?? "var(--f4-accent)" } as React.CSSProperties}
                      onClick={() => onAbrir(o)}
                    >
                      {o.sistema ? (
                        <span className="cal-chip-icone" aria-hidden="true">
                          <Icon name={o.tipo === "pagamento" ? "wallet" : "menu-compras"} />
                        </span>
                      ) : null}
                      {o.horaInicio ? <span className="cal-chip-hora f4-num">{o.horaInicio}</span> : null}
                      <span className="cal-chip-titulo">
                        {o.tipo === "evento" ? null : <span className="f4-visually-hidden">{rotuloDoTipo(o)}: </span>}
                        {o.titulo}
                      </span>
                      {o.atrasada ? (
                        <>
                          <span className="cal-chip-atraso" aria-hidden="true">
                            !
                          </span>
                          <span className="f4-visually-hidden"> Atrasada</span>
                        </>
                      ) : null}
                    </button>
                  </li>
                ))}
                {quantos > POR_DIA ? (
                  <li>
                    <button type="button" className="cal-mais" onClick={() => onDia(dia)}>
                      +{quantos - POR_DIA} mais
                    </button>
                  </li>
                ) : null}
              </ul>
            </li>
          );
        })}
      </ol>
    </div>
  );
}
