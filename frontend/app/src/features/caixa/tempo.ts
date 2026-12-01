/** The shift's own clock, apart from logica.ts so that it stays in the cash register's chunk (the shell reads logica.ts on every screen). */
import { diaEHora, hora } from "./logica";

/** How long the shift has been open: "12 min", "5 h", "5 h 08 min". */
export function tempoDoTurno(abertoEm: string, agora: number): string {
  const minutos = Math.max(0, Math.floor((agora - new Date(abertoEm).getTime()) / 60_000));
  if (minutos < 60) {
    return `${minutos} min`;
  }

  const resto = minutos % 60;
  return `${Math.floor(minutos / 60)} h${resto === 0 ? "" : ` ${String(resto).padStart(2, "0")} min`}`;
}

/** The opening time, with the day when it was not today. */
export function desde(abertoEm: string, agora: number): string {
  const mesmoDia = new Date(abertoEm).toDateString() === new Date(agora).toDateString();
  return mesmoDia ? hora(abertoEm) : diaEHora(abertoEm);
}
