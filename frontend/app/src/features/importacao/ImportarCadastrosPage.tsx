import { Button, DataTable, Money, Notice, Skeleton, ToneBadge, useFaixa } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useRef, useState } from "react";
import { type Arquivo, agruparPorLinha, type Falha, lerArquivo, SEM_PERMISSAO } from "../cardapio/importacao";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { Acompanhamento, OpcoesEmMassa } from "./EmMassa";
import { HistoricoDeImportacoes } from "./HistoricoDeImportacoes";
import {
  aplicarCadastro,
  atualizarNumeros,
  carregarModeloDeCadastro,
  desfazerCadastro,
  diasDaPrevia,
  diasEmPalavras,
  diasNovosDaPrevia,
  type ItemDaPrevia,
  JA_DESFEITA,
  lerMapeamentoSalvo,
  type ModoDaImportacao,
  mapeamentoDosCampos,
  type OpcoesDaImportacao,
  type PreviaDeCadastro,
  pedirPreviaDeCadastro,
  type ResumoDeCadastro,
  rotuloDaAcao,
  semEscrita,
  type TipoDeCadastro,
  type TipoEmMassa,
} from "./importacao";
import { CONFIGURACOES, type Configuracao } from "./tipos";
import "../cardapio/cardapio.css";
import "../cardapio/importacao.css";
import "./importacao-cadastros.css";

type Desfazendo =
  | { passo: "ocioso" }
  | { passo: "confirmando" }
  | { passo: "desfazendo" }
  | { passo: "recusada"; mensagem: string }
  | { passo: "falhou"; falha: Falha }
  | { passo: "desfeita"; revertidos: number; jaEstava: boolean };

type Passo =
  | { passo: "escolher" }
  | { passo: "conferindo"; arquivo: Arquivo }
  | { passo: "previa"; arquivo: Arquivo; previa: PreviaDeCadastro }
  | { passo: "aplicando"; arquivo: Arquivo; previa: PreviaDeCadastro }
  | { passo: "segundo-plano"; execucaoId: string }
  | {
      passo: "feito";
      resumo: ResumoDeCadastro;
      dias: number;
      quais: string | null;
      importacaoId: string | null;
      desfazer: Desfazendo;
    };

const LIMITE_DA_LISTA = 30;

function quaisDias(itens: ItemDaPrevia[]): string | null {
  const dias = diasDaPrevia(itens);
  const primeiro = dias[0];
  const ultimo = dias.at(-1);
  return primeiro && ultimo ? diasEmPalavras(dias.length, primeiro, ultimo) : null;
}

function Contagens({ resumo, dias, config }: { resumo: ResumoDeCadastro; dias: number; config: Configuracao }) {
  return (
    <ul className="imp-cartao" aria-label="O que a planilha faz">
      {config.contaDias ? (
        <li className="imp-contagem">
          <span>{dias === 1 ? "Dia novo" : "Dias novos"}</span>
          <span className="f4-num">{dias}</span>
        </li>
      ) : null}
      <li className="imp-contagem">
        <span>{config.contagens.criados}</span>
        <span className="f4-num">{resumo.criados}</span>
      </li>
      {config.contagens.atualizados ? (
        <li className="imp-contagem">
          <span>{config.contagens.atualizados}</span>
          <span className="f4-num">{resumo.atualizados}</span>
        </li>
      ) : null}
      <li className="imp-contagem">
        <span>{config.contagens.semMudanca}</span>
        <span className="f4-num">{resumo.semMudanca}</span>
      </li>
      {config.rotuloDoTotal && resumo.totalCentavos > 0 ? (
        <li className="imp-contagem">
          <span>{config.rotuloDoTotal}</span>
          <Money cents={resumo.totalCentavos} />
        </li>
      ) : null}
    </ul>
  );
}

function Itens({ itens, celular, config }: { itens: ItemDaPrevia[]; celular: boolean; config: Configuracao }) {
  const [todos, setTodos] = useState(false);
  const mostrados = todos ? itens : itens.slice(0, LIMITE_DA_LISTA);
  return (
    <section aria-labelledby="imc-itens-titulo" className="cdp">
      <h3 id="imc-itens-titulo" className="imp-subtitulo">
        Linha por linha
      </h3>
      {celular ? (
        <ol className="imp-cartao imc-itens">
          {mostrados.map((i) => {
            const r = rotuloDaAcao(i.acao, config.atualiza);
            return (
              <li key={i.linha}>
                <div className="imc-cabeca">
                  <strong className="f4-num">Linha {i.linha}</strong>
                  <ToneBadge tone={r.tom}>{r.texto}</ToneBadge>
                </div>
                <span className="imc-chave">{i.chave}</span>
              </li>
            );
          })}
        </ol>
      ) : (
        <DataTable
          caption="O que cada linha faz"
          rows={mostrados}
          rowKey={(i) => String(i.linha)}
          columns={[
            { key: "linha", header: "Linha", cell: (i) => <strong className="f4-num">{i.linha}</strong> },
            { key: "registro", header: config.registro, cell: (i) => i.chave },
            {
              key: "acao",
              header: "O que acontece",
              cell: (i) => {
                const r = rotuloDaAcao(i.acao, config.atualiza);
                return <ToneBadge tone={r.tom}>{r.texto}</ToneBadge>;
              },
            },
          ]}
        />
      )}
      {!todos && itens.length > LIMITE_DA_LISTA ? (
        <Button variant="secondary" onClick={() => setTodos(true)}>
          Mostrar as {itens.length} linhas
        </Button>
      ) : null}
    </section>
  );
}

function Erros({ previa, celular }: { previa: PreviaDeCadastro; celular: boolean }) {
  const grupos = agruparPorLinha(previa.erros);
  return (
    <section aria-labelledby="imp-erros-titulo" className="cdp">
      <h3 id="imp-erros-titulo" className="imp-subtitulo">
        {previa.erros.length === 1 ? "1 erro para corrigir" : `${previa.erros.length} erros para corrigir`}
      </h3>
      <p className="imp-lead">Corrija a planilha e escolha o arquivo de novo. Nada foi importado.</p>
      {celular ? (
        <ol className="imp-cartao">
          {grupos.map((g) => (
            <li key={g.linha}>
              <strong className="f4-num">Linha {g.linha}</strong>
              <ul>
                {g.erros.map((e) => (
                  <li key={`${e.coluna}-${e.mensagem}`}>
                    {e.coluna ? <strong>{e.coluna}: </strong> : null}
                    {e.mensagem}
                  </li>
                ))}
              </ul>
            </li>
          ))}
        </ol>
      ) : (
        <DataTable
          caption="Erros da planilha"
          rows={grupos.flatMap((g) => g.erros)}
          rowKey={(e) => `${e.linha}-${e.coluna}-${e.mensagem}`}
          columns={[
            { key: "linha", header: "Linha", cell: (e) => <strong className="f4-num">{e.linha}</strong> },
            { key: "coluna", header: "Coluna", cell: (e) => e.coluna },
            { key: "problema", header: "Problema", cell: (e) => e.mensagem },
          ]}
        />
      )}
    </section>
  );
}

function Desfazer({
  config,
  quais,
  estado,
  onMudar,
  onConfirmar,
}: {
  config: Configuracao;
  /** Which days leave the reports, when the import is of days. */
  quais: string | null;
  estado: Desfazendo;
  onMudar: (d: Desfazendo) => void;
  onConfirmar: () => void;
}) {
  if (estado.passo === "desfeita") {
    return (
      <Notice tone="info" title="Importação desfeita">
        {estado.jaEstava
          ? "Esta importação já tinha sido desfeita antes. Nada mais foi alterado."
          : estado.revertidos === 1
            ? `1 ${config.substantivo.um} voltou ao que era.`
            : `${estado.revertidos} ${config.substantivo.varios} voltaram ao que eram.`}
      </Notice>
    );
  }

  if (estado.passo === "ocioso") {
    return (
      <div className="imp-acoes">
        <Button variant="secondary" onClick={() => onMudar({ passo: "confirmando" })}>
          Desfazer esta importação
        </Button>
      </div>
    );
  }

  return (
    <section className="imc-desfazer" aria-labelledby="imc-desfazer-titulo">
      <h3 id="imc-desfazer-titulo" className="imp-subtitulo">
        Desfazer esta importação?
      </h3>
      {quais ? (
        <p>
          Saem dos relatórios: <strong>{quais}</strong>.
        </p>
      ) : null}
      <p>{config.efeitoDoDesfazer}</p>
      <p className="imp-lead">{config.limiteDoDesfazer}</p>
      {estado.passo === "recusada" ? (
        <p role="alert" className="f4-field-error">
          {estado.mensagem}
        </p>
      ) : null}
      {estado.passo === "falhou" ? (
        <p role="alert" className="f4-field-error">
          {estado.falha.mensagem}
        </p>
      ) : null}
      <div className="imp-confirmar">
        <Button
          variant="secondary"
          disabled={estado.passo === "desfazendo"}
          onClick={() => onMudar({ passo: "ocioso" })}
        >
          Manter a importação
        </Button>
        <Button variant="danger" loading={estado.passo === "desfazendo"} onClick={onConfirmar}>
          {estado.passo === "falhou" && estado.falha.offline ? "Tentar de novo" : "Desfazer importação"}
        </Button>
      </div>
    </section>
  );
}

/** One screen for the three register sheets (customers, open commissions, open bills): template, file, line-by-line preview, apply, then undo. The server decides; the screen shows its answer. */
function ImportarCadastrosPage({ tipo, execucaoId }: { tipo: TipoDeCadastro; execucaoId?: string }) {
  const config = CONFIGURACOES[tipo];
  const queryClient = useQueryClient();
  const permissoes = usePermissoes();
  const celular = useFaixa() === "celular";
  const modelo = useQuery({
    queryKey: [config.consulta, "importacao", tipo, "modelo"],
    queryFn: () => carregarModeloDeCadastro(tipo),
    retry: false,
  });
  const [estado, setEstado] = useState<Passo>(
    execucaoId ? { passo: "segundo-plano", execucaoId } : { passo: "escolher" },
  );
  const [modo, setModo] = useState<ModoDaImportacao>("criar-e-atualizar");
  const [campos, setCampos] = useState<Record<string, string>>({});
  const [salvar, setSalvar] = useState(false);
  const salvo = useQuery({
    queryKey: ["importacao", tipo, "mapeamento"],
    queryFn: async () => {
      const m = await lerMapeamentoSalvo(tipo as TipoEmMassa);
      setCampos((atual) => ({ ...m, ...atual }));
      return m;
    },
    enabled: Boolean(config.emMassa),
    retry: false,
  });
  const opcoes: OpcoesDaImportacao | undefined = config.emMassa
    ? { modo, mapeamento: mapeamentoDosCampos(campos), salvarMapeamento: salvar }
    : undefined;
  const [falha, setFalha] = useState<Falha | null>(null);
  const [recusa, setRecusa] = useState<string | null>(null);
  const entrada = useRef<HTMLInputElement>(null);

  if (!permissoes.carregado || modelo.isPending) {
    return <Skeleton rows={3} label="Carregando a importação" />;
  }

  if (!permissoes.pode(config.permissao) || (modelo.error instanceof Error && modelo.error.message === "403")) {
    return (
      <Notice
        tone="error"
        action={
          <Link to={config.voltar.to} className="f4-btn" data-variant="secondary">
            Voltar para {config.voltar.rotulo}
          </Link>
        }
      >
        {SEM_PERMISSAO}
      </Notice>
    );
  }

  if (modelo.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void modelo.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar a importação.
      </Notice>
    );
  }

  const { exemploCsv, colunas, bytesMaximos, linhasMaximas } = modelo.data;

  function baixarModelo() {
    const url = URL.createObjectURL(new Blob([`﻿${exemploCsv}`], { type: "text/csv;charset=utf-8" }));
    const a = document.createElement("a");
    a.href = url;
    a.download = config.nomeDoModelo;
    a.click();
    URL.revokeObjectURL(url);
  }

  async function conferir(arquivo: Arquivo) {
    setFalha(null);
    setEstado({ passo: "conferindo", arquivo });
    const r = await pedirPreviaDeCadastro(tipo, arquivo, opcoes);
    if (r.tipo === "previa") {
      setEstado({ passo: "previa", arquivo, previa: r.previa });
      return;
    }

    setEstado(r.refazer || r.semPermissao ? { passo: "escolher" } : { passo: "conferindo", arquivo });
    setFalha(r);
  }

  async function escolher(file: File | undefined) {
    if (!file) {
      return;
    }

    setRecusa(null);
    setFalha(null);
    const lido = await lerArquivo(file, bytesMaximos);
    if (typeof lido === "string") {
      setRecusa(lido);
      setEstado({ passo: "escolher" });
      return;
    }

    await conferir(lido);
  }

  async function confirmar(arquivo: Arquivo, previa: PreviaDeCadastro) {
    setFalha(null);
    setEstado({ passo: "aplicando", arquivo, previa });
    const r = await aplicarCadastro(tipo, arquivo, opcoes);
    if (r.tipo === "em-segundo-plano") {
      setEstado({ passo: "segundo-plano", execucaoId: r.execucao.id });
      return;
    }

    if (r.tipo === "aplicada") {
      await atualizarNumeros(queryClient, config.consulta);
      // Only a 201 gives something to undo: a 200 wrote nothing (or is the answer to a repeat).
      const desfazivel = r.escreveu || (r.jaAplicada && !semEscrita(r.resumo));
      setEstado({
        passo: "feito",
        resumo: r.resumo,
        dias: diasNovosDaPrevia(previa.itens),
        quais: config.contaDias ? quaisDias(previa.itens) : null,
        importacaoId: desfazivel ? r.importacaoId : null,
        desfazer: { passo: "ocioso" },
      });
      return;
    }

    if (r.tipo === "invalida") {
      setEstado({ passo: "previa", arquivo, previa: r.previa });
      return;
    }

    setEstado(r.refazer || r.semPermissao ? { passo: "escolher" } : { passo: "previa", arquivo, previa });
    setFalha(r);
  }

  async function desfazer(atual: Extract<Passo, { passo: "feito" }>) {
    if (!atual.importacaoId) {
      return;
    }

    setEstado({ ...atual, desfazer: { passo: "desfazendo" } });
    const r = await desfazerCadastro(tipo, atual.importacaoId);
    if (r.tipo === "desfeita") {
      await atualizarNumeros(queryClient, config.consulta);
      setEstado({
        ...atual,
        importacaoId: null,
        desfazer: { passo: "desfeita", revertidos: r.revertidos, jaEstava: false },
      });
      return;
    }

    // Already undone (another tab, another person, a lost answer): the import is undone, so say so instead of offering the button again.
    if (r.tipo === "recusada" && r.codigo === JA_DESFEITA) {
      await atualizarNumeros(queryClient, config.consulta);
      setEstado({ ...atual, importacaoId: null, desfazer: { passo: "desfeita", revertidos: 0, jaEstava: true } });
      return;
    }

    setEstado({
      ...atual,
      desfazer: r.tipo === "recusada" ? { passo: "recusada", mensagem: r.mensagem } : { passo: "falhou", falha: r },
    });
  }

  const comErros = estado.passo === "previa" && !estado.previa.valida;
  const ocupado = (estado.passo === "conferindo" && !falha) || estado.passo === "aplicando";

  if (estado.passo === "segundo-plano") {
    return (
      <section className="cdp" aria-labelledby="imp-titulo">
        <TituloDaTela titleId="imp-titulo" title={config.titulo} />
        <Acompanhamento
          execucaoId={estado.execucaoId}
          config={config}
          onOutra={() => setEstado({ passo: "escolher" })}
          onConcluida={() => atualizarNumeros(queryClient, config.consulta)}
        />
      </section>
    );
  }

  if (estado.passo === "feito") {
    const nada = semEscrita(estado.resumo);
    const desfeita = estado.desfazer.passo === "desfeita";
    const saidas = (
      <>
        <Button variant="secondary" onClick={() => setEstado({ passo: "escolher" })}>
          Importar outra planilha
        </Button>
        <Link to={config.voltar.to} className="f4-btn cdp-link" data-variant="primary">
          {config.voltar.verRotulo}
        </Link>
      </>
    );
    const atual = estado;
    return (
      <section className="cdp" aria-labelledby="imp-titulo">
        <TituloDaTela
          titleId="imp-titulo"
          title={desfeita ? "Importação desfeita" : nada ? "Nada para mudar" : config.tituloDoResultado}
          actions={celular ? null : saidas}
        />
        <p className="imp-lead" role="status">
          {desfeita
            ? estado.desfazer.passo === "desfeita" && estado.desfazer.jaEstava
              ? "Nada foi alterado agora."
              : "Tudo voltou ao que era antes desta planilha."
            : nada
              ? "Esta planilha já estava cadastrada. Nada foi alterado."
              : "As mudanças já estão valendo."}
        </p>
        {nada || desfeita ? null : <Contagens resumo={estado.resumo} dias={estado.dias} config={config} />}
        {estado.importacaoId || desfeita ? (
          <Desfazer
            config={config}
            quais={estado.quais}
            estado={estado.desfazer}
            onMudar={(d) => setEstado({ ...atual, desfazer: d })}
            onConfirmar={() => void desfazer(atual)}
          />
        ) : null}
        {celular ? <div className="imp-acoes">{saidas}</div> : null}
      </section>
    );
  }

  const explicacao = `${config.descricao} CSV ou XLSX, até ${Math.round(bytesMaximos / 1024 / 1024)} MB e ${linhasMaximas} linhas.`;
  const acoes = (
    <>
      <Button variant="secondary" onClick={baixarModelo}>
        Baixar modelo
      </Button>
      <Button
        variant={estado.passo === "escolher" || comErros ? "primary" : "secondary"}
        disabled={ocupado}
        onClick={() => entrada.current?.click()}
      >
        {estado.passo === "escolher" ? "Escolher arquivo" : "Escolher outro arquivo"}
      </Button>
    </>
  );

  return (
    <section className="cdp" aria-labelledby="imp-titulo">
      <TituloDaTela
        titleId="imp-titulo"
        title={config.titulo}
        subtitle={celular ? null : explicacao}
        actions={celular ? null : acoes}
      />
      {celular ? (
        <>
          <p className="imp-voltar">
            <Link to={config.voltar.to}>‹ {config.voltar.rotulo}</Link>
          </p>
          <p className="imp-lead">{explicacao}</p>
          <div className="imp-acoes">{acoes}</div>
        </>
      ) : null}
      <details className="imc-guia" open={estado.passo === "escolher"}>
        <summary className="imp-subtitulo">Antes de montar a planilha</summary>
        <ul className="imc-avisos">
          {config.avisos.map((a) => (
            <li key={a}>{a}</li>
          ))}
        </ul>
        <ul className="imc-colunas" aria-label="Colunas do modelo">
          {colunas.map((c) => (
            <li key={c}>{c}</li>
          ))}
        </ul>
        {config.regras ? (
          <details className="imc-regras">
            <summary>Ver regras da planilha</summary>
            <ul className="imc-avisos">
              {config.regras.map((r) => (
                <li key={r}>{r}</li>
              ))}
            </ul>
          </details>
        ) : null}
      </details>
      <input
        ref={entrada}
        id="imp-arquivo"
        className="f4-visually-hidden"
        type="file"
        accept=".csv,.xlsx,text/csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
        tabIndex={-1}
        aria-label="Arquivo da planilha"
        onChange={(e) => {
          const file = e.target.files?.[0];
          e.target.value = "";
          void escolher(file);
        }}
      />

      {config.emMassa ? (
        <OpcoesEmMassa
          colunas={colunas}
          modos={modelo.data.modos}
          modo={modo}
          onModo={setModo}
          campos={campos}
          onCampos={setCampos}
          salvar={salvar}
          onSalvar={setSalvar}
          temSalvo={Object.keys(salvo.data ?? {}).length > 0}
          desabilitado={ocupado}
        />
      ) : null}

      {recusa ? (
        <p role="alert" className="f4-field-error">
          {recusa}
        </p>
      ) : null}

      {config.listaDeImportacoes && estado.passo === "escolher" ? <HistoricoDeImportacoes /> : null}

      {estado.passo === "conferindo" && !falha ? (
        <p role="status" className="imp-progresso">
          <span className="f4-spinner" aria-hidden="true" /> Conferindo {estado.arquivo.nome}…
        </p>
      ) : null}

      {falha && estado.passo !== "previa" ? (
        <Notice
          tone={falha.semPermissao ? "info" : "error"}
          action={
            falha.offline && estado.passo === "conferindo" ? (
              <Button variant="secondary" onClick={() => void conferir(estado.arquivo)}>
                Tentar de novo
              </Button>
            ) : undefined
          }
        >
          {falha.mensagem}
        </Notice>
      ) : null}

      {estado.passo === "previa" || estado.passo === "aplicando" ? (
        <section aria-labelledby="imp-previa" className="cdp">
          <h2 id="imp-previa" className="imp-subtitulo">
            {estado.arquivo.nome}{" "}
            <ToneBadge tone={estado.previa.valida ? "success" : "warning"}>
              {estado.previa.valida ? "Pronta" : "Com erros"}
            </ToneBadge>
          </h2>
          {estado.previa.valida ? (
            <>
              {semEscrita(estado.previa.resumo) ? (
                <p className="imp-lead">Nada para mudar: o que está na planilha já está cadastrado.</p>
              ) : (
                <Contagens
                  resumo={estado.previa.resumo}
                  dias={diasNovosDaPrevia(estado.previa.itens)}
                  config={config}
                />
              )}
              <Itens itens={estado.previa.itens} celular={celular} config={config} />
              {config.avisoDeSubstituicao && estado.previa.itens.some((i) => i.acao === "atualizar") ? (
                <Notice tone="warning" title="Antes de confirmar">
                  {config.avisoDeSubstituicao(estado.previa.itens.filter((i) => i.acao === "atualizar"))}
                </Notice>
              ) : null}
              <div className="imp-confirmar">
                <Button
                  loading={estado.passo === "aplicando"}
                  error={falha?.mensagem}
                  onClick={() => void confirmar(estado.arquivo, estado.previa)}
                >
                  {falha?.offline ? "Tentar de novo" : "Confirmar importação"}
                </Button>
              </div>
            </>
          ) : (
            <Erros previa={estado.previa} celular={celular} />
          )}
        </section>
      ) : null}
    </section>
  );
}

export const ImportarClientesPage = () => <ImportarCadastrosPage tipo="clientes" />;
export const ImportarComissoesPage = () => <ImportarCadastrosPage tipo="comissoes" />;
export const ImportarFichasPage = () => <ImportarCadastrosPage tipo="fichas" />;
export const ImportarContasPage = () => <ImportarCadastrosPage tipo="contas" />;
export const ImportarHistoricoPage = () => <ImportarCadastrosPage tipo="historico" />;
export const ImportarEmMassaPage = ({ tipo, execucaoId }: { tipo: TipoEmMassa; execucaoId?: string }) => (
  <ImportarCadastrosPage tipo={tipo} {...(execucaoId ? { execucaoId } : {})} />
);
