import { Button, Chip, Notice, Skeleton, type Tone, ToneBadge } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { useAgora } from "../comandas/agora";
import { useProdutos } from "../comandas/cardapio";
import { useOnline } from "../fila/conexao";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import "../cardapio/cardapio.css";
import "../comandas/movimento.css";
import "./promocoes.css";
import { CHAVE_DAS_PROMOCOES, carregarPromocoes, enviar, Recusado } from "./dados";
import { EditorDePromocao } from "./EditorDePromocao";
import {
  conflitos,
  corpoDeAtivacao,
  doTipo,
  type FiltroDeSituacao,
  type FiltroDeTipo,
  naSituacao,
  nomesEntreAspas,
  type ProdutoDoCardapio,
  type Regra,
  type Situacao,
  situacao,
  type Tipo,
  textoDaOferta,
  textoDeQuando,
  textoDosProdutos,
} from "./logica";

const SEM_PERMISSAO = "Você não tem permissão para isso.";
const MUDOU = "Esta regra foi alterada em outro aparelho. A lista foi atualizada; tente de novo.";
const MUDOU_SEM_LISTA = "Esta regra foi alterada em outro aparelho e não deu para atualizar a lista; tente de novo.";

const SELOS: Record<Situacao, { texto: string; tom: Tone }> = {
  agora: { texto: "Ativa agora", tom: "success" },
  agendada: { texto: "Agendada", tom: "warning" },
  fora: { texto: "Fora da janela", tom: "warning" },
  desativada: { texto: "Desativada", tom: "neutral" },
  encerrada: { texto: "Encerrada", tom: "neutral" },
};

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
  ["paradas", "Desativadas ou encerradas"],
];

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

function Linha({
  regra,
  agora,
  produtos,
  unidade,
  disputa,
  gerencia,
  emCurso,
  erro,
  onEditar,
  onAtivar,
}: {
  regra: Regra;
  agora: Date;
  produtos: readonly ProdutoDoCardapio[] | undefined;
  unidade: string | undefined;
  disputa: readonly Regra[];
  gerencia: boolean;
  /** The rule whose switch is waiting for the server, if any. */
  emCurso: string | null;
  erro: string | undefined;
  onEditar: () => void;
  onAtivar: () => void;
}) {
  const oferta = textoDaOferta(regra, produtos);
  const selo = SELOS[situacao(regra, agora)];
  return (
    <li className="gestao-linha promo-linha" data-parado={selo.tom === "neutral" ? "true" : undefined}>
      <div className="gestao-topo">
        <span className="gestao-nome">
          {regra.nome}
          <span className="gestao-codigo">{textoDosProdutos(regra, produtos)}</span>
        </span>
        <span className="gestao-preco f4-num">
          {oferta.valor}
          <span className="gestao-codigo">{oferta.nota}</span>
        </span>
      </div>
      <div className="f4-num">
        <span>{`${regra.tipo === "combo" ? "Combo" : "Promoção"} · ${textoDeQuando(regra)}`}</span>
        <span className="gestao-codigo">
          {regra.todasAsUnidades ? "Todas as unidades" : `Só em ${unidade ?? "esta unidade"}`}
        </span>
      </div>
      <div className="gestao-selos">
        <ToneBadge tone={selo.tom}>{selo.texto}</ToneBadge>
      </div>
      {gerencia ? (
        <div className="gestao-controles">
          <Button variant="secondary" aria-label={`Editar ${regra.nome}`} onClick={onEditar}>
            Editar
          </Button>
          <Button
            variant="secondary"
            aria-label={`${regra.ativo ? "Desativar" : "Ativar"} ${regra.nome}`}
            loading={emCurso === regra.id}
            disabled={emCurso !== null}
            onClick={onAtivar}
          >
            {regra.ativo ? "Desativar" : "Ativar"}
          </Button>
        </div>
      ) : null}
      {disputa.length > 0 ? (
        <p className="promo-extra">
          <ToneBadge tone="alert">Conflito</ToneBadge>
          <span>{` com ${nomesEntreAspas(disputa)} no mesmo produto e momento.`}</span>
        </p>
      ) : null}
      {erro ? (
        <p role="alert" className="f4-field-error promo-extra">
          {erro}
        </p>
      ) : null}
    </li>
  );
}

/**
 * Promotions and combos at /gestao/promocoes: who may see them reads every rule of the unit; who may manage creates, schedules, turns on and off. The server applies them by itself at each launch
 * (ADR-020); this screen only keeps the rules and words their state, on the device's clock.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=promocoes.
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
  const [tipo, setTipo] = useState<FiltroDeTipo>("todas");
  const [filtro, setFiltro] = useState<FiltroDeSituacao>("qualquer");
  const [aviso, setAviso] = useState<Aviso | null>(null);
  const [edicao, setEdicao] = useState<Edicao | null>(null);
  const [emCurso, setEmCurso] = useState<string | null>(null);
  const [erros, setErros] = useState<Record<string, string>>({});

  if (!online && consulta.data === undefined) {
    return <Notice tone="info">Sem conexão. As promoções aparecem quando a conexão voltar.</Notice>;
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

  const visiveis = regras.filter((r) => doTipo(r, tipo) && naSituacao(r, filtro, agora));
  const disputas = new Map(regras.map((r) => [r.id, conflitos(r, regras, agora)]));
  const haConflito = [...disputas.values()].some((d) => d.length > 0);

  return (
    <section aria-labelledby="promo-titulo">
      <h2 id="promo-titulo" className="app-empty-title">
        Promoções
      </h2>
      <p className="gestao-lead">
        Descontos e combos: quando valem, onde valem e em quais produtos. Entram sozinhos no lançamento quando estão na
        janela.
      </p>
      {!online ? <Notice tone="info">Sem conexão. A lista pode estar desatualizada.</Notice> : null}
      {aviso ? <Notice tone={aviso.tom}>{aviso.texto}</Notice> : null}
      {gerencia ? (
        <div className="div-modos">
          <Button onClick={() => abrir("percentual", null)}>Nova promoção</Button>
          <Button variant="secondary" onClick={() => abrir("combo", null)}>
            Novo combo
          </Button>
        </div>
      ) : (
        <Notice tone="info">Você só consulta as promoções e os combos.</Notice>
      )}

      {regras.length === 0 ? (
        <p className="gestao-vazio">
          Nenhuma promoção ou combo ainda. Uma regra criada aqui entra sozinha no preço, no dia e no horário escolhidos.
        </p>
      ) : (
        <>
          <div className="div-modos" role="group" aria-label="Tipo">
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
          <div className="div-modos" role="group" aria-label="Situação">
            {SITUACOES.map(([valor, texto]) => (
              <Chip
                key={valor}
                selected={filtro === valor}
                {...(valor === "qualquer" ? {} : { count: regras.filter((r) => naSituacao(r, valor, agora)).length })}
                onClick={() => setFiltro(valor)}
              >
                {texto}
              </Chip>
            ))}
          </div>
          {haConflito ? (
            <Notice tone="warning">
              Há regras disputando o mesmo produto no mesmo momento. Cada item recebe uma promoção só: o combo vem
              primeiro; entre descontos, vale o maior.
            </Notice>
          ) : null}
          {visiveis.length === 0 ? (
            <>
              <p className="gestao-vazio">Nada por aqui com esse filtro.</p>
              <Button
                variant="secondary"
                onClick={() => {
                  setTipo("todas");
                  setFiltro("qualquer");
                }}
              >
                Limpar filtros
              </Button>
            </>
          ) : (
            <div className="promo-tabela">
              {/* Column headings of the computer table; each row already says what its values are. */}
              <div className="promo-cabeca" aria-hidden="true">
                <span>Nome</span>
                <span>Oferta</span>
                <span>Quando e onde</span>
                <span>Situação</span>
              </div>
              <ul className="gestao-lista" aria-label="Promoções e combos">
                {visiveis.map((regra) => (
                  <Linha
                    key={regra.id}
                    regra={regra}
                    agora={agora}
                    produtos={cardapio.data}
                    unidade={unidade}
                    disputa={disputas.get(regra.id) ?? []}
                    gerencia={gerencia}
                    emCurso={emCurso}
                    erro={erros[regra.id]}
                    onEditar={() => abrir(regra.tipo, regra)}
                    onAtivar={() => void ativar(regra)}
                  />
                ))}
              </ul>
            </div>
          )}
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
