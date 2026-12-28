import { readdirSync, readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { createMemoryHistory } from "@tanstack/react-router";
import { describe, expect, it } from "vitest";
import { telasDoAssistente } from "./features/assistente/telas";
import { createAppRouter } from "./router";

const RAIZ = resolve(__dirname, "../../..");
const COPIA = resolve(RAIZ, "backend/src/Assistente/Infrastructure/conhecimento.gerado.json");
const GUIAS = resolve(RAIZ, "docs/guias");
/** Not for who uses the system: the script of whoever runs the training. */
const FORA = ["treino.md"];

/** The guides as plain reading: the title out of the text, and a link to another guide becomes its name. */
function guias() {
  return readdirSync(GUIAS)
    .filter((nome) => nome.endsWith(".md") && !FORA.includes(nome))
    .sort()
    .map((nome) => {
      const [titulo = "", ...resto] = readFileSync(resolve(GUIAS, nome), "utf8").replaceAll("\r\n", "\n").split("\n");
      return {
        titulo: titulo.replace(/^#\s*/, ""),
        texto: resto
          .join("\n")
          .replace(/\[([^\]]+)\]\([^)]+\)/g, "$1")
          .trim(),
      };
    });
}

describe("what the assistant knows of the system", () => {
  it("is the same in the server's copy (ATUALIZAR_CONHECIMENTO=1 pnpm --filter @flow4tech/app test conhecimento rewrites it)", () => {
    const atual = `${JSON.stringify({ telas: telasDoAssistente, guias: guias() }, null, 2)}\n`;
    if (process.env["ATUALIZAR_CONHECIMENTO"] === "1") {
      writeFileSync(COPIA, atual);
    }

    expect(readFileSync(COPIA, "utf8")).toBe(atual);
  });

  it("names each screen once and only with addresses the app has", () => {
    const nomes = telasDoAssistente.map((t) => t.nome);
    expect(new Set(nomes).size).toBe(nomes.length);
    expect(nomes).toContain("DRE");
    for (const { caminho } of telasDoAssistente) {
      const router = createAppRouter(createMemoryHistory({ initialEntries: [caminho] }));
      const { pathname, search } = router.parseLocation(router.history.location);
      const tela = router.matchRoutes(pathname, search).at(-1);
      expect(tela?.fullPath, caminho).toBe(pathname);
      // What the address asks for inside the screen is something the screen understands.
      expect(tela?.search, caminho).toEqual(search);
    }
  });
});
