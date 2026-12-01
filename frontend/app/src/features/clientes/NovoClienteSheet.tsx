import { BottomSheet, Button, Switch } from "@flow4tech/design-system";
import { useId, useState } from "react";
import { api } from "../sessao/sessao";
import type { Cliente } from "./consultas";
import { AvisoDeDuplicidade, CamposDoCadastro, useFormularioDoCliente } from "./FormularioDoCliente";
import { CAMPOS_VAZIOS, CONSENTIMENTO, DESCRICAO_DO_ATENDIMENTO, SEM_CONSENTIMENTO } from "./logica";

interface Props {
  onFechar: () => void;
  onCadastrado: (cliente: Cliente) => void;
  onAbrir: (id: string) => void;
}

/** Registration. The consent is an explicit act of the person: it starts off and nothing is sent without it. Mounted only while open, so it always starts empty. */
export function NovoClienteSheet({ onFechar, onCadastrado, onAbrir }: Props) {
  const id = useId();
  const chave = `${id}-atendimento`;
  const [consentiu, setConsentiu] = useState(false);
  const formulario = useFormularioDoCliente(
    CAMPOS_VAZIOS,
    (dados, confirmarDuplicidade) =>
      api.POST("/clientes", {
        body: {
          ...dados,
          consentimento: {
            concedido: consentiu,
            finalidade: CONSENTIMENTO.finalidade,
            versaoDoTexto: CONSENTIMENTO.versaoDoTexto,
          },
          confirmarDuplicidade,
        },
      }),
    onCadastrado,
    () => (consentiu ? null : SEM_CONSENTIMENTO),
  );
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      size="md"
      title="Novo cliente"
      description="Só o nome é obrigatório. Peça o documento apenas quando houver motivo (fiado ou nota com CPF)."
      error={formulario.falha}
      loading={formulario.enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} loading={formulario.enviando}>
            {formulario.candidatos ? "Cadastrar mesmo assim" : "Criar cliente"}
          </Button>
        </>
      }
    >
      <form id={id} className="cli-pilha" onSubmit={(e) => void formulario.enviar(e)} noValidate>
        <AvisoDeDuplicidade candidatos={formulario.candidatos} onAbrir={onAbrir} />
        <CamposDoCadastro formulario={formulario} />
        <fieldset className="f4-options">
          <legend className="f4-field-label">O cliente autorizou</legend>
          <div className="cli-consent">
            <Switch
              id={chave}
              label=""
              aria-label="Atendimento"
              aria-describedby={`${chave}-texto`}
              checked={consentiu}
              disabled={formulario.enviando}
              error={formulario.falha === SEM_CONSENTIMENTO}
              onCheckedChange={(marcado) => {
                setConsentiu(marcado);
                formulario.setFalha(undefined);
              }}
            />
            <label htmlFor={chave}>
              <b>Atendimento</b>
              <small id={`${chave}-texto`} className="cli-sub">
                {DESCRICAO_DO_ATENDIMENTO}
              </small>
            </label>
          </div>
        </fieldset>
      </form>
    </BottomSheet>
  );
}
