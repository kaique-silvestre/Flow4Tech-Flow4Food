import type { components } from "@flow4tech/api-client";
import type { Tone } from "@flow4tech/design-system";

export type EstadoDaReserva = "reservada" | "chegou" | "cancelada" | "nao-compareceu";

/** A booking as the screen reads it (`ReservaDto`; the numbers of the contract may come as text). */
export type Reserva = Omit<components["schemas"]["ReservaDto"], "pessoas" | "estado"> & {
  pessoas: number;
  estado: EstadoDaReserva;
};

export type CorpoDaReserva = components["schemas"]["CriarReservaRequest"];

/** The word and the badge tone of each state: the marker shape differs per tone, so a state is never color alone. */
export const SELO: Record<EstadoDaReserva, { palavra: string; tom: Tone }> = {
  reservada: { palavra: "Aguardando", tom: "warning" },
  chegou: { palavra: "Chegou", tom: "success" },
  cancelada: { palavra: "Cancelada", tom: "neutral" },
  "nao-compareceu": { palavra: "Não compareceu", tom: "alert" },
};

const porHorario = (a: Reserva, b: Reserva) => Date.parse(a.horario) - Date.parse(b.horario);

export function agrupar(reservas: readonly Reserva[]) {
  const ordenadas = [...reservas].sort(porHorario);
  return {
    aguardando: ordenadas.filter((r) => r.estado === "reservada"),
    encerradas: ordenadas.filter((r) => r.estado !== "reservada"),
  };
}

/** How many bookings of the list are in each state (the chips and the indicators). */
export function contarPorEstado(reservas: readonly Reserva[]): Record<EstadoDaReserva, number> {
  const quantas = { reservada: 0, chegou: 0, cancelada: 0, "nao-compareceu": 0 };
  for (const { estado } of reservas) {
    quantas[estado] += 1;
  }

  return quantas;
}

export const textoDePessoas = (n: number) => `${n} ${n === 1 ? "pessoa" : "pessoas"}`;

export function resumoDaEspera(aguardando: readonly Reserva[]): string {
  const pessoas = aguardando.reduce((soma, r) => soma + r.pessoas, 0);
  return `${aguardando.length} ${aguardando.length === 1 ? "reserva" : "reservas"} · ${textoDePessoas(pessoas)}`;
}

const doisDigitos = (n: number) => String(n).padStart(2, "0");

/** The calendar date (device clock) as `AAAA-MM-DD`, the value a date field takes. */
export function diaDoCalendario(instante: number): string {
  const d = new Date(instante);
  return `${d.getFullYear()}-${doisDigitos(d.getMonth() + 1)}-${doisDigitos(d.getDate())}`;
}

/** The hour of a booking on the device clock, plus `dd/mm` when the calendar date is not its operating day (after midnight). */
export function quando(reserva: Pick<Reserva, "horario" | "diaOperacional">) {
  const d = new Date(reserva.horario);
  const outroDia = diaDoCalendario(d.getTime()) !== reserva.diaOperacional;
  return {
    hora: `${doisDigitos(d.getHours())}:${doisDigitos(d.getMinutes())}`,
    data: outroDia ? `${doisDigitos(d.getDate())}/${doisDigitos(d.getMonth() + 1)}` : null,
  };
}

/** Same window in which the table map already shows the table as reserved (120 min before the booking). */
const ANTECEDENCIA_SEM_PERGUNTA = 120 * 60_000;

/** Arriving opens a comanda and cannot be undone: a booking still far ahead asks first (a tap on the wrong row would lose it). */
export function chegadaAntecipada(reserva: Pick<Reserva, "horario">, agora: number): boolean {
  return Date.parse(reserva.horario) - agora > ANTECEDENCIA_SEM_PERGUNTA;
}

export interface Formulario {
  nome: string;
  telefone: string;
  pessoas: string;
  dia: string;
  hora: string;
  mesaId: string;
  observacao: string;
}

export const FORMULARIO_VAZIO: Formulario = {
  nome: "",
  telefone: "",
  pessoas: "",
  dia: "",
  hora: "",
  mesaId: "",
  observacao: "",
};

type ErrosDoFormulario = Partial<Record<keyof Formulario, string>>;

/** Format only, the same limits as the server's rules: opening hours and table overlap are the server's answer. */
export function validarReserva(
  form: Formulario,
  agora: number,
): { erros: ErrosDoFormulario; corpo: CorpoDaReserva | null } {
  const erros: ErrosDoFormulario = {};
  const nome = form.nome.trim().replace(/\s+/g, " ");
  const telefone = form.telefone.trim();
  const pessoas = Number(form.pessoas);
  const instante = new Date(`${form.dia}T${form.hora}`);
  if (nome === "") {
    erros.nome = "Informe o nome.";
  }

  const digitos = telefone.replace(/\D/g, "").length;
  if (telefone !== "" && (!/^\+?[\d ()-]+$/.test(telefone) || digitos < 8 || digitos > 15)) {
    erros.telefone = "Use de 8 a 15 dígitos (aceita + no começo, espaços, traços e parênteses).";
  }

  if (!/^\d{1,3}$/.test(form.pessoas.trim()) || pessoas < 1) {
    erros.pessoas = "Informe quantas pessoas, de 1 a 999.";
  }

  if (form.dia === "") {
    erros.dia = "Escolha a data.";
  }

  if (form.hora === "") {
    erros.hora = "Escolha o horário.";
  } else if (form.dia !== "" && !(instante.getTime() >= agora)) {
    erros.hora = "Escolha um horário que ainda não passou.";
  }

  if (Object.keys(erros).length > 0) {
    return { erros, corpo: null };
  }

  return {
    erros,
    corpo: {
      nome,
      telefone: telefone || null,
      pessoas,
      horario: instante.toISOString(),
      mesaId: form.mesaId || null,
      observacao: form.observacao.trim() || null,
    },
  };
}

type AcaoDaReserva = "criar" | "chegou" | "cancelar" | "nao-compareceu";

interface Recusa {
  texto: string;
  /** The table already has a booking too close to the asked time. */
  conflito: boolean;
  /** The booking is gone or no longer waiting: nothing left to retry on it. */
  encerrada: boolean;
}

const recusa = (texto: string, extra: Partial<Recusa> = {}): Recusa => ({
  texto,
  conflito: false,
  encerrada: false,
  ...extra,
});

/** What the person reads for each refusal of the reservation routes; the code never reaches the screen. */
export function mensagemDaReserva(
  acao: AcaoDaReserva,
  status: number,
  codigo: string | undefined,
  alvo: { mesa: string; hora: string },
): Recusa {
  if (status === 403) {
    return recusa("Você não tem permissão para isso.");
  }

  switch (codigo) {
    case "sobreposta":
      return recusa(
        `${alvo.mesa} já tem reserva a menos de 2 horas das ${alvo.hora}. Escolha outro horário ou outra mesa.`,
        { conflito: true },
      );
    case "fora-do-horario":
      return recusa(
        acao === "chegou"
          ? "A unidade está fora do horário de funcionamento agora. A reserva continua aguardando."
          : "A unidade está fechada nesse horário. Confira a agenda de funcionamento.",
      );
    case "mesas-desligadas":
      return recusa(
        acao === "chegou"
          ? "Esta unidade não usa mesas. Cancele e reserve de novo, sem mesa."
          : "Esta unidade não usa mesas. Reserve sem mesa.",
      );
    case "mesa-indisponivel":
      return recusa("A mesa desta reserva não está mais disponível. Cancele e reserve de novo em outra mesa.");
    case "estado-invalido":
      return recusa("Esta reserva já foi encerrada em outro aparelho. Atualizamos a lista.", { encerrada: true });
    case "nao-encontrada":
      return acao === "criar"
        ? recusa("Essa mesa não existe mais. Escolha outra.")
        : recusa("Esta reserva não existe mais. Atualizamos a lista.", { encerrada: true });
    case "invalido":
      return recusa("Confira os dados. O horário não pode estar no passado.");
    default:
      return recusa("Não foi possível salvar. Tente de novo.");
  }
}
