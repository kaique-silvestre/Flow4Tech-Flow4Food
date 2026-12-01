import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";
import { Recusado } from "./consultas";
import { metodosParaQuitar } from "./credito";

export type ContaDeFiado = components["schemas"]["ContaDeFiadoDto"];
export type Voucher = components["schemas"]["VoucherDto"];

/** Under `["clientes"]`: whatever changes a customer (consent, anonymization) refreshes the balances too. */
export const CHAVE_DO_FIADO = ["clientes", "fiado"] as const;
export const chaveDaConta = (id: string) => [...CHAVE_DO_FIADO, "conta", id] as const;
export const chaveDosVouchers = (id: string) => ["clientes", "vouchers", id] as const;

function lido<T>({ data, response }: { data?: T | undefined; response: Response }): T {
  if (response.status === 403) {
    throw new Recusado();
  }

  if (data === undefined) {
    throw new Error("credito");
  }

  return data;
}

/** Who has a limit or owes something, in the server's order (largest debt first). */
export function useContasDeFiado(enabled = true) {
  return useQuery({
    queryKey: [...CHAVE_DO_FIADO, "lista"],
    enabled,
    queryFn: async () =>
      lido(await api.GET("/clientes/fiado")).map((c) => ({
        clienteId: c.clienteId,
        nome: c.nome,
        limiteCentavos: Number(c.limiteCentavos),
        dividaCentavos: Number(c.dividaCentavos),
        disponivelCentavos: Number(c.disponivelCentavos),
      })),
  });
}

export type Devedor = NonNullable<ReturnType<typeof useContasDeFiado>["data"]>[number];

/** The balances are money: nothing of them stays in memory after the screen leaves, so reopening starts from what the server says now. */
export function useContaDeFiado(clienteId: string) {
  return useQuery({
    queryKey: chaveDaConta(clienteId),
    gcTime: 0,
    queryFn: async () => lido(await api.GET("/clientes/{clienteId}/fiado", { params: { path: { clienteId } } })),
  });
}

export function useVouchers(clienteId: string) {
  return useQuery({
    queryKey: chaveDosVouchers(clienteId),
    gcTime: 0,
    queryFn: async () => lido(await api.GET("/clientes/{clienteId}/vouchers", { params: { path: { clienteId } } })),
  });
}

/** The methods a debt can be settled with now. Not the receipt's own cache: that one holds another shape of the same route. */
export function useMetodosParaQuitar() {
  return useQuery({
    queryKey: [...CHAVE_DO_FIADO, "metodos"],
    queryFn: async () => metodosParaQuitar(lido(await api.GET("/pagamentos/metodos"))),
  });
}
