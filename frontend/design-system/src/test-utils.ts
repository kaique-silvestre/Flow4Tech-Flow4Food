import { readFileSync } from "node:fs";
import { dirname, resolve } from "node:path";

/** A stylesheet with its relative `@import`s inlined in order, as the bundler ships it: the tests read the cascade, not one file of it. */
export function folha(caminho: string): string {
  return readFileSync(caminho, "utf8").replace(/^@import "(\.[^"]+)";$/gm, (_, relativo: string) =>
    folha(resolve(dirname(caminho), relativo)),
  );
}
