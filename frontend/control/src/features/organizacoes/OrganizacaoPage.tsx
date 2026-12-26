import {
  Button,
  EmptyState,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Skeleton,
  StatCard,
  StatGrid,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { useAdministrador } from "../../administrador";
import { useSituacao } from "../impersonacao/api";
import { ImpersonarSheet } from "../impersonacao/ImpersonarSheet";
import { mensagemDaRecusa as razaoDaImpersonacao } from "../impersonacao/texto";
import { PlanoAba } from "../planos/PlanoAba";
import { AtoSheet } from "./AtoSheet";
import {
  criarUnidade,
  definirLimite,
  ErroDeApi,
  editar,
  encerrar,
  type Ficha,
  pedirRestauracao,
  reativar,
  suspender,
} from "./api";
import { AssinaturaAba } from "./assinatura/AssinaturaAba";
import { CHAVE_DAS_ORGANIZACOES, useFicha } from "./consultas";
import { data, dataHora, haQuanto, iniciais, nomeDaAcao, SITUACOES, usoDoLimite } from "./texto";
import { UsuariosAba } from "./usuarios/UsuariosAba";

type Ato = "editar" | "suspender" | "reativar" | "encerrar" | "unidade" | "limite" | "restaurar" | undefined;

function NaoEncontrada() {
  return (
    <EmptyState
      title="Organização não encontrada"
      action={
        <Link to="/organizacoes" className="ct-link-botao">
          Voltar à lista
        </Link>
      }
    >
      Ela não existe ou não está entre as organizações atribuídas a você.
    </EmptyState>
  );
}

export function OrganizacaoPage({ id }: { id: string }) {
  const ficha = useFicha(id);
  if (ficha.isError) {
    return ficha.error instanceof ErroDeApi && ficha.error.status === 404 ? (
      <NaoEncontrada />
    ) : (
      <Notice
        tone="error"
        title="Não foi possível carregar a organização"
        action={
          <Button size="sm" onClick={() => void ficha.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Verifique a conexão e tente de novo.
      </Notice>
    );
  }

  return ficha.data === undefined ? (
    <Skeleton rows={5} label="Carregando a organização" />
  ) : (
    <Conteudo ficha={ficha.data} />
  );
}

function Conteudo({ ficha }: { ficha: Ficha }) {
  const queryClient = useQueryClient();
  const administrador = useAdministrador();
  const permissoes = administrador.data?.permissoes ?? [];
  const pode = (p: string) => permissoes.includes(p);
  const [ato, setAto] = useState<Ato>();
  const [impersonando, setImpersonando] = useState(false);
  const podeImpersonar = pode("suporte:impersonar");
  const impersonacao = useSituacao(ficha.resumo.id, podeImpersonar);
  const [aviso, setAviso] = useState<string | undefined>();
  const { resumo } = ficha;
  const encerrada = resumo.situacao === "encerrada";
  const situacao = SITUACOES[resumo.situacao];
  const [edicao, setEdicao] = useState({
    nome: resumo.nome,
    documento: resumo.documento ?? "",
    contatoEmail: resumo.contatoEmail ?? "",
    contatoTelefone: resumo.contatoTelefone ?? "",
  });
  const [nomeDaUnidade, setNomeDaUnidade] = useState("");
  const [limite, setLimite] = useState(resumo.limiteDeUnidades === null ? "" : String(resumo.limiteDeUnidades));
  const [confirmacao, setConfirmacao] = useState("");
  const [mes, setMes] = useState("");

  const concluir = (texto: string) => {
    setAto(undefined);
    setAviso(texto);
    void queryClient.invalidateQueries({ queryKey: CHAVE_DAS_ORGANIZACOES });
  };
  const fechar = () => setAto(undefined);
  const cheia = resumo.limiteDeUnidades !== null && resumo.unidades >= resumo.limiteDeUnidades;
  const limiteNumero = limite.trim() === "" ? null : Number(limite);

  return (
    <>
      <div className="ct-org-cab">
        <span className="ct-org-logo" aria-hidden="true">
          {iniciais(resumo.nome)}
        </span>
        <div>
          <h2>{resumo.nome}</h2>
          <div className="ct-org-sub">
            <ToneBadge tone={situacao.tom}>{situacao.nome}</ToneBadge>
            <span>Cliente desde {data(resumo.criadaEm)}</span>
          </div>
        </div>
        <div className="ct-org-acoes">
          {podeImpersonar ? (
            <Button
              variant="secondary"
              onClick={() => setImpersonando(true)}
              disabled={impersonacao.data === undefined || !impersonacao.data.permitido}
              title={
                impersonacao.data?.permitido === false
                  ? razaoDaImpersonacao[(impersonacao.data.razao ?? "erro") as keyof typeof razaoDaImpersonacao]
                  : "Entrar como uma pessoa desta organização"
              }
            >
              Impersonar
            </Button>
          ) : null}
          {pode("organizacao:editar") ? (
            <Button variant="secondary" onClick={() => setAto("editar")}>
              Editar dados
            </Button>
          ) : null}
          {resumo.situacao === "ativa" && pode("assinatura:suspender") ? (
            <Button variant="secondary" onClick={() => setAto("suspender")}>
              Suspender
            </Button>
          ) : null}
          {resumo.situacao === "suspensa" && pode("assinatura:reativar") ? (
            <Button onClick={() => setAto("reativar")}>Reativar</Button>
          ) : null}
          {!encerrada && pode("organizacao:excluir") ? (
            <Button variant="danger" onClick={() => setAto("encerrar")}>
              Encerrar
            </Button>
          ) : null}
        </div>
      </div>
      {aviso ? (
        <Notice
          tone="info"
          action={
            <Button size="sm" variant="ghost" onClick={() => setAviso(undefined)}>
              Dispensar
            </Button>
          }
        >
          {aviso}
        </Notice>
      ) : null}
      {resumo.situacao === "suspensa" && resumo.suspensaoMotivo ? (
        <Notice tone="warning" title="Acesso suspenso">
          {resumo.suspensaoMotivo}
        </Notice>
      ) : null}
      {encerrada ? (
        <Notice tone="warning" title="Organização encerrada">
          Os dados ficam guardados. Nenhum ato vale mais para ela.
        </Notice>
      ) : null}
      <Tabs defaultValue="resumo">
        <TabList aria-label="Seções da organização">
          <Tab value="resumo">Resumo</Tab>
          <Tab value="unidades">Unidades</Tab>
          <Tab value="usuarios">Usuários</Tab>
          <Tab value="assinatura">Assinatura</Tab>
          <Tab value="plano">Plano</Tab>
          <Tab value="historico">Histórico</Tab>
        </TabList>
        <TabPanel value="resumo">
          <StatGrid label="Números da organização">
            <StatCard
              label="Unidades"
              value={usoDoLimite(resumo.unidades, resumo.limiteDeUnidades)}
              note={
                resumo.limiteProprio === null
                  ? resumo.planoNome === null
                    ? "limite padrão"
                    : "limite do plano"
                  : "limite próprio"
              }
            />
            <StatCard label="Usuários ativos" value={usoDoLimite(resumo.usuarios, resumo.limiteDeUsuarios)} />
            <StatCard
              label="Último acesso"
              value={encerrada ? "—" : haQuanto(resumo.ultimoAcesso)}
              note={dataHora(resumo.ultimoAcesso)}
            />
          </StatGrid>
          <SectionCard title="Dados da organização">
            <dl className="ct-fatos">
              <div>
                <dt>Documento</dt>
                <dd>{resumo.documento ?? "—"}</dd>
              </div>
              <div>
                <dt>E-mail de contato</dt>
                <dd>{resumo.contatoEmail ?? "—"}</dd>
              </div>
              <div>
                <dt>Telefone</dt>
                <dd>{resumo.contatoTelefone ?? "—"}</dd>
              </div>
              <div>
                <dt>Dono</dt>
                <dd>
                  {resumo.donoNome ?? "—"}
                  <br />
                  <span className="ct-sub">{resumo.donoEmail ?? ""}</span>
                </dd>
              </div>
            </dl>
          </SectionCard>
          {pode("exportacao_dados:cliente") && !encerrada ? (
            <SectionCard
              title="Dados arquivados"
              description="O detalhe antigo de um mês pode voltar para o sistema por 30 dias. O pedido roda em segundo plano, o dono é avisado e o ato fica no histórico."
              actions={
                <Button size="sm" variant="secondary" onClick={() => setAto("restaurar")}>
                  Restaurar mês arquivado
                </Button>
              }
            />
          ) : null}
        </TabPanel>
        <TabPanel value="unidades">
          <SectionCard
            title="Unidades"
            description={`${usoDoLimite(resumo.unidades, resumo.limiteDeUnidades)} (${resumo.limiteProprio === null ? (resumo.planoNome === null ? "limite padrão" : "limite do plano") : "limite próprio"})`}
            actions={
              <span className="ct-acoes-linha">
                {pode("unidade_organizacao:definir_limite") && !encerrada ? (
                  <Button size="sm" variant="secondary" onClick={() => setAto("limite")}>
                    Alterar limite
                  </Button>
                ) : null}
                {pode("unidade_organizacao:criar") && !encerrada ? (
                  <Button
                    size="sm"
                    onClick={() => setAto("unidade")}
                    disabled={cheia}
                    title={cheia ? "Limite atingido: aumente o limite primeiro" : undefined}
                  >
                    Criar unidade
                  </Button>
                ) : null}
              </span>
            }
          >
            <LogList label="Unidades da organização">
              {ficha.unidades.map((u) => (
                <LogItem key={u.id} title={u.nome} />
              ))}
            </LogList>
          </SectionCard>
        </TabPanel>
        <TabPanel value="usuarios">
          <UsuariosAba
            organizacao={resumo.id}
            encerrada={encerrada}
            podeGerenciar={pode("usuario_organizacao:gerenciar")}
          />
        </TabPanel>
        <TabPanel value="assinatura">
          <AssinaturaAba organizacao={resumo.id} permissoes={permissoes} />
        </TabPanel>
        <TabPanel value="plano">
          <PlanoAba
            ficha={ficha}
            encerrada={encerrada}
            podeGerenciar={pode("plano:gerenciar")}
            podeVer={pode("cobranca:ver")}
          />
        </TabPanel>
        <TabPanel value="historico">
          <SectionCard title="Histórico da organização" description="Cada linha tem autor, horário e motivo.">
            {ficha.historico.length === 0 ? (
              <p className="ct-sub">Nenhum ato da plataforma ainda.</p>
            ) : (
              <LogList label="Atos da plataforma nesta organização">
                {ficha.historico.map((e) => (
                  <LogItem
                    key={`${e.em}-${e.acao}`}
                    title={nomeDaAcao(e.acao)}
                    detail={[e.por, dataHora(e.em), e.motivo].filter(Boolean).join(" · ")}
                  />
                ))}
              </LogList>
            )}
          </SectionCard>
        </TabPanel>
      </Tabs>

      {impersonando && impersonacao.data ? (
        <ImpersonarSheet
          organizacao={resumo.id}
          nomeDaOrganizacao={resumo.nome}
          situacao={impersonacao.data}
          aoFechar={() => setImpersonando(false)}
        />
      ) : null}
      <AtoSheet
        aberta={ato === "editar"}
        aoFechar={fechar}
        titulo="Editar dados da organização"
        confirmar="Salvar"
        valido={edicao.nome.trim() !== ""}
        campos={
          <>
            <TextField
              label="Nome"
              value={edicao.nome}
              onChange={(e) => setEdicao({ ...edicao, nome: e.target.value })}
            />
            <TextField
              label="Documento"
              value={edicao.documento}
              onChange={(e) => setEdicao({ ...edicao, documento: e.target.value })}
            />
            <TextField
              label="E-mail de contato"
              type="email"
              value={edicao.contatoEmail}
              onChange={(e) => setEdicao({ ...edicao, contatoEmail: e.target.value })}
            />
            <TextField
              label="Telefone"
              value={edicao.contatoTelefone}
              onChange={(e) => setEdicao({ ...edicao, contatoTelefone: e.target.value })}
            />
          </>
        }
        enviar={(motivo) => editar(resumo.id, { ...edicao, motivo })}
        aoConcluir={() => concluir("Dados atualizados.")}
      />
      <AtoSheet
        aberta={ato === "suspender"}
        aoFechar={fechar}
        titulo="Suspender a organização"
        descricao="Pausa reversível: o app recusa todas as pessoas na próxima requisição. Nada é apagado."
        confirmar="Suspender"
        perigo
        enviar={(motivo) => suspender(resumo.id, motivo)}
        aoConcluir={() => concluir("Organização suspensa. O app já a recusa.")}
      />
      <AtoSheet
        aberta={ato === "reativar"}
        aoFechar={fechar}
        titulo="Reativar a organização"
        descricao="O acesso volta por completo."
        confirmar="Reativar"
        motivoObrigatorio={false}
        enviar={(motivo) => reativar(resumo.id, motivo)}
        aoConcluir={() => concluir("Organização reativada.")}
      />
      <AtoSheet
        aberta={ato === "encerrar"}
        aoFechar={fechar}
        titulo="Encerrar a organização"
        descricao="Fim de contrato: a organização fica suspensa e marcada como encerrada, e os dados ficam guardados. Não volta por esta tela."
        confirmar="Encerrar"
        perigo
        valido={confirmacao.trim() === resumo.nome}
        campos={
          <TextField
            label="Digite o nome da organização para confirmar"
            placeholder={resumo.nome}
            value={confirmacao}
            onChange={(e) => setConfirmacao(e.target.value)}
          />
        }
        enviar={(motivo) => encerrar(resumo.id, motivo, confirmacao.trim())}
        aoConcluir={() => concluir("Organização encerrada.")}
      />
      <AtoSheet
        aberta={ato === "unidade"}
        aoFechar={fechar}
        titulo="Criar unidade em nome da organização"
        descricao={`Usa ${usoDoLimite(resumo.unidades + 1, resumo.limiteDeUnidades)} unidades.`}
        confirmar="Criar unidade"
        valido={nomeDaUnidade.trim() !== ""}
        campos={
          <TextField label="Nome da unidade" value={nomeDaUnidade} onChange={(e) => setNomeDaUnidade(e.target.value)} />
        }
        enviar={(motivo) => criarUnidade(resumo.id, nomeDaUnidade.trim(), motivo)}
        aoConcluir={() => {
          setNomeDaUnidade("");
          concluir("Unidade criada.");
        }}
      />
      <AtoSheet
        aberta={ato === "restaurar"}
        aoFechar={fechar}
        titulo="Restaurar mês arquivado"
        confirmar="Pedir restauração"
        valido={/^\d{4}-(0[1-9]|1[0-2])$/.test(mes)}
        campos={
          <TextField
            label="Mês"
            type="month"
            placeholder="AAAA-MM"
            value={mes}
            onChange={(e) => setMes(e.target.value)}
          />
        }
        enviar={(motivo) => pedirRestauracao(resumo.id, mes, motivo)}
        aoConcluir={() => {
          setMes("");
          concluir(
            `Restauração de ${mes.split("-").reverse().join("/")} pedida. Se esse mês já tinha sido pedido ou restaurado, nada muda.`,
          );
        }}
      />
      <AtoSheet
        aberta={ato === "limite"}
        aoFechar={fechar}
        titulo="Alterar o limite de unidades"
        descricao="Deixe em branco para voltar ao limite padrão. Nunca abaixo do que a organização já usa."
        confirmar="Salvar limite"
        valido={limiteNumero === null || (Number.isInteger(limiteNumero) && limiteNumero >= 1)}
        campos={
          <TextField
            label="Limite de unidades"
            type="number"
            min={1}
            value={limite}
            onChange={(e) => setLimite(e.target.value)}
          />
        }
        enviar={(motivo) => definirLimite(resumo.id, limiteNumero, motivo)}
        aoConcluir={() => concluir("Limite de unidades atualizado.")}
      />
    </>
  );
}
