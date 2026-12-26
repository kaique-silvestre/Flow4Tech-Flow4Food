import type { components } from "@flow4tech/api-client";

export type Papel = components["schemas"]["PapelDto"];

/** Every printer of these widths leaves the same room at the sides: 48 mm of text on the 58 paper, 72 mm on the 80. That is 1.5 mm a column, on both. */
const COLUNA_MM = 1.5;
const LINHA_MM = 3.6;
const LINHA_GRANDE_MM = 6.4;
const SOBRA_EMBAIXO_MM = 10;

/** Black on white whatever the theme, and nothing of the app around it. */
const SO_O_PAPEL = `
.coz-papel { display: none }
@media print {
  body { min-height: 0; margin: 0; background: white }
  body > :not(.coz-papel) { display: none }
  body > .coz-papel { display: block; margin: 0 auto; color: black }
  .coz-papel p { margin: 0; font-family: "Courier New", Courier, "Liberation Mono", monospace; font-weight: 700; white-space: pre }
}`;

/** Some browsers never say the print window closed: after this the station goes on. */
const ESPERA_MAXIMA_MS = 60_000;

/** The page is as long as the text, so the printer cuts right after it. */
export function alturaDoPapel(papel: Pick<Papel, "linhas">): number {
  const texto = papel.linhas.reduce((mm, l) => mm + (l.grande ? LINHA_GRANDE_MM : LINHA_MM), 0);
  return Math.ceil(texto + SOBRA_EMBAIXO_MM);
}

/**
 * Prints one paper and nothing else of the page: the paper is put beside the app only while the browser prints, with the style that hides the rest. Ends when the browser says it is done with it, which is
 * all a browser can say: whether the paper came out, nobody tells it.
 */
export async function imprimirPapel(papel: Papel): Promise<void> {
  const largura = Number(papel.largura);
  const folha = document.createElement("div");
  folha.className = "coz-papel";
  folha.style.width = `${Number(papel.colunas) * COLUNA_MM}mm`;
  for (const linha of papel.linhas) {
    const p = document.createElement("p");
    p.textContent = linha.texto;
    p.style.fontSize = `${(COLUNA_MM / 0.6) * (linha.grande ? 2 : 1)}mm`;
    p.style.lineHeight = `${linha.grande ? LINHA_GRANDE_MM : LINHA_MM}mm`;
    folha.append(p);
  }

  const pagina = document.createElement("style");
  pagina.textContent = `@page { size: ${largura}mm ${alturaDoPapel(papel)}mm; margin: 0 } ${SO_O_PAPEL}`;
  document.head.append(pagina);
  document.body.append(folha);
  try {
    await new Promise<void>((resolver) => {
      const pronto = () => {
        clearTimeout(limite);
        window.removeEventListener("afterprint", pronto);
        resolver();
      };
      const limite = setTimeout(pronto, ESPERA_MAXIMA_MS);
      window.addEventListener("afterprint", pronto);
      window.print();
    });
  } finally {
    folha.remove();
    pagina.remove();
  }
}

/** A paper of this screen's own making, to see if the printer answers. */
export function papelDeTeste(largura: number, impressora: string, agora: Date): Papel {
  const colunas = largura === 58 ? 32 : 48;
  const risco = { texto: "-".repeat(colunas), grande: false };
  const hora = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" }).format(agora);
  return {
    id: "teste",
    tentativa: 1,
    largura,
    colunas,
    linhas: [
      { texto: "TESTE", grande: true },
      { texto: impressora.slice(0, colunas), grande: false },
      { texto: `Impresso às ${hora}`, grande: false },
      risco,
      { texto: "Se deu para ler", grande: true },
      { texto: "está tudo certo.", grande: true },
      risco,
    ],
  };
}
