// Large import (T7): the owner imports a 1,990-row menu sheet (preview, then apply) while a few waiters keep working (the runner starts pico-do-salao.js beside this process).
// RNF2 has no figure for imports: the 10,000 ms limit below is PROVISIONAL (same as a 12-month report) and is written as such in the report; the waiters' 300 ms must hold meanwhile.
import { check } from 'k6';
import encoding from 'k6/encoding';
import { chamar, entrarDono, limiares, minhaSessao, uuid, SMOKE } from './lib.js';

const LINHAS = SMOKE ? 200 : 1990;
const RODADAS = SMOKE ? 1 : Number(__ENV.IMPORTACOES || 3);

export const options = {
  setupTimeout: '300s',
  scenarios: { dono: { executor: 'per-vu-iterations', vus: 1, iterations: RODADAS, maxDuration: '30m' } },
  thresholds: limiares(['unica'], { 'importacao-previa': 10000, 'importacao-aplicar': 10000 }),
  summaryTrendStats: ['avg', 'p(50)', 'p(95)', 'p(99)', 'max'],
};

export function setup() {
  return { sessoes: [entrarDono()], marca: Date.now().toString(36).toUpperCase().slice(-5) };
}

function planilha(marca, rodada) {
  const linhas = ['tipo;codigo;nome;preco;categoria;grupo;minimo;maximo'];
  for (let i = 0; i < LINHAS; i++) linhas.push(`produto;I${marca}${rodada}${String(i).padStart(4, '0')};Item importado ${rodada}-${i};${(10 + (i % 40)).toFixed(2).replace('.', ',')};Cervejas;;;`);
  return encoding.b64encode(linhas.join('\n'));
}

let rodada = 0;

export default function (dados) {
  const sessao = minhaSessao(dados.sessoes);
  const conteudoBase64 = planilha(dados.marca, rodada++);
  const previa = chamar('POST', '/cardapio/importacao/previa', sessao, { formato: 'csv', conteudoBase64 }, 'importacao-previa', 'unica');
  if (!check(previa, { 'previa 200': (x) => x.status === 200, 'previa valida': (x) => x.json('valida') === true })) return;
  const aplicada = chamar('POST', '/cardapio/importacao', sessao, { importacaoId: uuid(), formato: 'csv', conteudoBase64 }, 'importacao-aplicar', 'unica');
  check(aplicada, { 'aplicar 201': (x) => x.status === 201 });
}
