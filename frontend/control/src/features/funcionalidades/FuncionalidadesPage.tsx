import {
  BottomSheet,
  Button,
  EmptyState,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  Switch,
  Tag,
  Textarea,
} from "@flow4tech/design-system";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useAdministrador } from "../../administrador";
import {
  type Alteracao,
  alterar,
  CHAVE_DA_MATRIZ,
  type ItemDoCatalogo,
  lerMatriz,
  listarOrganizacoes,
  listarUnidades,
  previa,
  type Regra,
} from "./api";
import "./funcionalidades.css";

const PERMISSAO = "feature_flag:gerenciar";

interface Pendente {
  alteracao: Alteracao;
  /** What the person is doing, in words, for the sheet. */
  rotulo: string;
}

function escopoDa(r: Regra): string {
  if (r.planoId) {
    return `Plano ${r.planoNome ?? ""}`.trim();
  }

  if (r.unidadeId !== null) {
    return `${r.organizacaoNome ?? "Organização"} · ${r.unidadeNome ?? "Unidade"}`;
  }

  return r.organizacaoNome ?? "Organização";
}

function NovaExcecao({ catalogo, onRevisar }: { catalogo: ItemDoCatalogo[]; onRevisar: (p: Pendente) => void }) {
  const [funcionalidade, setFuncionalidade] = useState("");
  const [organizacao, setOrganizacao] = useState("");
  const [unidade, setUnidade] = useState("");
  const [estado, setEstado] = useState("desligada");
  const organizacoes = useQuery({
    queryKey: ["control", "funcionalidades", "organizacoes"],
    queryFn: listarOrganizacoes,
  });
  const unidades = useQuery({
    queryKey: ["control", "funcionalidades", "unidades", organizacao],
    queryFn: () => listarUnidades(organizacao),
    enabled: organizacao !== "",
  });
  const nomeDaFuncionalidade = catalogo.find((c) => c.chave === funcionalidade)?.nome ?? "";
  const nomeDaOrganizacao = organizacoes.data?.find((o) => o.id === organizacao)?.nome ?? "";
  const pronta = funcionalidade !== "" && organizacao !== "";

  return (
    <SectionCard title="Nova exceção">
      <div className="fn-form">
        <Select label="Funcionalidade" value={funcionalidade} onChange={(e) => setFuncionalidade(e.target.value)}>
          <option value="">Escolha</option>
          {catalogo.map((c) => (
            <option key={c.chave} value={c.chave}>
              {c.nome}
            </option>
          ))}
        </Select>
        <Select
          label="Organização"
          value={organizacao}
          onChange={(e) => {
            setOrganizacao(e.target.value);
            setUnidade("");
          }}
        >
          <option value="">Escolha</option>
          {organizacoes.data?.map((o) => (
            <option key={o.id} value={o.id}>
              {o.nome}
            </option>
          ))}
        </Select>
        <Select
          label="Unidade"
          value={unidade}
          onChange={(e) => setUnidade(e.target.value)}
          disabled={organizacao === ""}
        >
          <option value="">Toda a organização</option>
          {unidades.data?.map((u) => (
            <option key={u.id} value={u.id}>
              {u.nome}
            </option>
          ))}
        </Select>
        <Select label="Estado" value={estado} onChange={(e) => setEstado(e.target.value)}>
          <option value="desligada">Desligada</option>
          <option value="ligada">Ligada</option>
        </Select>
        <Button
          disabled={!pronta}
          onClick={() =>
            onRevisar({
              alteracao: {
                funcionalidade,
                organizacaoAlvo: organizacao,
                unidadeAlvo: unidade === "" ? null : unidade,
                ligada: estado === "ligada",
              },
              rotulo: `${estado === "ligada" ? "Ligar" : "Desligar"} ${nomeDaFuncionalidade} em ${nomeDaOrganizacao}`,
            })
          }
        >
          Revisar…
        </Button>
      </div>
    </SectionCard>
  );
}

function FolhaDeConfirmacao({ pendente, onFechar }: { pendente: Pendente | undefined; onFechar: () => void }) {
  const queryClient = useQueryClient();
  const [motivo, setMotivo] = useState("");
  const [recusa, setRecusa] = useState<string | undefined>();
  const contagem = useQuery({
    queryKey: ["control", "funcionalidades", "previa", pendente?.alteracao],
    queryFn: () => previa(pendente!.alteracao),
    enabled: pendente !== undefined,
  });
  const gravar = useMutation({
    mutationFn: () => alterar(pendente!.alteracao, motivo.trim()),
    onSuccess: async (r) => {
      if (r.tipo === "ok") {
        await queryClient.invalidateQueries({ queryKey: CHAVE_DA_MATRIZ });
        setMotivo("");
        setRecusa(undefined);
        onFechar();
        return;
      }

      setRecusa(
        r.tipo === "invalida"
          ? "O motivo precisa de pelo menos 5 caracteres."
          : r.tipo === "escopo"
            ? "Seu escopo não permite mudar todas as organizações."
            : r.tipo === "nao-encontrada"
              ? "Organização ou unidade não encontrada no seu escopo."
              : r.tipo === "sem-permissao"
                ? "Seu perfil não gerencia funcionalidades."
                : "Não foi possível salvar. Tente de novo.",
      );
    },
    onError: () => setRecusa("Não foi possível salvar. Tente de novo."),
  });
  const n = contagem.data;

  return (
    <BottomSheet
      open={pendente !== undefined}
      onOpenChange={(aberto) => {
        if (!aberto) {
          setRecusa(undefined);
          onFechar();
        }
      }}
      title="Confirmar alteração"
      description={pendente?.rotulo}
      error={recusa}
      loading={gravar.isPending}
      janela
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button
            loading={gravar.isPending}
            disabled={motivo.trim().length < 5 || contagem.isPending}
            onClick={() => gravar.mutate()}
          >
            Confirmar
          </Button>
        </>
      }
    >
      <p className="fn-afetadas" aria-live="polite">
        {contagem.isPending
          ? "Calculando…"
          : contagem.isError
            ? "Não foi possível contar as organizações afetadas."
            : n === 0
              ? "Nenhuma organização muda de estado."
              : `${n} ${n === 1 ? "organização muda" : "organizações mudam"} de estado.`}
      </p>
      <Textarea
        label="Motivo"
        hint="Fica na auditoria da plataforma."
        rows={3}
        value={motivo}
        onChange={(e) => setMotivo(e.target.value)}
      />
    </BottomSheet>
  );
}

export function FuncionalidadesPage() {
  const matriz = useQuery({ queryKey: CHAVE_DA_MATRIZ, queryFn: lerMatriz });
  const administrador = useAdministrador();
  const [pendente, setPendente] = useState<Pendente | undefined>();
  const pode = administrador.data?.permissoes.includes(PERMISSAO) ?? false;

  if (matriz.isPending) {
    return <Skeleton rows={4} label="Carregando as funcionalidades" />;
  }

  if (matriz.isError) {
    return (
      <EmptyState
        title="Não foi possível carregar as funcionalidades"
        action={<Button onClick={() => void matriz.refetch()}>Tentar novamente</Button>}
      >
        Tente de novo em instantes.
      </EmptyState>
    );
  }

  const { catalogo, regras, podeAlterarGlobal } = matriz.data;
  const planos = matriz.data.planos ?? [];
  const globalDe = (chave: string) =>
    regras.find((r) => r.funcionalidade === chave && r.organizacaoId === null && !r.planoId);
  const doPlano = (chave: string, plano: string) =>
    regras.find((r) => r.funcionalidade === chave && r.planoId === plano);
  const excecoes = regras.filter((r) => r.organizacaoId !== null || Boolean(r.planoId));
  const nomeDe = (chave: string) => catalogo.find((c) => c.chave === chave)?.nome ?? chave;

  return (
    <div className="fn-coluna">
      {pode ? null : (
        <Notice tone="info" title="Só leitura">
          Seu perfil vê as funcionalidades, mas não as altera.
        </Notice>
      )}
      <SectionCard title="Funcionalidades do app">
        <ul className="fn-lista">
          {catalogo.map((c) => {
            const ligada = globalDe(c.chave)?.ligada ?? c.ligadaPorPadrao;
            return (
              <li key={c.chave}>
                <span className="ct-duas">
                  {c.nome}
                  <small>{c.grupo}</small>
                </span>
                <Tag>{ligada ? "Ligada" : "Desligada"} para todas</Tag>
                <Switch
                  label={`${c.nome} para todas as organizações`}
                  checked={ligada}
                  disabled={!pode || !podeAlterarGlobal}
                  onCheckedChange={(valor) =>
                    setPendente({
                      alteracao: { funcionalidade: c.chave, organizacaoAlvo: null, unidadeAlvo: null, ligada: valor },
                      rotulo: `${valor ? "Ligar" : "Desligar"} ${c.nome} para todas as organizações`,
                    })
                  }
                />
                {planos.length > 0 ? (
                  <fieldset className="fn-planos">
                    <legend>Por plano</legend>
                    {planos.map((p) => {
                      const regra = doPlano(c.chave, p.id);
                      return (
                        <Switch
                          key={p.id}
                          label={regra ? p.nome : `${p.nome} (segue todas)`}
                          aria-label={`${c.nome} no plano ${p.nome}`}
                          checked={regra?.ligada ?? ligada}
                          disabled={!pode || !podeAlterarGlobal}
                          onCheckedChange={(valor) =>
                            setPendente({
                              alteracao: {
                                funcionalidade: c.chave,
                                organizacaoAlvo: null,
                                unidadeAlvo: null,
                                planoAlvo: p.id,
                                ligada: valor,
                              },
                              rotulo: `${valor ? "Ligar" : "Desligar"} ${c.nome} no plano ${p.nome}`,
                            })
                          }
                        />
                      );
                    })}
                  </fieldset>
                ) : null}
              </li>
            );
          })}
        </ul>
      </SectionCard>
      <SectionCard title="Exceções por plano, organização e unidade">
        {excecoes.length === 0 ? (
          <p className="ct-suave">Nenhuma exceção. Toda organização segue a regra de todas.</p>
        ) : (
          <ul className="fn-lista">
            {excecoes.map((r) => (
              <li key={`${r.funcionalidade}-${r.organizacaoId}-${r.unidadeId ?? ""}-${r.planoId ?? ""}`}>
                <span className="ct-duas">
                  {nomeDe(r.funcionalidade)} · {escopoDa(r)}
                  <small>
                    {r.autor}: {r.motivo}
                  </small>
                </span>
                <Tag>{r.ligada ? "Ligada" : "Desligada"}</Tag>
                {pode ? (
                  <Button
                    variant="secondary"
                    onClick={() =>
                      setPendente({
                        alteracao: {
                          funcionalidade: r.funcionalidade,
                          organizacaoAlvo: r.organizacaoId,
                          unidadeAlvo: r.unidadeId,
                          ...(r.planoId ? { planoAlvo: r.planoId } : {}),
                          ligada: null,
                        },
                        rotulo: `Remover a exceção de ${nomeDe(r.funcionalidade)} em ${escopoDa(r)}`,
                      })
                    }
                  >
                    Remover
                  </Button>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </SectionCard>
      {pode ? <NovaExcecao catalogo={catalogo} onRevisar={setPendente} /> : null}
      <FolhaDeConfirmacao pendente={pendente} onFechar={() => setPendente(undefined)} />
    </div>
  );
}
