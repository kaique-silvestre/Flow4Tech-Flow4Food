import { BottomSheet, Button, LogItem, LogList, SectionCard, Select, Tag } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { type ReactNode, useState } from "react";
import { api } from "../sessao/sessao";
import { aparelho, comRegra, liberarPedeConfirmacao, limitesDe, type Regra, semRegra } from "./acesso";
import type { Pessoa } from "./logica";
import { AREAS, ROTULOS } from "./rotulos";

const SEM_PERMISSAO = "Você não tem permissão para isso.";
const SEM_CONEXAO = "Sem conexão. Tente de novo.";
const FALHOU = "Não foi possível salvar. Tente de novo.";

const quando = (iso: string) => new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" });
const rotulo = (permissao: string | null) => ROTULOS[permissao ?? ""] ?? permissao ?? "";

export interface Pedido {
  titulo: string;
  descricao: string;
  ok: string;
  /** Returns what went wrong, and the question stays open. */
  fazer: () => Promise<string | undefined>;
}

/** The question before a destructive action. It stays while the request is out, so the answer is never lost. */
export function Confirmacao({ pedido, onFechar }: { pedido: Pedido | null; onFechar: () => void }) {
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string>();
  const fechar = () => {
    setErro(undefined);
    onFechar();
  };

  async function confirmar() {
    setErro(undefined);
    setEnviando(true);
    const falha = await pedido?.fazer().catch(() => SEM_CONEXAO);
    setEnviando(false);
    if (falha) {
      setErro(falha);
    } else {
      onFechar();
    }
  }

  return (
    <BottomSheet
      open={pedido !== null}
      onOpenChange={(aberta) => {
        if (!aberta && !enviando) {
          fechar();
        }
      }}
      dialogo
      title={pedido?.titulo ?? ""}
      description={pedido?.descricao}
      error={erro}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" disabled={enviando} onClick={fechar}>
            Cancelar
          </Button>
          <Button variant="danger" loading={enviando} onClick={() => void confirmar()}>
            {pedido?.ok}
          </Button>
        </>
      }
    />
  );
}

/**
 * A new temporary credential for an operational account. The value lives only in this component's state: never in the
 * query cache, the storage or a log; closing the window forgets it.
 */
export function RedefinirAcesso({ pessoa, perguntar }: { pessoa: Pessoa; perguntar: (p: Pedido) => void }) {
  const [nova, setNova] = useState<{ credencial: string; expiraEm: string } | null>(null);
  const [copiada, setCopiada] = useState(false);
  const queryClient = useQueryClient();

  async function redefinir() {
    const { data, response } = await api.POST("/contas/{id}/redefinir-acesso", {
      params: { path: { id: pessoa.id } },
    });
    if (data) {
      setCopiada(false);
      setNova(data);
      // The reset ended the sessions of the person.
      void queryClient.invalidateQueries({ queryKey: ["sessoes"] });
      return undefined;
    }

    return response.status === 403 ? SEM_PERMISSAO : FALHOU;
  }

  return (
    <>
      <Button
        variant="secondary"
        size="sm"
        onClick={() =>
          perguntar({
            titulo: `Redefinir acesso de ${pessoa.nome}?`,
            descricao: "A senha atual deixa de valer e as sessões são encerradas.",
            ok: "Redefinir",
            fazer: redefinir,
          })
        }
      >
        Redefinir acesso
      </Button>
      <BottomSheet
        open={nova !== null}
        // Only the button closes it: a stray Esc would lose a credential that is not shown again.
        onOpenChange={() => undefined}
        dialogo
        title="Nova credencial"
        description={`Entregue a ${pessoa.nome} agora. Ela não aparece de novo.`}
        footer={<Button onClick={() => setNova(null)}>Já anotei, fechar</Button>}
      >
        {nova ? (
          <div className="pessoa-credencial">
            <p className="pessoa-meta">Usuário</p>
            <code>{pessoa.usuario}</code>
            <p className="pessoa-meta">Credencial temporária</p>
            <code>{nova.credencial}</code>
            <Button
              variant="secondary"
              size="sm"
              onClick={() => void navigator.clipboard?.writeText(nova.credencial).then(() => setCopiada(true))}
            >
              {copiada ? "Copiada" : "Copiar"}
            </Button>
            <p className="pessoa-meta">Vale até {quando(nova.expiraEm)}. A pessoa define a própria senha ao entrar.</p>
          </div>
        ) : null}
      </BottomSheet>
    </>
  );
}

/** The live sessions of one person. The server lets only an owner read them, so the query runs only for one. */
export function useSessoes(contaId: string, habilitado: boolean) {
  return useQuery({
    queryKey: ["sessoes"],
    enabled: habilitado,
    queryFn: async () => {
      const { data } = await api.GET("/sessoes/todas");
      if (!data) {
        throw new Error("sessoes");
      }

      return data;
    },
    select: (todas) => todas.filter((s) => s.contaId === contaId),
  });
}

type Sessoes = ReturnType<typeof useSessoes>;

/** There is no route to end all of a person's sessions: one request for each. */
function useEncerrar() {
  const queryClient = useQueryClient();
  return async (ids: readonly string[]) => {
    let falhas = 0;
    try {
      for (const id of ids) {
        const { response } = await api.POST("/sessoes/{id}/revogar", { params: { path: { id } } });
        // 404: it ended meanwhile.
        falhas += response.ok || response.status === 404 ? 0 : 1;
      }
    } finally {
      // Also when the connection drops half way: some sessions already ended.
      await queryClient.invalidateQueries({ queryKey: ["sessoes"] });
    }

    if (falhas === 0) {
      return undefined;
    }

    return ids.length === 1
      ? "Não foi possível encerrar a sessão."
      : `Não foi possível encerrar ${falhas} de ${ids.length} sessões.`;
  };
}

export function DeslogarDeTudo({
  pessoa,
  sessoes,
  perguntar,
}: {
  pessoa: Pessoa;
  sessoes: Sessoes;
  perguntar: (p: Pedido) => void;
}) {
  const encerrar = useEncerrar();
  // Never the one in use.
  const outras = (sessoes.data ?? []).filter((s) => !s.atual).map((s) => s.id);
  if (outras.length === 0) {
    return null;
  }

  return (
    <Button
      variant="danger"
      size="sm"
      onClick={() =>
        perguntar({
          titulo: `Deslogar ${pessoa.nome}?`,
          descricao: "A pessoa precisa entrar de novo nos aparelhos em que está.",
          ok: "Deslogar",
          fazer: () => encerrar(outras),
        })
      }
    >
      Deslogar de tudo
    </Button>
  );
}

function Falha({ children, onTentar }: { children: ReactNode; onTentar: () => void }) {
  return (
    <div role="alert">
      <p className="pessoa-meta">{children}</p>
      <Button variant="secondary" size="sm" onClick={onTentar}>
        Tentar novamente
      </Button>
    </div>
  );
}

export function OndeEntrou({ sessoes, perguntar }: { sessoes: Sessoes; perguntar: (p: Pedido) => void }) {
  const encerrar = useEncerrar();
  return (
    <SectionCard title="Logado agora">
      {sessoes.isPending ? (
        <p className="pessoa-meta" role="status">
          Carregando as sessões…
        </p>
      ) : sessoes.isError ? (
        <Falha onTentar={() => void sessoes.refetch()}>Não foi possível carregar as sessões.</Falha>
      ) : sessoes.data.length === 0 ? (
        <p className="pessoa-meta">Ninguém logado agora.</p>
      ) : (
        <LogList label="Sessões">
          {sessoes.data.map((s) => (
            <LogItem
              key={s.id}
              title={aparelho(s.agente)}
              detail={`Entrou ${quando(s.criadaEm)} · último uso ${quando(s.ultimaAtividadeEm)}`}
              end={
                s.atual ? (
                  <Tag>Esta sessão</Tag>
                ) : (
                  <Button
                    variant="secondary"
                    size="sm"
                    aria-label={`Encerrar sessão: ${aparelho(s.agente)}, ${quando(s.criadaEm)}`}
                    onClick={() =>
                      perguntar({
                        titulo: "Encerrar esta sessão?",
                        descricao: `${aparelho(s.agente)}, entrou ${quando(s.criadaEm)}.`,
                        ok: "Encerrar",
                        fazer: () => encerrar([s.id]),
                      })
                    }
                  >
                    Encerrar
                  </Button>
                )
              }
            />
          ))}
        </LogList>
      )}
    </SectionCard>
  );
}

async function lerExtras(id: string) {
  const { data } = await api.GET("/contas/{id}/perfis", { params: { path: { id } } });
  if (!data) {
    throw new Error("extras");
  }

  return data.overrides;
}

function porArea(catalogo: readonly string[]) {
  const recurso = (p: string) => p.slice(0, p.indexOf(":"));
  const conhecidos = new Set(AREAS.flatMap(([, recursos]) => recursos));
  return [
    ...AREAS.map(([area, recursos]) => [area, catalogo.filter((p) => recursos.includes(recurso(p)))] as const),
    ["Outras", catalogo.filter((p) => !conhecidos.has(recurso(p)))] as const,
  ].filter(([, lista]) => lista.length > 0);
}

/** Give or block one permission for this person only. The route takes the whole set, so it is read again before each write. */
export function PermissoesExtras({
  pessoa,
  unidades,
  perguntar,
}: {
  pessoa: Pessoa;
  unidades: ReadonlyMap<string, string>;
  perguntar: (p: Pedido) => void;
}) {
  const queryClient = useQueryClient();
  const [permissao, setPermissao] = useState("");
  const [efeito, setEfeito] = useState<"allow" | "deny">("allow");
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string>();
  const extras = useQuery({ queryKey: ["pessoas", "extras", pessoa.id], queryFn: () => lerExtras(pessoa.id) });
  const catalogo = useQuery({
    queryKey: ["pessoas", "catalogo"],
    enabled: pessoa.ativa,
    queryFn: async () => {
      const { data } = await api.GET("/perfis/matriz");
      if (!data) {
        throw new Error("catalogo");
      }

      return data.permissoes;
    },
  });

  async function gravar(mudar: (atuais: Regra[]) => Regra[]) {
    const { response } = await api.PUT("/contas/{id}/overrides", {
      params: { path: { id: pessoa.id } },
      body: { regras: mudar(await lerExtras(pessoa.id)) },
    });
    if (response.ok) {
      void queryClient.invalidateQueries({ queryKey: ["sessoes"] });
      await queryClient.invalidateQueries({ queryKey: ["pessoas"] });
      return undefined;
    }

    return response.status === 403 ? SEM_PERMISSAO : FALHOU;
  }

  async function liberar() {
    setErro(undefined);
    setEnviando(true);
    const falha = await gravar((atuais) => comRegra(atuais, "allow", permissao)).catch(() => SEM_CONEXAO);
    setEnviando(false);
    setErro(falha);
    if (!falha) {
      setPermissao("");
    }
  }

  function adicionar() {
    if (efeito === "allow") {
      if (liberarPedeConfirmacao(extras.data ?? [], permissao)) {
        perguntar({
          titulo: `Liberar "${rotulo(permissao)}"?`,
          descricao: `${pessoa.nome} passa a poder fazer isso sem limite, no lugar de um bloqueio ou limite desta pessoa ou do perfil, e precisa entrar de novo.`,
          ok: "Liberar",
          fazer: () => gravar((atuais) => comRegra(atuais, "allow", permissao)),
        });
        return;
      }

      void liberar();
      return;
    }

    perguntar({
      titulo: `Bloquear "${rotulo(permissao)}"?`,
      descricao: `${pessoa.nome} deixa de poder fazer isso e precisa entrar de novo.`,
      ok: "Bloquear",
      fazer: () => gravar((atuais) => comRegra(atuais, "deny", permissao)),
    });
  }

  return (
    <SectionCard title="Permissões extras" description="Dar ou tirar uma permissão só desta pessoa.">
      {extras.isPending ? (
        <p className="pessoa-meta" role="status">
          Carregando…
        </p>
      ) : extras.isError ? (
        <Falha onTentar={() => void extras.refetch()}>Não foi possível carregar as permissões extras.</Falha>
      ) : (
        <>
          {extras.data.length === 0 ? (
            <p className="pessoa-meta">Nenhuma. Vale só o perfil.</p>
          ) : (
            <LogList label="Permissões extras desta pessoa">
              {extras.data.map((r) => (
                <LogItem
                  key={`${r.efeito} ${r.permissao} ${r.unidadeDaRegraId}`}
                  title={`${r.efeito === "allow" ? "Liberada" : "Bloqueada"} · ${rotulo(r.permissao)}`}
                  detail={
                    [
                      r.unidadeDaRegraId ? `Só em ${unidades.get(r.unidadeDaRegraId) ?? "outra unidade"}` : "",
                      limitesDe(r),
                    ]
                      .filter(Boolean)
                      .join(" · ") || undefined
                  }
                  end={
                    pessoa.ativa ? (
                      <Button
                        variant="secondary"
                        size="sm"
                        aria-label={`Remover ${rotulo(r.permissao)}`}
                        onClick={() =>
                          perguntar({
                            titulo: "Remover permissão extra?",
                            descricao: `${rotulo(r.permissao)}: a pessoa volta a seguir o perfil e precisa entrar de novo.`,
                            ok: "Remover",
                            fazer: () => gravar((atuais) => semRegra(atuais, r)),
                          })
                        }
                      >
                        Remover
                      </Button>
                    ) : undefined
                  }
                />
              ))}
            </LogList>
          )}
          {catalogo.isError ? (
            <Falha onTentar={() => void catalogo.refetch()}>Não foi possível carregar as permissões.</Falha>
          ) : null}
          {pessoa.ativa ? (
            <div className="pessoa-extra">
              <Select label="Permissão" value={permissao} onChange={(e) => setPermissao(e.target.value)}>
                <option value="">Escolha a permissão…</option>
                {porArea(catalogo.data ?? []).map(([area, lista]) => (
                  <optgroup key={area} label={area}>
                    {lista.map((p) => (
                      <option key={p} value={p}>
                        {rotulo(p)}
                      </option>
                    ))}
                  </optgroup>
                ))}
              </Select>
              <Select label="Tipo" value={efeito} onChange={(e) => setEfeito(e.target.value as "allow" | "deny")}>
                <option value="allow">Liberar</option>
                {/* The server never lets the owner be blocked. */}
                {pessoa.dono ? null : <option value="deny">Bloquear</option>}
              </Select>
              <Button variant="secondary" disabled={permissao === ""} loading={enviando} onClick={adicionar}>
                Adicionar
              </Button>
            </div>
          ) : null}
          {erro ? (
            <p role="alert" className="f4-field-error">
              {erro}
            </p>
          ) : null}
        </>
      )}
    </SectionCard>
  );
}
