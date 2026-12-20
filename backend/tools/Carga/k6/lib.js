// Shared code of the load scenarios (F4-0252). One scenario per k6 process: the k6 VU ids are only contiguous that way, and each VU owns ONE session (its own refresh token),
// so two VUs never share a refresh cookie (a reused refresh token revokes the session, ADR-010). Sessions are obtained in setup(), sequentially, with the real login (login protection untouched).
import http from 'k6/http';
import exec from 'k6/execution';
import { sleep } from 'k6';
import { Counter } from 'k6/metrics';

export const BASE = __ENV.BASE_URL || 'http://api:8080';
export const SMOKE = __ENV.SMOKE === '1';
export const volume = JSON.parse(open('/out/carga-volume.json'));
export const casa = volume.casas[Number(__ENV.CASA || 0)];

export const conflitos = new Counter('conflitos_esperados');

http.setResponseCallback(http.expectedStatuses(200, 201));

const JSON_HEADERS = { 'Content-Type': 'application/json', 'X-F4T-Csrf': '1' };

export function uuid() {
  const hex = '0123456789abcdef';
  const r = (n) => { let s = ''; for (let i = 0; i < n; i++) s += hex[Math.floor(Math.random() * 16)]; return s; };
  const ts = Date.now().toString(16).padStart(12, '0');
  return `${ts.slice(0, 8)}-${ts.slice(8, 12)}-7${r(3)}-${'89ab'[Math.floor(Math.random() * 4)]}${r(3)}-${r(12)}`;
}

function sessaoDe(resposta) {
  const cookie = resposta.cookies['__Host-f4t_refresh'];
  return { token: resposta.json('accessToken'), refresh: cookie && cookie[0] ? cookie[0].value : '', expira: Date.now() + resposta.json('expiraEmSegundos') * 1000 };
}

/** Real login. Used by setup(); a failure stops the run (never retried in a loop: that is what the protection exists to stop). */
export function entrar(corpo) {
  const r = http.post(`${BASE}/login`, JSON.stringify({ ...corpo, senha: volume.senha }), { headers: JSON_HEADERS, jar: new http.CookieJar(), tags: { operacao: 'login' } });
  if (r.status !== 200) throw new Error(`login failed (${r.status}) for ${corpo.usuario || corpo.email}`);
  return sessaoDe(r);
}

export function entrarGarcom(i) { return entrar({ organizacaoDoLogin: casa.organizacaoId, usuario: casa.garcons[i] }); }
export function entrarCaixa(i) { return entrar({ organizacaoDoLogin: casa.organizacaoId, usuario: casa.caixas[i] }); }
export function entrarDono() { return entrar({ email: casa.dono }); }

/** Logins in setup, one after the other, a short pause between them (Argon2id is memory-hungry: never many at once). */
export function entrarTodos(quantos, fabrica) {
  const lista = [];
  for (let i = 0; i < quantos; i++) { lista.push(fabrica(i)); sleep(0.15); }
  return lista;
}

let estado = null;

/** The session of THIS VU: slot idInTest - 1 of the list prepared by setup(). Refreshes the access token a minute before it expires. */
export function minhaSessao(lista) {
  if (!estado) {
    const slot = exec.vu.idInTest - 1;
    if (slot >= lista.length) throw new Error(`VU ${exec.vu.idInTest} has no session (only ${lista.length}): raise the number of accounts or lower the VUs`);
    estado = { ...lista[slot] };
  }
  if (Date.now() > estado.expira - 60000) {
    const r = http.post(`${BASE}/refresh`, null, { headers: { 'X-F4T-Csrf': '1', Cookie: `__Host-f4t_refresh=${estado.refresh}` }, jar: new http.CookieJar(), tags: { operacao: 'refresh' } });
    if (r.status !== 200) throw new Error(`refresh failed (${r.status})`);
    estado = sessaoDe(r);
  }
  return estado;
}

export function cabecalhos(sessao) {
  return { Authorization: `Bearer ${sessao.token}`, 'Content-Type': 'application/json' };
}

/** POST/GET with the operation tag the thresholds and the report use; `aceitos` lists extra expected statuses (counted, not failures). */
export function chamar(metodo, caminho, sessao, corpo, operacao, fase, aceitos) {
  const params = { headers: cabecalhos(sessao), tags: { operacao, fase: fase || 'unica' } };
  if (aceitos) params.responseCallback = http.expectedStatuses(200, 201, ...aceitos);
  const url = `${BASE}${caminho}`;
  const r = metodo === 'GET' ? http.get(url, params) : http.post(url, corpo === undefined ? null : JSON.stringify(corpo), params);
  if (aceitos && aceitos.includes(r.status)) conflitos.add(1, { operacao });
  return r;
}

/** Phases of a run, from the start instant stored by setup(): [{nome, ate (s since start), pensarMs}]. */
export function faseDe(dados, fases) {
  const s = (Date.now() - dados.inicio) / 1000;
  for (const f of fases) if (s < f.ate) return f;
  return fases[fases.length - 1];
}

export function pensar(ms) { sleep((ms * (0.5 + Math.random())) / 1000); }

export function escolher(lista) { return lista[Math.floor(Math.random() * lista.length)]; }

/** Popular products first: index drawn with a quadratic skew. */
export function produtoPopular() { return casa.produtos[Math.floor(Math.pow(Math.random(), 2) * casa.produtos.length)]; }

export function limiares(fases, operacoes) {
  const t = { checks: ['rate>0.999'], http_req_failed: ['rate<0.001'] };
  for (const f of fases) for (const [op, ms] of Object.entries(operacoes)) t[`http_req_duration{operacao:${op},fase:${f}}`] = [`p(95)<${ms}`];
  return t;
}

/** Same sub-metrics for phases that have no target (so the report has their p95): the limit is only a ceiling that never trips. */
export function informativos(fases, operacoes) {
  const t = {};
  for (const f of fases) for (const op of Object.keys(operacoes)) t[`http_req_duration{operacao:${op},fase:${f}}`] = ['p(95)<3600000'];
  return t;
}
