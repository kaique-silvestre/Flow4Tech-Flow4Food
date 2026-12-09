import { Button, Notice, Skeleton, Tab, TabList, TabPanel, Tabs, useFaixa } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { useOnline, useTelaQuePodeDesatualizar } from "../fila/conexao";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { useSessao } from "../sessao/sessao";
import { Colaboradores } from "./Colaboradores";
import { Comissoes } from "./Comissoes";
import {
  CHAVE_DA_COMISSAO,
  CHAVE_DAS_COMISSOES,
  CHAVE_DAS_UNIDADES,
  CHAVE_DOS_COLABORADORES,
  carregarColaboradores,
  carregarComissao,
  carregarLivro,
  carregarUnidades,
} from "./dados";
import { EditorDeColaborador } from "./EditorDeColaborador";
import { EsqueletoDaEquipe, EsqueletoDasComissoes } from "./Esqueleto";
import "./equipe.css";
import type { Colaborador } from "./logica";
import { RegraDeComissao } from "./RegraDeComissao";

const SEM_PERMISSAO = "Você não tem permissão para isso.";

type Aba = "colaboradores" | "comissoes" | "regra";

/**
 * Equipe e comissões at /gestao/equipe: who works in the house, with or without a login, and the commission rule in layers. Three sections, each shown only to who may use it
 * (`equipe:ver`, `comissao:ver` or `comissao:ver-proprias`, `comissao:configurar`); who may manage (`equipe:gerenciar`) creates, edits and deactivates.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=equipe. The "Comissões" ledger (F4-0226): all entries for `comissao:ver`, only the caller's own for `comissao:ver-proprias`.
 */
export function EquipePage() {
  const queryClient = useQueryClient();
  const permissoes = usePermissoes();
  const celular = useFaixa() === "celular";
  const online = useOnline();
  const sessao = useSessao();
  const unidadeAtiva = sessao.status === "ativa" ? (sessao.unidadeAtivaId ?? undefined) : undefined;
  const ver = permissoes.carregado && permissoes.pode("equipe:ver");
  const gerencia = permissoes.pode("equipe:gerenciar");
  const configura = permissoes.carregado && permissoes.pode("comissao:configurar");
  const veTodas = permissoes.carregado && permissoes.pode("comissao:ver");
  const veProprias = permissoes.carregado && permissoes.pode("comissao:ver-proprias");
  const veComissoes = veTodas || veProprias;
  const [aba, setAba] = useState<Aba | null>(null);
  const [edicao, setEdicao] = useState<{ vez: number; colaborador: Colaborador | null } | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);

  const lista = useQuery({ queryKey: CHAVE_DOS_COLABORADORES, queryFn: carregarColaboradores, enabled: ver });
  const regra = useQuery({ queryKey: CHAVE_DA_COMISSAO, queryFn: carregarComissao, enabled: configura });
  const livro = useQuery({
    queryKey: [...CHAVE_DAS_COMISSOES, veTodas ? "todas" : "proprias", unidadeAtiva],
    queryFn: () => carregarLivro(!veTodas),
    enabled: veComissoes,
  });
  const unidades = useQuery({ queryKey: CHAVE_DAS_UNIDADES, queryFn: carregarUnidades, enabled: ver });
  useTelaQuePodeDesatualizar(
    lista.data === undefined && regra.data === undefined && livro.data === undefined
      ? null
      : "A lista pode estar desatualizada.",
  );

  if (!online && lista.data === undefined && regra.data === undefined && livro.data === undefined) {
    return <p>A equipe aparece quando a conexão voltar.</p>;
  }

  if (!permissoes.carregado) {
    return <EsqueletoDaEquipe />;
  }

  if (!ver && !configura && !veComissoes) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  const abaAtual: Aba = aba ?? (ver ? "colaboradores" : veComissoes ? "comissoes" : "regra");
  const recarregarLista = () => void queryClient.invalidateQueries({ queryKey: CHAVE_DOS_COLABORADORES });
  const recarregarRegra = () => {
    void queryClient.invalidateQueries({ queryKey: CHAVE_DA_COMISSAO });
    // A waiter's own percentage shows in the list too.
    recarregarLista();
  };
  const recarregarLivro = () => void queryClient.invalidateQueries({ queryKey: CHAVE_DAS_COMISSOES });
  const abrir = (colaborador: Colaborador | null) => {
    setAviso(null);
    setEdicao((antes) => ({ vez: (antes?.vez ?? 0) + 1, colaborador }));
  };
  const nomesDasUnidades = new Map((unidades.data ?? []).map((u) => [u.id, u.nome]));

  function falha(recarregar: () => void, texto: string) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={recarregar}>
            Tentar novamente
          </Button>
        }
      >
        {texto}
      </Notice>
    );
  }

  function painelDosColaboradores() {
    if (lista.isPending) {
      return <Skeleton rows={4} label="Carregando os colaboradores" />;
    }

    if (!lista.data) {
      return falha(() => void lista.refetch(), "Não foi possível carregar os colaboradores.");
    }

    return (
      <Colaboradores
        colaboradores={lista.data}
        unidades={nomesDasUnidades}
        regraPadrao={regra.data?.vigente.percentual}
        celular={celular}
        gerencia={gerencia}
        onAbrir={abrir}
        onNovo={() => abrir(null)}
      />
    );
  }

  function painelDasComissoes() {
    if (livro.isPending) {
      return <EsqueletoDasComissoes label="Carregando as comissões" />;
    }

    if (!livro.data) {
      return falha(() => void livro.refetch(), "Não foi possível carregar as comissões.");
    }

    return (
      <Comissoes
        livro={livro.data}
        proprias={!veTodas}
        podeAjustar={permissoes.pode("comissao:ajustar")}
        podePagar={permissoes.pode("comissao:pagar")}
        celular={celular}
        onMudou={(texto) => {
          setAviso(texto);
          recarregarLivro();
          // A paid entry becomes a bill to pay: the finance screens read it again.
          void queryClient.invalidateQueries({ queryKey: ["financeiro"] });
        }}
        onDesatualizado={recarregarLivro}
      />
    );
  }

  function painelDaRegra() {
    if (regra.isPending) {
      return <Skeleton rows={4} label="Carregando a regra de comissão" />;
    }

    if (!regra.data) {
      return falha(() => void regra.refetch(), "Não foi possível carregar a regra de comissão.");
    }

    return (
      <RegraDeComissao
        comissao={regra.data}
        colaboradores={lista.data ?? []}
        unidade={unidadeAtiva}
        veColaboradores={ver}
        onMudou={recarregarRegra}
      />
    );
  }

  return (
    <section className="equipe" aria-labelledby="equipe-titulo">
      <TituloDaTela
        titleId="equipe-titulo"
        title="Equipe e comissões"
        subtitle="Quem trabalha na casa, a regra de comissão do garçom e o que cada um tem a receber."
        actions={
          gerencia && ver && abaAtual === "colaboradores" ? (
            <Button onClick={() => abrir(null)}>Novo colaborador</Button>
          ) : veComissoes && abaAtual === "comissoes" && permissoes.pode("comissao:importar") ? (
            <Link to="/gestao/equipe/importar-comissoes" className="f4-btn" data-variant="secondary">
              Importar por planilha
            </Link>
          ) : undefined
        }
      />
      {aviso ? <Notice tone="info">{aviso}</Notice> : null}
      {gerencia || !ver || aviso || abaAtual !== "colaboradores" ? null : (
        <Notice tone="info">Você só consulta a equipe.</Notice>
      )}
      <Tabs value={abaAtual} onValueChange={(v) => setAba(v as Aba)}>
        <TabList aria-label="Seções da equipe">
          {ver ? <Tab value="colaboradores">Colaboradores</Tab> : null}
          {veComissoes ? <Tab value="comissoes">Comissões</Tab> : null}
          {configura ? <Tab value="regra">Regra de comissão</Tab> : null}
        </TabList>
        {ver ? (
          <TabPanel value="colaboradores" className="eq-painel">
            {painelDosColaboradores()}
          </TabPanel>
        ) : null}
        {veComissoes ? (
          <TabPanel value="comissoes" className="eq-painel">
            {painelDasComissoes()}
          </TabPanel>
        ) : null}
        {configura ? (
          <TabPanel value="regra" className="eq-painel">
            {painelDaRegra()}
          </TabPanel>
        ) : null}
      </Tabs>
      {edicao && ver ? (
        <EditorDeColaborador
          key={edicao.vez}
          colaborador={edicao.colaborador}
          unidades={unidades.data ?? []}
          unidadeAtiva={unidadeAtiva}
          somenteLeitura={!gerencia}
          onFechar={() => setEdicao(null)}
          onSalvo={(nome, nova) => {
            setEdicao(null);
            setAviso(`“${nome}” ${nova ? "cadastrado" : "salvo"}.`);
            recarregarLista();
          }}
          onDesatualizado={recarregarLista}
        />
      ) : null}
    </section>
  );
}
