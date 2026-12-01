import { useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";
import type { Reserva } from "./logica";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
export class Recusado extends Error {}

/** The bookings of one operating day; without a date the server answers its own "today". The table map reads the same answer to name the guest of a reserved table. */
export function useReservas(dia: string | undefined, enabled: boolean) {
  return useQuery<Reserva[]>({
    queryKey: ["reservas", dia ?? "hoje"],
    enabled,
    refetchInterval: 15_000,
    queryFn: async () => {
      const { data, response } = await api.GET("/reservas", { params: { query: dia ? { dia } : {} } });
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("reservas");
      }

      return data.map((r) => ({ ...(r as unknown as Reserva), pessoas: Number(r.pessoas) }));
    },
  });
}
