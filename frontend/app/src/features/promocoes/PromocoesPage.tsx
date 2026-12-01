import {
  Button,
  Chip,
  EmptyState,
  Notice,
  Skeleton,
  StatCard,
  StatGrid,
  Toolbar,
  useFaixa,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useAgora } from "../comandas/agora";
import { useProdutos } from "../comandas/cardapio";
import { useOnline, useTelaQuePodeDesatualizar } from "../fila/conexao";
import { TituloDaTela } from "../pagina/titulo";
import { useCaixaEstreita } from "../reservas/largura";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import "./promocoes.css";
import { CHAVE_DAS_PROMOCOES, carregarPromocoes, enviar, Recusado } from "./dados";
import { EditorDePromocao } from "./EditorDePromocao";
import { CartoesDeRegras, type Linhas, TabelaDeRegras } from "./ListaDeRegras";
import {
  conflitos,
  corpoDeAtivacao,
  doTipo,
  type FiltroDeSituacao,
  type FiltroDeTipo,
  naSituacao,
  type Regra,
  type Tipo,
} from "./logica";

const SEM_PERMISSAO = "Você não tem permissão para isso.";
const MUDOU = "Esta regra foi alterada em outro aparelho. A lista foi atualizada; tente de novo.";
const MUDOU_SEM_LISTA = "Esta regra foi alterada em outro aparelho e não deu para atualizar a lista; tente de novo.";

/** Under this width of the screen's box the table does not fit without scrolling its actions out of sight: the cards take its place. */
const LARGURA_DA_TABELA = 900;

const TIPOS: readonly (readonly [FiltroDeTipo, string])[] = [
  ["todas", "Todas"],
  ["promocoes", "Promoções"],
  ["combos", "Combos"],
];

const SITUACOES: readonly (readonly [FiltroDeSituacao, string])[] = [
  ["qualquer", "Qualquer situação"],
  ["agora", "Ativas agora"],
  ["agendada", "Agendadas"],
  ["fora", "Fora da janela"],
  ["paradas", "Desativadas"],
];

/** The four indicators, counted over every rule of the unit. */
const INDICADORES = [
  ["agora", "Ativas agora", "Valendo neste momento"],
  ["agendada", "Agendadas", "Ainda não começaram"],
  ["fora", "Fora da janela", "Voltam no próximo horário"],
  ["paradas", "Desativadas ou encerradas", "Não valem"],
] as const;

interface Aviso {
  tom: "info" | "error";
  texto: string;
}

interface Edicao {
  /** A new number every time it opens: the form starts clean. */
  vez: number;
  tipo: Tipo;
  regra: Regra | null;
}

/**
 * Promotions and combos at /gestao/promocoes: who may see them reads every rule of the unit; who may manage creates, schedules, turns on and off. The server applies them by itself at each launch
 * (ADR-020); this screen only keeps the rules and words their state, on the device's clock.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=promocoes. Indicators and one table from 500px; cards on the phone and in a box too narrow for the table.
 */
export function PromocoesPage() {
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("promocao:ver");
  const gerencia = permissoes.pode("promocao:gerenciar");
  const consulta = useQuery({ queryKey: CHAVE_DAS_PROMOCOES, queryFn: carregarPromocoes, enabled: pode });
  const veCardapio = permissoes.pode("produto:ver");
  const cardapio = useProdutos(pode && veCardapio);
  const unidade = useContextoDaSessao()?.unidade;
  const agora = new Date(useAgora());
  const online = useOnline();
  // Turning a rule on or off is not queued: with a list on screen and no connection, the banner says it may be old.
  useTelaQuePodeDesatualizar(consulta.data === undefined ? null : "A lista pode estar desatualizada.");
  const celular = useFaixa() === "celular";
  const [medir, estreita] = useCaixaEstreita(LARGURA_DA_TABELA);
  const [tipo, setTipo] = useState<FiltroDeTipo>("todas");
  const [filtro, setFiltro] = useState<FiltroDeSituacao>("qualquer");
  const [aviso, setAviso] = useState<Aviso | null>(null);
  const [edicao, setEdicao] = useState<Edicao | null>(null);
  const [emCurso, setEmCurso] = useState<string | null>(null);
  const [erros, setErros] = useState<Record<string, string>>({});

  if (!online && consulta.data === undefined) {
    // The connection banner is the shell's: here only what the empty screen is waiting for.
    return <p>As promoções aparecem quando a conexão voltar.</p>;
  }

  if (!permissoes.carregado || (pode && consulta.isPending)) {
    return <Skeleton rows={4} label="Carregando as promoções" />;
  }

  if (!pode || consulta.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  const regras = consulta.data;
  if (!regras) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar as promoções.
      </Notice>
    );
  }

  const recarregar = async () => {
    const lida = await consulta.refetch();
    return lida.isError ? undefined : lida.data;
  };

  const abrir = (novoTipo: Tipo, regra: Regra | null) => {
    setAviso(null);
    setEdicao((antes) => ({ vez: (antes?.vez ?? 0) + 1, tipo: novoTipo, regra }));
  };

  async function ativar(regra: Regra) {
    setAviso(null);
    setErros(({ [regra.id]: _, ...resto }) => resto);
    setEmCurso(regra.id);
    const resposta = await enviar(() =>
      api.PUT("/promocoes/{promocaoId}", {
        params: { path: { promocaoId: regra.id } },
        body: corpoDeAtivacao(regra, !regra.ativo),
      }),
    );
    // The list is read again after a success and after the answers that say it is stale.
    const velha = resposta.ok || resposta.status === 404 || resposta.status === 409;
    const lida = velha ? await recarregar() : undefined;
    setEmCurso(null);
    if (resposta.ok) {
      const fim = regra.tipo === "combo" ? "o" : "a";
      setAviso({ tom: "info", texto: `“${regra.nome}” ${regra.ativo ? "desativad" : "ativad"}${fim}.` });
    } else if (resposta.status === 404) {
      setAviso({ tom: "error", texto: resposta.mensagem });
    } else {
      const conflito = lida ? MUDOU : MUDOU_SEM_LISTA;
      setErros((atual) => ({ ...atual, [regra.id]: resposta.status === 409 ? conflito : resposta.mensagem }));
    }
  }

  const quantas = (situacao: FiltroDeSituacao) => regras.filter((r) => naSituacao(r, situacao, agora)).length;
  const visiveis = regras.filter((r) => doTipo(r, tipo) && naSituacao(r, filtro, agora));
  const disputas = new Map(regras.map((r) => [r.id, conflitos(r, regras, agora)]));
  const haConflito = [...disputas.values()].some((d) => d.length > 0);
  const linhas: Linhas = {
    agora,
    produtos: cardapio.data,
    unidade,
    disputas,
    gerencia,
    emCurso,
    erros,
    onEditar: (regra) => abrir(regra.tipo, regra),
    onAtivar: (regra) => void ativar(regra),
  };
  const semResultado = (
    <div className="promo-sem-resultado">
      <p>Nada por aqui com esse filtro.</p>
      <Button
        variant="secondary"
        size="sm"
        onClick={() => {
          setTipo("todas");
          setFiltro("qualquer");
        }}
      >
        Limpar filtros
      </Button>
    </div>
  );

  /** The phone has no indicators: there the chips of the situation keep their counts. */
  const situacoes = (
    <div className="promo-chips" role="group" aria-label="Situação">
      {SITUACOES.map(([valor, texto]) => (
        <Chip
          key={valor}
          selected={filtro === valor}
          {...(celular && valor !== "qualquer" ? { count: quantas(valor) } : {})}
          onClick={() => setFiltro(valor)}
        >
          {celular && valor === "paradas" ? "Desativadas ou encerradas" : texto}
        </Chip>
      ))}
    </div>
  );

  const emCartoes = celular || estreita;

  function lista() {
    if (emCartoes) {
      return visiveis.length === 0 ? semResultado : <CartoesDeRegras regras={visiveis} {...linhas} />;
    }

    return <TabelaDeRegras regras={visiveis} vazio={semResultado} {...linhas} />;
  }

  return (
    <section ref={medir} className="promo" aria-labelledby="promo-titulo">
      <TituloDaTela
        titleId="promo-titulo"
        title="Promoções"
        subtitle="Descontos e combos: quando valem, onde valem e em quais produtos. Entram sozinhos no lançamento quando estão na janela."
        actions={
          gerencia ? (
            <>
              <Button variant="secondary" onClick={() => abrir("combo", null)}>
                Novo combo
              </Button>
              <Button onClick={() => abrir("percentual", null)}>Nova promoção</Button>
            </>
          ) : undefined
        }
      />
      {aviso ? <Notice tone={aviso.tom}>{aviso.texto}</Notice> : null}
      {gerencia ? null : <Notice tone="info">Você só consulta as promoções e os combos.</Notice>}
      {celular ? null : (
        <StatGrid label="Resumo">
          {INDICADORES.map(([valor, nome, nota]) => (
            <StatCard key={valor} label={nome} value={quantas(valor)} note={nota} />
          ))}
        </StatGrid>
      )}

      {regras.length === 0 ? (
        <EmptyState title="Nenhuma promoção ou combo ainda.">
          Uma regra criada aqui entra sozinha no preço, no dia e no horário escolhidos.
        </EmptyState>
      ) : (
        <>
          {/* The two groups share the line where there is room; in a narrow box each takes its own, from the left. */}
          <Toolbar end={emCartoes ? undefined : situacoes}>
            <div className="promo-chips" role="group" aria-label="Tipo">
              {TIPOS.map(([valor, texto]) => (
                <Chip
                  key={valor}
                  selected={tipo === valor}
                  count={regras.filter((r) => doTipo(r, valor)).length}
                  onClick={() => setTipo(valor)}
                >
                  {texto}
                </Chip>
              ))}
            </div>
            {emCartoes ? situacoes : null}
          </Toolbar>
          {haConflito ? (
            <Notice tone="warning">
              Há regras disputando o mesmo produto no mesmo momento. Cada item recebe uma promoção só: o combo vem
              primeiro; entre descontos, vale o maior.
            </Notice>
          ) : null}
          {lista()}
        </>
      )}

      {edicao && gerencia ? (
        <EditorDePromocao
          key={edicao.vez}
          tipo={edicao.tipo}
          regra={edicao.regra}
          regras={regras}
          cardapio={{
            permitido: veCardapio,
            produtos: cardapio.data,
            falhou: cardapio.isError,
            recarregar: () => void cardapio.refetch(),
          }}
          unidade={unidade}
          agora={agora}
          recarregarRegras={recarregar}
          onFechar={() => setEdicao(null)}
          onSalva={(nome, salvo, nova) => {
            setEdicao(null);
            const fim = salvo === "combo" ? "o" : "a";
            setAviso({ tom: "info", texto: `“${nome}” ${nova ? "criad" : "salv"}${fim}.` });
            void recarregar();
          }}
          onSumiu={(texto) => {
            setEdicao(null);
            setAviso({ tom: "error", texto });
            void recarregar();
          }}
        />
      ) : null}
    </section>
  );
}
