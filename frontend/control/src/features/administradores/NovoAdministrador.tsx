import { BottomSheet, Button, Notice, Select, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useState } from "react";
import { type Criado, chaves, criarAdministrador, usePerfis } from "./api";
import { mensagemDaFalha, quando } from "./formato";
import { descricoesDosPerfis, nomeDoPerfil, perfisDeFabrica, perfisOferecidos } from "./perfis";

/** The temporary credential lives in this component's state only: closing the window drops it, and no request can bring it back. */
function CredencialMostrada({ criado, aoConcluir }: { criado: Criado; aoConcluir: () => void }) {
  return (
    <BottomSheet
      open
      onOpenChange={(aberto) => !aberto && aoConcluir()}
      title="Administrador criado"
      description="Entregue a credencial por um canal seguro. Ela aparece só desta vez."
      janela
      footer={<Button onClick={aoConcluir}>Concluir</Button>}
    >
      <TextField
        label="Credencial temporária"
        value={criado.credencialTemporaria}
        readOnly
        onFocus={(e) => e.target.select()}
      />
      <Notice tone="info">
        A pessoa troca a senha no primeiro acesso, até {quando(criado.expiraEm)}. Depois disso a credencial deixa de
        valer.
      </Notice>
    </BottomSheet>
  );
}

export function NovoAdministrador({ aoFechar }: { aoFechar: () => void }) {
  const queryClient = useQueryClient();
  const perfis = usePerfis();
  const [nome, setNome] = useState("");
  const [email, setEmail] = useState("");
  const [perfil, setPerfil] = useState("suporte");
  const [senha, setSenha] = useState("");
  const [erroDaSenha, setErroDaSenha] = useState<string>();
  const [erro, setErro] = useState<string>();
  const [enviando, setEnviando] = useState(false);
  const [criado, setCriado] = useState<Criado>();

  const oferecidos = perfisOferecidos(perfis.data?.perfis ?? perfisDeFabrica);

  async function enviar(evento: FormEvent) {
    evento.preventDefault();
    setErro(undefined);
    setErroDaSenha(undefined);
    if (senha.length === 0) {
      setErroDaSenha("Confirme a sua senha.");
      return;
    }

    setEnviando(true);
    const resultado = await criarAdministrador(senha, { nome, email, perfil });
    setEnviando(false);
    setSenha("");
    if (resultado.ok) {
      await queryClient.invalidateQueries({ queryKey: chaves.lista });
      setCriado(resultado.valor);
    } else if (resultado.falha === "senha") {
      setErroDaSenha("Senha incorreta.");
    } else {
      setErro(mensagemDaFalha[resultado.falha]);
    }
  }

  if (criado) {
    return <CredencialMostrada criado={criado} aoConcluir={aoFechar} />;
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberto) => !aberto && aoFechar()}
      title="Novo administrador"
      description="Ele recebe uma credencial temporária, mostrada uma vez, e troca a senha no primeiro acesso. O super admin é único e não é criado aqui."
      janela
      size="md"
      loading={enviando}
      error={erro}
      footer={
        <>
          <Button variant="secondary" onClick={aoFechar}>
            Cancelar
          </Button>
          <Button type="submit" form="novo-administrador" loading={enviando}>
            Criar administrador
          </Button>
        </>
      }
    >
      <form id="novo-administrador" onSubmit={(e) => void enviar(e)} className="ct-formulario">
        <TextField label="Nome" value={nome} onChange={(e) => setNome(e.target.value)} required autoComplete="off" />
        <TextField
          label="E-mail"
          type="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          required
          autoComplete="off"
        />
        <Select
          label="Perfil"
          value={perfil}
          onChange={(e) => setPerfil(e.target.value)}
          hint={descricoesDosPerfis[perfil]}
        >
          {oferecidos.map((chave) => (
            <option key={chave} value={chave}>
              {nomeDoPerfil(chave)}
            </option>
          ))}
        </Select>
        <TextField
          label="Sua senha, para confirmar"
          type="password"
          value={senha}
          onChange={(e) => setSenha(e.target.value)}
          error={erroDaSenha}
          autoComplete="current-password"
        />
      </form>
    </BottomSheet>
  );
}
