import { Button } from "@flow4tech/design-system";
import { useId, useRef } from "react";

/** A file choice drawn by the design system, not the browser: a button, the name of the file and what is accepted. The input stays for the screen reader and the form, out of the tab order. */
export function Arquivo({
  label,
  hint,
  nome,
  erro,
  carregando = false,
  onEscolher,
}: {
  label: string;
  hint: string;
  /** The file chosen, if the screen keeps it. */
  nome?: string | undefined;
  erro?: string | undefined;
  carregando?: boolean;
  onEscolher: (arquivo: File | undefined) => void;
}) {
  const id = useId();
  const entrada = useRef<HTMLInputElement>(null);
  return (
    <div className="f4-field fin-arquivo" data-state={erro ? "error" : "default"}>
      <span className="f4-field-label" id={`${id}-rotulo`}>
        {label}
      </span>
      <div className="fin-arquivo-linha">
        <Button variant="secondary" size="sm" loading={carregando} onClick={() => entrada.current?.click()}>
          {nome ? "Trocar arquivo" : "Escolher arquivo"}
        </Button>
        <span className="fin-arquivo-nome">{nome ?? "Nenhum arquivo escolhido"}</span>
      </div>
      <input
        ref={entrada}
        id={id}
        type="file"
        hidden
        aria-labelledby={`${id}-rotulo`}
        accept=".pdf,.png,.jpg,.jpeg,application/pdf,image/png,image/jpeg"
        onChange={(e) => {
          onEscolher(e.target.files?.[0]);
          e.target.value = "";
        }}
      />
      <p className="f4-field-hint">{hint}</p>
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
    </div>
  );
}
