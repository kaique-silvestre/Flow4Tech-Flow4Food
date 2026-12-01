import { Avatar, BottomSheet, Button, Checkbox, Notice, SectionCard, SheetBody } from "@flow4tech/design-system";
import { acoesPermitidas, nomesDosPerfis, type Perfil, type Pessoa, textoDeAcoes } from "./logica";

export interface PropsDaFicha {
  /** `null` is closed. */
  pessoa: Pessoa | null;
  perfis: readonly Perfil[];
  /** The person is the one signed in: nothing to change here. */
  propria: boolean;
  celular: boolean;
  /** The profile whose change is in flight. */
  emCurso: string | null;
  erro: string | null;
  onAlternar: (pessoa: Pessoa, perfil: Perfil) => void;
  onFechar: () => void;
}

/** Who the person is, in one line under the name. */
function identificacao(pessoa: Pessoa, perfis: readonly Perfil[]): string {
  const dela = nomesDosPerfis(pessoa, perfis).join(", ");
  return [
    dela || (pessoa.dono ? "Dono" : "Sem perfil"),
    pessoa.usuario ? `usuário ${pessoa.usuario}` : "conta com e-mail",
    pessoa.ativa ? "Ativa" : "Inativa",
  ].join(" · ");
}

/** The record of one person (prototype "ficha do usuario"): the profiles, each saved as it is ticked. */
export function FichaDaPessoa(props: PropsDaFicha) {
  const { pessoa, perfis, propria, celular, emCurso, erro, onAlternar, onFechar } = props;
  return (
    <BottomSheet
      open={pessoa !== null}
      onOpenChange={(open) => {
        if (!open) {
          onFechar();
        }
      }}
      size="ficha"
      title={pessoa?.nome ?? "Pessoa"}
      description={pessoa ? identificacao(pessoa, perfis) : undefined}
      headerStart={pessoa ? <Avatar name={pessoa.nome} size="lg" /> : undefined}
      closeButton={!celular}
      error={erro ?? undefined}
      loading={emCurso !== null}
      footer={celular ? <Button onClick={onFechar}>Pronto</Button> : undefined}
    >
      <SheetBody>
        <div className="pessoa-ficha">
          {pessoa === null ? null : propria ? (
            <Notice tone="info">Você não pode mudar o seu próprio perfil. Peça a outra pessoa com acesso.</Notice>
          ) : perfis.length === 0 ? (
            <Notice tone="info">Não há perfis ainda. Crie os perfis modelo na lista.</Notice>
          ) : (
            <SectionCard title="Perfil" description="Escolha os perfis desta pessoa. Ela entra de novo para valer.">
              <div className="f4-options" role="group" aria-label="Perfis">
                {perfis.map((perfil) => (
                  <Checkbox
                    key={perfil.id}
                    label={perfil.nome}
                    description={emCurso === perfil.id ? "Salvando…" : textoDeAcoes(acoesPermitidas(perfil))}
                    checked={pessoa.perfilIds.includes(perfil.id)}
                    // Held while a change is in flight, without `disabled`: a disabled box would drop the keyboard focus.
                    aria-disabled={emCurso !== null || undefined}
                    aria-busy={emCurso === perfil.id || undefined}
                    onChange={() => {
                      if (emCurso === null) {
                        onAlternar(pessoa, perfil);
                      }
                    }}
                  />
                ))}
              </div>
            </SectionCard>
          )}
        </div>
      </SheetBody>
    </BottomSheet>
  );
}
