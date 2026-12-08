import { Button, EmptyState, Notice, SectionCard, Skeleton, useFaixa } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api, contaDaSessao, useSessao } from "../sessao/sessao";
import { concede } from "./acesso";
import { FichaDaPessoa } from "./FichaDaPessoa";
import { ehOProprio, type Perfil, type Pessoa } from "./logica";
import { PessoasLista } from "./PessoasLista";
import { PessoasTabela } from "./PessoasTabela";
import "./usuarios.css";

interface Dados {
  pessoas: Pessoa[];
  perfis: Perfil[];
  unidades: Map<string, string>;
}

/** A refusal by right is a bare 403: the screen says "sem permissão" and never why. */
class Recusado extends Error {}

async function carregar(): Promise<Dados> {
  const [contas, perfis, unidades] = await Promise.all([api.GET("/contas"), api.GET("/perfis"), api.GET("/unidades")]);
  if (contas.response.status === 403 || perfis.response.status === 403) {
    throw new Recusado();
  }

  if (!contas.data || !perfis.data) {
    throw new Error("pessoas");
  }

  // Unit names are a nicety: without them the rows still list the people.
  return {
    pessoas: contas.data,
    perfis: perfis.data,
    unidades: new Map((unidades.data ?? []).map((u) => [u.id, u.nome])),
  };
}

const SEM_PERMISSAO = "Você não tem permissão para isso.";

export function PessoasPage() {
  const queryClient = useQueryClient();
  const permissoes = usePermissoes();
  const celular = useFaixa() === "celular";
  const [aberta, setAberta] = useState<string | null>(null);
  const [emCurso, setEmCurso] = useState<string | null>(null);
  const [erro, setErro] = useState<string | null>(null);
  const [criando, setCriando] = useState(false);
  const [erroModelos, setErroModelos] = useState<string | null>(null);
  const [criados, setCriados] = useState<string[] | null>(null);

  const dados = useQuery({ queryKey: ["pessoas"], queryFn: carregar });
  const sessao = useSessao();
  const eu = contaDaSessao();
  const souDono = dados.data?.pessoas.some((p) => p.id === eu && p.dono) ?? false;
  // The owner holds the whole catalog; anyone else is asked what their own profiles and extras give.
  const meus = useQuery({
    queryKey: ["pessoas", "meus-direitos", eu],
    enabled: eu !== null && dados.data !== undefined && !souDono,
    queryFn: async () => {
      const { data } = await api.GET("/contas/{id}/perfis", { params: { path: { id: eu ?? "" } } });
      return data ? [...data.perfis.flatMap((p) => p.regras), ...data.overrides] : [];
    },
  });

  async function criarModelos() {
    setErroModelos(null);
    setCriando(true);
    try {
      const { data, response } = await api.POST("/perfis/modelos");
      if (data) {
        setCriados(data.filter((m) => m.criado).map((m) => m.nome));
        await queryClient.invalidateQueries({ queryKey: ["pessoas"] });
      } else {
        setErroModelos(
          response.status === 403 ? SEM_PERMISSAO : "Não foi possível criar os perfis modelo. Tente de novo.",
        );
      }
    } catch {
      setErroModelos("Sem conexão. Tente de novo.");
    } finally {
      setCriando(false);
    }
  }

  async function alternar(pessoa: Pessoa, perfil: Perfil) {
    setErro(null);
    setEmCurso(perfil.id);
    const tem = pessoa.perfilIds.includes(perfil.id);
    const caminho = { params: { path: { id: pessoa.id, perfilId: perfil.id } } };
    try {
      const { response } = tem
        ? await api.DELETE("/contas/{id}/perfis/{perfilId}", caminho)
        : await api.PUT("/contas/{id}/perfis/{perfilId}", caminho);
      if (response.ok) {
        await queryClient.invalidateQueries({ queryKey: ["pessoas"] });
      } else if (response.status === 403) {
        setErro(SEM_PERMISSAO);
      } else if (response.status === 404) {
        setErro("Esta pessoa ou este perfil não existe mais. Atualize a tela.");
      } else {
        setErro("Não foi possível salvar. Tente de novo.");
      }
    } catch {
      setErro("Sem conexão. Tente de novo.");
    } finally {
      setEmCurso(null);
    }
  }

  if (!permissoes.carregado || dados.isPending) {
    return <Skeleton rows={6} label="Carregando as pessoas" />;
  }

  if (!permissoes.pode("perfil:ver") || dados.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  if (dados.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void dados.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar as pessoas.
      </Notice>
    );
  }

  const { pessoas, perfis, unidades } = dados.data;
  const podeAtribuir = permissoes.pode("permissao:atribuir");
  const podeCriarModelos = permissoes.pode("perfil:gerir") && perfis.length === 0;
  const selecionada = pessoas.find((p) => p.id === aberta) ?? null;
  const unidadeAtiva = sessao.status === "ativa" ? sessao.unidadeAtivaId : null;
  const podeRedefinir = souDono || concede(meus.data ?? [], "usuario:redefinir-acesso", unidadeAtiva);
  const Pessoas = celular ? PessoasLista : PessoasTabela;
  const abrir = (id: string) => {
    setErro(null);
    setAberta(id);
  };

  return (
    <section aria-labelledby="pessoas-titulo" className="pessoas">
      <TituloDaTela
        titleId="pessoas-titulo"
        title="Usuários"
        subtitle="Quem acessa o sistema e o que cada pessoa pode fazer."
      />
      {/* Tablet and computer reach the profiles by the side menu; the phone's bar has no place for them. */}
      {celular ? (
        <div>
          <Link to="/gestao/perfis" className="f4-btn pessoas-ligacao" data-variant="secondary" data-size="sm">
            Perfis e permissões
          </Link>
        </div>
      ) : null}

      {criados && criados.length > 0 ? (
        <Notice tone="info">{`Perfis criados: ${criados.join(", ")}. Agora escolha o perfil de cada pessoa.`}</Notice>
      ) : null}

      {podeCriarModelos ? (
        <SectionCard
          title="Ainda não há perfis"
          description="Crie os modelos Garçom, Caixa, Gerente e Estoquista com um toque."
        >
          <Button loading={criando} error={erroModelos ?? undefined} onClick={() => void criarModelos()}>
            Criar perfis modelo
          </Button>
        </SectionCard>
      ) : null}

      {pessoas.length === 0 ? (
        <EmptyState title="Nenhuma pessoa cadastrada">
          Quando o dono convidar alguém, a pessoa aparece aqui para receber um perfil.
        </EmptyState>
      ) : (
        <Pessoas
          pessoas={pessoas}
          perfis={perfis}
          unidades={unidades}
          eu={eu}
          onAbrir={podeAtribuir || podeRedefinir ? abrir : undefined}
        />
      )}

      <FichaDaPessoa
        pessoa={selecionada}
        perfis={perfis}
        unidades={unidades}
        propria={selecionada !== null && ehOProprio(selecionada, eu)}
        celular={celular}
        podeAtribuir={podeAtribuir}
        podeRedefinir={podeRedefinir}
        veSessoes={souDono}
        emCurso={emCurso}
        erro={erro}
        onAlternar={(pessoa, perfil) => void alternar(pessoa, perfil)}
        onFechar={() => setAberta(null)}
      />
    </section>
  );
}
