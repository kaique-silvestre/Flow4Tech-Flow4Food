import { type Comanda, nomeExibido } from "../comandas/tipos";

/** The global search (prototype "BUSCA GLOBAL"): the screens of the menu the caller sees and the open comandas the server sent them. */
export interface Tela {
  to: string;
  label: string;
  grupo?: string | undefined;
  /** Words that also find it, never shown. */
  tambem?: string | undefined;
}

export const MAXIMO_DE_COMANDAS = 5;

const normalizar = (texto: string) =>
  texto
    .normalize("NFD")
    .replace(/\p{Diacritic}/gu, "")
    .toLowerCase();

const palavras = (texto: string) =>
  normalizar(texto)
    .split(/[\s#]+/)
    .filter(Boolean);

export function procurar<T extends Tela>(texto: string, telas: readonly T[], comandas: readonly Comanda[]) {
  const termos = palavras(texto);
  const bate = (alvo: string) => {
    const onde = normalizar(alvo);
    return termos.every((termo) => onde.includes(termo));
  };
  const numeros = new Set(termos.map(Number));
  const achadas =
    termos.length === 0
      ? []
      : comandas
          .filter((c) => bate(`${c.numeroTexto} ${nomeExibido(c)} ${c.garcomNome ?? ""}`))
          // The number typed is the surest sign: that comanda comes first.
          .sort((a, b) => Number(numeros.has(b.numero)) - Number(numeros.has(a.numero)));
  return {
    telas: telas.filter((t) => bate(`${t.label} ${t.grupo ?? ""} ${t.tambem ?? ""}`)),
    comandas: achadas.slice(0, MAXIMO_DE_COMANDAS),
    totalDeComandas: achadas.length,
  };
}

/** A text cut where the typed words are, to mark them. */
export function trechos(texto: string, busca: string): { texto: string; achado: boolean }[] {
  // Letter by letter, so each position of `onde` is the same position of `texto`.
  const onde = texto
    .split("")
    .map((letra) => normalizar(letra) || letra)
    .join("");
  const marcado = new Array<boolean>(texto.length).fill(false);
  for (const termo of palavras(busca)) {
    for (let i = onde.indexOf(termo); i >= 0; i = onde.indexOf(termo, i + termo.length)) {
      marcado.fill(true, i, i + termo.length);
    }
  }

  const partes: { texto: string; achado: boolean }[] = [];
  for (let i = 0; i < texto.length; i += 1) {
    const ultima = partes.at(-1);
    if (ultima && ultima.achado === marcado[i]) {
      ultima.texto += texto[i];
    } else {
      partes.push({ texto: texto[i] ?? "", achado: marcado[i] ?? false });
    }
  }

  return partes;
}
