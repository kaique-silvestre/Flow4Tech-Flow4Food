import { Button, Checkbox, EmptyState, Notice, SectionCard, Select, Skeleton } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useId, useState } from "react";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { ROTULOS } from "../usuarios/rotulos";
import { FalhaDaGravacao, Recusado, useConfiguracao, useDefinirWidgets, usePerfis, useRestaurarWidgets } from "./dados";
import { descricaoDoWidget, tituloDoWidget } from "./logica";
import "./dashboard.css";

const SEM_PERMISSAO = "Você não tem permissão para configurar o dashboard.";

const igual = (a: ReadonlySet<string>, b: ReadonlySet<string>) => a.size === b.size && [...a].every((x) => b.has(x));

/**
 * Which widgets each profile sees (`dashboard:configurar`). A profile with no choice sees every widget its permissions allow; saving a choice only narrows that, it never grants a widget the person has no permission for.
 * One profile at a time: the same words for every profile, and the answer of the server (400, 404, 403) in one message.
 */
export function ConfigurarPage() {
  const ids = useId();
  const permissoes = usePermissoes();
  const configura = permissoes.carregado && permissoes.pode("dashboard:configurar");
  const configuracao = useConfiguracao(configura);
  const perfis = usePerfis(configura);
  const definir = useDefinirWidgets();
  const restaurar = useRestaurarWidgets();
  const [escolhido, setEscolhido] = useState<string | null>(null);
  const [rascunho, setRascunho] = useState<{ perfilId: string; widgets: ReadonlySet<string> } | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);

  const cabecalho = (
    <TituloDaTela
      titleId="dashboard-config-titulo"
      title="Configurar dashboard"
      subtitle="Escolha os widgets de cada perfil."
    />
  );

  if (!permissoes.carregado) {
    return (
      <section className="dash" aria-labelledby="dashboard-config-titulo">
        {cabecalho}
        <Skeleton rows={4} label="Carregando a configuração" />
      </section>
    );
  }

  if (!configura || configuracao.error instanceof Recusado) {
    return (
      <section className="dash" aria-labelledby="dashboard-config-titulo">
        {cabecalho}
        <Notice tone="info">{SEM_PERMISSAO}</Notice>
      </section>
    );
  }

  if (configuracao.isPending) {
    return (
      <section className="dash" aria-labelledby="dashboard-config-titulo">
        {cabecalho}
        <Skeleton rows={4} label="Carregando a configuração" />
      </section>
    );
  }

  if (configuracao.isError) {
    return (
      <section className="dash" aria-labelledby="dashboard-config-titulo">
        {cabecalho}
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void configuracao.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar a configuração.
        </Notice>
      </section>
    );
  }

  const { catalogo, porPerfil } = configuracao.data;
  const guardadas = new Map(porPerfil.map((p) => [p.perfilId, p]));
  const nomes = new Map((perfis.data ?? []).map((p) => [p.id, p.nome]));
  const lista = [
    ...(perfis.data ?? []).map((p) => ({ id: p.id, nome: p.nome })),
    ...porPerfil.filter((p) => !nomes.has(p.perfilId)).map((p) => ({ id: p.perfilId, nome: "Perfil sem nome" })),
  ];

  if (perfis.isPending) {
    return (
      <section className="dash" aria-labelledby="dashboard-config-titulo">
        {cabecalho}
        <Skeleton rows={4} label="Carregando os perfis" />
      </section>
    );
  }

  if (lista.length === 0) {
    return (
      <section className="dash" aria-labelledby="dashboard-config-titulo">
        {cabecalho}
        <EmptyState
          title="Nenhum perfil para configurar."
          action={
            <Link to="/gestao/perfis" className="f4-btn dash-ir" data-variant="secondary">
              Perfis e permissões
            </Link>
          }
        >
          Crie um perfil para escolher o que ele vê no dashboard.
        </EmptyState>
      </section>
    );
  }

  const perfilId = lista.some((p) => p.id === escolhido) ? (escolhido as string) : (lista[0] as { id: string }).id;
  const nomeDoPerfil = lista.find((p) => p.id === perfilId)?.nome ?? "";
  const guardada = guardadas.get(perfilId);
  const todos = new Set(catalogo.map((w) => w.id));
  const inicial: ReadonlySet<string> = guardada ? new Set(guardada.widgets) : todos;
  const marcados = rascunho?.perfilId === perfilId ? rascunho.widgets : inicial;
  const mudou = !igual(marcados, inicial);
  const ocupado = definir.isPending || restaurar.isPending;
  const falha =
    (definir.error ?? restaurar.error) instanceof FalhaDaGravacao ? (definir.error ?? restaurar.error)?.message : null;
  const falhaGenerica =
    (definir.isError || restaurar.isError) && !falha ? "Não foi possível salvar. Tente novamente." : null;

  const alternar = (id: string, ligado: boolean) => {
    const proximo = new Set(marcados);
    if (ligado) {
      proximo.add(id);
    } else {
      proximo.delete(id);
    }

    setAviso(null);
    definir.reset();
    restaurar.reset();
    setRascunho({ perfilId, widgets: proximo });
  };

  const salvar = () => {
    setAviso(null);
    definir.mutate(
      { perfilId, widgets: catalogo.filter((w) => marcados.has(w.id)).map((w) => w.id) },
      {
        onSuccess: () => {
          setRascunho(null);
          setAviso(`Escolha salva para o perfil ${nomeDoPerfil}.`);
        },
      },
    );
  };

  const voltarAoPadrao = () => {
    setAviso(null);
    restaurar.mutate(perfilId, {
      onSuccess: () => {
        setRascunho(null);
        setAviso(`O perfil ${nomeDoPerfil} voltou ao padrão: todos os widgets que ele pode ver.`);
      },
    });
  };

  const motivos = ocupado
    ? ["Salvando…"]
    : [
        !mudou ? "Salvar: nada mudou ainda." : null,
        !guardada ? "Voltar ao padrão: este perfil já usa o padrão." : null,
      ].filter((m): m is string => m !== null);

  return (
    <section className="dash" aria-labelledby="dashboard-config-titulo">
      {cabecalho}

      <SectionCard
        title="Widgets do perfil"
        description={
          guardada
            ? "Este perfil tem uma escolha própria."
            : "Este perfil usa o padrão: todos os widgets que as permissões dele permitem."
        }
      >
        <form
          className="dash-form"
          onSubmit={(e) => {
            e.preventDefault();
            salvar();
          }}
        >
          <Select
            label="Perfil"
            value={perfilId}
            disabled={ocupado}
            onChange={(e) => {
              setEscolhido(e.target.value);
              setAviso(null);
              definir.reset();
              restaurar.reset();
            }}
          >
            {lista.map((p) => (
              <option key={p.id} value={p.id}>
                {guardadas.has(p.id) ? `${p.nome} (personalizado)` : p.nome}
              </option>
            ))}
          </Select>

          <fieldset className="dash-widgets" disabled={ocupado}>
            <legend>Widgets que este perfil vê</legend>
            <ul>
              {catalogo.map((w) => (
                <li key={w.id}>
                  <Checkbox
                    label={tituloDoWidget(w.id)}
                    description={`${descricaoDoWidget(w.id)} Exige: ${ROTULOS[w.permissao] ?? w.permissao}.`}
                    checked={marcados.has(w.id)}
                    onChange={(e) => alternar(w.id, e.target.checked)}
                  />
                </li>
              ))}
            </ul>
          </fieldset>

          {marcados.size === 0 ? (
            <Notice tone="info">
              Nenhum widget marcado: quem tem só este perfil verá apenas a lista de pendências.
            </Notice>
          ) : null}
          {falha || falhaGenerica ? <Notice tone="error">{falha ?? falhaGenerica}</Notice> : null}
          {aviso ? <Notice tone="info">{aviso}</Notice> : null}

          <div className="dash-acoes">
            <Button
              type="submit"
              loading={definir.isPending}
              disabled={!mudou || ocupado}
              aria-describedby={`${ids}-motivos`}
            >
              Salvar escolha
            </Button>
            <Button
              variant="secondary"
              disabled={!guardada || ocupado}
              loading={restaurar.isPending}
              aria-describedby={`${ids}-motivos`}
              onClick={voltarAoPadrao}
            >
              Voltar ao padrão
            </Button>
          </div>
          <p id={`${ids}-motivos`} className="dash-nota dash-motivos" aria-live="polite">
            {motivos.join(" ")}
          </p>
        </form>
      </SectionCard>
    </section>
  );
}
