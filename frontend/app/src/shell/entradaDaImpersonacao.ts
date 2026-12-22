// The entrance of an impersonation (F4-0288). The Control Tower opens the app at `/#imp=<one-time code>`. A fragment is never sent to a server and never reaches an access log or a referrer; this reads it,
// takes it out of the address at once (the code must not stay in the history or in a copied link) and posts it in the BODY of a POST. The code lives 90 seconds and works once.
import { entrarComCodigo, type ResultadoDaImpersonacao } from "../features/sessao/sessao";

const PREFIXO = "#imp=";

/** The code in the address, removed from it; null when there is none. */
export function tirarCodigoDoEndereco(): string | null {
  const hash = window.location.hash;
  if (!hash.startsWith(PREFIXO)) {
    return null;
  }

  const codigo = decodeURIComponent(hash.slice(PREFIXO.length));
  window.history.replaceState(null, "", `${window.location.pathname}${window.location.search}`);
  return codigo.length > 0 ? codigo : null;
}

/** Runs before the session is restored: an impersonation entrance replaces whatever session the cookie held. Resolves with the outcome, or null when there was no code. */
export async function entrarSeHouverCodigo(): Promise<ResultadoDaImpersonacao | null> {
  const codigo = tirarCodigoDoEndereco();
  return codigo === null ? null : await entrarComCodigo(codigo);
}

/** Time left as `mm:ss` (or `h:mm:ss`), never negative. */
export function tempoRestante(fimEm: string, agora: number): string {
  const total = Math.max(0, Math.floor((new Date(fimEm).getTime() - agora) / 1000));
  const h = Math.floor(total / 3600);
  const m = Math.floor((total % 3600) / 60);
  const s = total % 60;
  const dois = (n: number) => String(n).padStart(2, "0");
  return h > 0 ? `${h}:${dois(m)}:${dois(s)}` : `${dois(m)}:${dois(s)}`;
}
