import { Button, type EscolhaDoMenu, Icon, menuRecolhido, PageHeader, useFaixa } from "@flow4tech/design-system";
import { Outlet, useNavigate, useRouterState } from "@tanstack/react-router";
import { lazy, type ReactNode, Suspense, useEffect, useState } from "react";
import { Sino } from "./features/avisos/Sino";
import { useAgora } from "./features/comandas/agora";
import { AlternarMenuContext } from "./features/comandas/atalhos";
import { useComandas } from "./features/comandas/consultas";
import { estadoDaComanda } from "./features/comandas/lista";
import { CozinhaAoVivo, usePedidosNaCozinha } from "./features/cozinha/resumo";
import { BarraDeFila } from "./features/fila/BarraDeFila";
import { useMapaDeMesas } from "./features/mesas/consultas";
import { semMesas } from "./features/mesas/tipos";
import { AlvoDoTituloContext, useAlvoDoTitulo } from "./features/pagina/titulo";
import { useEstadoDaAssinatura } from "./features/sessao/assinatura";
import { useContextoDaSessao } from "./features/sessao/contexto";
import { useFuncionalidades } from "./features/sessao/funcionalidades";
import { usePermissoes } from "./features/sessao/permissoes";
import { useSessao } from "./features/sessao/sessao";
import { Assistente } from "./shell/Assistente";
import { AvisoDeAssinatura, TelaDaAssinatura } from "./shell/AvisoDeAssinatura";
import { AvisoDeComunicado } from "./shell/AvisoDeComunicado";
import { abasVisiveis, salaoTabs, type TabItem } from "./shell/abas";
import { BuscaGlobal } from "./shell/busca";
import { Organizacao, Usuario } from "./shell/Identidade";
import { BarraDeAbas, type Contagem, MenuLateral } from "./shell/Navegacao";
import { BotaoDeTema, CaixaDoCabecalho, Hoje, Migalhas } from "./shell/Topo";
import { TrocaDeUnidade, useUnidades } from "./shell/unidade";

// Only who receives the warnings downloads it.
const AvisosDeEstoque = lazy(() => import("./features/estoque/AvisosDeEstoque"));

const CHAVE_DO_MENU = "f4t-menu";

function escolhaSalvaDoMenu(): EscolhaDoMenu {
  try {
    const valor = window.localStorage.getItem(CHAVE_DO_MENU);
    return valor === "trilho" || valor === "completo" ? valor : null;
  } catch {
    return null;
  }
}

/** The person's own choice of rail or full menu, per device and never sent to the server; it beats the automatic one of the band. */
function useEscolhaDoMenu() {
  const [escolha, definir] = useState<EscolhaDoMenu>(escolhaSalvaDoMenu);
  const guardar = (nova: Exclude<EscolhaDoMenu, null>) => {
    definir(nova);
    try {
      window.localStorage.setItem(CHAVE_DO_MENU, nova);
    } catch {
      // Private mode: the choice lasts until the page closes.
    }
  };
  return [escolha, guardar] as const;
}

/** Leaves the screen when the session ends (signed out here, expired, or revoked): the person lands on the sign-in. */
function useSairQuandoAnonima() {
  const sessao = useSessao();
  const navigate = useNavigate();
  useEffect(() => {
    if (sessao.status === "anonima") {
      void navigate({ to: "/salao/entrar" });
    }
  }, [sessao.status, navigate]);
}

/** The open comandas beside "Comandas" in the side menu, with the dot of the stalled ones: the same answer the list reads. */
function useContagemDeComandas(enabled: boolean): Contagem | undefined {
  const comandas = useComandas(enabled).data;
  const agora = useAgora();
  if (!enabled || comandas === undefined) {
    return undefined;
  }

  const paradas = comandas.filter((c) => estadoDaComanda(c, agora).status === "parada").length;
  const abertas = comandas.length === 1 ? "1 comanda aberta" : `${comandas.length} comandas abertas`;
  const alerta = paradas === 0 ? "" : paradas === 1 ? ", 1 parada" : `, ${paradas} paradas`;
  return { total: comandas.length, atencao: paradas > 0, descricao: `${abertas}${alerta}` };
}

/** The orders not ready yet beside "Cozinha e bar", with the dot of the late ones. */
function useContagemDaCozinha(): Contagem | undefined {
  const pedidos = usePedidosNaCozinha();
  if (!pedidos) {
    return undefined;
  }

  const { naoProntos, atrasados } = pedidos;
  const fila =
    naoProntos === 0
      ? "nenhum pedido a preparar"
      : naoProntos === 1
        ? "1 pedido não pronto"
        : `${naoProntos} pedidos não prontos`;
  const alerta = atrasados === 0 ? "" : atrasados === 1 ? ", 1 atrasado" : `, ${atrasados} atrasados`;
  return { total: naoProntos, atencao: atrasados > 0, descricao: `${fila}${alerta}` };
}

/**
 * The frame of the app proper. Tablet and computer: side menu (organization and unit, screens by group), a one-line bar that never scrolls away (search, day, who is signed in) and the breadcrumbs. Phone: the header of the screen, the
 * tab bar, and no frame at all where the route asks for the whole screen (an open comanda). Reference: .scratch/S-00-novo-sistema/prototipos/index.html (#m=web, #m=mobile).
 */
export function Shell({ children, tabs = salaoTabs }: { children?: ReactNode; tabs?: readonly TabItem[] }) {
  useSairQuandoAnonima();
  const sessao = useSessao();
  const contexto = useContextoDaSessao();
  const permissoes = usePermissoes();
  const mapa = useMapaDeMesas(permissoes.pode("mesa:ver") && tabs.some((tab) => tab.requerMesas));
  const temMesas = mapa.data !== undefined && !semMesas(mapa.data);
  const faixa = useFaixa();
  const celular = faixa === "celular";
  const funcionalidades = useFuncionalidades();
  const assinatura = useEstadoDaAssinatura().data;
  const visiveis = abasVisiveis(
    tabs,
    permissoes.pode,
    temMesas,
    faixa,
    funcionalidades.ligada,
    funcionalidades.ligadaComCerteza,
  );
  const [escolha, guardarEscolha] = useEscolhaDoMenu();
  const recolhido = menuRecolhido(faixa, escolha);
  const alternarMenu = () => guardarEscolha(recolhido ? "completo" : "trilho");
  const contagem = useContagemDeComandas(!celular && permissoes.pode("comanda:ver"));
  const naCozinha = useContagemDaCozinha();
  const rota = useRouterState({ select: (s) => s.matches.at(-1)?.staticData });
  const titulo = rota?.titulo ?? "Salão";
  const comandaAberta = rota?.telaCheiaNoCelular === true;
  const telaCheia = celular && comandaAberta;
  // Tablet and computer: the open comanda is a panel beside the list, and the frame gives it the height of the window.
  const comPainel = !celular && comandaAberta && !rota.semPainel;
  const { alvo, definirNo, definirResto, ocupado } = useAlvoDoTitulo();
  const variasUnidades = (useUnidades().data?.length ?? 0) > 1;
  const [trocando, setTrocando] = useState(false);
  const unidade = sessao.status === "ativa" ? sessao.unidadeAtivaId : null;
  const caixa = permissoes.pode("caixa:ver") ? <CaixaDoCabecalho /> : null;
  const nomeDaUnidade = contexto ? `${contexto.organizacao} · ${contexto.unidade}` : "";
  const cabecalho = (
    <div ref={definirNo} className="app-titulo">
      {ocupado ? null : <PageHeader title={titulo} />}
    </div>
  );

  return (
    <AlternarMenuContext value={alternarMenu}>
      <AlvoDoTituloContext value={alvo}>
        <div
          className="app-shell"
          data-faixa={faixa}
          data-menu={celular ? "inferior" : recolhido ? "trilho" : "completo"}
          data-tela={telaCheia ? "cheia" : comPainel ? "painel" : undefined}
        >
          {celular ? null : (
            <aside className="app-lateral">
              <Organizacao contexto={contexto} onTrocar={variasUnidades ? () => setTrocando(true) : undefined} />
              <MenuLateral
                tabs={visiveis}
                recolhido={recolhido}
                contagens={{
                  ...(contagem ? { "/salao": contagem } : {}),
                  ...(naCozinha ? { "/gestao/cozinha": naCozinha } : {}),
                }}
              />
            </aside>
          )}
          <div className="app-coluna">
            {celular ? null : (
              <>
                <header className="app-topbar">
                  <Button
                    variant="secondary"
                    iconOnly
                    className="app-recolher"
                    aria-expanded={!recolhido}
                    aria-label={recolhido ? "Expandir menu" : "Recolher menu"}
                    title={recolhido ? "Expandir menu" : "Recolher menu"}
                    onClick={alternarMenu}
                  >
                    <Icon name="panel" size={18} />
                  </Button>
                  <BuscaGlobal faixa={faixa} telas={visiveis} verComandas={permissoes.pode("comanda:ver")} />
                  <p className="app-contexto">
                    <Hoje />
                    {caixa}
                  </p>
                  {permissoes.pode("notificacao:ver-proprios") ? <Sino /> : null}
                  <Assistente key={unidade} />
                  <BotaoDeTema />
                  <Usuario nome={contexto?.usuario} />
                </header>
                <Migalhas grupo={rota?.grupo} pai={rota?.pai} titulo={titulo} />
                <div className="app-pagina">{cabecalho}</div>
              </>
            )}
            {celular && !telaCheia ? (
              <header className="app-topo">
                {cabecalho}
                {contexto ? (
                  <p className="app-contexto">
                    {variasUnidades ? (
                      <button
                        type="button"
                        className="app-unidade"
                        aria-label={`${nomeDaUnidade}: trocar unidade`}
                        onClick={() => setTrocando(true)}
                      >
                        {nomeDaUnidade}
                        <Icon name="chevron-down" size={16} />
                      </button>
                    ) : (
                      nomeDaUnidade
                    )}
                    {caixa} · <strong>{contexto.usuario}</strong>
                  </p>
                ) : null}
                {permissoes.pode("notificacao:ver-proprios") ? <Sino /> : null}
                <BotaoDeTema />
                <div ref={definirResto} className="app-resto" />
              </header>
            ) : null}
            {/* The whole-screen comanda has no header: this is the one `h1` of the page, whatever the screen is showing (the comanda, loading, a failure). */}
            {telaCheia ? <h1 className="f4-visually-hidden">{rota.semPainel ? titulo : "Comanda"}</h1> : null}
            <CozinhaAoVivo key={`cozinha-${unidade}`} />
            <BarraDeFila />
            <AvisoDeAssinatura estado={assinatura} />
            <AvisoDeComunicado />
            {permissoes.pode("estoque:alerta-receber") ? (
              <Suspense fallback={null}>
                <AvisosDeEstoque key={unidade} />
              </Suspense>
            ) : null}
            {/* Keyed by the unit: a screen open when the unit changes starts over, live stream included. */}
            <main key={unidade} className="app-content">
              {assinatura?.acesso === "nenhum" ? <TelaDaAssinatura estado={assinatura} /> : (children ?? <Outlet />)}
            </main>
            {celular && !telaCheia ? <BarraDeAbas tabs={visiveis} /> : null}
          </div>
          {trocando ? <TrocaDeUnidade onFechar={() => setTrocando(false)} /> : null}
        </div>
      </AlvoDoTituloContext>
    </AlternarMenuContext>
  );
}
