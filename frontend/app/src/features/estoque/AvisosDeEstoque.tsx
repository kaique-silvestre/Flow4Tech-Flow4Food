import type { components } from "@flow4tech/api-client";
import { Button, Notice } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import { esperaDoBackoff, lerEventos } from "../comandas/fluxo";
import { api } from "../sessao/sessao";
import { quantidade } from "./logica";

type Aviso = components["schemas"]["AvisoDeEstoqueDto"];

const chaveDe = (a: Aviso) => `${a.insumoId}|${a.desde}`;

/** Reads `GET /estoque/alertas/fluxo` with the session's fetch while mounted; each event carries the whole standing list. A dropped stream is reopened with backoff. */
function useAvisos(): Aviso[] {
  const [avisos, setAvisos] = useState<Aviso[]>([]);
  useEffect(() => {
    const controle = new AbortController();
    const { signal } = controle;
    let timer: ReturnType<typeof setTimeout> | undefined;
    let falhas = 0;
    const ligar = async () => {
      try {
        const { response } = await api.GET("/estoque/alertas/fluxo", { parseAs: "stream", signal });
        if (!response.ok || !response.body) {
          throw new Error("fluxo");
        }

        const leitor = response.body.pipeThrough(new TextDecoderStream()).getReader();
        let resto = "";
        for (let lido = await leitor.read(); !lido.done; lido = await leitor.read()) {
          const { eventos, resto: sobra } = lerEventos(resto, lido.value);
          resto = sobra;
          for (const evento of eventos) {
            if (evento.nome === "alertas") {
              falhas = 0;
              setAvisos(evento.dados as unknown as Aviso[]);
            }
          }
        }
      } catch {
        falhas += 1;
      }

      if (!signal.aborted) {
        timer = setTimeout(() => void ligar(), esperaDoBackoff(falhas));
      }
    };
    void ligar();
    return () => {
      controle.abort();
      clearTimeout(timer);
    };
  }, []);
  return avisos;
}

/** The low stock warning on every screen, for who receives it. Dismissing hides what is on it; a new fall brings the banner back. */
export default function AvisosDeEstoque() {
  const avisos = useAvisos();
  const [vistos, setVistos] = useState<ReadonlySet<string>>(new Set());
  if (avisos.every((a) => vistos.has(chaveDe(a)))) {
    return null;
  }

  return (
    <Notice
      tone="warning"
      action={
        <Button variant="secondary" onClick={() => setVistos(new Set(avisos.map(chaveDe)))}>
          Dispensar
        </Button>
      }
    >
      Estoque baixo: {avisos.map((a) => `${a.nome} (${quantidade(Number(a.disponivel), a.unidadeBase)})`).join(", ")}.{" "}
      <Link to="/gestao/estoque">Ver estoque</Link>
    </Notice>
  );
}
