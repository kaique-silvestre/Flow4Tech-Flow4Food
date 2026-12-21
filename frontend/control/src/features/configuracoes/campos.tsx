import { Textarea, TextField } from "@flow4tech/design-system";
import { mensagemDoProblema } from "./rotulos";

/** Field path -> the code the server (or the screen) refused it with. */
export type Erros = Record<string, string>;

/** The words under a field for its code. */
export const mensagem = (codigo: string | undefined) => (codigo === undefined ? undefined : mensagemDoProblema(codigo));

/** A whole number field: the draft keeps the text the person typed (an empty field is not 0), the document gets a number. */
export function CampoNumero({
  campo,
  rotulo,
  unidade,
  dica,
  valor,
  aoMudar,
  somenteLeitura,
  erro,
}: {
  campo: string;
  rotulo: string;
  unidade?: string;
  dica?: string;
  valor: number;
  aoMudar: (valor: number) => void;
  somenteLeitura: boolean;
  erro: string | undefined;
}) {
  return (
    <TextField
      label={unidade ? `${rotulo} (${unidade})` : rotulo}
      hint={dica}
      error={mensagem(erro)}
      type="number"
      inputMode="numeric"
      name={campo}
      value={Number.isNaN(valor) ? "" : valor}
      disabled={somenteLeitura}
      onChange={(e) => aoMudar(e.target.value === "" ? Number.NaN : Number(e.target.value))}
    />
  );
}

export function CampoTexto({
  campo,
  rotulo,
  dica,
  valor,
  aoMudar,
  somenteLeitura,
  erro,
  longo = false,
}: {
  campo: string;
  rotulo: string;
  dica?: string;
  valor: string;
  aoMudar: (valor: string) => void;
  somenteLeitura: boolean;
  erro: string | undefined;
  longo?: boolean;
}) {
  return longo ? (
    <Textarea
      label={rotulo}
      hint={dica}
      error={mensagem(erro)}
      name={campo}
      rows={3}
      value={valor}
      disabled={somenteLeitura}
      onChange={(e) => aoMudar(e.target.value)}
    />
  ) : (
    <TextField
      label={rotulo}
      hint={dica}
      error={mensagem(erro)}
      name={campo}
      value={valor}
      disabled={somenteLeitura}
      onChange={(e) => aoMudar(e.target.value)}
    />
  );
}
