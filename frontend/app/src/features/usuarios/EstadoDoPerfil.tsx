import { Button, LogItem, LogList, SectionCard } from "@flow4tech/design-system";
import { useId, useState } from "react";
import { api } from "../sessao/sessao";
import { Confirmacao, type Pedido } from "./AcessoDaPessoa";
import { perfilBloqueado, perfilInativo } from "./logica";
import type { Coluna } from "./matriz";
import { emUso, textoDoUso, type Uso } from "./uso";

const SEM_PERMISSAO = "Você não tem permissão para isso.";
const SEM_CONEXAO = "Sem conexão. Tente de novo.";
const EM_USO =
  "Este perfil está em uso: há pessoas, perfis ou convites pendentes que dependem dele. Tire o perfil de quem o usa ou cancele o convite e tente de novo.";

/** The words of a refusal of the state routes. 409 carries the code `perfil-em-uso` (the only conflict of delete and deactivate). */
function recusaDeEstado(status: number): string {
  if (status === 403) {
    return SEM_PERMISSAO;
  }

  if (status === 404) {
    return "Este perfil não existe mais. Atualize a tela.";
  }

  return status === 409 ? EM_USO : "Não foi possível salvar. Tente de novo.";
}

export interface EstadoProps {
  coluna: Coluna & { id: string };
  uso: Uso;
  /** The server answered (also with a conflict): the screen reads profiles, people and pending permissions again. */
  onMudou: () => void;
}

/** Lock, deactivate and delete a custom profile. Deactivate and delete are refused while the profile is in use: the button says why before the press, and the server's 409 is shown if the screen was stale. */
export function EstadoDoPerfil({ coluna, uso, onMudou }: EstadoProps) {
  const dica = useId();
  const [pedido, setPedido] = useState<Pedido | null>(null);
  const [emCurso, setEmCurso] = useState<"bloqueio" | "ativo" | null>(null);
  const [erro, setErro] = useState<string>();
  const bloqueado = perfilBloqueado(coluna);
  const inativo = perfilInativo(coluna);
  const travado = emUso(uso);

  async function chamar(fazer: () => Promise<Response>): Promise<string | undefined> {
    const resposta = await fazer();
    if (resposta.ok) {
      onMudou();
      return undefined;
    }

    if (resposta.status === 409) {
      onMudou();
    }

    return recusaDeEstado(resposta.status);
  }

  const path = { params: { path: { id: coluna.id } } };
  const mudarAtivo = (ativo: boolean) =>
    chamar(async () => (await api.PUT("/perfis/{id}/ativo", { ...path, body: { ativo } })).response);
  const mudarBloqueio = (bloqueio: boolean) =>
    chamar(async () => (await api.PUT("/perfis/{id}/bloqueio", { ...path, body: { bloqueado: bloqueio } })).response);

  async function direto(qual: "bloqueio" | "ativo", fazer: () => Promise<string | undefined>) {
    setErro(undefined);
    setEmCurso(qual);
    try {
      setErro(await fazer());
    } catch {
      setErro(SEM_CONEXAO);
    } finally {
      setEmCurso(null);
    }
  }

  return (
    <SectionCard
      title="Situação do perfil"
      description="Bloquear trava as regras, desativar tira o perfil da escolha, excluir apaga."
    >
      <LogList label="Situação do perfil">
        <LogItem
          title={bloqueado ? "Regras bloqueadas" : "Regras livres"}
          detail={
            bloqueado
              ? "Ninguém muda as regras à mão enquanto estiver bloqueado."
              : "Quem gerencia perfis pode mudar as regras."
          }
          end={
            <Button
              variant="secondary"
              size="sm"
              loading={emCurso === "bloqueio"}
              disabled={emCurso !== null}
              onClick={() => void direto("bloqueio", () => mudarBloqueio(!bloqueado))}
            >
              {bloqueado ? "Desbloquear" : "Bloquear regras"}
            </Button>
          }
        />
        <LogItem
          title={inativo ? "Perfil inativo" : "Perfil ativo"}
          detail={inativo ? "Não pode ser dado a ninguém." : "Pode ser dado às pessoas."}
          end={
            inativo ? (
              <Button
                variant="secondary"
                size="sm"
                loading={emCurso === "ativo"}
                disabled={emCurso !== null}
                onClick={() => void direto("ativo", () => mudarAtivo(true))}
              >
                Ativar
              </Button>
            ) : (
              <Button
                variant="secondary"
                size="sm"
                disabled={travado || emCurso !== null}
                aria-describedby={travado ? dica : undefined}
                onClick={() =>
                  setPedido({
                    titulo: `Desativar "${coluna.nome}"?`,
                    descricao: "O perfil deixa de aparecer para ser dado a alguém. Dá para ativar de novo.",
                    ok: "Desativar",
                    fazer: () => mudarAtivo(false).catch(() => SEM_CONEXAO),
                  })
                }
              >
                Desativar
              </Button>
            )
          }
        />
        <LogItem
          title="Excluir perfil"
          detail="Apaga o perfil e as regras dele. Não dá para desfazer."
          end={
            <Button
              variant="danger"
              size="sm"
              disabled={travado || emCurso !== null}
              aria-describedby={travado ? dica : undefined}
              onClick={() =>
                setPedido({
                  titulo: `Excluir "${coluna.nome}"?`,
                  descricao: "O perfil e as regras dele são apagados e não voltam.",
                  ok: "Excluir",
                  fazer: () =>
                    chamar(async () => (await api.DELETE("/perfis/{id}", path)).response).catch(() => SEM_CONEXAO),
                })
              }
            >
              Excluir
            </Button>
          }
        />
      </LogList>
      {travado ? (
        <p id={dica} className="pessoa-meta perfis-em-uso">
          <b>Em uso por {textoDoUso(uso)}.</b> Desativar e excluir ficam travados até você tirar o perfil de quem o usa.
        </p>
      ) : null}
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
      <Confirmacao pedido={pedido} onFechar={() => setPedido(null)} />
    </SectionCard>
  );
}
