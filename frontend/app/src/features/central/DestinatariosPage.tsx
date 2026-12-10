import {
  Button,
  Checkbox,
  EmptyState,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  ToneBadge,
} from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { useOnline } from "../fila/conexao";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import {
  FalhaDaGravacao,
  Recusado,
  SemPermissaoParaPessoas,
  useDefinirDestinatario,
  useDestinatarios,
  usePessoas,
  useRemoverDestinatario,
} from "./resumoDados";
import { escolhaEmFrase, nomeDaPessoa, SECOES, secoesEmOrdem, TODAS_AS_SECOES } from "./resumoLogica";
import "./resumo.css";

const SEM_PERMISSAO = "Você não tem permissão para escolher quem recebe o resumo do dia.";

interface Rascunho {
  contaId: string;
  secoes: ReadonlySet<string>;
  porEmail: boolean;
}

/**
 * Who receives the day summary (`relatorio:configurar-resumo-do-dia`, the owner): pick a person, the sections they get and whether it also goes by e-mail.
 * What a person sees is still cut by their permissions: choosing a section never grants it. Removing asks for confirmation on the row.
 */
export function DestinatariosPage() {
  const permissoes = usePermissoes();
  const online = useOnline();
  const configura = permissoes.carregado && permissoes.pode("relatorio:configurar-resumo-do-dia");
  const lista = useDestinatarios(configura);
  const pessoas = usePessoas(configura);
  const definir = useDefinirDestinatario();
  const remover = useRemoverDestinatario();
  const [rascunho, setRascunho] = useState<Rascunho | null>(null);
  const [aRemover, setARemover] = useState<string | null>(null);
  const [aviso, setAviso] = useState<string | null>(null);

  // The way to the summary is the header's button, except where the notice already carries it (no permission).
  const cabecalho = (comAcao = true) => (
    <TituloDaTela
      titleId="destinatarios-titulo"
      title="Quem recebe o resumo do dia"
      subtitle="Escolha as pessoas e o que cada uma recebe."
      actions={
        comAcao ? (
          <Link to="/gestao/resumo-do-dia" className="f4-btn res-ir" data-variant="secondary">
            Ver o resumo
          </Link>
        ) : undefined
      }
    />
  );

  if (!permissoes.carregado || (configura && lista.isPending)) {
    return (
      <section className="res" aria-labelledby="destinatarios-titulo">
        {cabecalho()}
        <Skeleton rows={4} label="Carregando quem recebe o resumo" />
      </section>
    );
  }

  if (!configura || lista.error instanceof Recusado) {
    return (
      <section className="res" aria-labelledby="destinatarios-titulo">
        {cabecalho(false)}
        <div className="res-recusa">
          <Notice
            tone="info"
            action={
              <Link to="/gestao/resumo-do-dia" className="f4-btn res-ir" data-variant="secondary" data-size="sm">
                Ver o resumo
              </Link>
            }
          >
            {SEM_PERMISSAO}
          </Notice>
        </div>
      </section>
    );
  }

  if (lista.isError) {
    return (
      <section className="res" aria-labelledby="destinatarios-titulo">
        {cabecalho()}
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void lista.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          {online
            ? "Não foi possível carregar quem recebe o resumo."
            : "Sem conexão. Tente de novo quando a conexão voltar."}
        </Notice>
      </section>
    );
  }

  const destinatarios = lista.data?.destinatarios ?? [];
  const porConta = new Map(destinatarios.map((d) => [d.contaId, d]));
  const nomes = new Map((pessoas.data ?? []).map((p) => [p.id, p.nome]));
  const escolhida = rascunho ? porConta.get(rascunho.contaId) : undefined;
  const ocupado = definir.isPending || remover.isPending;
  const falha =
    ((definir.error ?? remover.error) instanceof FalhaDaGravacao ? (definir.error ?? remover.error)?.message : null) ??
    (definir.isError || remover.isError ? "Não foi possível salvar. Tente novamente." : null);

  const limpar = () => {
    setAviso(null);
    definir.reset();
    remover.reset();
  };

  const escolherPessoa = (contaId: string) => {
    limpar();
    if (!contaId) {
      setRascunho(null);
      return;
    }

    const atual = porConta.get(contaId);
    setRascunho({
      contaId,
      secoes: new Set(atual ? atual.secoes : TODAS_AS_SECOES),
      porEmail: atual?.porEmail ?? false,
    });
  };

  const alternar = (chave: string, ligado: boolean) => {
    if (!rascunho) {
      return;
    }

    limpar();
    const proximo = new Set(rascunho.secoes);
    if (ligado) {
      proximo.add(chave);
    } else {
      proximo.delete(chave);
    }

    setRascunho({ ...rascunho, secoes: proximo });
  };

  const alternarEmail = (ligado: boolean) => {
    if (rascunho) {
      limpar();
      setRascunho({ ...rascunho, porEmail: ligado });
    }
  };

  const salvar = () => {
    if (!rascunho) {
      return;
    }

    limpar();
    const nome = nomeDaPessoa(nomes.get(rascunho.contaId) ?? porConta.get(rascunho.contaId)?.nome);
    definir.mutate(
      { contaId: rascunho.contaId, secoes: secoesEmOrdem(rascunho.secoes), porEmail: rascunho.porEmail },
      {
        onSuccess: () => {
          setRascunho(null);
          setAviso(`${nome} recebe o resumo do dia.`);
        },
      },
    );
  };

  const confirmarRemocao = (contaId: string, nome: string) => {
    limpar();
    remover.mutate(contaId, {
      onSuccess: () => {
        setARemover(null);
        setAviso(`${nome} não recebe mais o resumo do dia.`);
      },
    });
  };

  const motivo = !online
    ? "Sem conexão: salvar fica disponível quando a conexão voltar."
    : !rascunho
      ? "Escolha uma pessoa para continuar."
      : null;

  return (
    <section className="res" aria-labelledby="destinatarios-titulo">
      {cabecalho()}

      {aviso ? <Notice tone="info">{aviso}</Notice> : null}
      {falha ? <Notice tone="error">{falha}</Notice> : null}

      <SectionCard
        title="Quem recebe hoje"
        description="Quem não está na lista lê o resumo com todas as seções que as permissões deixam."
      >
        {destinatarios.length === 0 ? (
          <EmptyState title="Ninguém foi escolhido ainda.">
            Escolha uma pessoa abaixo para definir o que ela recebe e se o resumo vai também por e-mail.
          </EmptyState>
        ) : (
          <ul className="res-lista">
            {destinatarios.map((d) => {
              const nome = nomeDaPessoa(d.nome);
              const confirmando = aRemover === d.contaId;
              return (
                <li key={d.contaId}>
                  <span className="res-lista-texto">
                    <b>{nome}</b>
                    <small className="res-nota">{escolhaEmFrase(d.secoes)}</small>
                    {d.porEmail ? <ToneBadge tone="success">Também por e-mail</ToneBadge> : null}
                  </span>
                  {confirmando ? (
                    <span className="res-confirma" role="group" aria-label={`Confirmar a remoção de ${nome}`}>
                      <span className="res-nota">
                        Remover {nome} da lista? Quem não está na lista recebe tudo o que as permissões permitem.
                      </span>
                      <Button
                        variant="danger"
                        size="sm"
                        loading={remover.isPending}
                        disabled={!online}
                        onClick={() => confirmarRemocao(d.contaId, nome)}
                      >
                        Confirmar remoção
                      </Button>
                      <Button variant="secondary" size="sm" disabled={ocupado} onClick={() => setARemover(null)}>
                        Manter
                      </Button>
                    </span>
                  ) : (
                    <span className="res-acoes-linha">
                      <Button
                        variant="secondary"
                        size="sm"
                        aria-label={`Alterar ${nome}`}
                        disabled={ocupado}
                        onClick={() => escolherPessoa(d.contaId)}
                      >
                        Alterar
                      </Button>
                      <Button
                        variant="ghost"
                        size="sm"
                        aria-label={`Remover ${nome}`}
                        disabled={ocupado}
                        onClick={() => {
                          limpar();
                          setARemover(d.contaId);
                        }}
                      >
                        Remover
                      </Button>
                    </span>
                  )}
                </li>
              );
            })}
          </ul>
        )}
      </SectionCard>

      <SectionCard title={escolhida ? "Alterar o que a pessoa recebe" : "Adicionar quem recebe"}>
        {pessoas.isError ? (
          <Notice
            tone="error"
            action={
              <Button variant="secondary" size="sm" onClick={() => void pessoas.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            {pessoas.error instanceof SemPermissaoParaPessoas
              ? "Sem permissão para listar as pessoas."
              : "Não foi possível carregar as pessoas da equipe."}
          </Notice>
        ) : (
          <form
            className="res-form"
            onSubmit={(e) => {
              e.preventDefault();
              salvar();
            }}
          >
            <Select
              label="Pessoa"
              value={rascunho?.contaId ?? ""}
              disabled={ocupado || pessoas.isPending}
              onChange={(e) => escolherPessoa(e.target.value)}
            >
              <option value="">Escolha uma pessoa</option>
              {(pessoas.data ?? []).map((p) => (
                <option key={p.id} value={p.id}>
                  {porConta.has(p.id) ? `${nomeDaPessoa(p.nome)} (já recebe)` : nomeDaPessoa(p.nome)}
                </option>
              ))}
            </Select>

            <fieldset className="res-secoes-escolha" disabled={ocupado || !rascunho}>
              <legend>O que a pessoa recebe</legend>
              <ul>
                {SECOES.map((s) => (
                  <li key={s.chave}>
                    <Checkbox
                      label={s.titulo}
                      description={s.descricao}
                      checked={rascunho?.secoes.has(s.chave) ?? false}
                      onChange={(e) => alternar(s.chave, e.target.checked)}
                    />
                  </li>
                ))}
              </ul>
            </fieldset>

            <Checkbox
              label="Receber também por e-mail"
              description="O resumo chega na caixa de entrada da pessoa, só com números e sem dados de clientes."
              checked={rascunho?.porEmail ?? false}
              disabled={ocupado || !rascunho}
              onChange={(e) => alternarEmail(e.target.checked)}
            />

            <p className="res-nota">
              Cada pessoa só vê o que as permissões dela permitem, mesmo que a seção esteja marcada.
            </p>
            {rascunho && rascunho.secoes.size === 0 ? (
              <Notice tone="warning">Nenhuma seção marcada: a pessoa não verá nada no resumo.</Notice>
            ) : null}

            <div className="res-acoes">
              <Button
                type="submit"
                loading={definir.isPending}
                disabled={!rascunho || !online || ocupado}
                aria-describedby="res-motivo"
              >
                {escolhida ? "Salvar alterações" : "Adicionar a quem recebe"}
              </Button>
              {rascunho ? (
                <Button variant="secondary" disabled={ocupado} onClick={() => escolherPessoa("")}>
                  Cancelar
                </Button>
              ) : null}
            </div>
            <p id="res-motivo" className="res-nota res-motivo" aria-live="polite">
              {motivo ?? ""}
            </p>
          </form>
        )}
      </SectionCard>
    </section>
  );
}
