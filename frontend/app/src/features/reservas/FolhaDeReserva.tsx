import { BottomSheet, Button, Notice, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useState } from "react";
import { flushSync } from "react-dom";
import type { Mesa } from "../comandas/tipos";
import { nomeDaMesa } from "../mesas/tipos";
import { api } from "../sessao/sessao";
import {
  diaDoCalendario,
  FORMULARIO_VAZIO,
  type Formulario,
  mensagemDaReserva,
  type Reserva,
  validarReserva,
} from "./logica";

interface Props {
  /** The day the screen shows (absent = today): the date field starts on it, never in the past. */
  dia: string | undefined;
  /** The active tables of the unit; empty hides the field (no tables, or the caller may not see them). */
  mesas: readonly Mesa[];
  onClose: () => void;
  onCriada: (reserva: Reserva) => void;
}

const ID_DO_FORMULARIO = "reserva-nova";

/** Brings a refusal into view when it appears. Centered: the nearest edge is behind the pinned footer of a sheet (and behind the tab bar of the page). */
export const aVista = (elemento: HTMLElement | null) => elemento?.scrollIntoView?.({ block: "center" });

/** What a refusal of the server speaks about: changing one of these makes it stale. */
const DO_PEDIDO: ReadonlySet<keyof Formulario> = new Set(["dia", "hora", "mesaId"]);

/**
 * "Nova reserva": the sheet on the phone, the side panel on tablet and computer. It needs a connection (a booking is never queued). Any refusal keeps the sheet open with what was typed;
 * the 409 of the table overlap is the screen's conflict state.
 */
export function FolhaDeReserva({ dia, mesas, onClose, onCriada }: Props) {
  const queryClient = useQueryClient();
  const hoje = diaDoCalendario(Date.now());
  const [form, setForm] = useState<Formulario>(() => ({
    ...FORMULARIO_VAZIO,
    dia: dia !== undefined && dia > hoje ? dia : hoje,
  }));
  const [erros, setErros] = useState<Partial<Record<keyof Formulario, string>>>({});
  /** `semResposta`: the line dropped and the booking may have been saved, so the warning stays whatever changes. */
  const [falha, setFalha] = useState<{ texto: string; conflito: boolean; semResposta?: boolean } | null>(null);
  const [enviando, setEnviando] = useState(false);

  const campo = (nome: keyof Formulario) => ({
    value: form[nome],
    error: erros[nome],
    onChange: (e: { target: { value: string } }) => {
      const novo = { ...form, [nome]: e.target.value };
      setForm(novo);
      // A marked field keeps its message only while it is still wrong (the time one also depends on the date).
      const { erros: ainda } = validarReserva(novo, Date.now());
      setErros((antes) => Object.fromEntries(Object.entries(ainda).filter(([marcado]) => marcado in antes)));
      if (DO_PEDIDO.has(nome) && !falha?.semResposta) {
        setFalha(null);
      }
    },
  });

  async function reservar(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const formulario = e.currentTarget;
    const { erros: achados, corpo } = validarReserva(form, Date.now());
    // Rendered at once, so the first wrong field can be found below.
    flushSync(() => setErros(achados));
    setFalha(null);
    if (!corpo) {
      const errado = formulario.querySelector<HTMLElement>('[aria-invalid="true"]');
      errado?.scrollIntoView?.({ block: "center" });
      errado?.focus({ preventScroll: true });
      return;
    }

    if (enviando) {
      return;
    }

    setEnviando(true);
    try {
      const { data, error, response } = await api.POST("/reservas", { body: corpo });
      if (data) {
        onCriada(data as unknown as Reserva);
        return;
      }

      const mesa = mesas.find((m) => m.id === form.mesaId);
      setFalha(
        mensagemDaReserva("criar", response.status, (error as { codigo?: string } | undefined)?.codigo, {
          mesa: mesa ? nomeDaMesa(mesa) : "A mesa",
          hora: form.hora,
        }),
      );
      void queryClient.invalidateQueries({ queryKey: ["reservas"] });
      void queryClient.invalidateQueries({ queryKey: ["mesas"] });
    } catch {
      // The server may have saved it before the line dropped, and a booking has no client id to repeat safely.
      setFalha({
        texto: "Sem conexão. Confira a lista antes de tentar de novo, para não reservar duas vezes.",
        conflito: false,
        semResposta: true,
      });
      void queryClient.invalidateQueries({ queryKey: ["reservas"] });
    }

    setEnviando(false);
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        // While sending, Escape and the scrim do nothing: the answer (a conflict) needs the sheet and what was typed.
        if (!aberta && !enviando) {
          onClose();
        }
      }}
      title="Nova reserva"
      description="Depois da meia-noite, use a data do calendário."
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={enviando}>
            Voltar
          </Button>
          <Button type="submit" form={ID_DO_FORMULARIO} loading={enviando}>
            Reservar
          </Button>
        </>
      }
    >
      <form id={ID_DO_FORMULARIO} className="agenda-form" onSubmit={(e) => void reservar(e)} noValidate>
        <TextField label="Nome" maxLength={80} autoComplete="off" required {...campo("nome")} />
        <TextField label="Telefone (opcional)" type="tel" maxLength={30} autoComplete="off" {...campo("telefone")} />
        <TextField
          label="Pessoas"
          inputMode="numeric"
          maxLength={3}
          autoComplete="off"
          required
          {...campo("pessoas")}
        />
        <div className="agenda-horas">
          <TextField label="Data" type="date" min={hoje} required {...campo("dia")} />
          <TextField label="Horário" type="time" required {...campo("hora")} />
        </div>
        {mesas.length > 0 ? (
          <div className="f4-field">
            <label htmlFor="reserva-mesa" className="f4-field-label">
              Mesa (opcional)
            </label>
            <div className="f4-field-control">
              <select id="reserva-mesa" className="f4-input" value={form.mesaId} onChange={campo("mesaId").onChange}>
                <option value="">Sem mesa</option>
                {mesas.map((m) => (
                  <option key={m.id} value={m.id}>
                    {nomeDaMesa(m)}
                  </option>
                ))}
              </select>
            </div>
          </div>
        ) : null}
        <TextField label="Observação (opcional)" maxLength={200} autoComplete="off" {...campo("observacao")} />
        {falha ? (
          <div ref={aVista}>
            <Notice
              tone={falha.conflito ? "warning" : "error"}
              title={falha.conflito ? "Horário em conflito" : undefined}
            >
              {falha.texto}
            </Notice>
          </div>
        ) : null}
      </form>
    </BottomSheet>
  );
}
