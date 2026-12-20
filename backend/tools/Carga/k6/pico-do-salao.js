// Salao peak (T7, RNF2): waiters open comandas and launch rounds, in three phases of load (realista, pico, estresse).
// Targets (RNF2, p95): launching an item < 300 ms, opening a comanda < 500 ms; no error. CASA picks the house (0 largest); VUS the waiters (<= accounts of the volume).
// One process = one scenario: the runner starts the other houses as extra processes beside this one.
import { check } from 'k6';
import exec from 'k6/execution';
import { casa, chamar, entrarGarcom, entrarTodos, escolher, faseDe, informativos, limiares, minhaSessao, pensar, produtoPopular, uuid, SMOKE } from './lib.js';

const VUS = Math.min(Number(__ENV.VUS || casa.garcons.length), casa.garcons.length);
const D = SMOKE ? 8 : Number(__ENV.FASE_SEGUNDOS || 180);
export const FASES = [
  { nome: 'realista', ate: D, pensarMs: 15000 },
  { nome: 'pico', ate: 2 * D, pensarMs: 3000 },
  { nome: 'estresse', ate: 3 * D, pensarMs: 300 },
];

export const options = {
  setupTimeout: '600s',
  scenarios: { garcons: { executor: 'constant-vus', vus: VUS, duration: `${3 * D}s` } },
  thresholds: { ...limiares(['realista', 'pico'], { 'lancar-item': 300, 'abrir-comanda': 500 }), ...informativos(['estresse'], { 'lancar-item': 0, 'abrir-comanda': 0 }) },
  summaryTrendStats: ['avg', 'p(50)', 'p(95)', 'p(99)', 'max'],
};

export function setup() {
  return { inicio: Date.now() + 1000, sessoes: entrarTodos(VUS, entrarGarcom) };
}

let abertas = [];
let abertasNoTotal = 0;
const MAXIMO_ABERTAS = 3;

function abrir(sessao, fase) {
  const slot = exec.vu.idInTest - 1;
  const indiceDaMesa = slot + abertas.length * VUS;
  const mesa = indiceDaMesa < casa.mesas.length ? casa.mesas[indiceDaMesa] : null;
  const r = chamar('POST', '/comandas', sessao, { identificacao: mesa ? undefined : `Balcao ${slot}-${abertasNoTotal}`, mesaId: mesa || undefined, pessoas: 2 }, 'abrir-comanda', fase, [409]);
  if (r.status === 201) {
    abertas.push({ id: r.json('id'), versao: r.json('versao'), rodadas: 0 });
    abertasNoTotal++;
  }
  check(r, { 'abrir-comanda 201 ou conflito': (x) => x.status === 201 || x.status === 409 });
}

function lancar(sessao, fase) {
  const comanda = escolher(abertas);
  const itens = [];
  for (let i = 0, n = 1 + Math.floor(Math.random() * 3); i < n; i++) itens.push({ produtoId: produtoPopular().id, quantidade: 1 + Math.floor(Math.random() * 2) });
  const r = chamar('POST', `/comandas/${comanda.id}/rodadas`, sessao, { rodadaId: uuid(), versao: comanda.versao, itens }, 'lancar-item', fase, [409]);
  if (r.status === 201) {
    comanda.versao = r.json('comandaVersao');
    comanda.rodadas++;
  } else if (r.status === 409) {
    abertas = abertas.filter((c) => c !== comanda);
  }
  check(r, { 'lancar-item 201 ou conflito': (x) => x.status === 201 || x.status === 409 });
}

export default function (dados) {
  const sessao = minhaSessao(dados.sessoes);
  const fase = faseDe(dados, FASES);
  const rodadasEsgotadas = abertas.filter((c) => c.rodadas >= 8).length;
  if (abertas.length === 0 || (abertas.length < MAXIMO_ABERTAS && (Math.random() < 0.2 || rodadasEsgotadas === abertas.length) && abertasNoTotal < 12)) abrir(sessao, fase.nome);
  else if (Math.random() < 0.1) chamar('GET', '/comandas', sessao, undefined, 'listar-comandas', fase.nome);
  else lancar(sessao, fase.nome);
  pensar(fase.pensarMs);
}
