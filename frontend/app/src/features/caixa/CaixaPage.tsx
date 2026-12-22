import { Button, EmptyState, Notice, Skeleton, Tab, TabList, TabPanel, Tabs } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useNavigate, useSearch } from "@tanstack/react-router";
import { useEffect, useRef, useState } from "react";
import { EstornoDoCaixa } from "../comandas/EstornoAtalho";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { AbrirCaixaSheet } from "./AbrirCaixaSheet";
import { Aprovacoes } from "./Aprovacoes";
import { ComandasEsperando } from "./ComandasEsperando";
import "./caixa.css";
import { type Decisao, DecisaoSheet } from "./DecisaoSheet";
import { DetalheDoTurnoSheet } from "./DetalheDoTurnoSheet";
import { useLeituraDoCaixa, useMovimentos, usePendentes } from "./dados";
import { FecharCaixaSheet } from "./FecharCaixaSheet";
import { FormasDePagamento } from "./FormasDePagamento";
import { Indicadores } from "./Indicadores";
import type { TipoDeMovimento } from "./logica";
import { MovimentoSheet } from "./MovimentoSheet";
import { Movimentos } from "./Movimentos";
import { Turnos } from "./Turnos";

/** Opening or closing the shift takes away the button that did it: when the focus is left nowhere, it goes to the title. */
function useFocoNoTitulo(estado: string | undefined) {
  const anterior = useRef(estado);
  useEffect(() => {
    if (anterior.current !== undefined && anterior.current !== estado && document.activeElement === document.body) {
      document.querySelector<HTMLElement>("[data-foco-reserva]")?.focus();
    }

    anterior.current = estado;
  }, [estado]);
}

export function CaixaPage() {
  const queryClient = useQueryClient();
  const permissoes = usePermissoes();
  const unidade = useContextoDaSessao()?.unidade;
  const [abrindo, setAbrindo] = useState(false);
  const [fechando, setFechando] = useState(false);
  const [movimento, setMovimento] = useState<TipoDeMovimento | null>(null);
  const [estornando, setEstornando] = useState(false);
  const [aviso, setAviso] = useState<string | null>(null);
  const [vendo, setVendo] = useState<string | null>(null);
  const [decisao, setDecisao] = useState<Decisao | null>(null);
  const { aba: abaDaUrl } = useSearch({ strict: false });
  const navigate = useNavigate();

  const leitura = useLeituraDoCaixa();
  const aberto = leitura.data?.tipo === "turno";
  const movimentos = useMovimentos(aberto);
  // Managers see the differences waiting for a decision whatever the state of their own shift.
  const verTodos = permissoes.pode("caixa:ver-todos");
  const pendentes = usePendentes(verTodos);
  useFocoNoTitulo(leitura.data?.tipo);
  // The windows belong to one state of the register: when it changes under them (opened or closed elsewhere), none comes back later.
  useEffect(() => {
    if (aberto) {
      setAbrindo(false);
    } else {
      setMovimento(null);
      setFechando(false);
      setEstornando(false);
    }
  }, [aberto]);
  const atualizar = () => queryClient.invalidateQueries({ queryKey: ["caixa"] });

  if (leitura.isPending || !permissoes.carregado) {
    return <Skeleton rows={3} label="Carregando o caixa" />;
  }

  if (leitura.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void leitura.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar o caixa.
      </Notice>
    );
  }

  if (leitura.data.tipo === "semPermissao") {
    return <Notice tone="info">Você não tem permissão para ver o caixa.</Notice>;
  }

  const resumo = leitura.data.tipo === "turno" ? leitura.data.resumo : null;
  const esperando = verTodos ? (pendentes.data?.length ?? 0) : 0;
  const veComandas = permissoes.pode("comanda:ver");
  // The refund has a limit; /sessao/permissoes lists it for whoever holds any rule of it (each refund is still decided by the server with its value).
  const podeEstornar = permissoes.pode("pagamento:estornar") && veComandas;
  // The tab lives in the address; one the caller may not see falls back to the first.
  const aba = abaDaUrl === "turnos" || (abaDaUrl === "aprovacoes" && verTodos) ? abaDaUrl : "agora";
  const irPara = (nova: string) =>
    void navigate({
      to: "/salao/caixa",
      search: nova === "turnos" || nova === "aprovacoes" ? { aba: nova } : {},
      replace: true,
    });
  const subtitulo =
    aba === "turnos"
      ? `Histórico de turnos, movimentos e diferenças.${verTodos ? "" : " Você vê só os seus turnos."}`
      : aba === "aprovacoes"
        ? "Fechamentos com diferença acima da tolerância esperam aqui."
        : "Recebimentos do turno, sangria e fechamento.";
  return (
    <section className="caixa" aria-labelledby="caixa-titulo">
      <TituloDaTela
        titleId="caixa-titulo"
        title="Caixa"
        reservaDeFoco
        subtitle={`${subtitulo}${unidade ? ` ${unidade}.` : ""}`}
        actions={
          resumo && aba === "agora" ? (
            <>
              <Button variant="secondary" className="caixa-acao" onClick={() => setMovimento("suprimento")}>
                Suprimento
              </Button>
              <Button variant="secondary" className="caixa-acao" onClick={() => setMovimento("sangria")}>
                Sangria
              </Button>
              {permissoes.pode("caixa:fechar") ? (
                <Button className="caixa-acao" onClick={() => setFechando(true)}>
                  Fechar caixa
                </Button>
              ) : null}
            </>
          ) : undefined
        }
      />
      {aviso && resumo ? (
        <Notice
          tone="info"
          action={
            <Button variant="secondary" onClick={() => setAviso(null)}>
              Ok
            </Button>
          }
        >
          {aviso}
        </Notice>
      ) : null}
      <Tabs value={aba} onValueChange={irPara}>
        <TabList aria-label="Seções do caixa">
          <Tab value="agora">Agora</Tab>
          <Tab value="turnos">Turnos</Tab>
          {verTodos ? (
            <Tab value="aprovacoes">
              Aprovações{esperando > 0 ? <span className="caixa-selo f4-num">{` ${esperando}`}</span> : null}
            </Tab>
          ) : null}
        </TabList>
        <TabPanel value="agora" className="caixa-painel">
          {esperando > 0 ? (
            // No sum of the differences: the list brings only the cash one, and a method may be what is out.
            <Notice
              tone="warning"
              action={
                <Button
                  variant="secondary"
                  onClick={() => {
                    irPara("aprovacoes");
                    // The button goes away with its tab: the title takes the focus.
                    document.querySelector<HTMLElement>("[data-foco-reserva]")?.focus();
                  }}
                >
                  Ver aprovações
                </Button>
              }
            >
              <b>
                {esperando === 1
                  ? "1 fechamento com diferença aguarda aprovação"
                  : `${esperando} fechamentos com diferença aguardam aprovação`}
              </b>
            </Notice>
          ) : null}
          {resumo ? (
            <>
              <Indicadores resumo={resumo} />
              <div className="caixa-duas" data-lateral={veComandas || undefined}>
                <div className="caixa-coluna">
                  <FormasDePagamento resumo={resumo} />
                  <Movimentos consulta={movimentos} onEstornar={podeEstornar ? () => setEstornando(true) : undefined} />
                </div>
                {veComandas ? <ComandasEsperando /> : null}
              </div>
            </>
          ) : (
            <div className="caixa-fechado">
              <EmptyState
                plain
                title="Você não tem caixa aberto"
                action={
                  permissoes.pode("caixa:abrir") ? (
                    <Button onClick={() => setAbrindo(true)}>Abrir caixa</Button>
                  ) : undefined
                }
              >
                Caixa fechado. Abra o caixa para receber.
              </EmptyState>
            </div>
          )}
        </TabPanel>
        <TabPanel value="turnos" className="caixa-painel">
          <Turnos onVer={setVendo} />
        </TabPanel>
        {verTodos ? (
          <TabPanel value="aprovacoes" className="caixa-painel">
            <Aprovacoes consulta={pendentes} onVer={setVendo} onDecidir={setDecisao} />
          </TabPanel>
        ) : null}
      </Tabs>
      {vendo ? (
        <DetalheDoTurnoSheet
          id={vendo}
          onClose={() => setVendo(null)}
          onDecidir={
            verTodos
              ? (nova) => {
                  setVendo(null);
                  setDecisao(nova);
                }
              : undefined
          }
        />
      ) : null}
      {decisao ? <DecisaoSheet {...decisao} onClose={() => setDecisao(null)} /> : null}

      {resumo ? (
        <>
          <MovimentoSheet
            tipo={movimento ?? "suprimento"}
            open={movimento !== null}
            onOpenChange={(aberta) => {
              if (!aberta) {
                setMovimento(null);
              }
            }}
            onAtualizar={atualizar}
            onFeito={(mensagem) => {
              setMovimento(null);
              setAviso(mensagem);
            }}
          />
          {estornando ? (
            <EstornoDoCaixa
              onFechar={() => setEstornando(false)}
              onEstornado={(texto) => {
                setEstornando(false);
                setAviso(texto);
              }}
            />
          ) : null}
          <FecharCaixaSheet
            resumo={resumo}
            open={fechando}
            onClose={() => {
              setFechando(false);
              void atualizar();
            }}
          />
        </>
      ) : (
        <AbrirCaixaSheet open={abrindo} onOpenChange={setAbrindo} onAtualizar={atualizar} />
      )}
    </section>
  );
}
