/** Apart from dados.ts, which the shell reads on every screen: the history stays in the cash register's chunk. */
import { useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";
import { paraTurno, type Turno } from "./logica";

/** The shifts of the unit the caller may see, newest first, as the server sends them. */
export function useTurnos() {
  return useQuery<Turno[]>({
    queryKey: ["caixa", "turnos"],
    queryFn: async () => {
      const { data } = await api.GET("/caixa/turnos");
      if (!data) {
        throw new Error("turnos");
      }

      return data.map(paraTurno);
    },
  });
}
