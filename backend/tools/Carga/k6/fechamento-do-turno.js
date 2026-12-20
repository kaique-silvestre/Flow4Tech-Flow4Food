// Simultaneous closing at the end of a shift (T7, RNF2): every cashier closes the open comandas of the house at once, then closes the shift.
// Targets (RNF2, p95): register a payment < 500 ms; closing a comanda and the shift use the same 500 ms (RNF2 gives no separate figure: assumption recorded in the report); reading the bill < 1,500 ms (screen load).
// setup(): waiters open COMANDAS comandas with rounds; cashiers open their shift. The run only measures the closing.
import { check } from 'k6';
import exec from 'k6/execution';
import { casa, cabecalhos, chamar, entrarCaixa, entrarGarcom, entrarTodos, escolher, limiares, minhaSessao, pensar, produtoPopular, uuid, SMOKE } from './lib.js';

const CAIXAS = Math.min(Number(__ENV.VUS || casa.caixas.length), casa.caixas.length);
const COMANDAS = Number(__ENV.COMANDAS || (SMOKE ? 24 : 600));
const PREPARO = Math.min(casa.garcons.length, 10);
const POR_CAIXA = Math.ceil(COMANDAS / CAIXAS);

export const options = {
  setupTimeout: '1800s',
  scenarios: { caixas: { executor: 'per-vu-iterations', vus: CAIXAS, iterations: POR_CAIXA + 1, maxDuration: '30m' } },
  thresholds: limiares(['unica'], { 'pagar': 500, 'fechar-comanda': 500, 'fechar-caixa': 500, 'conta': 1500 }),
  summaryTrendStats: ['avg', 'p(50)', 'p(95)', 'p(99)', 'max'],
};

export function setup() {
  const garcons = entrarTodos(PREPARO, entrarGarcom);
  const caixas = entrarTodos(CAIXAS, entrarCaixa);
  for (const caixa of caixas) {
    const atual = chamar('GET', '/caixa/turnos/atual', caixa, undefined, 'preparo', 'unica', [404]);
    if (atual.status === 404) chamar('POST', '/caixa/turnos', caixa, { fundoCentavos: 20000 }, 'preparo', 'unica');
  }

  const comandas = [];
  for (let i = 0; i < COMANDAS; i++) {
    const garcom = garcons[i % garcons.length];
    const aberta = chamar('POST', '/comandas', garcom, { identificacao: `Fecha ${i}`, pessoas: 2 }, 'preparo', 'unica', [409]);
    if (aberta.status !== 201) continue;
    let versao = aberta.json('versao');
    for (let r = 0, n = 1 + (i % 3); r < n; r++) {
      const itens = [{ produtoId: produtoPopular().id, quantidade: 1 + (i % 2) }, { produtoId: produtoPopular().id, quantidade: 1 }];
      const rodada = chamar('POST', `/comandas/${aberta.json('id')}/rodadas`, garcom, { rodadaId: uuid(), versao, itens }, 'preparo', 'unica');
      if (rodada.status === 201) versao = rodada.json('comandaVersao');
    }

    comandas.push({ id: aberta.json('id') });
  }

  return { caixas, comandas, preparadas: comandas.length };
}

let fila = null;

export default function (dados) {
  const sessao = minhaSessao(dados.caixas);
  if (!fila) {
    const slot = exec.vu.idInTest - 1;
    fila = dados.comandas.filter((_, i) => i % CAIXAS === slot);
  }

  if (fila.length === 0) {
    const atual = chamar('GET', '/caixa/turnos/atual', sessao, undefined, 'preparo', 'unica');
    const esperado = atual.json('fundoCentavos') + atual.json('recebidoDinheiroCentavos');
    const r = chamar('POST', '/caixa/turnos/atual/fechar', sessao, { contadoCentavos: esperado }, 'fechar-caixa', 'unica');
    check(r, { 'fechar-caixa 200': (x) => x.status === 200 });
    return;
  }

  const comanda = fila.shift();
  const conta = chamar('GET', `/comandas/${comanda.id}/conta`, sessao, undefined, 'conta', 'unica');
  if (conta.status !== 200) return;
  const pago = chamar('POST', `/comandas/${comanda.id}/pagamentos`, sessao, { pagamentoId: uuid(), recebidoCentavos: conta.json('saldoCentavos'), versao: conta.json('versao') }, 'pagar', 'unica');
  if (check(pago, { 'pagar 201': (x) => x.status === 201 })) {
    const fechada = chamar('POST', `/comandas/${comanda.id}/fechar`, sessao, { versao: pago.json('comandaVersao') }, 'fechar-comanda', 'unica');
    check(fechada, { 'fechar-comanda 200': (x) => x.status === 200 });
  }

  pensar(Number(__ENV.PENSAR_MS || 400));
}
