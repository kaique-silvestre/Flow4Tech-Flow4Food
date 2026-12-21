import {
  BottomSheet,
  Button,
  Checkbox,
  type Column,
  DataTable,
  EmptyState,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  Tag,
  TextField,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { AtoSheet } from "../AtoSheet";
import { CHAVE_DAS_ORGANIZACOES } from "../consultas";
import { dataHora, haQuanto } from "../texto";
import {
  aplicarModelo,
  type Credencial,
  criarUsuario,
  darPerfil,
  definirDono,
  desativarUsuario,
  editarUsuario,
  redefinirAcesso,
  tirarPerfil,
  type Usuario,
} from "./api";
import { usePerfis, useUsuarios } from "./consultas";

type Ato = "criar" | "editar" | "redefinir" | "desativar" | "dono" | "dar-perfil" | "tirar-perfil" | "modelo";

interface Props {
  organizacao: string;
  /** An ended organization takes no act. */
  encerrada: boolean;
  /** `usuario_organizacao:gerenciar`: the reads need only the card. */
  podeGerenciar: boolean;
}

/** The people and profiles of an organization (F4-0278): the platform acts through the same protections the app has (last owner, e-mail accounts recover by e-mail). */
export function UsuariosAba({ organizacao, encerrada, podeGerenciar }: Props) {
  const queryClient = useQueryClient();
  const usuarios = useUsuarios(organizacao);
  const perfis = usePerfis(organizacao);
  const [ato, setAto] = useState<Ato>();
  const [alvo, setAlvo] = useState<Usuario>();
  const [aviso, setAviso] = useState<string | undefined>();
  const [credencial, setCredencial] = useState<Credencial>();
  const [novo, setNovo] = useState({ usuario: "", nome: "", unidades: [] as string[] });
  const [nome, setNome] = useState("");
  const [perfilId, setPerfilId] = useState("");
  const [modelo, setModelo] = useState("");

  const age = podeGerenciar && !encerrada;
  const abrir = (qual: Ato, pessoa?: Usuario) => {
    setAlvo(pessoa);
    setNome(pessoa?.nome ?? "");
    setPerfilId("");
    setAto(qual);
  };
  const fechar = () => setAto(undefined);
  const concluir = (texto: string, nova?: Credencial) => {
    setAto(undefined);
    setAviso(texto);
    setCredencial(nova);
    void queryClient.invalidateQueries({ queryKey: CHAVE_DAS_ORGANIZACOES });
  };

  if (usuarios.isError || perfis.isError) {
    return (
      <Notice tone="error" title="Não foi possível carregar os usuários">
        Tente de novo em instantes.
      </Notice>
    );
  }

  if (usuarios.data === undefined || perfis.data === undefined) {
    return <Skeleton rows={4} label="Carregando os usuários" />;
  }

  const { unidades } = usuarios.data;
  const modelosLivres = perfis.data.modelos.filter((m) => m.perfilId === null);
  const perfisAtivos = perfis.data.perfis.filter((p) => p.ativo);
  const perfisPossiveis = (pessoa: Usuario | undefined, tirar: boolean) =>
    (tirar ? perfis.data.perfis : perfisAtivos).filter(
      (p) => (pessoa?.perfis.some((x) => x.id === p.id) ?? false) === tirar,
    );

  const colunas: readonly Column<Usuario>[] = [
    {
      key: "nome",
      header: "Pessoa",
      cell: (u) => (
        <span className="ct-duas-linhas">
          <b>{u.nome}</b>
          <small>{u.email ?? u.usuario ?? "—"}</small>
        </span>
      ),
    },
    {
      key: "perfil",
      header: "Perfis",
      cell: (u) => (
        <span>
          {u.dono ? <Tag tone="accent">Dono</Tag> : null} {u.perfis.map((p) => p.nome).join(", ")}
          {!u.dono && u.perfis.length === 0 ? "—" : null}
        </span>
      ),
    },
    {
      key: "situacao",
      header: "Situação",
      cell: (u) => (
        <span className="ct-duas-linhas">
          <span>{u.ativo ? "Ativo" : "Desativado"}</span>
          {u.ativo && u.deveTrocarSenha ? (
            <small>
              Troca de senha pendente
              {u.credencialExpiraEm ? ` · vale até ${dataHora(u.credencialExpiraEm)}` : ""}
            </small>
          ) : (
            <small title={dataHora(u.ultimoAcesso)}>{haQuanto(u.ultimoAcesso)}</small>
          )}
        </span>
      ),
    },
    ...(age
      ? [
          {
            key: "acoes",
            header: "Ações",
            cell: (u: Usuario) =>
              u.ativo ? (
                <span className="ct-org-acoes">
                  <Button size="sm" variant="secondary" onClick={() => abrir("editar", u)}>
                    Editar
                  </Button>
                  {u.usuario !== null ? (
                    <Button size="sm" variant="secondary" onClick={() => abrir("redefinir", u)}>
                      Redefinir acesso
                    </Button>
                  ) : null}
                  <Button size="sm" variant="secondary" onClick={() => abrir("dar-perfil", u)}>
                    Dar perfil
                  </Button>
                  {u.perfis.length > 0 ? (
                    <Button size="sm" variant="secondary" onClick={() => abrir("tirar-perfil", u)}>
                      Tirar perfil
                    </Button>
                  ) : null}
                  {u.email !== null ? (
                    <Button size="sm" variant="secondary" onClick={() => abrir("dono", u)}>
                      {u.dono ? "Tirar de dono" : "Tornar dono"}
                    </Button>
                  ) : null}
                  <Button size="sm" variant="danger" onClick={() => abrir("desativar", u)}>
                    Desativar
                  </Button>
                </span>
              ) : (
                "—"
              ),
          } satisfies Column<Usuario>,
        ]
      : []),
  ];

  return (
    <>
      {aviso ? (
        <Notice
          tone="info"
          action={
            <Button size="sm" variant="ghost" onClick={() => setAviso(undefined)}>
              Dispensar
            </Button>
          }
        >
          {aviso}
        </Notice>
      ) : null}
      {age ? (
        <div className="ct-org-acoes">
          <Button onClick={() => abrir("criar")}>Novo usuário</Button>
        </div>
      ) : null}
      <DataTable
        caption="Usuários da organização"
        columns={colunas}
        rows={usuarios.data.usuarios}
        rowKey={(u) => u.id}
        tall
        empty={
          <EmptyState plain title="Nenhum usuário">
            A organização ainda não tem contas.
          </EmptyState>
        }
      />
      <SectionCard
        title="Perfis"
        description="Perfis de permissão da organização. Um modelo cria o perfil pronto, que depois pode ser dado a cada pessoa."
        actions={
          age && modelosLivres.length > 0 ? (
            <Button size="sm" variant="secondary" onClick={() => abrir("modelo")}>
              Aplicar modelo
            </Button>
          ) : undefined
        }
      >
        {perfis.data.perfis.length === 0 ? (
          <EmptyState plain title="Nenhum perfil">
            Aplique um modelo para criar o primeiro.
          </EmptyState>
        ) : (
          <ul className="ct-lista-simples">
            {perfis.data.perfis.map((p) => (
              <li key={p.id}>
                <b>{p.nome}</b> · {p.titulares} {p.titulares === 1 ? "pessoa" : "pessoas"}
                {p.ativo ? "" : " · desativado"}
              </li>
            ))}
          </ul>
        )}
      </SectionCard>

      <AtoSheet
        aberta={ato === "criar"}
        aoFechar={fechar}
        titulo="Novo usuário"
        descricao="Usuário operacional (garçom, caixa). Ele recebe uma credencial temporária e troca a senha no primeiro acesso."
        confirmar="Criar usuário"
        valido={novo.usuario.trim() !== "" && novo.nome.trim() !== "" && novo.unidades.length > 0}
        campos={
          <>
            <TextField
              label="Nome da pessoa"
              value={novo.nome}
              onChange={(e) => setNovo({ ...novo, nome: e.target.value })}
              autoComplete="off"
            />
            <TextField
              label="Nome de usuário"
              value={novo.usuario}
              onChange={(e) => setNovo({ ...novo, usuario: e.target.value })}
              autoComplete="off"
            />
            <fieldset>
              <legend>Unidades onde trabalha</legend>
              {unidades.map((u) => (
                <Checkbox
                  key={u.id}
                  label={u.nome}
                  checked={novo.unidades.includes(u.id)}
                  onChange={(e) =>
                    setNovo({
                      ...novo,
                      unidades: e.target.checked ? [...novo.unidades, u.id] : novo.unidades.filter((x) => x !== u.id),
                    })
                  }
                />
              ))}
            </fieldset>
          </>
        }
        enviar={(motivo) =>
          criarUsuario(
            organizacao,
            { usuario: novo.usuario.trim(), nome: novo.nome.trim(), unidadeIds: novo.unidades },
            motivo,
          )
        }
        aoConcluir={(c) => {
          setNovo({ usuario: "", nome: "", unidades: [] });
          concluir("Usuário criado.", c);
        }}
      />
      <AtoSheet
        aberta={ato === "editar"}
        aoFechar={fechar}
        titulo="Editar usuário"
        confirmar="Salvar"
        valido={nome.trim() !== ""}
        campos={<TextField label="Nome" value={nome} onChange={(e) => setNome(e.target.value)} />}
        enviar={(motivo) => editarUsuario(organizacao, alvo?.id ?? "", nome.trim(), motivo)}
        aoConcluir={() => concluir("Nome atualizado.")}
      />
      <AtoSheet
        aberta={ato === "redefinir"}
        aoFechar={fechar}
        titulo="Redefinir o acesso"
        descricao={`Gera uma nova credencial temporária para ${alvo?.nome ?? "a pessoa"}, encerra as sessões abertas e exige a troca no próximo acesso.`}
        confirmar="Redefinir acesso"
        perigo
        enviar={(motivo) => redefinirAcesso(organizacao, alvo?.id ?? "", motivo)}
        aoConcluir={(c) => concluir("Acesso redefinido. As sessões abertas foram encerradas.", c)}
      />
      <AtoSheet
        aberta={ato === "desativar"}
        aoFechar={fechar}
        titulo="Desativar o usuário"
        descricao={`${alvo?.nome ?? "A pessoa"} perde o acesso agora e a conta não volta por esta tela. O histórico fica guardado.`}
        confirmar="Desativar"
        perigo
        enviar={(motivo) => desativarUsuario(organizacao, alvo?.id ?? "", motivo)}
        aoConcluir={() => concluir("Usuário desativado.")}
      />
      <AtoSheet
        aberta={ato === "dono"}
        aoFechar={fechar}
        titulo={alvo?.dono ? "Tirar de dono" : "Tornar dono"}
        descricao="A organização sempre mantém pelo menos um dono ativo: o último não pode ser retirado."
        confirmar={alvo?.dono ? "Tirar de dono" : "Tornar dono"}
        perigo={alvo?.dono ?? false}
        enviar={(motivo) => definirDono(organizacao, alvo?.id ?? "", !(alvo?.dono ?? false), motivo)}
        aoConcluir={() => concluir("Dono atualizado.")}
      />
      <AtoSheet
        aberta={ato === "dar-perfil" || ato === "tirar-perfil"}
        aoFechar={fechar}
        titulo={ato === "tirar-perfil" ? "Tirar perfil" : "Dar perfil"}
        descricao={alvo?.nome ?? ""}
        confirmar={ato === "tirar-perfil" ? "Tirar perfil" : "Dar perfil"}
        valido={perfilId !== ""}
        campos={
          <Select label="Perfil" value={perfilId} onChange={(e) => setPerfilId(e.target.value)}>
            <option value="">Escolha um perfil</option>
            {perfisPossiveis(alvo, ato === "tirar-perfil").map((p) => (
              <option key={p.id} value={p.id}>
                {p.nome}
              </option>
            ))}
          </Select>
        }
        enviar={(motivo) =>
          ato === "tirar-perfil"
            ? tirarPerfil(organizacao, alvo?.id ?? "", perfilId, motivo)
            : darPerfil(organizacao, alvo?.id ?? "", perfilId, motivo)
        }
        aoConcluir={() => concluir(ato === "tirar-perfil" ? "Perfil retirado." : "Perfil dado.")}
      />
      <AtoSheet
        aberta={ato === "modelo"}
        aoFechar={fechar}
        titulo="Aplicar modelo de permissão"
        descricao="Cria na organização o perfil do modelo, com as permissões prontas. Repetir não duplica."
        confirmar="Aplicar modelo"
        valido={modelo !== ""}
        campos={
          <Select label="Modelo" value={modelo} onChange={(e) => setModelo(e.target.value)}>
            <option value="">Escolha um modelo</option>
            {modelosLivres.map((m) => (
              <option key={m.chave} value={m.chave}>
                {m.nome} ({m.permissoes} permissões)
              </option>
            ))}
          </Select>
        }
        enviar={(motivo) => aplicarModelo(organizacao, modelo, motivo)}
        aoConcluir={() => {
          setModelo("");
          concluir("Perfil criado a partir do modelo.");
        }}
      />
      <BottomSheet
        open={credencial !== undefined}
        onOpenChange={(aberto) => {
          if (!aberto) {
            setCredencial(undefined);
          }
        }}
        title="Credencial temporária"
        janela
        footer={<Button onClick={() => setCredencial(undefined)}>Fechar</Button>}
      >
        <div className="ct-credencial">
          <Notice tone="warning" title="Anote agora">
            A credencial abaixo aparece uma única vez e não fica guardada em lugar nenhum. A pessoa troca a senha no
            primeiro acesso.
          </Notice>
          <code className="ct-credencial-valor">{credencial?.credencialTemporaria}</code>
          <p>Vale até {credencial ? dataHora(credencial.expiraEm) : ""}.</p>
        </div>
      </BottomSheet>
    </>
  );
}
