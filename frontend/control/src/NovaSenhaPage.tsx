import { Button, Notice, TextField } from "@flow4tech/design-system";
import { useNavigate } from "@tanstack/react-router";
import { type FormEvent, useState } from "react";
import { trocarSenha } from "./api";
import { Marca } from "./EntrarPage";

/** The first access (or a reset) hands out a temporary password: nothing else of the Control Tower opens until it is changed. */
export function NovaSenhaPage() {
  const navigate = useNavigate();
  const [atual, setAtual] = useState("");
  const [nova, setNova] = useState("");
  const [confirmacao, setConfirmacao] = useState("");
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | null>(null);
  const [erroDeCampo, setErroDeCampo] = useState<{ campo: "atual" | "nova" | "confirmacao"; texto: string } | null>(
    null,
  );

  async function aoEnviar(evento: FormEvent) {
    evento.preventDefault();
    setErro(null);
    if (atual === "") {
      setErroDeCampo({ campo: "atual", texto: "Informe a senha atual." });
      return;
    }

    if (nova === "") {
      setErroDeCampo({ campo: "nova", texto: "Informe a nova senha." });
      return;
    }

    if (nova === atual) {
      setErroDeCampo({ campo: "nova", texto: "A nova senha precisa ser diferente da atual." });
      return;
    }

    if (confirmacao !== nova) {
      setErroDeCampo({ campo: "confirmacao", texto: "As senhas não são iguais." });
      return;
    }

    setErroDeCampo(null);
    setEnviando(true);
    const resultado = await trocarSenha(atual, nova);
    setEnviando(false);
    if (resultado.tipo === "ok") {
      await navigate({ to: "/visao-geral" });
      return;
    }

    if (resultado.tipo === "senha-atual") {
      setErroDeCampo({ campo: "atual", texto: "A senha atual não confere." });
    } else {
      setErro(
        resultado.tipo === "recusada"
          ? "A nova senha não atende à política de senhas da plataforma. Escolha uma mais longa e diferente das anteriores."
          : "Sem conexão ou servidor fora do ar. Tente de novo.",
      );
    }
  }

  const erroDe = (campo: "atual" | "nova" | "confirmacao") =>
    erroDeCampo?.campo === campo ? erroDeCampo.texto : undefined;
  return (
    <main className="ct-entrada">
      <div className="ct-entrada-coluna">
        <Marca />
        <form className="ct-cartao" onSubmit={aoEnviar} noValidate>
          <div>
            <h2 className="ct-titulo-cartao">Troque a senha para continuar</h2>
            <p className="ct-nota">A senha atual é temporária. Escolha uma nova senha para abrir a Control Tower.</p>
          </div>
          {erro ? (
            <Notice tone="error" icon="warn">
              {erro}
            </Notice>
          ) : null}
          <TextField
            label="Senha atual"
            type="password"
            autoComplete="current-password"
            value={atual}
            error={erroDe("atual")}
            onChange={(e) => setAtual(e.target.value)}
          />
          <TextField
            label="Nova senha"
            type="password"
            autoComplete="new-password"
            value={nova}
            error={erroDe("nova")}
            onChange={(e) => setNova(e.target.value)}
          />
          <TextField
            label="Repita a nova senha"
            type="password"
            autoComplete="new-password"
            value={confirmacao}
            error={erroDe("confirmacao")}
            onChange={(e) => setConfirmacao(e.target.value)}
          />
          <Button type="submit" loading={enviando}>
            Trocar senha
          </Button>
        </form>
      </div>
    </main>
  );
}
