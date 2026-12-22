import { DescontoSheet } from "../DescontoSheet";
import { DividirSheet } from "../DividirSheet";
import { EstornoSheet } from "../EstornoSheet";
import { ESTORNO_SEM_CONEXAO } from "../estorno";
import { FecharContaSheet } from "../FecharConta";
import { bloqueioDaOperacao } from "../movimento";
import { PreContaSheet } from "../PreContaSheet";
import { nomeExibido } from "../tipos";
import type { ContextoDaConta } from "./AbaConta";
import type { AcoesDoCabecalho } from "./CabecalhoDaConta";

/** The sheets of the bill: pre-bill, closing, discount, split and refund. */
export function FolhasDaConta({
  comanda,
  conta,
  itens,
  versao,
  atualizarDados,
  setAviso,
  pode,
  filaDaComanda,
  estado,
  cabecalho,
}: ContextoDaConta & { cabecalho: AcoesDoCabecalho }) {
  const { fechamento, preConta, recibo, desconto, divisao, estorno } = estado;
  const aberta = conta.estado === "aberta";
  // What the computer's bill links to, under the same conditions as the header and the menu of the comanda.
  const daConta = {
    ...(aberta ? { onPreConta: () => preConta.setAberta(true) } : {}),
    ...(aberta && desconto.temDesconto && pode("comanda:ver") ? { onDesconto: () => desconto.abrir(null) } : {}),
    ...(aberta && pode("comanda:dividir") ? { onDividir: divisao.abrir } : {}),
    ...(pode("pagamento:estornar") ? { onEstorno: () => estorno.setAberto(true) } : {}),
  };
  return (
    <>
      <PreContaSheet
        open={preConta.aberta}
        onOpenChange={preConta.setAberta}
        comandaId={comanda.id}
        nome={nomeExibido(comanda)}
        podePedir={pode("comanda:ver")}
        contaPedidaEm={comanda.contaPedidaEm}
      />
      {pode("comanda:fechar") && pode("comanda:receber-pagamento") ? (
        <FecharContaSheet
          open={fechamento.aberto}
          onOpenChange={fechamento.setAberto}
          comandaId={comanda.id}
          comanda={comanda}
          cabecalho={cabecalho}
          nome={nomeExibido(comanda)}
          conta={conta}
          itens={itens}
          versao={versao}
          onAtualizar={atualizarDados}
          {...daConta}
          {...(pode("comanda:reimprimir") ? { onVerRecibo: recibo.abrir } : {})}
        />
      ) : null}
      <DescontoSheet
        alvo={desconto.alvo}
        onOpenChange={(aberto) => {
          if (!aberto) {
            desconto.fechar();
          }
        }}
        conta={conta}
        acoes={desconto.alvo?.item ? desconto.acoes : ["desconto"]}
        bloqueio={
          !navigator.onLine
            ? "Sem conexão. Desconto, cortesia e brinde precisam do servidor e não ficam na fila."
            : filaDaComanda
              ? "Há ações desta comanda na fila. Aplique depois que forem enviadas."
              : null
        }
        enviando={desconto.enviando}
        erro={desconto.erro}
        onAplicar={(pedido) => void desconto.aplicar(pedido)}
      />
      {pode("comanda:dividir") ? (
        <DividirSheet
          open={divisao.aberta}
          onOpenChange={(aberto) => {
            if (!aberto) {
              divisao.fechar();
            }
          }}
          comandaId={comanda.id}
          nome={nomeExibido(comanda)}
          conta={conta}
          itens={itens}
          versao={versao}
          bloqueio={bloqueioDaOperacao(navigator.onLine, filaDaComanda, "Dividir a conta")}
          onAtualizar={atualizarDados}
        />
      ) : null}
      {pode("pagamento:estornar") ? (
        <EstornoSheet
          open={estorno.aberto}
          onOpenChange={estorno.setAberto}
          comandaId={comanda.id}
          bloqueio={navigator.onLine ? null : ESTORNO_SEM_CONEXAO}
          onEstornado={() => {
            setAviso("Estorno feito.");
            void atualizarDados();
          }}
        />
      ) : null}
    </>
  );
}
