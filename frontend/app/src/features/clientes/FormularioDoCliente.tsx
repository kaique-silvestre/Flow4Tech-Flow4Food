import { Button, LogItem, LogList, Notice, TextField } from "@flow4tech/design-system";
import { type FormEvent, useEffect, useRef, useState } from "react";
import type { Cliente } from "./consultas";
import {
  type CamposDoCliente,
  type ErrosDoCliente,
  formatarContato,
  mensagemDeErro,
  paraEnvio,
  SEM_CONEXAO,
  validarCliente,
} from "./logica";

interface Resposta {
  data?: Cliente | undefined;
  error?: { codigo: string; candidatos?: Cliente[] | null } | undefined;
  response: Response;
}

type Gravar = (dados: ReturnType<typeof paraEnvio>, confirmarDuplicidade: boolean) => Promise<Resposta>;

/**
 * What registering and editing share: the fields, their format errors, the refusal of the server in words and the duplicate warning. The confirmation ("mesmo assim") is only sent right after the warning:
 * changing any field forgets it. Nothing typed is lost on a refusal.
 */
export function useFormularioDoCliente(
  inicial: CamposDoCliente,
  gravar: Gravar,
  aoGravar: (cliente: Cliente) => void,
  /** A reason not to send at all (the missing consent); null lets it go. */
  impedimento: () => string | null = () => null,
) {
  const [campos, setCampos] = useState(inicial);
  const [erros, setErros] = useState<ErrosDoCliente>({});
  const [candidatos, setCandidatos] = useState<Cliente[] | null>(null);
  const [falha, setFalha] = useState<string | undefined>();
  const [enviando, setEnviando] = useState(false);

  async function enviar(e: FormEvent) {
    e.preventDefault();
    const achados = validarCliente(campos);
    const impedido = impedimento();
    setErros(achados);
    setFalha(impedido ?? undefined);
    if (impedido !== null || Object.keys(achados).length > 0) {
      return;
    }

    setEnviando(true);
    try {
      const { data, error, response } = await gravar(paraEnvio(campos), candidatos !== null);
      if (data) {
        setCandidatos(null);
        aoGravar(data);
      } else if (error?.codigo === "possivel-duplicidade") {
        setCandidatos(error.candidatos ?? []);
      } else {
        setCandidatos(null);
        setFalha(mensagemDeErro(response.status, error?.codigo));
      }
    } catch {
      setFalha(SEM_CONEXAO);
    } finally {
      setEnviando(false);
    }
  }

  function mudar(parte: Partial<CamposDoCliente>) {
    setCampos((atual) => ({ ...atual, ...parte }));
    setCandidatos(null);
    setFalha(undefined);
  }

  return { campos, setCampos, erros, candidatos, falha, setFalha, enviando, mudar, enviar };
}

type Formulario = ReturnType<typeof useFormularioDoCliente>;

/** Two columns from 500px. In the record every contact is already optional by what is written; in the new registration the label says so. */
export function CamposDoCadastro({ formulario, naFicha = false }: { formulario: Formulario; naFicha?: boolean }) {
  const { campos, erros, enviando, mudar } = formulario;
  const campo = (nome: keyof CamposDoCliente) => ({
    value: campos[nome],
    error: erros[nome],
    disabled: enviando,
    autoComplete: "off",
    onChange: (e: { target: { value: string } }) => mudar({ [nome]: e.target.value }),
  });
  const opcional = naFicha ? "" : " (opcional)";
  return (
    <div className="cli-campos">
      <TextField label="Nome" maxLength={120} {...campo("nome")} />
      <TextField label="Telefone" inputMode="tel" placeholder="(00) 00000-0000" {...campo("telefone")} />
      <TextField
        label={`E-mail${opcional}`}
        inputMode="email"
        placeholder={naFicha ? "Opcional" : undefined}
        {...campo("email")}
      />
      <TextField
        label={`CPF ou CNPJ${opcional}`}
        inputMode="numeric"
        placeholder={naFicha ? "Só quando necessário (fiado, nota)" : undefined}
        {...campo("documento")}
      />
    </div>
  );
}

/** The warning of the server: the customers that share a contact, shown as they came (masked for who may not see them). */
export function AvisoDeDuplicidade({
  candidatos,
  onAbrir,
}: {
  candidatos: Cliente[] | null;
  onAbrir: (id: string) => void;
}) {
  const aviso = useRef<HTMLDivElement>(null);
  // The question comes from the answer of the server: bring it, and "Abrir cadastro", into view.
  useEffect(() => {
    if (candidatos !== null) {
      aviso.current?.scrollIntoView?.({ block: "nearest" });
    }
  }, [candidatos]);
  if (candidatos === null) {
    return null;
  }

  return (
    <div ref={aviso}>
      <Notice tone="warning" title="Possível duplicidade">
        Já há cadastro com o mesmo telefone, e-mail ou documento. Abra o que existe ou confirme que é outra pessoa.
      </Notice>
      <LogList label="Cadastros parecidos">
        {candidatos.map((c) => (
          <LogItem
            key={c.id}
            title={c.nome}
            detail={[formatarContato("telefone", c.telefone), c.email, formatarContato("documento", c.documento)]
              .filter(Boolean)
              .join(" · ")}
            end={
              <Button
                variant="secondary"
                size="sm"
                aria-label={`Abrir cadastro de ${c.nome}`}
                onClick={() => onAbrir(c.id)}
              >
                Abrir cadastro
              </Button>
            }
          />
        ))}
      </LogList>
    </div>
  );
}
