import { Button, EmptyState, Notice, RadioCard, SectionCard, Skeleton, ToneBadge } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useState } from "react";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { AlertaDeImpressao } from "./AlertaDeImpressao";
import { CONFIGURAR_PRACAS, GERENCIAR_IMPRESSORAS, type Impressora, useImpressao } from "./dados";
import {
  type EstacaoGuardada,
  type EstadoDaEstacao,
  guardarEstacao,
  lerEstacao,
  type PapelImpresso,
  useEstacao,
} from "./estacao";
import { VER_FILA } from "./fila";
import { imprimirPapel, papelDeTeste } from "./imprimir";
import "./cozinha.css";

const ESTADOS: Record<EstadoDaEstacao, { tom: "success" | "warning" | "alert"; titulo: string; texto: string }> = {
  conectando: { tom: "warning", titulo: "Conectando", texto: "Um instante." },
  pronta: {
    tom: "success",
    titulo: "Pronta para imprimir",
    texto: "Cada pedido novo sai sozinho. Deixe esta tela aberta.",
  },
  reconectando: {
    tom: "warning",
    titulo: "Sem conexão",
    texto: "Tentando de novo. O que chegar enquanto isso sai quando a conexão voltar, sem repetir.",
  },
  "impressora-desligada": {
    tom: "alert",
    titulo: "Impressora desligada no sistema",
    texto: "Escolha outra, ou peça ao gerente para ligar esta em Praças e preparo.",
  },
  "sem-permissao": { tom: "alert", titulo: "Sem acesso", texto: SEM_PERMISSAO },
  "outra-aba": {
    tom: "warning",
    titulo: "Aberta em outra aba",
    texto: "Este aparelho já imprime por outra aba. Se ela fechar, esta assume.",
  },
};

/**
 * The printing station at /gestao/cozinha/estacao: a device left open beside the printer. It prints through the browser, so with the browser's own silent printing on, nobody touches it.
 */
export function EstacaoPage() {
  const permissoes = usePermissoes();
  if (!permissoes.carregado) {
    return <Skeleton rows={6} label="Carregando a estação de impressão" />;
  }

  return permissoes.pode(VER_FILA) ? (
    <Estacao podeConfigurar={permissoes.pode(CONFIGURAR_PRACAS) || permissoes.pode(GERENCIAR_IMPRESSORAS)} />
  ) : (
    <Notice tone="info">{SEM_PERMISSAO}</Notice>
  );
}

function Estacao({ podeConfigurar }: { podeConfigurar: boolean }) {
  const consulta = useImpressao();
  const [estacao, setEstacao] = useState(lerEstacao);
  const mudar = (mudanca: Partial<EstacaoGuardada>) => {
    const nova = { ...estacao, ...mudanca };
    guardarEstacao(nova);
    setEstacao(nova);
  };
  const { estado, impressos } = useEstacao(estacao.id, estacao.impressoraId, estacao.ligada);
  const impressoras = consulta.data?.impressoras ?? [];
  const escolhida = impressoras.find((i) => i.id === estacao.impressoraId);
  const configurar = podeConfigurar ? (
    <Link to="/gestao/cozinha-e-bar" className="f4-btn" data-variant="secondary" data-size="sm">
      Ir para Praças e preparo
    </Link>
  ) : undefined;

  return (
    <section className="coz" aria-labelledby="estacao-titulo">
      <TituloDaTela
        titleId="estacao-titulo"
        title="Estação de impressão"
        subtitle="Deixe aberta no aparelho ligado à impressora da cozinha ou do bar."
      />
      {consulta.data?.modo === "nao" ? (
        <Notice tone="info" title="A impressão está desligada nesta unidade" action={configurar}>
          Ligue em Praças e preparo, na opção Imprimir pedido na praça.
        </Notice>
      ) : null}
      <AlertaDeImpressao />
      {estacao.ligada && estacao.impressoraId ? (
        <Ligada
          estado={estado}
          impressora={escolhida}
          impressos={impressos}
          manual={consulta.data?.modo === "manual"}
          onParar={() => mudar({ ligada: false })}
        />
      ) : consulta.isPending ? (
        <Skeleton rows={3} label="Carregando as impressoras" />
      ) : consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as impressoras.
        </Notice>
      ) : impressoras.length === 0 ? (
        <EmptyState title="Nenhuma impressora ligada" action={configurar}>
          Cadastre a impressora em Praças e preparo e volte aqui.
        </EmptyState>
      ) : (
        <SectionCard title="Qual impressora está ligada a este aparelho?">
          <fieldset className="coz-grupo">
            <legend className="f4-visually-hidden">Impressora</legend>
            {impressoras.map((i) => (
              <RadioCard
                key={i.id}
                name="impressora"
                label={i.nome}
                description={`Papel de ${i.largura} mm${i.conectada ? " · já aberta em um aparelho" : ""}`}
                checked={escolhida?.id === i.id}
                onChange={() => mudar({ impressoraId: i.id })}
              />
            ))}
          </fieldset>
          <div className="coz-acoes">
            <Button disabled={!escolhida} onClick={() => mudar({ ligada: true })}>
              Começar a imprimir
            </Button>
            <Teste impressora={escolhida} />
          </div>
          <p className="coz-dica">
            Antes, deixe esta impressora como a padrão do aparelho. Para sair sem a janela de impressão, abra o Chrome
            no modo de impressão direta.
          </p>
        </SectionCard>
      )}
    </section>
  );
}

function Teste({ impressora }: { impressora: Impressora | undefined }) {
  const [indo, setIndo] = useState(false);
  return (
    <Button
      variant="secondary"
      disabled={!impressora}
      loading={indo}
      onClick={() => {
        if (impressora) {
          setIndo(true);
          void imprimirPapel(papelDeTeste(Number(impressora.largura), impressora.nome, new Date())).finally(() =>
            setIndo(false),
          );
        }
      }}
    >
      Imprimir um teste
    </Button>
  );
}

function Ligada({
  estado,
  impressora,
  impressos,
  manual,
  onParar,
}: {
  estado: EstadoDaEstacao;
  impressora: Impressora | undefined;
  impressos: readonly PapelImpresso[];
  manual: boolean;
  onParar: () => void;
}) {
  const { tom, titulo, texto } = ESTADOS[estado];
  const [ultimo, ...anteriores] = impressos;
  return (
    <div className="coz-estacao">
      <SectionCard
        title={impressora?.nome ?? "Impressora"}
        description={impressora ? `Papel de ${impressora.largura} mm` : undefined}
        actions={
          <Button variant="secondary" size="sm" onClick={onParar}>
            Parar
          </Button>
        }
      >
        <div role="status">
          <ToneBadge tone={tom}>{titulo}</ToneBadge>
          <p>{estado === "pronta" && manual ? "Sai o que for pedido para imprimir. Deixe esta tela aberta." : texto}</p>
        </div>
        <div className="coz-acoes">
          <Teste impressora={impressora} />
        </div>
      </SectionCard>
      <SectionCard title="Último papel">
        {ultimo ? (
          <>
            <Cupom impresso={ultimo} />
            {anteriores.length > 0 ? (
              <p className="coz-dica">
                {`Antes deste: ${anteriores.map((i) => `${resumo(i)} às ${hora(i.as)}`).join(", ")}.`}
              </p>
            ) : null}
          </>
        ) : (
          <EmptyState title="Nenhum papel ainda" plain>
            Os pedidos impressos nesta tela aparecem aqui.
          </EmptyState>
        )}
      </SectionCard>
    </div>
  );
}

const hora = (as: Date) => new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" }).format(as);
const resumo = ({ papel }: PapelImpresso) =>
  (papel.linhas.find((l) => l.texto.startsWith("Comanda "))?.texto ?? "papel").toLowerCase();

/** The paper as it left, drawn like the slip in the hand of the cook. */
function Cupom({ impresso }: { impresso: PapelImpresso }) {
  return (
    <figure className="coz-cupom" data-largura={impresso.papel.largura}>
      <figcaption>{`Impresso às ${hora(impresso.as)}`}</figcaption>
      <div className="coz-cupom-papel">
        {impresso.papel.linhas.map((l, i) =>
          /^-+$/.test(l.texto) ? (
            // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a paper already printed never change.
            <hr key={i} />
          ) : (
            // biome-ignore lint/suspicious/noArrayIndexKey: the lines of a paper already printed never change.
            <p key={i} data-grande={l.grande || undefined}>
              {l.texto}
            </p>
          ),
        )}
      </div>
    </figure>
  );
}
