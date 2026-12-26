// Long report during the peak (T7, RNF2): the owner of the largest house reads the 12-month history while the waiters work (the runner starts pico-do-salao.js beside this process).
// Targets (RNF2, p95): day report < 3,000 ms; period report (12 months) < 10,000 ms; the waiters' thresholds in the other process must still hold.
import { check } from 'k6';
import { casa, chamar, entrarDono, limiares, minhaSessao, pensar, volume, SMOKE } from './lib.js';

const DURACAO = SMOKE ? 20 : Number(__ENV.DURACAO_SEGUNDOS || 540);
const ULTIMO = volume.ultimoDia;

function diasAtras(dia, n) {
  const d = new Date(`${dia}T12:00:00Z`);
  d.setUTCDate(d.getUTCDate() - n);
  return d.toISOString().slice(0, 10);
}

const LONGO = `de=${diasAtras(ULTIMO, volume.dias - 1)}&ate=${ULTIMO}`;
const DIA = `de=${ULTIMO}&ate=${ULTIMO}`;

const RELATORIOS = [
  ['relatorio-do-dia', `/relatorios/vendas-do-dia?dia=${ULTIMO}`],
  ['relatorio-do-dia', `/relatorios/vendas-por-produto?${DIA}&ordem=receita&limite=50`],
  ['relatorio-do-dia', '/relatorios/dashboard'],
  ['relatorio-longo', `/relatorios/vendas-por-produto?${LONGO}&ordem=quantidade&limite=200`],
  ['relatorio-longo', `/relatorios/vendas-por-garcom?${LONGO}`],
  ['relatorio-longo', `/relatorios/pico-de-vendas?${LONGO}`],
  ['relatorio-longo', `/relatorios/cmv-por-produto?${LONGO}`],
  ['relatorio-longo', `/relatorios/fechamento-de-caixa?${LONGO}`],
  ['relatorio-longo', `/relatorios/dre?${LONGO}`],
  ['relatorio-do-dia', `/relatorios/historico-de-comandas?${DIA}`],
  // S-10 exit criterion (F4-0321): the income statement, theoretical cost and cash flow of 12 months and of the day.
  ['relatorio-do-dia', `/relatorios/dre?${DIA}`],
  ['relatorio-do-dia', `/financeiro/fluxo-de-caixa?${DIA}`],
  ['relatorio-longo', `/relatorios/dre?${LONGO}&regime=competencia`],
  ['relatorio-longo', `/relatorios/engenharia-de-cardapio?${LONGO}`],
  ['relatorio-longo', `/financeiro/fluxo-de-caixa?${LONGO}&agrupar=mes`],
];

export const options = {
  setupTimeout: '300s',
  scenarios: { dono: { executor: 'constant-vus', vus: 1, duration: `${DURACAO}s` } },
  thresholds: limiares(['unica'], { 'relatorio-do-dia': 3000, 'relatorio-longo': 10000 }),
  summaryTrendStats: ['avg', 'p(50)', 'p(95)', 'p(99)', 'max'],
};

export function setup() {
  return { sessoes: [entrarDono()] };
}

let proximo = 0;

export default function (dados) {
  const sessao = minhaSessao(dados.sessoes);
  const [operacao, caminho] = RELATORIOS[proximo++ % RELATORIOS.length];
  const r = chamar('GET', caminho, sessao, undefined, operacao, 'unica');
  check(r, { [`${caminho.split('?')[0]} 200`]: (x) => x.status === 200 });
  pensar(2000);
}
