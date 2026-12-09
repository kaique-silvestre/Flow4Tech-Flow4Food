import { Button, Notice, Skeleton, Tab, TabList, TabPanel, Tabs, useFaixa } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useOnline, useTelaQuePodeDesatualizar } from "../fila/conexao";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { useSessao } from "../sessao/sessao";
import { Colaboradores } from "./Colaboradores";
import {
  CHAVE_DA_COMISSAO,
  CHAVE_DAS_UNIDADES,
  CHAVE_DOS_COLABORADORES,
  carregarColaboradores,
  carregarComissao,
  carregarUnidades,
} from "./dados";
import { EditorDeColaborador } from "./EditorDeColaborador";
import "./equipe.css";
import type { Colaborador } from "./logica";
import { RegraDeComissao } from "./RegraDeComissao";

const SEM_PERMISSAO = "Você não tem permissão para isso.";

type Aba = "colaboradores" | "regra";

/**
 * Equipe e comissões at /gestao/equipe: who works in the house, with or without a login, and the commission rule in layers. Two sections, each shown only to who may use it
 * (`equipe:ver`, `comissao:configurar`); who may manage (`equipe:gerenciar`) creates, edits and deactivates.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=equipe. The "Comissões" ledger of the prototype is another ticket.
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
  const [aba, setAba] = useState<Aba | null>(null);
  const [edicao, setEdicao] = useState<{ vez: number; colaborador: Colaborador | null } | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);

  const lista = useQuery({ queryKey: CHAVE_DOS_COLABORADORES, queryFn: carregarColaboradores, enabled: ver });
  const regra = useQuery({ queryKey: CHAVE_DA_COMISSAO, queryFn: carregarComissao, enabled: configura });
  const unidades = useQuery({ queryKey: CHAVE_DAS_UNIDADES, queryFn: carregarUnidades, enabled: ver });
  useTelaQuePodeDesatualizar(
    lista.data === undefined && regra.data === undefined ? null : "A lista pode estar desatualizada.",
  );

  if (!online && lista.data === undefined && regra.data === undefined) {
    return <p>A equipe aparece quando a conexão voltar.</p>;
  }

  if (!permissoes.carregado) {
    return <Skeleton rows={4} label="Carregando a equipe" />;
  }

  if (!ver && !configura) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  const abaAtual: Aba = aba ?? (ver ? "colaboradores" : "regra");
  const recarregarLista = () => void queryClient.invalidateQueries({ queryKey: CHAVE_DOS_COLABORADORES });
  const recarregarRegra = () => {
    void queryClient.invalidateQueries({ queryKey: CHAVE_DA_COMISSAO });
    // A waiter's own percentage shows in the list too.
    recarregarLista();
  };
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
        subtitle="Quem trabalha na casa, com ou sem acesso ao sistema, e a regra de comissão do garçom."
        actions={
          gerencia && ver && abaAtual === "colaboradores" ? (
            <Button onClick={() => abrir(null)}>Novo colaborador</Button>
          ) : undefined
        }
      />
      {aviso ? <Notice tone="info">{aviso}</Notice> : null}
      {gerencia || !ver ? null : <Notice tone="info">Você só consulta a equipe.</Notice>}
      <Tabs value={abaAtual} onValueChange={(v) => setAba(v as Aba)}>
        <TabList aria-label="Seções da equipe">
          {ver ? <Tab value="colaboradores">Colaboradores</Tab> : null}
          {configura ? <Tab value="regra">Regra de comissão</Tab> : null}
        </TabList>
        {ver ? (
          <TabPanel value="colaboradores" className="eq-painel">
            {painelDosColaboradores()}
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
