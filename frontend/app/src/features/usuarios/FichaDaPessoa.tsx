import {
  Avatar,
  BottomSheet,
  Button,
  Checkbox,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  SheetBody,
  Tab,
  TabList,
  TabPanel,
  Tabs,
} from "@flow4tech/design-system";
import { useState } from "react";
import {
  Confirmacao,
  DeslogarDeTudo,
  OndeEntrou,
  type Pedido,
  PermissoesExtras,
  RedefinirAcesso,
  useSessoes,
} from "./AcessoDaPessoa";
import {
  acoesPermitidas,
  nomesDasUnidades,
  nomesDosPerfis,
  type Perfil,
  type Pessoa,
  perfilInativo,
  textoDeAcoes,
  ultimoAcesso,
} from "./logica";

export interface PropsDaFicha {
  /** `null` is closed. */
  pessoa: Pessoa | null;
  perfis: readonly Perfil[];
  unidades: ReadonlyMap<string, string>;
  /** The person is the one signed in: nothing to change here. */
  propria: boolean;
  celular: boolean;
  /** What the signed-in person may do here: absent, not disabled, when they may not. */
  podeAtribuir: boolean;
  podeRedefinir: boolean;
  /** The server lets only an owner see and end other people's sessions. */
  veSessoes: boolean;
  /** The profile whose change is in flight. */
  emCurso: string | null;
  erro: string | null;
  onAlternar: (pessoa: Pessoa, perfil: Perfil) => void;
  onFechar: () => void;
}

/** Who the person is, in one line under the name. */
function identificacao(pessoa: Pessoa, perfis: readonly Perfil[]): string {
  const dela = nomesDosPerfis(pessoa, perfis).join(", ");
  return [
    dela || (pessoa.dono ? "Dono" : "Sem perfil"),
    pessoa.usuario ? `usuário ${pessoa.usuario}` : "conta com e-mail",
    pessoa.ativa ? "Ativa" : "Inativa",
  ].join(" · ");
}

/** Where the person works, read only: no route changes it. Nothing is said when none of the names could be read. */
function OndeAtua({ pessoa, unidades }: { pessoa: Pessoa; unidades: ReadonlyMap<string, string> }) {
  const nomes = nomesDasUnidades(pessoa, unidades);
  const semNome = pessoa.unidadeIds.length - nomes.length;
  if (nomes.length === 0 && semNome > 0) {
    return null;
  }

  return (
    <SectionCard title="Onde pode atuar">
      <LogList label="Unidades">
        {nomes.length === 0 ? <LogItem title="Sem unidade" /> : null}
        {nomes.map((nome) => (
          <LogItem key={nome} title={nome} />
        ))}
        {semNome > 0 ? (
          <LogItem title={`E mais ${semNome} ${semNome === 1 ? "unidade" : "unidades"} fora do seu acesso`} />
        ) : null}
      </LogList>
    </SectionCard>
  );
}

/** When and from what device the person last signed in. Said in words even when there is nothing to show. */
function UltimoAcesso({ pessoa }: { pessoa: Pessoa }) {
  const a = ultimoAcesso(pessoa);
  return (
    <SectionCard title="Último acesso">
      <LogList label="Último acesso">
        <LogItem
          title={a.quando}
          detail={pessoa.ultimoAcessoEm ? "Quando entrou pela última vez" : "Ainda não houve entrada"}
        />
        {a.aparelho ? <LogItem title={a.aparelho} detail="Aparelho" /> : null}
        {a.ip ? <LogItem title={a.ip} detail="Endereço de rede" /> : null}
      </LogList>
    </SectionCard>
  );
}

/** The record of one person (prototype "ficha do usuario"): reset and sign out on top, then access and sessions. */
export function FichaDaPessoa(props: PropsDaFicha) {
  const { pessoa, perfis, celular, emCurso, erro, onFechar } = props;
  return (
    <BottomSheet
      open={pessoa !== null}
      onOpenChange={(open) => {
        if (!open) {
          onFechar();
        }
      }}
      size="ficha"
      title={pessoa?.nome ?? "Pessoa"}
      description={pessoa ? identificacao(pessoa, perfis) : undefined}
      headerStart={pessoa ? <Avatar name={pessoa.nome} size="lg" /> : undefined}
      closeButton={!celular}
      loading={emCurso !== null}
      footer={celular ? <Button onClick={onFechar}>Pronto</Button> : undefined}
    >
      {pessoa ? <Conteudo key={pessoa.id} {...props} pessoa={pessoa} /> : null}
    </BottomSheet>
  );
}

type PropsDoConteudo = PropsDaFicha & { pessoa: Pessoa };

function Conteudo(props: PropsDoConteudo) {
  const { pessoa, propria, podeRedefinir, veSessoes } = props;
  const [pedido, setPedido] = useState<Pedido | null>(null);
  const sessoes = useSessoes(pessoa.id, veSessoes);
  // The route only resets an active operational account, never one's own.
  const redefine = podeRedefinir && !propria && pessoa.ativa && pessoa.usuario !== null;
  const acesso = <Acesso {...props} perguntar={setPedido} />;
  return (
    <>
      {redefine || veSessoes ? (
        <div className="pessoa-acoes">
          {redefine ? <RedefinirAcesso pessoa={pessoa} perguntar={setPedido} /> : null}
          {veSessoes ? <DeslogarDeTudo pessoa={pessoa} sessoes={sessoes} perguntar={setPedido} /> : null}
        </div>
      ) : null}
      {veSessoes ? (
        <Tabs defaultValue="acesso" className="f4-sheet-tabs">
          <TabList aria-label="Ficha">
            <Tab value="acesso">Acesso</Tab>
            <Tab value="sessoes">{`Onde entrou${sessoes.data ? ` ${sessoes.data.length}` : ""}`}</Tab>
          </TabList>
          <SheetBody>
            <TabPanel value="acesso">{acesso}</TabPanel>
            <TabPanel value="sessoes">
              <OndeEntrou sessoes={sessoes} perguntar={setPedido} />
            </TabPanel>
          </SheetBody>
        </Tabs>
      ) : (
        <SheetBody>{acesso}</SheetBody>
      )}
      <Confirmacao pedido={pedido} onFechar={() => setPedido(null)} />
    </>
  );
}

/** The profiles, each saved as it is ticked, the units and the extra permissions. */
function Acesso(props: PropsDoConteudo & { perguntar: (p: Pedido) => void }) {
  const { pessoa, perfis, unidades, propria, podeAtribuir, emCurso, erro, onAlternar, perguntar } = props;
  return (
    <div className="pessoa-ficha">
      {!podeAtribuir ? null : propria ? (
        <Notice tone="info">Você não pode mudar o seu próprio perfil. Peça a outra pessoa com acesso.</Notice>
      ) : perfis.length === 0 ? (
        <Notice tone="info">Não há perfis ainda. Crie os perfis modelo na lista.</Notice>
      ) : (
        <SectionCard title="Perfil" description="Escolha os perfis desta pessoa. Ela entra de novo para valer.">
          <div className="f4-options" role="group" aria-label="Perfis">
            {perfis.map((perfil) => {
              const tem = pessoa.perfilIds.includes(perfil.id);
              // An inactive profile cannot be handed out (the server refuses it); one the person already holds can still be taken away.
              const fechado = perfilInativo(perfil) && !tem;
              return (
                <Checkbox
                  key={perfil.id}
                  label={perfilInativo(perfil) ? `${perfil.nome} (inativo)` : perfil.nome}
                  description={
                    emCurso === perfil.id
                      ? "Salvando…"
                      : fechado
                        ? "Perfil inativo: ative em Perfis e permissões para dar a alguém."
                        : textoDeAcoes(acoesPermitidas(perfil))
                  }
                  checked={tem}
                  // Held while a change is in flight, without `disabled`: a disabled box would drop the keyboard focus.
                  aria-disabled={emCurso !== null || fechado || undefined}
                  aria-busy={emCurso === perfil.id || undefined}
                  onChange={() => {
                    if (emCurso === null && !fechado) {
                      onAlternar(pessoa, perfil);
                    }
                  }}
                />
              );
            })}
          </div>
          {erro ? (
            <p role="alert" className="f4-field-error">
              {erro}
            </p>
          ) : null}
        </SectionCard>
      )}
      <UltimoAcesso pessoa={pessoa} />
      <OndeAtua pessoa={pessoa} unidades={unidades} />
      {podeAtribuir && !propria ? <PermissoesExtras pessoa={pessoa} unidades={unidades} perguntar={perguntar} /> : null}
    </div>
  );
}
