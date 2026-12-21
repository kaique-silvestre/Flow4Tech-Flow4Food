import type { components } from "@flow4tech/api-client";
import { chamar } from "../../api";

export type PaginaDaAuditoria = components["schemas"]["ControlAuditoriaPagina"];
export type RegistroDaAuditoria = components["schemas"]["ControlAuditoriaItem"];
export type VerificacaoDaAuditoria = components["schemas"]["ControlAuditoriaVerificacao"];

export interface FiltroDaAuditoria {
  texto: string;
  administrador: string;
  tipo: string;
  /** Local calendar days (`AAAA-MM-DD`), both included. */
  de: string;
  ate: string;
  pagina: number;
  tamanho: number;
}

/** The server said no to the permission (the profile changed after the screen opened). */
export class SemPermissaoError extends Error {}

/** The first instant of a local calendar day, as the ISO instant the API compares with. */
function inicioDoDia(dia: string, somar = 0): string {
  const [ano = 0, mes = 1, d = 1] = dia.split("-").map(Number);
  return new Date(ano, mes - 1, d + somar).toISOString();
}

function consultaDe(filtro: FiltroDaAuditoria): string {
  const p = new URLSearchParams({ pagina: String(filtro.pagina), tamanho: String(filtro.tamanho) });
  if (filtro.texto.trim() !== "") {
    p.set("q", filtro.texto.trim());
  }

  if (filtro.administrador !== "") {
    p.set("administrador", filtro.administrador);
  }

  if (filtro.tipo !== "") {
    p.set("tipo", filtro.tipo);
  }

  if (filtro.de !== "") {
    p.set("de", inicioDoDia(filtro.de));
  }

  if (filtro.ate !== "") {
    p.set("ate", inicioDoDia(filtro.ate, 1));
  }

  return p.toString();
}

async function ler<T>(resposta: Response): Promise<T> {
  if (resposta.status === 403) {
    throw new SemPermissaoError("403");
  }

  if (!resposta.ok) {
    throw new Error(`auditoria ${resposta.status}`);
  }

  return (await resposta.json()) as T;
}

export async function listarAuditoria(filtro: FiltroDaAuditoria): Promise<PaginaDaAuditoria> {
  return ler(await chamar(`/control/api/auditoria/registros?${consultaDe(filtro)}`));
}

export async function verificarAuditoria(): Promise<VerificacaoDaAuditoria> {
  return ler(await chamar("/control/api/auditoria/verificar", { method: "POST" }));
}
