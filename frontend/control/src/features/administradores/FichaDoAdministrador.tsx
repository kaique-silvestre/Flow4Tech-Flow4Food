import {
  Avatar,
  BottomSheet,
  Button,
  KeyValue,
  Notice,
  Select,
  Skeleton,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useAdministrador } from "../../administrador";
import { PoliticaDeImpersonacao } from "../impersonacao/PoliticaDeImpersonacao";
import { chaves, desativarAdministrador, type Falha, mudarPerfilDoAdministrador, useFicha, usePerfis } from "./api";
import { mensagemDaFalha, quando } from "./formato";
import { descricoesDosPerfis, nomeDoPerfil, perfisDeFabrica, perfisOferecidos } from "./perfis";

export function SituacaoDoAdministrador({ ativo, pendente }: { ativo: boolean; pendente: boolean }) {
  if (!ativo) {
    return <ToneBadge tone="neutral">Desativado</ToneBadge>;
  }

  return pendente ? (
    <ToneBadge tone="warning">Convite pendente</ToneBadge>
  ) : (
    <ToneBadge tone="success">Ativo</ToneBadge>
  );
}

/** The file of one administrator. Changes (profile, deactivation) ask the password again. The per-organization scope of the person arrives with F4-0277 and takes its place in this file, under the profile. */
export function FichaDoAdministrador({ id, aoFechar }: { id: string; aoFechar: () => void }) {
  const queryClient = useQueryClient();
  const ficha = useFicha(id);
  const perfis = usePerfis();
  const [perfilEscolhido, setPerfilEscolhido] = useState<string>();
  const [senha, setSenha] = useState("");
  const [erroDaSenha, setErroDaSenha] = useState<string>();
  const [erro, setErro] = useState<string>();
  const [enviando, setEnviando] = useState(false);

  const dados = ficha.data;
  const permissoesDaPessoa = useAdministrador().data?.permissoes ?? [];
  const protegida = dados?.superAdmin === true;
  const perfilAtual = perfilEscolhido ?? dados?.perfil ?? "";
  const editavel = dados !== undefined && !protegida && dados.ativo;

  async function aplicar(acao: (senhaDigitada: string) => Promise<{ ok: true } | { ok: false; falha: Falha }>) {
    setErro(undefined);
    setErroDaSenha(undefined);
    if (senha.length === 0) {
      setErroDaSenha("Confirme a sua senha.");
      return;
    }

    setEnviando(true);
    const resultado = await acao(senha);
    setEnviando(false);
    setSenha("");
    if (resultado.ok) {
      await queryClient.invalidateQueries({ queryKey: chaves.lista });
      setPerfilEscolhido(undefined);
    } else if (resultado.falha === "senha") {
      setErroDaSenha("Senha incorreta.");
    } else {
      setErro(mensagemDaFalha[resultado.falha]);
    }
  }

  const salvarPerfil = () => aplicar(async (s) => await mudarPerfilDoAdministrador(s, id, perfilAtual));
  const desativar = () => aplicar(async (s) => await desativarAdministrador(s, id));

  return (
    <BottomSheet
      open
      onOpenChange={(aberto) => !aberto && aoFechar()}
      title={dados?.nome ?? "Administrador"}
      description={
        dados
          ? `${dados.email} · ${dados.ultimoLoginEm ? `último login ${quando(dados.ultimoLoginEm)}` : "ainda não entrou"}`
          : undefined
      }
      headerStart={dados ? <Avatar name={dados.nome} size="lg" /> : undefined}
      closeButton
      janela
      size="lg"
      loading={enviando}
      error={erro}
    >
      {dados === undefined ? (
        ficha.isError ? (
          <Notice
            tone="error"
            action={
              <Button size="sm" onClick={() => void ficha.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            Não foi possível carregar este administrador.
          </Notice>
        ) : (
          <Skeleton rows={4} label="Carregando" />
        )
      ) : (
        <div className="ct-formulario">
          {protegida ? (
            <Notice tone="info" title="Conta protegida">
              Não pode ser removida nem rebaixada por outros; recuperação só por procedimento controlado.
            </Notice>
          ) : null}
          <KeyValue
            items={[
              { label: "Situação", value: <SituacaoDoAdministrador ativo={dados.ativo} pendente={dados.pendente} /> },
              {
                label: "Último login",
                value: dados.ultimoLoginEm ? `${quando(dados.ultimoLoginEm)} · ${dados.ultimoIp ?? ""}` : "—",
              },
              {
                label: "Criado",
                value: `${quando(dados.criadoEm)}${dados.criadoPor ? ` por ${dados.criadoPor}` : ""}`,
              },
              { label: "Sessões abertas", value: String(dados.sessoesAtivas) },
              ...(dados.desativadoEm
                ? [
                    {
                      label: "Desativado",
                      value: `${quando(dados.desativadoEm)}${dados.desativadoPor ? ` por ${dados.desativadoPor}` : ""}`,
                    },
                  ]
                : []),
            ]}
          />
          <Select
            label="Perfil"
            value={perfilAtual}
            onChange={(e) => setPerfilEscolhido(e.target.value)}
            disabled={!editavel}
            hint={protegida ? "Perfil travado." : descricoesDosPerfis[perfilAtual]}
          >
            {(protegida ? [dados.perfil] : perfisOferecidos(perfis.data?.perfis ?? perfisDeFabrica)).map((chave) => (
              <option key={chave} value={chave}>
                {nomeDoPerfil(chave)}
              </option>
            ))}
          </Select>
          {dados.ativo ? (
            <PoliticaDeImpersonacao
              administrador={id}
              impersona={dados.permissoes.includes("suporte:impersonar")}
              podeEditar={permissoesDaPessoa.includes("suporte:impersonar_politica_configurar")}
            />
          ) : null}
          {editavel ? (
            <>
              <TextField
                label="Sua senha, para confirmar"
                type="password"
                value={senha}
                onChange={(e) => setSenha(e.target.value)}
                error={erroDaSenha}
                autoComplete="current-password"
              />
              <div className="ct-acoes">
                <Button variant="danger" onClick={() => void desativar()} loading={enviando}>
                  Desativar conta
                </Button>
                <Button onClick={() => void salvarPerfil()} loading={enviando} disabled={perfilAtual === dados.perfil}>
                  Salvar perfil
                </Button>
              </div>
              <p className="ct-nota">Desativar encerra as sessões da pessoa na próxima chamada.</p>
            </>
          ) : null}
        </div>
      )}
    </BottomSheet>
  );
}
