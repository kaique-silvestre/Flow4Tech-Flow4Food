// Realistic data for the visual audit, written through the real API of the throwaway stack (f4visual). Run once after `stack.sh up`:
//   node seed-data.mjs   (BASE defaults to the preview server, which proxies to the API)
// Writes data-ids.json next to the captures. Comanda ages are then backdated with SQL in the throwaway database only.
import { randomUUID } from "node:crypto";
import { execFileSync } from "node:child_process";
import { readFileSync, writeFileSync } from "node:fs";
import { OUT, SENHA } from "./lib.mjs";

const BASE = process.env.BASE ?? "http://127.0.0.1:4399";
const seed = JSON.parse(readFileSync(`${OUT}/seed-out/seed.json`, "utf8"));
const problems = [];

async function raw(token, method, path, body) {
  const headers = { "X-F4T-Csrf": "1", Origin: BASE };
  if (token) headers.Authorization = `Bearer ${token}`;
  if (body !== undefined) headers["Content-Type"] = "application/json";
  const r = await fetch(BASE + path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
  const text = await r.text();
  let json;
  try { json = text ? JSON.parse(text) : null; } catch { json = text; }
  return { status: r.status, json };
}

async function login(user) {
  const body = user.includes("@") ? { email: user, senha: SENHA } : { organizacaoDoLogin: seed.organizacaoA, usuario: user, senha: SENHA };
  const r = await raw(null, "POST", "/login", body);
  if (r.status !== 200) throw new Error(`login ${user}: ${r.status} ${JSON.stringify(r.json)}`);
  const token = r.json.accessToken;
  const call = async (method, path, data, quiet = false) => {
    const x = await raw(token, method, path, data);
    if (x.status >= 300) {
      const m = `${user} ${method} ${path} -> ${x.status} ${JSON.stringify(x.json)?.slice(0, 300)}`;
      if (!quiet) { problems.push(m); console.log("FAIL", m); }
      return null;
    }
    return x.json ?? {};
  };
  return { call };
}

const dono = await login("dono@bar-a.test");

// ---- profiles (factory models), invites
await dono.call("POST", "/perfis/modelos");
const perfis = await dono.call("GET", "/perfis");
console.log("perfis", JSON.stringify(perfis)?.slice(0, 600));

// ---- menu
const categorias = await dono.call("GET", "/cardapio/categorias");
const cat = Object.fromEntries(categorias.map((c) => [c.nome, c.id]));
for (const nome of ["Chopes", "Cervejas", "Drinks", "Pratos"]) {
  const c = await dono.call("POST", "/cardapio/categorias", { nome });
  if (c) cat[nome] = c.id;
}
const novos = [
  ["12", "Chope Pilsen 500ml", 1400, "Chopes"], ["11", "Chope Pilsen 300ml", 950, "Chopes"], ["13", "Chope IPA 400ml", 1850, "Chopes"],
  ["21", "Cerveja long neck", 1300, "Cervejas"], ["22", "Cerveja 600ml", 1790, "Cervejas"],
  ["31", "Caipirinha de limão", 2200, "Drinks"], ["32", "Gin tônica", 2800, "Drinks"], ["34", "Dose de cachaça", 1200, "Drinks"],
  ["41", "Porção de fritas", 3400, "Porções"], ["42", "Torresmo crocante", 3200, "Porções"], ["43", "Bolinho de bacalhau (6)", 3900, "Porções"], ["44", "Calabresa acebolada", 3600, "Porções"],
  ["51", "Picanha na chapa (2 pessoas)", 11900, "Pratos"], ["52", "Filé de tilápia", 5400, "Pratos"],
];
for (const [codigo, nome, precoCentavos, categoria] of novos) {
  await dono.call("POST", "/cardapio/produtos", { codigo, nome, precoCentavos, categoriaId: cat[categoria], ativo: true });
}
let produtos = await dono.call("GET", "/cardapio/produtos/gestao");
if (!Array.isArray(produtos)) produtos = await dono.call("GET", "/cardapio/produtos");
const lista = await dono.call("GET", "/cardapio/produtos");
const P = Object.fromEntries(lista.map((p) => [p.codigo, p]));

const ponto = await dono.call("POST", "/cardapio/grupos-opcao", { nome: "Ponto da carne", minimo: 1, maximo: 1, opcoes: [{ id: null, nome: "Mal passada", precoCentavos: 0 }, { id: null, nome: "Ao ponto", precoCentavos: 0 }, { id: null, nome: "Bem passada", precoCentavos: 0 }] });
const extras = await dono.call("POST", "/cardapio/grupos-opcao", { nome: "Adicionais", minimo: 0, maximo: 3, opcoes: [{ id: null, nome: "Cheddar", precoCentavos: 600 }, { id: null, nome: "Bacon", precoCentavos: 700 }, { id: null, nome: "Farofa da casa", precoCentavos: 400 }] });
if (ponto && extras) await dono.call("PUT", `/cardapio/produtos/${P["51"].id}/grupos-opcao`, { grupoIds: [ponto.id, extras.id] });
if (P["22"]) {
  const p = P["22"];
  await dono.call("PUT", `/cardapio/produtos/${p.id}`, { codigo: p.codigo, nome: p.nome, precoCentavos: p.precoCentavos, categoriaId: p.categoriaId, ativo: true, indisponivel: true, versao: p.versao });
}

// ---- tables
let mapa = await dono.call("GET", "/mesas/mapa");
const area = Object.fromEntries(mapa.areas.map((a) => [a.nome, a.id]));
const balcao = await dono.call("POST", "/mesas/areas", { nome: "Balcão" });
for (const n of ["7", "8", "9", "10", "11", "12"]) await dono.call("POST", "/mesas", { identificacao: n, capacidade: 4, areaId: Number(n) <= 9 ? area["Salão"] : area["Varanda"] });
for (const n of ["B1", "B2", "B3"]) await dono.call("POST", "/mesas", { identificacao: n, capacidade: 1, areaId: balcao?.id });
const mesas = await dono.call("GET", "/mesas");
const M = Object.fromEntries(mesas.map((m) => [m.identificacao, m.id]));

// ---- customers
const clientes = {};
for (const [chave, nome, telefone, email, documento] of [
  ["helena", "Helena Vasconcelos", "(31) 99645-1180", "helena.vasconcelos@exemplo.test", null],
  ["maria", "Dona Maria Aparecida", "(31) 98812-4471", null, null],
  ["beto", "Roberto Nogueira", "(31) 99102-7764", "beto.nogueira@exemplo.test", null],
  ["carla", "Carla Mendes", "(31) 98455-0932", "carla.mendes@exemplo.test", null],
  ["joao", "João Pedro Almeida", "(31) 99318-2205", null, null],
  ["sergio", "Sérgio Fontes", null, "sergio.fontes@exemplo.test", null],
]) {
  const c = await dono.call("POST", "/clientes", { nome, telefone, email, documento, consentimento: { concedido: true, finalidade: "atendimento", versaoDoTexto: "1" } });
  if (c) clientes[chave] = c.id;
}
for (const [chave, limite] of [["maria", 30000], ["beto", 50000], ["joao", 15000]]) await dono.call("PUT", `/clientes/${clientes[chave]}/fiado/limite`, { limiteCentavos: limite });
await dono.call("POST", `/clientes/${clientes.helena}/vouchers`, { voucherId: randomUUID(), valorCentavos: 5000, motivo: "Cortesia de aniversário" });

const metodos = await dono.call("GET", "/pagamentos/metodos");
console.log("metodos", metodos.map((m) => `${m.chave}:${m.nome}:${m.ativo}`).join(" | "));
const MT = Object.fromEntries(metodos.map((m) => [m.chave, m.id]));
// store credit ships inactive: switch it on so a "fiado" sale can be made
const credito = metodos.find((m) => m.chave === "conta-credito");
await dono.call("PUT", `/pagamentos/metodos/${credito.id}`, { nome: credito.nome, ativo: true });

// ---- cash register: one earlier shift closed with a shortage (history + pending approval), then the current one
async function abrirTurno(s, fundo) { return s.call("POST", "/caixa/turnos", { fundoCentavos: fundo }); }
await abrirTurno(dono, 15000);
await dono.call("POST", "/caixa/turnos/atual/suprimentos", { valorCentavos: 5000, motivo: "Reforço de troco", destino: "Cofre" });
await dono.call("POST", "/caixa/turnos/atual/sangrias", { valorCentavos: 3000, motivo: "Pagamento do gelo", destino: "Fornecedor" });
const contagens = metodos.filter((m) => m.ativo && !m.dinheiro && m.chave !== "conta-credito" && m.chave !== "vale").map((m) => ({ metodoId: m.id, contadoCentavos: 0 }));
let fechado = await dono.call("POST", "/caixa/turnos/atual/fechar", { contadoCentavos: 12500, contagens }, true);
if (!fechado) fechado = await dono.call("POST", "/caixa/turnos/atual/fechar", { contadoCentavos: 12500 });
await abrirTurno(dono, 20000);
await dono.call("POST", "/caixa/turnos/atual/suprimentos", { valorCentavos: 10000, motivo: "Reforço de troco", destino: "Cofre" });
await dono.call("POST", "/caixa/turnos/atual/sangrias", { valorCentavos: 8000, motivo: "Retirada para o cofre", destino: "Cofre" });
await dono.call("POST", "/caixa/turnos/atual/sangrias", { valorCentavos: 4500, motivo: "Compra de limão e gelo", destino: "Mercado" });
const operadorCaixa = await login("caixa");
await abrirTurno(operadorCaixa, 10000);
await operadorCaixa.call("POST", "/caixa/turnos/atual/suprimentos", { valorCentavos: 5000, motivo: "Moedas para troco", destino: "Cofre" });

// ---- comandas
const garcom = await login("garcom");
const garcom2 = await login("garcom2");
const C = {};
async function abrir(chave, quem, identificacao, mesa, pessoas, rodadas = []) {
  const c = await quem.call("POST", "/comandas", { identificacao: mesa ? null : identificacao, mesaId: mesa ? M[mesa] : null, pessoas });
  if (!c) return;
  C[chave] = { id: c.id, rodadas: [] };
  let versao = c.versao;
  for (const itens of rodadas) {
    const rodadaId = randomUUID();
    const r = await quem.call("POST", `/comandas/${c.id}/rodadas`, { rodadaId, versao, itens: itens.map(([cod, quantidade, observacao, extra]) => ({ produtoId: P[cod].id, quantidade, observacao: observacao ?? null, ...extra })) });
    if (!r) break;
    C[chave].rodadas.push(rodadaId);
    versao = (await atual(c.id)).versao;
  }
}
async function atual(id) { return (await dono.call("GET", "/comandas")).find((c) => c.id === id); }
async function conta(id) { return dono.call("GET", `/comandas/${id}/conta`); }

const grupoOpcoes = await dono.call("GET", `/cardapio/produtos/${P["51"].id}/grupos-opcao`);
const picanha = grupoOpcoes?.length ? { opcaoIds: [grupoOpcoes[0].opcoes[1].id, grupoOpcoes[1].opcoes[1].id] } : {};

await abrir("mesa1", garcom2, null, "1", 4, [[["12", 4], ["41", 1]], [["12", 4], ["43", 1, "Sem pimenta"]]]);
await abrir("mesa2", garcom2, null, "2", 2, [[["31", 2], ["42", 1]]]);
await abrir("mesa4", garcom, null, "4", 6, [[["51", 1, "Mandar com pratos extras", picanha], ["22", 0]].filter((i) => i[1] > 0), [["13", 3], ["REFRI", 2]]]);
await abrir("mesa7", garcom, null, "7", 3, [[["21", 6], ["44", 1]]]);
await abrir("mesa12", dono, null, "12", 5, [[["12", 5], ["32", 2], ["41", 2]], [["11", 3], ["AGUA", 2]]]);
await abrir("balcao", garcom2, null, "B3", 1, [[["11", 5], ["43", 1]], [["11", 3]]]);
await abrir("beto", dono, "Aniversário do Beto", null, 12, [[["12", 12], ["51", 2, null, picanha], ["41", 3]], [["31", 4], ["32", 3]]]);
await abrir("helena", garcom2, "Helena", null, 2, [[["32", 2], ["42", 1]]]);
await abrir("mesa9", garcom, null, "9", 2, [[["52", 2], ["22", 0], ["REFRI", 2]].filter((i) => i[1] > 0)]);
await abrir("vazia", dono, "Seu Jorge", null, 1);

// account requested (waiting for payment)
for (const k of ["mesa2", "mesa7"]) await dono.call("POST", `/comandas/${C[k].id}/pedir-conta`);

// partial payment
async function receber(k, linhas) {
  const atualizada = await conta(C[k].id);
  return dono.call("POST", `/comandas/${C[k].id}/recebimentos`, { versao: atualizada.versao, linhas: linhas.map((l) => ({ pagamentoId: randomUUID(), gorjetaCentavos: null, divisaoId: null, divisaoParte: null, ...l })) });
}
await receber("mesa12", [{ metodoId: MT.pix, recebidoCentavos: 8000 }]);

// paid and closed (history, cash movements), one in cash, one card + one fiado
async function pagarEFechar(k, linhas) {
  const x = await conta(C[k].id);
  const r = await receber(k, linhas(x.saldoCentavos ?? x.totalCentavos));
  if (r) {
    const y = await conta(C[k].id);
    if (y && y.estado !== "fechada") await dono.call("POST", `/comandas/${C[k].id}/fechar`, { versao: y.versao });
  }
}
await abrir("paga1", garcom2, null, "3", 2, [[["12", 2], ["41", 1]]]);
await abrir("paga2", garcom2, null, "5", 3, [[["31", 3], ["44", 1]]]);
await abrir("fiadoMaria", dono, "Dona Maria", null, 1, [[["21", 4], ["42", 1]]]);
await abrir("fiadoBeto", dono, "Beto almoço", null, 2, [[["51", 1, null, picanha], ["REFRI", 2]]]);
await pagarEFechar("paga1", (v) => [{ metodoId: MT.dinheiro, recebidoCentavos: Number(v) }]);
await pagarEFechar("paga2", (v) => [{ metodoId: MT.credito, recebidoCentavos: Number(v) }]);
for (const [k, cli] of [["fiadoMaria", "maria"], ["fiadoBeto", "beto"]]) {
  const c = await atual(C[k].id);
  if (c) await dono.call("PUT", `/comandas/${c.id}/cliente`, { versao: c.versao, clienteId: clientes[cli] });
  await pagarEFechar(k, (v) => [{ metodoId: MT["conta-credito"], recebidoCentavos: Number(v), clienteId: clientes[cli] }]);
}
await dono.call("POST", `/clientes/${clientes.beto}/fiado/recebimentos`, { recebimentoId: randomUUID(), metodoId: MT.pix, valorCentavos: 5000 });
// open comanda with a linked customer
{
  const c = await atual(C.helena.id);
  await dono.call("PUT", `/comandas/${c.id}/cliente`, { versao: c.versao, clienteId: clientes.helena });
}

// ---- promotions
const agora = new Date();
const dias = [0, 1, 2, 3, 4, 5, 6];
const promo = (nome, tipo, extra) => dono.call("POST", "/promocoes", { nome, tipo, percentual: null, valorCentavos: null, todasAsUnidades: false, ativo: true, validoDe: null, validoAte: null, diasDaSemana: dias, horaInicio: null, horaFim: null, ...extra });
await promo("Happy hour do chope", "percentual", { percentual: 20, diasDaSemana: [1, 2, 3, 4, 5], horaInicio: "17:00", horaFim: "20:00", produtos: [{ produtoId: P["11"].id, quantidade: null }, { produtoId: P["12"].id, quantidade: null }] });
await promo("Quarta do petisco", "valor", { valorCentavos: 600, diasDaSemana: [3], produtos: [{ produtoId: P["41"].id, quantidade: null }, { produtoId: P["42"].id, quantidade: null }] });
await promo("Combo balde + fritas", "combo", { valorCentavos: 8900, produtos: [{ produtoId: P["21"].id, quantidade: 5 }, { produtoId: P["41"].id, quantidade: 1 }] });
await promo("Domingo da caipirinha", "percentual", { percentual: 15, ativo: false, diasDaSemana: [0], produtos: [{ produtoId: P["31"].id, quantidade: null }] });

// ---- agenda: week open every day, one exception
const agenda = await dono.call("GET", "/agenda");
console.log("agenda", JSON.stringify(agenda)?.slice(0, 600));
const semana = [0, 1, 2, 3, 4, 5, 6].map(() => ({ abre: "11:00", fecha: "02:00" }));
await dono.call("PUT", "/agenda/semana", { semana, motivo: "Horário de verão do salão" });
const d = (n) => new Date(agora.getTime() + n * 86400000).toLocaleDateString("en-CA", { timeZone: "America/Sao_Paulo" });
await dono.call("PUT", "/agenda/excecoes", { excecoes: [{ dia: d(26), janela: null }, { dia: d(32), janela: { abre: "18:00", fecha: "03:00" } }], motivo: "Feriados" });

// ---- reservations of the current operating day
const em = (min) => new Date(Math.ceil((agora.getTime() + min * 60000) / 900000) * 900000).toISOString();
const R = {};
for (const [k, nome, telefone, pessoas, min, mesa, observacao] of [
  ["souza", "Família Souza", "(31) 99871-2204", 6, 30, "10", "Aniversário: vão trazer o bolo. Cadeira de criança."],
  ["carlos", "Carlos Andrade", "(31) 98123-4455", 2, 45, "8", null],
  ["marina", "Marina Lopes", null, 4, 75, "11", "Prefere a varanda."],
  ["time", "Time de quinta", "(31) 99200-1188", 10, 105, null, "Juntar duas mesas."],
  ["bruna", "Bruna Lima", "(31) 99555-0301", 3, 15, "6", null],
  ["pedro", "Pedro Henrique", null, 2, 20, null, null],
]) {
  const r = await dono.call("POST", "/reservas", { nome, telefone, pessoas, horario: em(min), mesaId: mesa ? M[mesa] : null, observacao });
  if (r) R[k] = r.id;
}
if (R.bruna) await dono.call("POST", `/reservas/${R.bruna}/chegou`);
if (R.pedro) await dono.call("POST", `/reservas/${R.pedro}/cancelar`);

// ---- one invite (People screen)
const garconsPerfil = Array.isArray(perfis) ? perfis.find((p) => /gar/i.test(p.nome)) : null;
await dono.call("POST", "/convites", { email: "marina.alves@bar-a.test", nome: "Marina Alves", perfilId: garconsPerfil?.id, unidadeInicialId: seed.unidadeCentroA });

// ---- ages (throwaway database only): push openings and rounds back so the list shows open, stalled and waiting states
const idade = { mesa1: [70, 6], mesa2: [95, 30], mesa4: [55, 8], mesa7: [130, 25], mesa12: [150, 75], balcao: [64, 3], beto: [125, 52], helena: [18, 4], mesa9: [48, 47], vazia: [2, null], paga1: [190, 150], paga2: [170, 110], fiadoMaria: [210, 180], fiadoBeto: [230, 200] };
let sql = "";
for (const [k, [aberta, ultima]] of Object.entries(idade)) {
  if (!C[k]) continue;
  sql += `update comandas set aberta_em = now() - interval '${aberta} minutes' where id = '${C[k].id}';\n`;
  sql += `update comandas set conta_pedida_em = now() - interval '5 minutes' where id = '${C[k].id}' and conta_pedida_em is not null;\n`;
  C[k].rodadas.forEach((r, i) => {
    const n = C[k].rodadas.length;
    const min = n === 1 ? ultima : Math.round(aberta - 2 - ((aberta - 2 - ultima) * i) / (n - 1));
    sql += `update rodadas set enviada_em = now() - interval '${min} minutes' where id = '${r}';\n`;
  });
}
sql += "update turnos_caixa set aberto_em = now() - interval '9 hours', fechado_em = now() - interval '5 hours' where fechado_em is not null;\n";
sql += "update turnos_caixa set aberto_em = now() - interval '4 hours 12 minutes' where fechado_em is null;\n";
try {
  execFileSync("docker", ["exec", "-i", "f4visual-db-1", "psql", "-q", "-v", "ON_ERROR_STOP=1", "-U", "flow4tech", "-d", "flow4tech"], { input: sql, stdio: ["pipe", "pipe", "pipe"] });
} catch (e) {
  problems.push(`backdating: ${e.stderr}`);
}

writeFileSync(`${OUT}/data-ids.json`, JSON.stringify({ comandas: C, clientes, mesas: M, reservas: R, produtos: Object.fromEntries(Object.entries(P).map(([k, v]) => [k, v.id])), problems }, null, 2));
console.log("done; problems:", problems.length);
