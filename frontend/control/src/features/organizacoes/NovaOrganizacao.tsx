import { BottomSheet, Button, Notice, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useState } from "react";
import { type Criada, criar } from "./api";
import { CHAVE_DAS_ORGANIZACOES } from "./consultas";
import { mensagemDaRecusa } from "./texto";

interface Props {
  aberta: boolean;
  aoFechar: () => void;
  aoAbrirFicha: (id: string) => void;
}

const VAZIO = { nome: "", primeiraUnidade: "", donoNome: "", donoEmail: "" };

/**
 * New organization with its first unit and owner. The key is made when the window opens and kept until it closes: a second press, a retry after a lost answer or a double click sends the SAME key and
 * the server answers with the same organization and no second owner. The temporary credential of the owner is shown here ONCE and kept nowhere else.
 */
export function NovaOrganizacao({ aberta, aoFechar, aoAbrirFicha }: Props) {
  const queryClient = useQueryClient();
  const [chave, setChave] = useState(() => crypto.randomUUID());
  const [campos, setCampos] = useState(VAZIO);
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | undefined>();
  const [criada, setCriada] = useState<Criada | undefined>();

  function fechar() {
    setCampos(VAZIO);
    setErro(undefined);
    setCriada(undefined);
    setChave(crypto.randomUUID());
    aoFechar();
  }

  async function enviar(evento: FormEvent) {
    evento.preventDefault();
    if (Object.values(campos).some((v) => v.trim() === "")) {
      setErro("Preencha todos os campos.");
      return;
    }

    setEnviando(true);
    setErro(undefined);
    const r = await criar({ chave, ...campos });
    setEnviando(false);
    if (r.tipo === "ok") {
      setCriada(r.valor);
      await queryClient.invalidateQueries({ queryKey: CHAVE_DAS_ORGANIZACOES });
    } else if (r.tipo === "recusada") {
      setErro(mensagemDaRecusa(r.recusa.codigo));
    } else if (r.tipo === "invalida") {
      setErro("Confira os campos: o e-mail do dono precisa ser válido.");
    } else if (r.tipo === "sem-permissao") {
      setErro("Seu perfil não pode criar organizações.");
    } else if (r.tipo === "indisponivel") {
      setErro("Este servidor não tem a credencial de operação da Control Tower.");
    } else {
      setErro("Não foi possível criar. Tente de novo: a mesma tentativa não cria duas organizações.");
    }
  }

  const campo = (nome: keyof typeof VAZIO, label: string, extra: { type?: string; autoFocus?: boolean } = {}) => (
    <TextField
      label={label}
      value={campos[nome]}
      onChange={(e) => setCampos({ ...campos, [nome]: e.target.value })}
      autoComplete="off"
      {...extra}
    />
  );

  return (
    <BottomSheet
      open={aberta}
      onOpenChange={(aberto) => {
        if (!aberto) {
          fechar();
        }
      }}
      title={criada ? "Organização criada" : "Nova organização"}
      description={
        criada
          ? undefined
          : "Cria a organização com a primeira unidade e o dono. O dono recebe uma credencial temporária."
      }
      janela
      loading={enviando}
      error={erro}
      footer={
        criada ? (
          <>
            <Button variant="secondary" onClick={fechar}>
              Fechar
            </Button>
            <Button onClick={() => aoAbrirFicha(criada.organizacaoId)}>Abrir a ficha</Button>
          </>
        ) : (
          <>
            <Button variant="secondary" onClick={fechar}>
              Cancelar
            </Button>
            <Button type="submit" form="nova-organizacao" loading={enviando}>
              Criar organização
            </Button>
          </>
        )
      }
    >
      {criada ? (
        <div className="ct-credencial">
          {criada.credencialTemporaria !== null ? (
            <>
              <Notice tone="warning" title="Anote agora">
                A credencial abaixo aparece uma única vez e não fica guardada em lugar nenhum. O dono troca no primeiro
                acesso.
              </Notice>
              <p>Credencial temporária do dono</p>
              <code className="ct-credencial-valor">{criada.credencialTemporaria}</code>
            </>
          ) : (
            <Notice tone="info">
              Esta organização já existia: nada foi criado de novo e nenhuma credencial é mostrada.
            </Notice>
          )}
        </div>
      ) : (
        <form id="nova-organizacao" onSubmit={(e) => void enviar(e)} className="ct-formulario">
          {campo("nome", "Nome da organização", { autoFocus: true })}
          {campo("primeiraUnidade", "Primeira unidade")}
          {campo("donoNome", "Nome do dono")}
          {campo("donoEmail", "E-mail do dono", { type: "email" })}
        </form>
      )}
    </BottomSheet>
  );
}
