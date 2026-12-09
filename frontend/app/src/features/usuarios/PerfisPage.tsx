import { Button, Notice, SearchField, SectionCard, SegmentedControl, Skeleton } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useState } from "react";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api, contaDaSessao } from "../sessao/sessao";
import { CHAVE_DA_MATRIZ, EditorDePerfil } from "./EditorDePerfil";
import { ListaDePerfis } from "./ListaDePerfis";
import { MatrizComparativa } from "./MatrizComparativa";
import type { Matriz, Rascunho } from "./matriz";
import { usoDoPerfil } from "./uso";
import "./usuarios.css";
import "./perfis.css";

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
class Recusado extends Error {}

async function carregar(): Promise<Matriz> {
  const { data, response } = await api.GET("/perfis/matriz");
  if (response.status === 403) {
    throw new Recusado();
  }

  if (!data) {
    throw new Error("matriz");
  }

  return data;
}

const CHAVE_DAS_PENDENCIAS = ["perfis-pendentes"];

export function PerfisPage() {
  const permissoes = usePermissoes();
  const podeVer = permissoes.pode("perfil:ver");
  const { view, perfil } = useSearch({ strict: false });
  const navigate = useNavigate();
  const dados = useQuery({ queryKey: CHAVE_DA_MATRIZ, queryFn: carregar, enabled: podeVer });
  // How many people use each profile is a nicety: without the answer the screen leaves the number out.
  const contas = useQuery({
    queryKey: ["perfis-contas"],
    queryFn: async () => (await api.GET("/contas")).data ?? null,
    enabled: podeVer,
  });
  // What each model gained since the profile was made. Without the answer the screen simply has nothing to offer.
  const pendencias = useQuery({
    queryKey: CHAVE_DAS_PENDENCIAS,
    queryFn: async () => (await api.GET("/perfis/permissoes-pendentes")).data ?? [],
    enabled: podeVer,
  });
  const queryClient = useQueryClient();
  const [busca, setBusca] = useState("");
  /** Unsaved changes by profile: switching profile or view keeps them until saved or discarded. */
  const [rascunhos, setRascunhos] = useState<Record<string, Rascunho>>({});
  const [emSalvamento, setEmSalvamento] = useState<Record<string, boolean>>({});

  if (permissoes.carregado && (!podeVer || dados.error instanceof Recusado)) {
    return <Notice tone="info">Você não tem permissão para isso.</Notice>;
  }

  if (!dados.data) {
    return dados.isError ? (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" loading={dados.isFetching} onClick={() => void dados.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar os perfis.
      </Notice>
    ) : (
      <Skeleton rows={6} label="Carregando os perfis" />
    );
  }

  const matriz = dados.data;
  const podeGerir = permissoes.pode("perfil:gerir");
  const escolhida =
    matriz.perfis.find((c) => c.chave === perfil) ?? matriz.perfis.find((c) => c.editavel) ?? matriz.perfis[0];
  const mostrar = (busca: { view?: "matriz"; perfil?: string }) =>
    void navigate({ to: "/gestao/perfis", search: busca, replace: true });
  const guardado = perfil ? { perfil } : {};
  const usam = (id: string) => contas.data?.filter((c) => c.perfilIds.includes(id)).length;
  const novas = (id: string) => pendencias.data?.find((p) => p.perfilId === id)?.permissoes ?? [];
  const comNovas = pendencias.data?.length ?? 0;
  const eu = contaDaSessao();
  const euUso = (id: string) => eu !== null && (contas.data?.find((c) => c.id === eu)?.perfilIds.includes(id) ?? false);
  const mudou = () => {
    for (const chave of [CHAVE_DA_MATRIZ, CHAVE_DAS_PENDENCIAS, ["perfis-contas"], ["pessoas"]]) {
      void queryClient.invalidateQueries({ queryKey: chave });
    }
  };
  const campoDeBusca = (
    <SearchField
      label="Buscar permissão"
      placeholder="Buscar permissão"
      value={busca}
      onChange={(e) => setBusca(e.target.value)}
    />
  );

  return (
    <section aria-labelledby="perfis-titulo" className="perfis">
      <TituloDaTela
        titleId="perfis-titulo"
        title="Perfis e permissões"
        subtitle="Um perfil é um conjunto de permissões com nome. O que a pessoa faz vem dele."
      />

      {comNovas > 0 && podeGerir ? (
        <Notice tone="info">
          {comNovas === 1
            ? "1 perfil tem permissões novas do modelo. Abra o perfil para escolher quais dar."
            : `${comNovas} perfis têm permissões novas do modelo. Abra cada perfil para escolher quais dar.`}
        </Notice>
      ) : null}

      {matriz.perfis.some((c) => c.id !== null) ? null : (
        <SectionCard title="Ainda não há perfis para editar" description="Os perfis padrão só podem ser consultados.">
          {podeGerir ? (
            <Link to="/salao/pessoas" className="f4-btn pessoas-ligacao" data-variant="secondary" data-size="sm">
              Criar perfis modelo em Usuários
            </Link>
          ) : null}
        </SectionCard>
      )}

      <div>
        <SegmentedControl
          label="Visão"
          options={[
            { value: "perfil", label: "Por perfil" },
            { value: "matriz", label: "Matriz comparativa" },
          ]}
          value={view === "matriz" ? "matriz" : "perfil"}
          onChange={(v) => mostrar(v === "matriz" ? { ...guardado, view: "matriz" } : guardado)}
        />
      </div>
      {view === "matriz" ? (
        <MatrizComparativa matriz={matriz} busca={busca.trim()} campoDeBusca={campoDeBusca} />
      ) : escolhida ? (
        <div className="perfis-dois">
          <ListaDePerfis
            matriz={matriz}
            escolhida={escolhida}
            pessoas={usam}
            novas={(id) => novas(id).length}
            onEscolher={(chave) => mostrar({ perfil: chave })}
          />
          <EditorDePerfil
            key={escolhida.chave}
            matriz={matriz}
            coluna={escolhida}
            pessoas={escolhida.id === null ? undefined : usam(escolhida.id)}
            campoDeBusca={campoDeBusca}
            busca={busca.trim()}
            rascunho={rascunhos[escolhida.chave] ?? {}}
            onRascunho={(r) => setRascunhos((todos) => ({ ...todos, [escolhida.chave]: r }))}
            podeGerir={podeGerir}
            ehMeu={escolhida.id !== null && euUso(escolhida.id)}
            uso={usoDoPerfil(escolhida, matriz.perfis, escolhida.id === null ? undefined : usam(escolhida.id))}
            pendentes={escolhida.id === null ? [] : novas(escolhida.id)}
            onMudou={mudou}
            salvando={emSalvamento[escolhida.chave] ?? false}
            onSalvando={(v) => setEmSalvamento((todos) => ({ ...todos, [escolhida.chave]: v }))}
          />
        </div>
      ) : null}
    </section>
  );
}
