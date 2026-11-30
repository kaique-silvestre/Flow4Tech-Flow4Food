import { Button, Chip, Notice, SearchField, Skeleton } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useState } from "react";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { CHAVE_DA_MATRIZ, EditorDePerfil } from "./EditorDePerfil";
import { MatrizComparativa } from "./MatrizComparativa";
import { type Matriz, nomeDoPerfil, type Rascunho } from "./matriz";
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

export function PerfisPage() {
  const permissoes = usePermissoes();
  const podeVer = permissoes.pode("perfil:ver");
  const { view, perfil } = useSearch({ strict: false });
  const navigate = useNavigate();
  const dados = useQuery({ queryKey: CHAVE_DA_MATRIZ, queryFn: carregar, enabled: podeVer });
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
  const campoDeBusca = (
    <SearchField
      className="comandas-busca"
      label="Buscar permissão"
      placeholder="Buscar permissão"
      value={busca}
      onChange={(e) => setBusca(e.target.value)}
    />
  );

  return (
    <section aria-labelledby="perfis-titulo">
      <TituloDaTela
        titleId="perfis-titulo"
        title="Perfis e permissões"
        subtitle="Um perfil é um conjunto de permissões com nome. O que a pessoa faz vem dele."
      />

      {matriz.perfis.some((c) => c.editavel) ? null : (
        <div className="pessoas-modelos">
          <p>Ainda não há perfis para editar. Os perfis padrão só podem ser consultados.</p>
          {podeGerir ? (
            <p className="comanda-voltar">
              <Link to="/salao/pessoas">Criar perfis modelo em Usuários</Link>
            </p>
          ) : null}
        </div>
      )}

      <div className="pessoa-sheet-perfis" role="group" aria-label="Visão">
        <Chip selected={view !== "matriz"} onClick={() => mostrar(guardado)}>
          Por perfil
        </Chip>
        <Chip selected={view === "matriz"} onClick={() => mostrar({ ...guardado, view: "matriz" })}>
          Matriz comparativa
        </Chip>
      </div>
      {view === "matriz" ? (
        <>
          {campoDeBusca}
          <MatrizComparativa matriz={matriz} busca={busca.trim()} />
        </>
      ) : escolhida ? (
        <div className="perfis-dois">
          <div className="pessoa-sheet-perfis perfis-lista" role="group" aria-label="Perfis">
            {matriz.perfis.map((c) => (
              <Chip key={c.chave} selected={c === escolhida} onClick={() => mostrar({ perfil: c.chave })}>
                {nomeDoPerfil(c)}
              </Chip>
            ))}
          </div>
          <EditorDePerfil
            key={escolhida.chave}
            matriz={matriz}
            coluna={escolhida}
            campoDeBusca={campoDeBusca}
            busca={busca.trim()}
            rascunho={rascunhos[escolhida.chave] ?? {}}
            onRascunho={(r) => setRascunhos((todos) => ({ ...todos, [escolhida.chave]: r }))}
            podeGerir={podeGerir}
            salvando={emSalvamento[escolhida.chave] ?? false}
            onSalvando={(v) => setEmSalvamento((todos) => ({ ...todos, [escolhida.chave]: v }))}
          />
        </div>
      ) : null}
    </section>
  );
}
