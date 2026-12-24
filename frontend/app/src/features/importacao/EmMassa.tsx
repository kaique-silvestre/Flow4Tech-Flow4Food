import { Button, Checkbox, Notice, Select, TextField } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { enderecoDosErros, lerExecucao, type ModoDaImportacao, terminou } from "./importacao";
import type { Configuracao } from "./tipos";

const MODOS: Record<ModoDaImportacao, string> = {
  criar: "Só criar (o que já existe é ignorado)",
  "criar-e-atualizar": "Criar e atualizar",
  "so-atualizar": "Só atualizar (o que não existe é ignorado)",
};

/** Mode and column mapping of the bulk kinds: the mode applies by the natural key; the mapping says which column of the file feeds each column of the template, and can be kept for the next import. */
export function OpcoesEmMassa({
  colunas,
  modos,
  modo,
  onModo,
  campos,
  onCampos,
  salvar,
  onSalvar,
  temSalvo,
  desabilitado,
}: {
  colunas: string[];
  modos?: string[] | undefined;
  modo: ModoDaImportacao;
  onModo: (m: ModoDaImportacao) => void;
  campos: Record<string, string>;
  onCampos: (c: Record<string, string>) => void;
  salvar: boolean;
  onSalvar: (s: boolean) => void;
  temSalvo: boolean;
  desabilitado: boolean;
}) {
  const disponiveis = (modos ?? Object.keys(MODOS)).filter((m): m is ModoDaImportacao => m in MODOS);
  return (
    <section className="imc-opcoes" aria-label="Opções da importação">
      <Select
        className="imc-campo"
        label="Modo"
        value={modo}
        disabled={desabilitado}
        onChange={(e) => onModo(e.target.value as ModoDaImportacao)}
      >
        {disponiveis.map((m) => (
          <option key={m} value={m}>
            {MODOS[m]}
          </option>
        ))}
      </Select>
      <details className="imc-regras" open={temSalvo}>
        <summary>Mapear colunas{temSalvo ? " (mapeamento salvo carregado)" : ""}</summary>
        <p className="imp-lead">Se o seu arquivo usa outros nomes de coluna, escreva aqui o nome usado em cada uma.</p>
        <ul className="imc-mapa">
          {colunas.map((c) => (
            <li key={c}>
              <TextField
                label={`Coluna “${c}” no seu arquivo`}
                value={campos[c] ?? ""}
                placeholder={c}
                disabled={desabilitado}
                onChange={(e) => onCampos({ ...campos, [c]: e.target.value })}
              />
            </li>
          ))}
        </ul>
        <Checkbox
          label="Guardar este mapeamento para a próxima importação"
          checked={salvar}
          disabled={desabilitado}
          onChange={(e) => onSalvar(e.target.checked)}
        />
      </details>
    </section>
  );
}

/** A background import: asks for its state every 2 s until it ends; closing the screen loses nothing (the notice and `?execucao=` bring it back). */
export function Acompanhamento({
  execucaoId,
  config,
  onOutra,
  onConcluida,
}: {
  execucaoId: string;
  config: Configuracao;
  onOutra: () => void;
  onConcluida: () => void | Promise<void>;
}) {
  const q = useQuery({
    queryKey: ["importacao", "execucao", execucaoId],
    queryFn: async () => {
      const e = await lerExecucao(execucaoId);
      if (e.estado === "concluida") {
        void onConcluida();
      }

      return e;
    },
    refetchInterval: (query) => (query.state.data && terminou(query.state.data) ? false : 2000),
    retry: 2,
  });

  if (q.isPending) {
    return (
      <p role="status" className="imp-progresso">
        <span className="f4-spinner" aria-hidden="true" /> Buscando a importação…
      </p>
    );
  }

  if (q.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void q.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível ver o andamento. A importação continua em segundo plano.
      </Notice>
    );
  }

  const e = q.data;
  const erros =
    e.erros > 0 ? (
      <a className="f4-btn" data-variant="secondary" href={enderecoDosErros(e.id)} download>
        Baixar relatório de erros (CSV)
      </a>
    ) : null;
  return (
    <section aria-label="Andamento da importação" className="cdp">
      {terminou(e) ? null : (
        <>
          <p role="status" className="imp-lead">
            {e.estado === "pendente" ? "Na fila…" : "Importando…"} Você pode fechar esta tela: avisamos quando terminar.
          </p>
          <progress className="imc-progresso" value={e.progresso} max={100} aria-label="Progresso da importação" />
          <span className="f4-num">{e.progresso}%</span>
        </>
      )}
      {e.estado === "concluida" ? (
        <>
          <Notice tone="info" title={config.tituloDoResultado}>
            {e.resumo
              ? `${e.resumo.criados} novos, ${e.resumo.atualizados} atualizados, ${e.resumo.semMudanca} sem mudança.`
              : "A importação terminou."}
          </Notice>
          {erros}
        </>
      ) : null}
      {e.estado === "falhou" ? (
        <>
          <Notice tone="error" title="A importação não foi aplicada">
            {e.erros > 0
              ? `${e.erros === 1 ? "1 linha tem erro" : `${e.erros} linhas têm erro`}. Baixe o relatório, corrija e envie de novo. Nada foi gravado.`
              : (e.motivo ?? "Nada foi gravado. Tente de novo.")}
          </Notice>
          {erros}
        </>
      ) : null}
      {terminou(e) ? (
        <div className="imp-acoes">
          <Button variant="secondary" onClick={onOutra}>
            Importar outra planilha
          </Button>
          <Link to={config.voltar.to} className="f4-btn cdp-link" data-variant="primary">
            {config.voltar.verRotulo}
          </Link>
        </div>
      ) : null}
    </section>
  );
}
