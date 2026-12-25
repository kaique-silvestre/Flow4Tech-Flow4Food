import type { Parametros } from "./api";

/** The name of each field as the person reads it (the history and the save sheet list changes by these names). */
export const ROTULOS: Record<string, string> = {
  "assinaturas.testeDias": "Duração padrão do teste",
  "assinaturas.toleranciaDias": "Tolerância de atraso",
  "assinaturas.fimDoTeste": "Ao fim do teste",
  "assinaturas.acessoDaSuspensa": "Acesso da organização suspensa",
  "assinaturas.janelaDeLeituraDias": "Janela de leitura após encerrar",
  "assinaturas.retencaoMeses": "Retenção dos dados após encerrar",
  "assinaturas.limites.prorrogarTesteFinanceiroDias": "Prorrogar teste: limite do Financeiro",
  "assinaturas.limites.prorrogarTesteOperacoesDias": "Prorrogar teste: limite de Operações",
  "assinaturas.limites.cortesiaDias": "Cortesia: limite em dias",
  "assinaturas.limites.excecaoDias": "Exceção manual: limite em dias",
  "assinaturas.limites.ajustePercentual": "Ajuste de cobrança: limite em %",
  "plataforma.contatoEmail": "E-mail de suporte",
  "plataforma.contatoTelefone": "Telefone de suporte",
  "plataforma.limiteUsuarios": "Limite padrão de usuários",
  "plataforma.limiteUnidades": "Limite padrão de unidades",
  "plataforma.textoSuspensa": "Texto da tela de suspensa",
  "plataforma.textoBloqueada": "Texto da tela de bloqueada",
  "plataforma.textoEncerrada": "Texto da tela de encerrada",
  "acesso.ips": "Endereços permitidos",
  "retencao.quenteMeses": "Retenção: dados quentes",
  "retencao.financeiroMeses": "Retenção: financeiro",
  "retencao.vendasMeses": "Retenção: vendas",
  "retencao.auditoriaMeses": "Retenção: auditoria",
  "retencao.anexosMeses": "Retenção: anexos",
  "retencao.notificacoesDias": "Retenção: notificações",
  "retencao.logTecnicoDias": "Retenção: log técnico",
  "retencao.avisoDias": "Aviso prévio de arquivamento",
  // What the server calls the group of limits in the history.
  "assinaturas.limites": "Limites por perfil",
};

const OPCOES: Record<string, string> = {
  suspensa: "Vira Suspensa",
  "ativa-com-tolerancia": "Vira Ativa com tolerância",
  "somente-leitura": "Somente leitura",
  nenhum: "Nenhum acesso",
};

export const OPCAO = (valor: string) => OPCOES[valor] ?? valor;

/** The retention fields: name in the document, label and unit. */
export const CAMPOS_DE_RETENCAO = [
  ["quenteMeses", "Dados quentes", "meses"],
  ["financeiroMeses", "Financeiro", "meses"],
  ["vendasMeses", "Vendas", "meses"],
  ["auditoriaMeses", "Auditoria", "meses"],
  ["anexosMeses", "Anexos", "meses"],
  ["notificacoesDias", "Notificações", "dias"],
  ["logTecnicoDias", "Log técnico", "dias"],
  ["avisoDias", "Aviso prévio de arquivamento", "dias"],
] as const;

/** The flat view of a document: field path -> the text that is shown for it. */
function achatar(p: Parametros): Record<string, string> {
  const { limites } = p.assinaturas;
  return {
    "assinaturas.testeDias": `${p.assinaturas.testeDias} dias`,
    "assinaturas.toleranciaDias": `${p.assinaturas.toleranciaDias} dias`,
    "assinaturas.fimDoTeste": OPCAO(p.assinaturas.fimDoTeste),
    "assinaturas.acessoDaSuspensa": OPCAO(p.assinaturas.acessoDaSuspensa),
    "assinaturas.janelaDeLeituraDias": `${p.assinaturas.janelaDeLeituraDias} dias`,
    "assinaturas.retencaoMeses": `${p.assinaturas.retencaoMeses} meses`,
    "assinaturas.limites.prorrogarTesteFinanceiroDias": `${limites.prorrogarTesteFinanceiroDias} dias`,
    "assinaturas.limites.prorrogarTesteOperacoesDias": `${limites.prorrogarTesteOperacoesDias} dias`,
    "assinaturas.limites.cortesiaDias": `${limites.cortesiaDias} dias`,
    "assinaturas.limites.excecaoDias": `${limites.excecaoDias} dias`,
    "assinaturas.limites.ajustePercentual": `${limites.ajustePercentual}%`,
    "plataforma.contatoEmail": p.plataforma.contatoEmail,
    "plataforma.contatoTelefone": p.plataforma.contatoTelefone || "(vazio)",
    "plataforma.limiteUsuarios": String(p.plataforma.limiteUsuarios),
    "plataforma.limiteUnidades": String(p.plataforma.limiteUnidades),
    "plataforma.textoSuspensa": p.plataforma.textoSuspensa,
    "plataforma.textoBloqueada": p.plataforma.textoBloqueada,
    "plataforma.textoEncerrada": p.plataforma.textoEncerrada,
    ...Object.fromEntries(
      CAMPOS_DE_RETENCAO.map(([nome, , unidade]) => [`retencao.${nome}`, `${p.retencao[nome]} ${unidade}`]),
    ),
    "acesso.ips": p.acesso.ips.map((ip) => ip.endereco).join(", "),
  };
}

export interface Mudanca {
  campo: string;
  rotulo: string;
  antes: string;
  depois: string;
}

/** What the draft changes against the version in force, in the order of the screen. */
export function mudancas(atual: Parametros, rascunho: Parametros): Mudanca[] {
  const a = achatar(atual);
  const b = achatar(rascunho);
  const lista = Object.keys(a)
    .filter((campo) => a[campo] !== b[campo])
    .map((campo) => ({ campo, rotulo: ROTULOS[campo] ?? campo, antes: a[campo] ?? "", depois: b[campo] ?? "" }));
  // A description of an address is part of the list too, even when no address changed.
  if (
    !lista.some((m) => m.campo === "acesso.ips") &&
    JSON.stringify(atual.acesso) !== JSON.stringify(rascunho.acesso)
  ) {
    lista.push({
      campo: "acesso.ips",
      rotulo: ROTULOS["acesso.ips"] ?? "",
      antes: a["acesso.ips"] ?? "",
      depois: b["acesso.ips"] ?? "",
    });
  }

  return lista;
}

/** The message under a field for the code the server answers with. */
export function mensagemDoProblema(codigo: string): string {
  switch (codigo) {
    case "fora-da-faixa":
      return "Fora da faixa permitida.";
    case "obrigatorio":
      return "Preencha este campo.";
    case "invalido":
      return "Valor inválido.";
    case "tamanho":
      return "Texto longo demais.";
    case "duplicado":
      return "Este endereço já está na lista.";
    case "lista-vazia":
      return "A lista não pode ficar vazia: ninguém entraria na Control Tower.";
    case "remove-o-proprio-ip":
      return "Não é possível remover o seu próprio IP: você ficaria sem acesso.";
    case "excede-o-maximo":
      return "Endereços demais na lista.";
    case "curto":
      return "Explique em pelo menos 5 caracteres.";
    default:
      return "Não foi aceito.";
  }
}

/** The numeric fields left empty: they cannot travel (an empty number is not 0), so the screen answers for them before sending. */
export function numerosVazios(p: Parametros): string[] {
  const { assinaturas: a, plataforma: g } = p;
  const numeros: Record<string, number> = {
    "assinaturas.testeDias": a.testeDias,
    "assinaturas.toleranciaDias": a.toleranciaDias,
    "assinaturas.janelaDeLeituraDias": a.janelaDeLeituraDias,
    "assinaturas.retencaoMeses": a.retencaoMeses,
    "assinaturas.limites.prorrogarTesteFinanceiroDias": a.limites.prorrogarTesteFinanceiroDias,
    "assinaturas.limites.prorrogarTesteOperacoesDias": a.limites.prorrogarTesteOperacoesDias,
    "assinaturas.limites.cortesiaDias": a.limites.cortesiaDias,
    "assinaturas.limites.excecaoDias": a.limites.excecaoDias,
    "assinaturas.limites.ajustePercentual": a.limites.ajustePercentual,
    "plataforma.limiteUsuarios": g.limiteUsuarios,
    "plataforma.limiteUnidades": g.limiteUnidades,
  };
  for (const [nome] of CAMPOS_DE_RETENCAO) {
    numeros[`retencao.${nome}`] = p.retencao[nome];
  }

  return Object.keys(numeros).filter((campo) => Number.isNaN(numeros[campo]));
}

/** The tab a field lives in. */
export function abaDoCampo(campo: string): "assinaturas" | "plataforma" | "acesso" {
  return campo.startsWith("assinaturas")
    ? "assinaturas"
    : campo.startsWith("plataforma") || campo.startsWith("retencao")
      ? "plataforma"
      : "acesso";
}
