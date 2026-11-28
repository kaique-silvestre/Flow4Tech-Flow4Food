/**
 * The `?dia=AAAA-MM-DD` of /gestao/reservas; absent is the server's operating day of today. In its own file because the router reads it: the rest of the screen stays out of the entry download.
 * A date that does not exist (or a half typed year) is dropped.
 */
export function buscaDeReservas(bruto: Record<string, unknown>): { dia?: string } {
  const dia = bruto["dia"];
  if (typeof dia !== "string" || !/^2\d{3}-\d{2}-\d{2}$/.test(dia)) {
    return {};
  }

  const data = new Date(`${dia}T00:00:00Z`);
  return !Number.isNaN(data.getTime()) && data.toISOString().startsWith(dia) ? { dia } : {};
}
