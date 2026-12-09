import { Button, Checkbox, LogItem, LogList, SectionCard } from "@flow4tech/design-system";
import { useId, useState } from "react";
import { api } from "../sessao/sessao";
import { ROTULOS } from "./rotulos";

const rotulo = (permissao: string) => ROTULOS[permissao] ?? permissao;

export interface NovasProps {
  perfilId: string;
  nomeDoPerfil: string;
  /** The permissions of the ready-made model that the profile lacks. */
  pendentes: readonly string[];
  /** Who may hand them over; others only read the list. */
  podeGerir: boolean;
  /** Why the boxes are held (own profile, locked, unsaved changes), in words; `undefined` when they are free. */
  motivo: string | undefined;
  onEntregue: (quantas: number) => void;
}

const FALHAS: Readonly<Record<number, string>> = {
  400: "Estas permissões não podem mais ser dadas a este perfil. Atualize a tela.",
  403: "O servidor recusou. Você só dá permissões que você mesmo tem, e nunca muda as do perfil que você usa.",
  404: "Este perfil não existe mais. Atualize a tela.",
  409: "Este perfil está bloqueado: desbloqueie as regras antes de dar permissões.",
};

/** What the model gained since the profile was made. Nothing is handed over by itself: the owner ticks each permission and presses the button (story 68). */
export function PermissoesNovas({ perfilId, nomeDoPerfil, pendentes, podeGerir, motivo, onEntregue }: NovasProps) {
  const dica = useId();
  const [marcadas, setMarcadas] = useState<readonly string[]>([]);
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string>();
  // A permission that left the list while the person was ticking is no longer chosen.
  const escolhidas = marcadas.filter((p) => pendentes.includes(p));
  const livre = podeGerir && motivo === undefined;

  async function entregar() {
    setErro(undefined);
    setEnviando(true);
    try {
      const { response } = await api.POST("/perfis/{id}/distribuir-permissoes", {
        params: { path: { id: perfilId } },
        body: { permissoes: [...escolhidas] },
      });
      if (response.ok) {
        setMarcadas([]);
        onEntregue(escolhidas.length);
      } else {
        setErro(FALHAS[response.status] ?? "Não foi possível dar as permissões. Tente de novo.");
      }
    } catch {
      setErro("Sem conexão. Tente de novo.");
    } finally {
      setEnviando(false);
    }
  }

  return (
    <SectionCard
      title={pendentes.length === 1 ? "1 permissão nova do modelo" : `${pendentes.length} permissões novas do modelo`}
      description={`O modelo de ${nomeDoPerfil} ganhou permissões que este perfil ainda não tem. Nada é dado sozinho: escolha quais.`}
    >
      {podeGerir ? (
        <>
          <div className="f4-options" role="group" aria-label="Permissões novas">
            {pendentes.map((p) => (
              <Checkbox
                key={p}
                label={
                  <>
                    {rotulo(p)}
                    <code>{p}</code>
                  </>
                }
                checked={escolhidas.includes(p)}
                disabled={!livre || enviando}
                onChange={(e) => setMarcadas(e.target.checked ? [...escolhidas, p] : escolhidas.filter((x) => x !== p))}
              />
            ))}
          </div>
          <div className="pessoa-marcas perfis-novas-acoes">
            <Button
              variant="secondary"
              size="sm"
              loading={enviando}
              disabled={!livre || escolhidas.length === 0}
              aria-describedby={dica}
              error={erro}
              onClick={() => void entregar()}
            >
              {escolhidas.length === 0
                ? "Dar ao perfil"
                : escolhidas.length === 1
                  ? "Dar 1 permissão ao perfil"
                  : `Dar ${escolhidas.length} permissões ao perfil`}
            </Button>
            <Button
              variant="ghost"
              size="sm"
              disabled={!livre || enviando || escolhidas.length === pendentes.length}
              onClick={() => setMarcadas([...pendentes])}
            >
              Marcar todas
            </Button>
          </div>
          <p id={dica} className="pessoa-meta">
            {motivo ??
              (escolhidas.length === 0
                ? "Marque ao menos uma permissão para poder dar."
                : "Quem usa este perfil precisa entrar de novo.")}
          </p>
        </>
      ) : (
        <LogList label="Permissões novas">
          {pendentes.map((p) => (
            <LogItem key={p} title={rotulo(p)} detail={p} />
          ))}
        </LogList>
      )}
    </SectionCard>
  );
}
