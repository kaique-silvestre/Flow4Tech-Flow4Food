import type { components } from "@flow4tech/api-client";
import type { Page } from "@playwright/test";
import type { Administrador } from "../src/api";
import type { Cobranca } from "../src/features/cobranca/api";
import type { Matriz } from "../src/features/funcionalidades/api";
import type { Situacao } from "../src/features/impersonacao/api";
import type { Ficha, Pagina } from "../src/features/organizacoes/api";
import type { Assinatura } from "../src/features/organizacoes/assinatura/api";
import type { Usuarios } from "../src/features/organizacoes/usuarios/api";
import type { VisaoGeral } from "../src/features/visao-geral/api";

/** The realm control answered inside the browser (`page.route`), so the screens of the Control Tower run with no backend (F4-0289), typed by the front's own contract types. */

const sessao: components["schemas"]["ControlSessaoResponse"] = {
  token: "token-e2e",
  expiraEm: new Date(Date.now() + 15 * 60_000).toISOString(),
  deveTrocarSenha: false,
};

const eu: Administrador = {
  id: "a1",
  nome: "Marina Alves",
  email: "marina@flow4tech.com.br",
  perfil: "Super admin",
  permissoes: [
    "plataforma:ver",
    "organizacao:ver",
    "cobranca:ver",
    "cobranca:ajustar",
    "plano:gerenciar",
    "operacao:ver_filas_e_jobs",
    "auditoria_plataforma:ver",
    "admin_plataforma:gerenciar",
    "feature_flag:gerenciar",
    "suporte:impersonar",
    "assinatura:ver",
    "assinatura:suspender",
    "assinatura:bloquear",
    "assinatura:reativar",
    "assinatura:prorrogar_teste",
    "assinatura:agendar_mudanca",
    "assinatura:cancelar",
    "assinatura:registrar_pagamento",
  ],
  ip: "203.0.113.10",
  ambiente: "producao",
};

const resumo: Ficha["resumo"] = {
  id: "o1",
  nome: "Cantina do Zé",
  documento: "12.345.678/0001-90",
  contatoEmail: "ze@cantina.com",
  contatoTelefone: null,
  situacao: "suspensa",
  suspensaEm: "2026-12-18T12:00:00Z",
  suspensaoMotivo: "Cobrança em aberto",
  encerradaEm: null,
  unidades: 1,
  limiteDeUnidades: 1,
  limiteProprio: null,
  limiteDeUsuarios: null,
  planoId: "p1",
  planoNome: "Piloto",
  usuarios: 3,
  ultimoAcesso: "2026-12-20T22:10:00Z",
  donoNome: "Zé",
  donoEmail: "ze@cantina.com",
  criadaEm: "2026-01-10T12:00:00Z",
};

const ficha: Ficha = { resumo, unidades: [{ id: "u1", nome: "Matriz" }], usuarios: [], historico: [] };

const lista: Pagina = {
  itens: [
    resumo,
    { ...resumo, id: "o2", nome: "Padaria Sol", situacao: "ativa", suspensaEm: null, suspensaoMotivo: null },
  ],
  total: 2,
  pagina: 1,
  tamanho: 100,
  contagens: { todas: 2, ativa: 1, suspensa: 1 },
};

const assinatura: Assinatura = {
  organizacaoId: "o1",
  nome: "Cantina do Zé",
  estado: "suspensa",
  modo: "leitura",
  desde: "2026-12-18T12:00:00Z",
  motivo: "Cobrança em aberto",
  testeFim: null,
  periodoPagoAte: "2026-12-13T12:00:00Z",
  toleranciaDias: 5,
  excecaoAte: null,
  leituraAte: null,
  acesso: "leitura",
  emAtraso: true,
  fimDaTolerancia: "2026-12-18T12:00:00Z",
  travaDeEmergencia: false,
  alcancaveis: ["ativa", "bloqueada", "encerrada"],
  agendamentos: [],
  historico: [
    {
      em: "2026-12-18T12:00:00Z",
      por: "Rotina da assinatura",
      acao: "assinatura:suspender",
      de: "ativa",
      para: "suspensa",
      motivo: "Cobrança em aberto",
    },
  ],
  limites: { prorrogarTesteDias: null, cortesiaDias: null, excecaoDias: null },
  podeLiberarBloqueada: true,
  agora: "2026-12-21T12:00:00Z",
};

const pessoa = (
  id: string,
  nome: string,
  extra: Partial<Usuarios["usuarios"][number]> = {},
): Usuarios["usuarios"][number] => ({
  id,
  nome,
  email: null,
  usuario: nome.toLowerCase(),
  dono: false,
  ativo: true,
  deveTrocarSenha: false,
  credencialExpiraEm: null,
  ultimoAcesso: null,
  perfis: [],
  unidades: [],
  ...extra,
});

const usuarios: Usuarios = {
  unidades: [{ id: "u1", nome: "Matriz" }],
  usuarios: [pessoa("c1", "Zé", { dono: true, email: "ze@cantina.com", usuario: null }), pessoa("c2", "Lia")],
};

const impersonacao: Situacao = {
  permitido: true,
  razao: null,
  livre: true,
  permiteEscrita: true,
  minutosMaximos: null,
  motivoObrigatorio: false,
  desligada: false,
};

const linha = (extra: Partial<Cobranca["atrasadas"][number]>): Cobranca["atrasadas"][number] => ({
  organizacaoId: "o1",
  nome: "Cantina do Zé",
  planoNome: "Piloto",
  precoEmCentavos: 34900,
  valorEmCentavos: 34900,
  vencimento: "2026-12-13T12:00:00Z",
  diasDeAtraso: 8,
  toleranciaRestanteDias: 0,
  fimDaTolerancia: "2026-12-18T12:00:00Z",
  diasParaVencer: 0,
  ...extra,
});

const cobranca: Cobranca = {
  mrrEmCentavos: 3_000_000,
  assinaturasAtivas: 3,
  aReceberEmCentavos: 8000,
  emAtrasoEmCentavos: 34900,
  suspensas: 1,
  suspensasEmCentavos: 34900,
  moeda: "BRL",
  atrasadas: [linha({})],
  proximos: [
    linha({
      organizacaoId: "o2",
      nome: "Padaria Sol",
      valorEmCentavos: 8000,
      precoEmCentavos: 10000,
      vencimento: "2026-12-31T12:00:00Z",
      diasDeAtraso: 0,
      fimDaTolerancia: null,
      diasParaVencer: 10,
    }),
  ],
  recentes: [
    {
      id: "p1",
      organizacaoId: "o3",
      nome: "Café Lua",
      valorEmCentavos: 19900,
      moeda: "BRL",
      pagoEm: "2026-12-20",
      referencia: "PIX-E2E-7",
      observacao: null,
      periodoDepois: "2027-01-19T12:00:00Z",
      por: "Ana",
      registradoEm: "2026-12-20T15:00:00Z",
    },
  ],
  provedor: "manual",
  limiteDoAjustePercentual: null,
  agora: "2026-12-21T12:00:00Z",
};

const funcionalidades: Matriz = {
  catalogo: [
    { chave: "estoque", nome: "Estoque", grupo: "Gestão", ligadaPorPadrao: true },
    { chave: "compras", nome: "Compras", grupo: "Gestão", ligadaPorPadrao: true },
    { chave: "reservas", nome: "Reservas", grupo: "Salão", ligadaPorPadrao: true },
  ],
  regras: [
    {
      funcionalidade: "compras",
      organizacaoId: "o1",
      organizacaoNome: "Cantina do Zé",
      unidadeId: null,
      unidadeNome: null,
      planoId: null,
      planoNome: null,
      ligada: true,
      motivo: "Piloto do módulo de compras",
      autor: "Marina Alves",
      alteradaEm: "2026-12-20T10:00:00Z",
    },
  ],
  podeAlterarGlobal: true,
  planos: [{ id: "p1", nome: "Piloto", ativo: true }],
};

const visaoGeral: VisaoGeral = {
  ativas: 4,
  emTeste: 3,
  emTesteAcabando: 1,
  emAtraso: 2,
  comandasHoje: 9,
  serie: Array.from({ length: 14 }, (_, i) => ({
    dia: `2026-12-${String(8 + i).padStart(2, "0")}`,
    comandas: [12, 9, 14, 3, 0, 18, 21, 15, 11, 16, 2, 0, 19, 9][i] ?? 0,
  })),
  atencao: [
    { organizacaoId: "o1", nome: "Cantina do Zé", nivel: "critico", motivo: "Suspensa por cobrança em aberto" },
    { organizacaoId: "o2", nome: "Padaria Sol", nivel: "info", motivo: "Teste acaba em 3 dias" },
  ],
  uso: [
    {
      organizacaoId: "o1",
      nome: "Cantina do Zé",
      situacao: "suspensa",
      unidades: 1,
      usuarios: 3,
      comandasHoje: 0,
      comandasNoPeriodo: 70,
      ultimoAcesso: "2026-12-20T22:10:00Z",
    },
    {
      organizacaoId: "o2",
      nome: "Padaria Sol",
      situacao: "ativa",
      unidades: 2,
      usuarios: 6,
      comandasHoje: 9,
      comandasNoPeriodo: 110,
      ultimoAcesso: "2026-12-21T11:30:00Z",
    },
  ],
  total: 2,
  pagina: 1,
  tamanho: 10,
  receita: { mrrEmCentavos: 3_000_000, emAtrasoEmCentavos: 34900, moeda: "BRL" },
};

const respostas: Record<string, unknown> = {
  "POST /control/renovar": sessao,
  "GET /control/eu": eu,
  "GET /control/api/visao-geral": visaoGeral,
  "GET /control/api/cobranca": cobranca,
  "GET /control/api/funcionalidades": funcionalidades,
  "GET /control/api/organizacoes": lista,
  "GET /control/api/organizacoes/o1": ficha,
  "GET /control/api/organizacoes/o1/assinatura": assinatura,
  "GET /control/api/organizacoes/o1/usuarios": usuarios,
  "GET /control/api/organizacoes/o1/impersonacao": impersonacao,
};

const API = /^\/control\/(login|renovar|sair|trocar-senha|eu|api\/.*)$/;

/** Answers every API call of the realm control; a route with no answer is a 404 and is listed in `semResposta` (the spec fails on it). */
export async function simularApi(page: Page): Promise<string[]> {
  const semResposta: string[] = [];
  await page.route(
    (url) => API.test(url.pathname),
    async (route) => {
      const request = route.request();
      const chave = `${request.method()} ${new URL(request.url()).pathname}`;
      const corpo = respostas[chave];
      if (corpo === undefined) {
        semResposta.push(chave);
        await route.fulfill({ status: 404, json: {} });
        return;
      }

      await route.fulfill({ status: 200, json: corpo });
    },
  );
  return semResposta;
}
