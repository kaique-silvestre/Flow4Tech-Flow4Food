import { Button } from "@flow4tech/design-system";
import { useEffect, useState } from "react";
import { encerrarImpersonacao, useSessao } from "../features/sessao/sessao";
import { tempoRestante } from "./entradaDaImpersonacao";

const MODO = { leitura: "somente leitura", escrita: "leitura e escrita" } as const;

/**
 * The fixed strip of an impersonation (F4-0288, story 56): who is really inside, where, as whom, the mode, the time left and the way out, on EVERY screen. It is a warning and a convenience: the mode and the end
 * are enforced by the server, so hiding this strip would change nothing. When the time runs out the next call is refused and the person lands on the sign-in.
 */
export function FaixaDeImpersonacao() {
  const sessao = useSessao();
  const [agora, setAgora] = useState(() => Date.now());
  const impersonacao = sessao.status === "ativa" ? sessao.impersonacao : null;
  useEffect(() => {
    if (impersonacao === null) {
      return;
    }

    const id = window.setInterval(() => setAgora(Date.now()), 1000);
    return () => window.clearInterval(id);
  }, [impersonacao]);

  if (impersonacao === null) {
    return null;
  }

  const restante = tempoRestante(impersonacao.fimEm, agora);
  const acabou = new Date(impersonacao.fimEm).getTime() <= agora;
  return (
    <div className="f4-impersonacao" role="status" aria-live="polite">
      <span>
        <b>{impersonacao.administradorNome}</b> está em <b>{impersonacao.organizacaoNome}</b> como{" "}
        <b>{impersonacao.usuarioNome}</b> · {MODO[impersonacao.modo as keyof typeof MODO] ?? impersonacao.modo}
      </span>
      <span className="f4-impersonacao-sp" />
      <span>
        {acabou ? "A sessão acabou" : "Restam"} <span className="f4-impersonacao-t">{restante}</span>
      </span>
      <Button size="sm" variant="secondary" onClick={() => void encerrarImpersonacao()}>
        Encerrar
      </Button>
    </div>
  );
}
