const GRAVIDADE: Readonly<Record<string, string>> = { info: "Informação", atencao: "Atenção", critico: "Crítico" };

export const rotuloDaGravidade = (g: string) => GRAVIDADE[g] ?? g;

/** The accessible name of the bell: the Actions waiting first, then the unread Notices. */
export function nomeDoSino(acoes: number, avisos: number): string {
  if (acoes > 0) {
    return `Avisos: ${acoes === 1 ? "1 ação pendente" : `${acoes} ações pendentes`}`;
  }

  return avisos > 0 ? `Avisos: ${avisos === 1 ? "1 aviso novo" : `${avisos} avisos novos`}` : "Avisos";
}

export type Recebimento = "padrao" | "recebe" | "nao-recebe";

/** The adjustments the server stores: only the profiles that left the default. */
export function ajustesDe(escolhas: Readonly<Record<string, Recebimento>>) {
  return Object.entries(escolhas)
    .filter(([, e]) => e !== "padrao")
    .map(([perfilId, e]) => ({ perfilId, recebe: e === "recebe" }));
}

export const recebimentoDe = (
  ajustes: readonly { perfilId: string; recebe: boolean }[],
  perfilId: string,
): Recebimento => {
  const a = ajustes.find((x) => x.perfilId === perfilId);
  return a === undefined ? "padrao" : a.recebe ? "recebe" : "nao-recebe";
};

/** The server's links name the API's first segment; the screens live under /gestao (the API owns /relatorios and /financeiro). */
export const destinoDoAviso = (link: string) =>
  link.startsWith("/relatorios") || link.startsWith("/financeiro")
    ? `/gestao${link}`
    : link.startsWith("/importacao/")
      ? link.replace("/importacao/", "/gestao/importar/")
      : link.startsWith("/financeiro?")
        ? `/gestao${link}`
        : link;

const TIPOS: Readonly<Record<string, string>> = {
  "conta-pagar-vence-em-breve": "Conta a pagar perto do vencimento",
  "conta-pagar-vence-hoje": "Conta a pagar vence hoje",
  "conta-pagar-atrasada": "Conta a pagar atrasada",
  "repasse-atrasado": "Repasse de operadora atrasado",
  "fiado-vencido": "Fiado vencido",
  "conta-paga": "Conta a pagar paga",
  "conta-recebida": "Conta a receber recebida",
  "relatorio-longo-pronto": "Relatório longo pronto",
  "pacote-contador-pronto": "Pacote do contador pronto",
  "importacao-concluida": "Importação terminou",
  "arquivamento-proximo": "Mês será arquivado em breve",
  "restauracao-de-arquivo-pronta": "Mês arquivado restaurado",
  "exportacao-volume-incomum": "Exportação em volume incomum",
  "calendario-lembrete": "Lembrete do calendário",
  "cozinha.pedido-pronto": "Pedido pronto na cozinha",
  "cozinha.item-recusado": "Item recusado na cozinha",
  "cozinha-impressao-falhou": "Pedido da cozinha não saiu no papel",
  "compra.preco-subiu": "Insumo chegou mais caro",
  "orcamento.perto-do-limite": "Orçamento perto do limite",
  "orcamento.estourado": "Orçamento no limite",
  "margem.produto-abaixo": "Lucro abaixo do alvo",
  "assistente.perto-do-teto": "Assistente de IA perto do teto do mês",
  "assistente.no-teto": "Assistente de IA parado no teto do mês",
};

export const rotuloDoTipo = (chave: string) => TIPOS[chave] ?? chave;
