import { BottomSheet, Button, Checkbox, Select, Switch, TextField } from "@flow4tech/design-system";
import { type FormEvent, useId, useState } from "react";
import { api } from "../sessao/sessao";
import { enviar } from "./dados";
import {
  type Colaborador,
  type Erros,
  type Formulario,
  FUNCOES,
  formularioDo,
  formularioNovo,
  validar,
} from "./logica";

interface Props {
  /** The person being edited, as the list had them; null creates one. */
  colaborador: Colaborador | null;
  unidades: readonly { id: string; nome: string }[];
  unidadeAtiva: string | undefined;
  /** Who only reads sees the form without a way to save it. */
  somenteLeitura: boolean;
  onFechar: () => void;
  onSalvo: (nome: string, nova: boolean) => void;
  /** The server says the person was changed elsewhere: the page reads the list again. */
  onDesatualizado: () => void;
}

/** The register of one collaborator (prototype `eqColabModal`): name, role, phone, units and, on an existing one, whether still active. The account link is kept as it is. */
export function EditorDeColaborador({
  colaborador,
  unidades,
  unidadeAtiva,
  somenteLeitura,
  onFechar,
  onSalvo,
  onDesatualizado,
}: Props) {
  const formId = useId();
  const nova = colaborador === null;
  const [form, setForm] = useState<Formulario>(colaborador ? formularioDo(colaborador) : formularioNovo(unidadeAtiva));
  const [marcados, setMarcados] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<string | undefined>();
  const erros: Erros = marcados ? validar(form) : {};
  const mudar = (parte: Partial<Formulario>) => setForm((f) => ({ ...f, ...parte }));
  const alternar = (id: string, marcada: boolean) =>
    mudar({ unidadeIds: marcada ? [...form.unidadeIds, id] : form.unidadeIds.filter((u) => u !== id) });

  async function salvar(e: FormEvent) {
    e.preventDefault();
    setMarcados(true);
    setFalha(undefined);
    if (Object.keys(validar(form)).length > 0 || enviando) {
      return;
    }

    setEnviando(true);
    const corpo = {
      nome: form.nome.trim(),
      funcao: form.funcao,
      telefone: form.telefone.trim() === "" ? null : form.telefone.trim(),
      usuarioId: colaborador?.usuarioId ?? null,
      unidadeIds: [...form.unidadeIds],
      ativo: form.ativo,
      versao: colaborador?.versao ?? 0,
    };
    const resposta = await enviar(() =>
      colaborador
        ? api.PUT("/equipe/colaboradores/{id}", { params: { path: { id: colaborador.id } }, body: corpo })
        : api.POST("/equipe/colaboradores", { body: corpo }),
    );
    setEnviando(false);
    if (resposta.ok) {
      onSalvo(corpo.nome, nova);
      return;
    }

    if (resposta.codigo === "versao-desatualizada") {
      onDesatualizado();
    }

    setFalha(resposta.mensagem);
  }

  const titulo = nova ? "Novo colaborador" : colaborador.nome;
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      size="lg"
      title={titulo}
      description="Colaborador pode existir sem usuário. O acesso ao sistema se cria em Usuários."
      trail={["Equipe", titulo]}
      loading={enviando}
      error={Object.keys(erros).length > 0 ? "Corrija os campos marcados." : falha}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={enviando}>
            {somenteLeitura ? "Fechar" : "Cancelar"}
          </Button>
          {somenteLeitura ? null : (
            <Button type="submit" form={formId} loading={enviando}>
              {nova ? "Criar colaborador" : "Salvar"}
            </Button>
          )}
        </>
      }
    >
      <form id={formId} className="eq-form" onSubmit={(e) => void salvar(e)} noValidate>
        <fieldset className="eq-form" disabled={somenteLeitura || enviando}>
          <TextField
            label="Nome"
            value={form.nome}
            onChange={(e) => mudar({ nome: e.target.value })}
            error={erros.nome}
            autoComplete="off"
            maxLength={80}
          />
          <Select label="Função" value={form.funcao} onChange={(e) => mudar({ funcao: e.target.value })}>
            {FUNCOES.map(([valor, nome]) => (
              <option key={valor} value={valor}>
                {nome}
              </option>
            ))}
          </Select>
          <TextField
            label="Telefone (opcional)"
            type="tel"
            value={form.telefone}
            onChange={(e) => mudar({ telefone: e.target.value })}
            autoComplete="off"
          />
          <fieldset className="eq-unidades" aria-describedby={erros.unidades ? `${formId}-un` : undefined}>
            <legend className="f4-field-label">Onde atua</legend>
            {unidades.map((u) => (
              <Checkbox
                key={u.id}
                label={u.nome}
                checked={form.unidadeIds.includes(u.id)}
                onChange={(e) => alternar(u.id, e.target.checked)}
              />
            ))}
            {erros.unidades ? (
              <p id={`${formId}-un`} role="alert" className="f4-field-error">
                {erros.unidades}
              </p>
            ) : null}
          </fieldset>
          {nova ? null : (
            <Switch
              label={form.ativo ? "Ativo" : "Inativo"}
              checked={form.ativo}
              onCheckedChange={(ativo) => mudar({ ativo })}
              disabled={somenteLeitura || enviando}
            />
          )}
          {nova || form.ativo ? null : (
            <p className="eq-nota">Sai das escolhas novas (garçom da comanda) e mantém o histórico.</p>
          )}
        </fieldset>
      </form>
    </BottomSheet>
  );
}
