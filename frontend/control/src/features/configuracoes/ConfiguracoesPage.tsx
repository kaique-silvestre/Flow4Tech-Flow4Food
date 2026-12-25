import {
  BottomSheet,
  Button,
  EmptyState,
  Notice,
  Skeleton,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  Textarea,
} from "@flow4tech/design-system";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useAdministrador } from "../../administrador";
import { AbaAcesso } from "./AbaAcesso";
import { AbaAssinaturas } from "./AbaAssinaturas";
import { AbaHistorico, quando } from "./AbaHistorico";
import { AbaPlataforma } from "./AbaPlataforma";
import {
  CHAVE_HISTORICO,
  CHAVE_PARAMETROS,
  lerHistorico,
  lerParametros,
  type Parametros,
  type ResultadoDaGravacao,
  restaurarVersao,
  salvarParametros,
  type VersaoDoHistorico,
} from "./api";
import { abaDoCampo, mensagemDoProblema, mudancas, numerosVazios } from "./rotulos";
import "./configuracoes.css";

type Aba = "assinaturas" | "plataforma" | "acesso" | "historico";

const EDITAR = "configuracao_plataforma:editar";
const POLITICAS = "assinatura:configurar_politicas";

/** What the sheet is saving: the draft, or the restoration of an old version. */
type Gravacao = { tipo: "salvar" } | { tipo: "restaurar"; versao: VersaoDoHistorico };

/**
 * The global parameters of the platform: one draft for the three tabs, one save (a new version with a reason), the history with restore. The server judges every write (ranges, the
 * caller's own address, the version the screen read); this screen reads what it answers and shows it next to the field.
 */
export function ConfiguracoesPage() {
  const administrador = useAdministrador();
  const queryClient = useQueryClient();
  const parametros = useQuery({ queryKey: CHAVE_PARAMETROS, queryFn: lerParametros });
  const historico = useQuery({ queryKey: CHAVE_HISTORICO, queryFn: lerHistorico });
  const [aba, setAba] = useState<Aba>("assinaturas");
  const [rascunho, setRascunho] = useState<Parametros | undefined>(undefined);
  const [erros, setErros] = useState<Record<string, string>>({});
  const [gravando, setGravando] = useState<Gravacao | undefined>(undefined);
  const [motivo, setMotivo] = useState("");
  const [recusa, setRecusa] = useState<string | undefined>(undefined);
  const [aviso, setAviso] = useState<string | undefined>(undefined);

  const gravar = useMutation({
    mutationFn: (g: {
      gravacao: Gravacao;
      versaoBase: number;
      motivo: string;
      parametros: Parametros;
    }): Promise<ResultadoDaGravacao> =>
      g.gravacao.tipo === "salvar"
        ? salvarParametros(g.versaoBase, g.motivo, g.parametros)
        : restaurarVersao(g.gravacao.versao.versao, g.versaoBase, g.motivo),
  });

  const permissoes = administrador.data?.permissoes ?? [];
  const podeEditar = permissoes.includes(EDITAR);
  const podePoliticas = podeEditar && permissoes.includes(POLITICAS);

  if (parametros.data === undefined) {
    return parametros.isError ? (
      <EmptyState
        title="Não foi possível carregar as configurações"
        action={<Button onClick={() => void parametros.refetch()}>Tentar novamente</Button>}
      >
        Nada foi alterado.
      </EmptyState>
    ) : (
      <Skeleton rows={4} label="Carregando as configurações" />
    );
  }

  const { versao, parametros: vigentes } = parametros.data;
  const atual = rascunho ?? vigentes;
  const lista = mudancas(vigentes, atual);
  const meuIp = administrador.data?.ip ?? "";

  function editar(novo: Parametros) {
    setRascunho(novo);
    setErros({});
    setAviso(undefined);
  }

  function descartar() {
    setRascunho(undefined);
    setErros({});
  }

  function fechar() {
    setGravando(undefined);
    setMotivo("");
    setRecusa(undefined);
  }

  function abrirSalvar() {
    const vazios = numerosVazios(atual);
    if (vazios.length > 0) {
      setErros(Object.fromEntries(vazios.map((c) => [c, "obrigatorio"])));
      setAba(abaDoCampo(vazios[0] ?? ""));
      return;
    }

    setGravando({ tipo: "salvar" });
  }

  async function confirmar() {
    if (gravando === undefined) {
      return;
    }

    const resultado = await gravar.mutateAsync({ gravacao: gravando, versaoBase: versao, motivo, parametros: atual });
    switch (resultado.tipo) {
      case "ok":
        queryClient.setQueryData(CHAVE_PARAMETROS, resultado.vigentes);
        await queryClient.invalidateQueries({ queryKey: CHAVE_HISTORICO });
        setRascunho(undefined);
        setErros({});
        setAviso(`Configuração salva como versão ${resultado.vigentes.versao}.`);
        fechar();
        return;
      case "invalido": {
        const { motivo: doMotivo, ...dosCampos } = resultado.problemas;
        if (Object.keys(dosCampos).length > 0) {
          setErros(dosCampos);
          setAba(abaDoCampo(Object.keys(dosCampos)[0] ?? ""));
          fechar();
          return;
        }

        setRecusa(mensagemDoProblema(doMotivo ?? "invalido"));
        return;
      }
      case "sem-mudanca":
        setRecusa("Nada mudou em relação à versão vigente.");
        return;
      case "desatualizada":
        setRecusa(
          `Outra pessoa salvou a versão ${resultado.versaoAtual} enquanto você editava. Recarregue para ver o que mudou.`,
        );
        return;
      case "sem-permissao":
        setRecusa("Seu perfil não pode salvar estas configurações.");
        return;
      default:
        setRecusa("Não foi possível salvar. Tente novamente.");
    }
  }

  async function recarregar() {
    descartar();
    fechar();
    await Promise.all([parametros.refetch(), historico.refetch()]);
  }

  const somenteLeitura = !podeEditar;
  const faltaPermissao = (permissao: string) => (
    <Notice tone="info" title="Só leitura">
      Falta a permissão <code>{permissao}</code>.
    </Notice>
  );

  return (
    <div className="cf-abas">
      {aviso ? (
        <Notice tone="info" icon="check">
          {aviso}
        </Notice>
      ) : null}
      {Object.keys(erros).some((campo) => !campo.startsWith("acesso.ips")) ? (
        <Notice tone="error" title="Corrija os campos marcados">
          Nada foi salvo.
        </Notice>
      ) : null}
      <Tabs value={aba} onValueChange={(v) => setAba(v as Aba)}>
        <TabList aria-label="Seções das configurações">
          <Tab value="assinaturas">Assinaturas</Tab>
          <Tab value="plataforma">Plataforma</Tab>
          <Tab value="acesso">Acesso e IP</Tab>
          <Tab value="historico">Histórico</Tab>
        </TabList>
        <TabPanel value="assinaturas" className="cf-painel">
          {podePoliticas ? null : faltaPermissao(somenteLeitura ? EDITAR : POLITICAS)}
          <AbaAssinaturas
            valor={atual.assinaturas}
            aoMudar={(a) => editar({ ...atual, assinaturas: a })}
            somenteLeitura={!podePoliticas}
            erros={erros}
          />
        </TabPanel>
        <TabPanel value="plataforma" className="cf-painel">
          {somenteLeitura ? faltaPermissao(EDITAR) : null}
          <AbaPlataforma
            valor={atual.plataforma}
            aoMudar={(p) => editar({ ...atual, plataforma: p })}
            retencao={atual.retencao}
            aoMudarRetencao={(r) => editar({ ...atual, retencao: r })}
            somenteLeitura={somenteLeitura}
            erros={erros}
          />
        </TabPanel>
        <TabPanel value="acesso" className="cf-painel">
          {somenteLeitura ? faltaPermissao(EDITAR) : null}
          <AbaAcesso
            ips={atual.acesso.ips}
            meuIp={meuIp}
            aoMudar={(ips) => editar({ ...atual, acesso: { ips } })}
            somenteLeitura={somenteLeitura}
            erros={erros}
          />
        </TabPanel>
        <TabPanel value="historico" className="cf-painel">
          <AbaHistorico
            versoes={historico.data}
            carregando={historico.isPending}
            falhou={historico.isError}
            tentar={() => void historico.refetch()}
            vigente={versao}
            podeRestaurar={podeEditar && lista.length === 0}
            aoRestaurar={(v) => setGravando({ tipo: "restaurar", versao: v })}
          />
          {podeEditar && lista.length > 0 ? (
            <p className="ct-nota">Salve ou descarte as alterações antes de restaurar uma versão.</p>
          ) : null}
        </TabPanel>
      </Tabs>
      {lista.length > 0 ? (
        <div className="cf-savebar" role="region" aria-label="Alterações não salvas">
          <span>
            <b>{lista.length}</b> {lista.length === 1 ? "alteração não salva" : "alterações não salvas"}
          </span>
          <Button variant="secondary" onClick={descartar}>
            Descartar
          </Button>
          <Button onClick={abrirSalvar}>Salvar…</Button>
        </div>
      ) : null}
      <BottomSheet
        open={gravando !== undefined}
        onOpenChange={(aberto) => {
          if (!aberto) {
            fechar();
          }
        }}
        title={gravando?.tipo === "restaurar" ? `Restaurar a versão ${gravando.versao.versao}` : "Salvar configurações"}
        description={
          gravando?.tipo === "restaurar"
            ? `Cria uma nova versão com os valores de ${quando(gravando.versao.criadaEm)}.`
            : `${lista.length} ${lista.length === 1 ? "alteração" : "alterações"}. Cria uma nova versão, com autor e motivo.`
        }
        error={recusa}
        loading={gravar.isPending}
        janela
        footer={
          <>
            {recusa?.includes("Recarregue") ? (
              <Button variant="secondary" onClick={() => void recarregar()}>
                Recarregar
              </Button>
            ) : (
              <Button variant="secondary" onClick={fechar}>
                Cancelar
              </Button>
            )}
            <Button loading={gravar.isPending} onClick={() => void confirmar()}>
              {gravando?.tipo === "restaurar" ? "Restaurar" : "Salvar"}
            </Button>
          </>
        }
      >
        {gravando?.tipo === "salvar" ? (
          <ul className="cf-mudancas">
            {lista.map((m) => (
              <li key={m.campo}>
                <b>{m.rotulo}</b>: {m.antes} → {m.depois}
              </li>
            ))}
          </ul>
        ) : null}
        <Textarea
          label="Motivo"
          hint="Fica no histórico e na auditoria."
          rows={3}
          value={motivo}
          onChange={(e) => setMotivo(e.target.value)}
        />
      </BottomSheet>
    </div>
  );
}
