import { Button, Icon, Notice, TextField } from "@flow4tech/design-system";
import { useNavigate } from "@tanstack/react-router";
import { type FormEvent, useState } from "react";
import { entrar, lerSessao, type ResultadoDeEntrada } from "./api";

export function Marca() {
  return (
    <div className="ct-marca">
      <span className="ct-marca-selo" aria-hidden="true">
        <Icon name="menu-configuracoes" size={22} />
      </span>
      <div>
        <h1>Control Tower</h1>
        <p>Acesso restrito à equipe da plataforma</p>
      </div>
    </div>
  );
}

export function EntrarPage() {
  const navigate = useNavigate();
  const [email, setEmail] = useState("");
  const [senha, setSenha] = useState("");
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<Exclude<ResultadoDeEntrada, { tipo: "ok" }> | null>(null);

  async function aoEnviar(evento: FormEvent) {
    evento.preventDefault();
    if (email.trim() === "" || senha === "") {
      setFalha({ tipo: "invalido" });
      return;
    }

    setEnviando(true);
    setFalha(null);
    const resultado = await entrar(email.trim(), senha);
    setEnviando(false);
    if (resultado.tipo === "ok") {
      const sessao = lerSessao();
      await navigate({ to: sessao.status === "ativa" && sessao.deveTrocarSenha ? "/nova-senha" : "/visao-geral" });
      return;
    }

    setSenha("");
    setFalha(resultado);
  }

  return (
    <main className="ct-entrada">
      <div className="ct-entrada-coluna">
        <Marca />
        <form className="ct-cartao" onSubmit={aoEnviar} noValidate>
          {falha?.tipo === "invalido" ? (
            <Notice tone="error" icon="warn">
              Não foi possível entrar. Confira o e-mail e a senha, ou fale com o super admin se o problema continuar.
            </Notice>
          ) : null}
          {falha?.tipo === "erro" ? (
            <Notice tone="error" icon="warn">
              Sem conexão ou servidor fora do ar. Tente de novo.
            </Notice>
          ) : null}
          <TextField
            label="E-mail"
            type="email"
            autoComplete="username"
            placeholder="voce@flow4tech.com.br"
            value={email}
            onChange={(e) => setEmail(e.target.value)}
          />
          <TextField
            label="Senha"
            type="password"
            autoComplete="current-password"
            value={senha}
            onChange={(e) => setSenha(e.target.value)}
          />
          <Button type="submit" loading={enviando}>
            Entrar
          </Button>
          <p className="ct-nota">
            Este login é separado do sistema dos clientes: uma conta não vale na outra. Após 5 tentativas erradas o
            acesso é bloqueado por um tempo e o super admin é avisado. Todo login de administrador gera alerta.
          </p>
        </form>
      </div>
    </main>
  );
}
