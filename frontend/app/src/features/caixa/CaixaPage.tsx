import { Button, EmptyState, Notice, Skeleton } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { EstornoDoCaixa } from "../comandas/EstornoAtalho";
import { TituloDaTela } from "../pagina/titulo";
import { useContextoDaSessao } from "../sessao/contexto";
import { usePermissoes } from "../sessao/permissoes";
import { AbrirCaixaSheet } from "./AbrirCaixaSheet";
import { ComandasEsperando } from "./ComandasEsperando";
import "./caixa.css";
import { useLeituraDoCaixa, useMovimentos, usePendentes } from "./dados";
import { FecharCaixaSheet } from "./FecharCaixaSheet";
import { FormasDePagamento } from "./FormasDePagamento";
import { Indicadores } from "./Indicadores";
import type { TipoDeMovimento } from "./logica";
import { MovimentoSheet } from "./MovimentoSheet";
import { Movimentos } from "./Movimentos";
import { Pendentes } from "./Pendentes";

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
  const secaoDasPendencias = useRef<HTMLDivElement>(null);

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
  // The refund has a limit, so /sessao/permissoes does not say who may do it: seeing payments opens the window and the server decides.
  const podeEstornar = permissoes.pode("pagamento:ver") && veComandas;
  return (
    <section className="caixa" aria-labelledby="caixa-titulo">
      <TituloDaTela
        titleId="caixa-titulo"
        title="Caixa"
        reservaDeFoco
        subtitle={`Recebimentos do turno, sangria e fechamento.${unidade ? ` ${unidade}.` : ""}`}
        actions={
          resumo ? (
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
      {esperando > 0 ? (
        // No sum of the differences: the list brings only the cash one, and a method may be what is out.
        <Notice
          tone="warning"
          action={
            <Button
              variant="secondary"
              onClick={() => {
                secaoDasPendencias.current?.scrollIntoView?.({ block: "start" });
                secaoDasPendencias.current?.focus({ preventScroll: true });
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
              permissoes.pode("caixa:abrir") ? <Button onClick={() => setAbrindo(true)}>Abrir caixa</Button> : undefined
            }
          >
            Caixa fechado. Abra o caixa para receber.
          </EmptyState>
        </div>
      )}
      {verTodos ? (
        <div ref={secaoDasPendencias} tabIndex={-1} className="caixa-pendencias">
          <Pendentes consulta={pendentes} />
        </div>
      ) : null}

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
