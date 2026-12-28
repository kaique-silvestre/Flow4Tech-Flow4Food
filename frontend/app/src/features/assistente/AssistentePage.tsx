import {
  BottomSheet,
  Button,
  KeyValue,
  Notice,
  SectionCard,
  Skeleton,
  ToneBadge,
  useFaixa,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { AbasDeConfiguracoes, CONFIGURAR_CHAVE, CONFIGURAR_LIMITES, VER_CONSUMO } from "./AbasDeConfiguracoes";
import { AcoesDaIa } from "./AcoesDaIa";
import { ConsumoDoMes } from "./ConsumoDoMes";
import { DadosParaAIa } from "./DadosParaAIa";
import { type Camada, type ChaveDeIa, type Configuracao, chamar, useConfiguracaoDoAssistente } from "./dados";
import { JanelaDaChave } from "./JanelaDaChave";
import { LimitesDeUso } from "./LimitesDeUso";
import { RetencaoDasConversas } from "./RetencaoDasConversas";

/** What is open over the screen: the key window, with or without a new key, or the confirmation of taking the assistant away. */
type Aberta =
  | { tipo: "chave"; camada: Camada; soModelo: boolean }
  | { tipo: "remover"; camada: Camada }
  | { tipo: "sem-ia" };

/**
 * The assistant in the settings, at /gestao/agenda/assistente: how much it was used and how much it may be (F4-0375), and the key of the house (F4-0372): the state in one sentence and one main action; the exception of
 * the unit stays folded until somebody needs it. Each person sees only the parts they have the permission of; without a key there is no use to show nor to limit.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=configuracoes.
 */
export function AssistentePage() {
  const permissoes = usePermissoes();
  const configura = permissoes.pode(CONFIGURAR_CHAVE);
  const limita = permissoes.pode(CONFIGURAR_LIMITES);
  const veConsumo = permissoes.pode(VER_CONSUMO);
  const consulta = useConfiguracaoDoAssistente(configura);
  const unidade = useContextoDaSessao()?.unidade;
  const noCelular = useFaixa() === "celular";
  if (!permissoes.carregado || (configura && consulta.isPending)) {
    return <Skeleton rows={4} label="Carregando o assistente" />;
  }

  if (!configura && !limita && !veConsumo) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  const desligado = consulta.data?.disponivel === false;
  const semChave = consulta.data !== undefined && !consulta.data.daOrganizacao && !consulta.data.daUnidade;
  return (
    <section className="ia" aria-labelledby="assistente-titulo">
      <TituloDaTela
        titleId="assistente-titulo"
        title={unidade && !noCelular ? `${unidade} · Assistente de IA` : "Assistente de IA"}
        subtitle="Tira dúvidas e consulta os dados da casa, com a sua própria conta de IA."
        reservaDeFoco
      />
      <AbasDeConfiguracoes />
      {veConsumo && !desligado ? <ConsumoDoMes ligado={!semChave} /> : null}
      {!configura ? null : consulta.data === undefined ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar o assistente.
        </Notice>
      ) : consulta.data.disponivel ? (
        <Configurado dados={consulta.data} unidade={unidade ?? "esta unidade"} />
      ) : (
        <Notice tone="info" title="Ainda não disponível">
          O assistente não foi preparado neste servidor. Fale com o suporte da Flow4Tech.
        </Notice>
      )}
      {limita && !desligado && !semChave ? <LimitesDeUso veConsumo={veConsumo} /> : null}
      {configura && consulta.data?.disponivel ? <RetencaoDasConversas /> : null}
    </section>
  );
}

function Configurado({ dados, unidade }: { dados: Configuracao; unidade: string }) {
  const queryClient = useQueryClient();
  const [aberta, setAberta] = useState<Aberta | null>(null);
  const { daOrganizacao: casa, daUnidade: propria, unidadeSemIa } = dados;
  const nomeDo = (chave: ChaveDeIa) => dados.provedores.find((p) => p.id === chave.provedor)?.nome ?? chave.provedor;
  const diferente = propria !== null || unidadeSemIa;
  const fechar = (mudou: boolean) => {
    setAberta(null);
    if (mudou) {
      void queryClient.invalidateQueries({ queryKey: ["assistente"] });
    }
  };
  const acoes = (camada: Camada, chave: ChaveDeIa) => (
    <>
      {chave.aceitarDeNovo ? (
        <Notice
          tone="warning"
          action={
            <Button variant="secondary" onClick={() => setAberta({ tipo: "chave", camada, soModelo: true })}>
              Ler e aceitar
            </Button>
          }
        >
          O aviso sobre os dados enviados mudou.
        </Notice>
      ) : null}
      <KeyValue
        items={[
          { label: "Provedor", value: nomeDo(chave) },
          { label: "Modelo", value: chave.modeloNome },
          { label: "Chave", value: `termina em ${chave.final}` },
        ]}
      />
      <div className="ia-acoes">
        <Button variant="secondary" size="sm" onClick={() => setAberta({ tipo: "chave", camada, soModelo: true })}>
          Trocar modelo
        </Button>
        <Button variant="secondary" size="sm" onClick={() => setAberta({ tipo: "chave", camada, soModelo: false })}>
          Trocar chave
        </Button>
        <Button variant="ghost" size="sm" onClick={() => setAberta({ tipo: "remover", camada })}>
          {camada === "unidade" ? "Voltar a usar a da casa" : "Remover"}
        </Button>
      </div>
    </>
  );

  return (
    <>
      <SectionCard
        title="Chave da casa"
        description={
          casa
            ? "Vale para todas as unidades."
            : "O assistente está desligado. Para ligar, use a chave da sua conta de IA."
        }
        actions={
          casa ? (
            <ToneBadge tone="success">Ligado</ToneBadge>
          ) : (
            <Button size="sm" onClick={() => setAberta({ tipo: "chave", camada: "organizacao", soModelo: false })}>
              Cadastrar chave
            </Button>
          )
        }
      >
        {casa ? acoes("organizacao", casa) : null}
      </SectionCard>
      <details className="ia-unidade" open={diferente || undefined}>
        <summary>{`Só em ${unidade}`}</summary>
        <SectionCard
          title={propria ? "Chave própria" : unidadeSemIa ? "Sem IA" : "Usa a chave da casa"}
          description={
            propria
              ? "O gasto daqui vai para outra conta."
              : unidadeSemIa
                ? "Ninguém usa o assistente nesta unidade."
                : "Se quiser, separe o gasto desta unidade ou deixe ela sem o assistente."
          }
        >
          {propria ? (
            acoes("unidade", propria)
          ) : (
            <div className="ia-acoes">
              {unidadeSemIa ? (
                <Button variant="secondary" size="sm" onClick={() => setAberta({ tipo: "remover", camada: "unidade" })}>
                  Voltar a usar a da casa
                </Button>
              ) : null}
              <Button
                variant="secondary"
                size="sm"
                onClick={() => setAberta({ tipo: "chave", camada: "unidade", soModelo: false })}
              >
                Usar outra chave aqui
              </Button>
              {unidadeSemIa ? null : (
                <Button variant="ghost" size="sm" onClick={() => setAberta({ tipo: "sem-ia" })}>
                  Deixar sem IA
                </Button>
              )}
            </div>
          )}
        </SectionCard>
      </details>
      <DadosParaAIa />
      <AcoesDaIa />
      {aberta?.tipo === "chave" ? (
        <JanelaDaChave
          dados={dados}
          camada={aberta.camada}
          soModelo={aberta.soModelo}
          unidade={unidade}
          onFechar={fechar}
        />
      ) : null}
      {aberta?.tipo === "remover" ? (
        <Confirmar
          {...(aberta.camada === "organizacao"
            ? {
                titulo: "Remover a chave da casa?",
                texto: "O assistente para em todas as unidades que usam esta chave. Para voltar, cole a chave de novo.",
                acao: "Remover",
              }
            : {
                titulo: "Voltar a usar a chave da casa?",
                texto: propria
                  ? `A chave própria de ${unidade} é apagada.`
                  : `O assistente volta a funcionar em ${unidade} quando a casa tiver uma chave.`,
                acao: "Voltar a usar",
              })}
          pedido={() => api.DELETE("/assistente/chave", { params: { query: { camada: aberta.camada } } })}
          onFechar={fechar}
        />
      ) : null}
      {aberta?.tipo === "sem-ia" ? (
        <Confirmar
          titulo={`Deixar ${unidade} sem IA?`}
          texto="Ninguém usa o assistente nesta unidade. As outras continuam como estão."
          acao="Deixar sem IA"
          pedido={() => api.PUT("/assistente/unidade/sem-ia")}
          onFechar={fechar}
        />
      ) : null}
    </>
  );
}

function Confirmar({
  titulo,
  texto,
  acao,
  pedido,
  onFechar,
}: {
  titulo: string;
  texto: string;
  acao: string;
  pedido: () => Promise<{ error?: unknown; response: Response }>;
  onFechar: (mudou: boolean) => void;
}) {
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);

  async function confirmar() {
    setEnviando(true);
    const { erro } = await chamar(pedido, "");
    setEnviando(false);
    setFalha(erro);
    if (erro === null) {
      onFechar(true);
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar(false)}
      title={titulo}
      description={texto}
      dialogo
      error={falha ?? undefined}
      footer={
        <>
          <Button variant="secondary" onClick={() => onFechar(false)} disabled={enviando}>
            Cancelar
          </Button>
          <Button onClick={() => void confirmar()} loading={enviando}>
            {acao}
          </Button>
        </>
      }
    />
  );
}
