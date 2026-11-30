// The list of pairs (app screen <-> prototype screen). app: how to reach it in the real app; proto: how to reach it in the prototype.
// app.user: account used (null = anonymous). proto: [hash, ...steps]. Steps get (page) for the app and (frame, page) for the prototype.
import { SENHA, seed, ids } from "./lib.mjs";

const DONO = "dono@bar-a.test";
const DONO_B = "dono@bar-b.test";
const wait = (ms = 450) => (p) => (p.page ? p.page() : p).waitForTimeout(ms);

// ---- app steps
const click = (name, exact = true) => async (p) => { await p.getByRole("button", { name, exact }).first().click(); await p.waitForTimeout(350); };
const tab = (name) => async (p) => { await p.getByRole("tab", { name }).or(p.getByRole("button", { name, exact: true })).first().click(); await p.waitForTimeout(500); };
const dialog = async (p) => { await p.getByRole("dialog").last().waitFor({ state: "visible" }); await p.waitForTimeout(500); };
const text = (t) => async (p) => { await p.getByText(t).first().waitFor({ state: "visible" }); };
const more = (item) => [click("Mais"), click(item), dialog];
const cm = (k) => () => `/salao/comanda/${ids().comandas[k].id}`;
const cli = (k, extra = "") => () => `/gestao/clientes?cliente=${ids().clientes[k]}${extra}`;
const a = (user, path, ...steps) => ({ user, path, steps });

// ---- prototype steps
const t = (label) => async (f) => { await f.locator("button:visible", { hasText: label }).last().click(); };
const first = (label) => async (f) => { await f.locator("button:visible", { hasText: label }).first().click(); };
const label = (name) => async (f) => { await f.getByRole("button", { name }).filter({ visible: true }).first().click(); };
const W = "m=web&profile=dono";
const M = "m=mobile&profile=garcom";
const MD = "m=mobile&profile=dono";
const OPEN = `${W}&open=3`;
const CONTA = [OPEN, t("Fechar conta →")];
const entry = (who) => async (_f, page) => { await page.locator(`#entry [data-pick="${who}"]`).click(); };

const S = [];
/** d = 1440x900, p = 390x844. A missing side is "" in the manifest, with the note. */
const add = (id, screen, def) => S.push({ id, screen, ...def });

// ================= entry
add("01-entrar-email", "Entrar (e-mail)", { app: a(null, "/salao/entrar", async (p) => p.getByLabel("Usuário ou e-mail").fill(DONO)), d: ["m=web&entry=1", entry("dono")], p: ["m=mobile&entry=1", entry("dono")], note: "Prototype login is reached through a profile chooser (listed as prototype-only)." });
add("02-entrar-usuario", "Entrar (usuário + código da organização)", { app: a(null, "/salao/entrar", async (p) => p.getByLabel("Usuário ou e-mail").fill("garcom")), d: ["m=web&entry=1", entry("garcom")], p: ["m=mobile&entry=1", entry("garcom")], note: "The prototype has no organization code field." });
add("03-entrar-erro", "Entrar (erro de senha)", { app: a(null, "/salao/entrar", async (p) => { await p.getByLabel("Usuário ou e-mail").fill("ninguem@bar-a.test"); await p.getByLabel("Senha", { exact: true }).fill("senha-errada-errada"); await p.getByRole("button", { name: "Entrar" }).click(); await p.getByRole("alert").first().waitFor(); }), note: "The prototype has no failed-login state (any password signs in)." });
add("04-trocar-senha", "Trocar senha provisória", { app: { user: "novato", temporary: true, path: null, steps: [text("Escolha sua senha")] }, note: "No prototype screen for the forced password change (only a sentence on the login screen)." });
add("05-unidade", "Escolha de unidade", { app: a("gerente", null, text("Escolha a unidade")), d: [W, async (f) => { await f.getByText("Bar do Zé").first().click(); }], p: [MD, async (f) => { await f.locator("[aria-label*='nidade']:visible").first().click(); }], note: "App: full screen after login. Prototype: unit switcher (menu on web, sheet on phone) inside the shell; closest counterpart." });
add("06-sem-unidade", "Conta sem unidade", { app: a("semunidade", null, text("Sem unidade")), note: "No prototype screen." });

// ================= comandas list / shell
add("10-comandas", "Comandas: lista (dono) e shell", { dark: true, app: a(DONO, "/salao"), d: [W], p: [`${MD}&tab=com`], note: "App owner list vs prototype owner list." });
add("11-comandas-garcom", "Comandas: lista (garçom)", { app: a("garcom2", "/salao"), d: ["m=web&profile=garcom"], p: [M] });
add("12-comandas-caixa", "Comandas: lista (caixa, turno aberto)", { app: a("caixa", "/salao"), d: ["m=web&profile=caixa"], p: ["m=mobile&profile=caixa&tab=com"] });
add("13-comandas-vazia", "Comandas: vazia", { app: a(DONO_B, "/salao", text("Nenhuma comanda aberta")), d: [`${W}&empty=1`], p: [`${M}&empty=1`] });
add("14-comandas-busca-sem-resultado", "Comandas: busca sem resultado", { app: a(DONO, "/salao", async (p) => p.getByLabel("Buscar comanda").fill("xyzxyz")), p: [M, async (f) => { await f.locator("input:visible").first().fill("xyzxyz"); }], note: "The web prototype has no search field on the list (screen search is Ctrl+K)." });
add("15-comandas-filtro-aguardando", "Comandas: filtro Aguardando", { app: a(DONO, "/salao", async (p) => { await p.getByRole("button", { name: /^Aguardando/ }).click(); }), d: [W, first("Aguardando")], p: [`${MD}&tab=com`, first("Aguardando")] });
add("16-comandas-sem-conexao", "Comandas: sem conexão", { app: { ...a(DONO, "/salao", async (p) => { await p.context().setOffline(true); await p.getByText("Sem conexão", { exact: false }).first().waitFor(); }), fresh: true }, d: [`${W}&err=1`], p: [`${M}&offline=1`], note: "Web prototype shows a load-error banner (err=1); phone prototype shows offline=1." });
add("17-nova-comanda", "Nova comanda", { app: a(DONO, "/salao", click("Nova comanda"), dialog), d: [W, label(/^Nova comanda/)], p: [`${M}&sheet=keypad`] });
add("18-nova-comanda-nome", "Nova comanda: dar um nome", { res: ["p"], app: a("garcom2", "/salao", click("Nova comanda"), click("Dar um nome"), dialog), p: [`${M}&sheet=name`], note: "On the computer the app and prototype use one single field (see 17-nova-comanda)." });
add("19-nova-comanda-mesa-ocupada", "Nova comanda: mesa já ocupada", { app: a(DONO, "/salao", click("Nova comanda"), async (p) => { const d = p.getByRole("dialog"); const campo = d.getByLabel("Mesa ou nome"); if (await campo.count()) await campo.fill("1"); else await d.getByRole("button", { name: "1", exact: true }).click(); await d.getByRole("button", { name: "OK", exact: true }).click(); await p.getByText("já está ocupada").first().waitFor(); await p.waitForTimeout(400); }), d: [W, label(/^Nova comanda/), async (f, page) => { await page.keyboard.type("1"); }], p: [`${M}&sheet=keypad`, async (f) => { await f.getByRole("button", { name: "3", exact: true }).filter({ visible: true }).click(); }], note: "Prototype has no confirmation dialog: it shows the typed table in the same sheet (Enter opens the existing comanda)." });

// ================= comanda
add("20-comanda-aberta", "Comanda aberta", { dark: true, app: a(DONO, cm("mesa1"), text("Mesa 1")), d: [OPEN], p: [`${M}&c=12`], note: "Prototype web: large window over the list; app: side panel next to the list." });
add("21-comanda-vazia-ultima-vez", "Comanda sem itens", { app: a(DONO, cm("vazia"), text("Seu Jorge")), note: "No prototype hash for an empty comanda." });
add("22-comanda-rodada-pendente", "Comanda com rodada não enviada", { app: { ...a(DONO, cm("mesa4"), click("Adicionar Chope Pilsen 500ml"), click("Adicionar Chope Pilsen 500ml"), click("Adicionar Porção de fritas"), wait()), fresh: true }, d: [OPEN, t("Chope Pilsen 500ml"), t("Porção de fritas")], p: [`${M}&c=12&pend=1`] });
add("23-enviar-rodada", "Enviar rodada (folha)", { app: { ...a(DONO, cm("mesa4"), click("Adicionar Chope Pilsen 500ml"), click("Adicionar Porção de fritas"), click("Enviar"), dialog), fresh: true }, p: [`${M}&c=12&pend=1&sheet=send`], note: "Web prototype sends directly with Enter/the Enviar button (no sheet)." });
add("24-quantidade", "Quantidade (teclado)", { app: { ...a(DONO, cm("mesa4"), click("Adicionar Chope Pilsen 500ml"), click("Ajustar Chope Pilsen 500ml"), dialog), fresh: true }, p: [`${M}&c=12&sheet=qty`], note: "Web prototype has only -1/+1 and a typed quantity in the search ('3 chope')." });
add("25-opcoes-do-produto", "Opções/adicionais do produto", { app: a(DONO, cm("mesa1"), async (p) => { await p.getByRole("button", { name: /^Opções de Picanha/ }).click(); }, dialog), note: "No options sheet in the prototype comanda: adding Picanha stages it directly." });
add("26-teclado-codigo", "Teclado numérico de código do produto", { app: a(DONO, cm("mesa1"), async (p) => { await p.getByRole("button", { name: /teclado numérico/ }).click(); await p.waitForTimeout(500); }), note: "No prototype counterpart." });
add("27-busca-de-produto", "Busca de produto na comanda", { app: a(DONO, cm("mesa1"), async (p) => { await p.getByLabel("Buscar produto").fill("cho"); await p.waitForTimeout(600); }), d: [OPEN, async (f) => { await f.locator("input[placeholder^='Produto']").fill("cho"); }], p: [`${M}&c=12`, async (f) => { const b = f.getByRole("button", { name: /Buscar produto/ }).filter({ visible: true }); if (await b.count()) await b.first().click(); await f.locator("input:visible").first().fill("cho"); }] });
add("28-comanda-mais-acoes", "Comanda: menu Mais ações", { app: a(DONO, cm("mesa12"), click("Mais"), dialog), d: [`${W}&view=table`, async (f) => { await f.getByRole("button", { name: "Ações de Mesa 12" }).click(); }], note: "Prototype keeps comanda actions in the window header; the nearest menu is the row menu of the Comandas table view." });
add("29-item-cancelar", "Cancelar item", { app: a(DONO, cm("mesa1"), click("Cancelar Porção de fritas"), dialog), d: [OPEN, first("Cancelar item")], p: [`${M}&c=12&sheet=cancel`] });
add("30-item-alterar", "Alterar item", { app: a(DONO, cm("mesa1"), click("Alterar Porção de fritas"), dialog), p: [`${M}&c=12&pend=1`, async (f) => { await f.locator("[aria-label^='Observação de']:visible").first().click(); }], note: "Phone prototype counterpart is the observation of a staged item (needs pend=1); web prototype has inline -1/+1 only." });
add("31-item-desconto", "Desconto/cortesia/brinde no item", { app: a(DONO, cm("mesa1"), click("Desconto em Porção de fritas"), dialog), note: "The prototype has no per-item discount (only bill discount in the Conta tab)." });
add("32-comanda-desconto", "Desconto na comanda", { app: a(DONO, cm("mesa12"), ...more("Desconto na comanda")), d: [...CONTA, async (f) => { await f.locator("[data-disc-edit]").first().click(); }], note: "Prototype: inline discount row in the Conta tab." });
add("33-transferir-itens", "Transferir itens", { app: a(DONO, cm("mesa12"), ...more("Transferir itens")), note: "The prototype has a Transferir entry in the table row menu (see the 28 prototype image) but answers 'ação não simulada': there is no transfer screen to compare." });
add("34-separar-itens", "Separar itens", { app: a(DONO, cm("mesa12"), ...more("Separar itens")), note: "No prototype counterpart." });
add("35-juntar-comandas", "Juntar comandas", { app: a(DONO, cm("mesa12"), ...more("Juntar comandas")), note: "No prototype counterpart found." });
add("36-dividir-conta", "Dividir a conta", { app: a(DONO, cm("mesa1"), ...more("Dividir a conta")), d: [...CONTA, first("Dividir")], p: [`${MD}&c=12&sheet=close`, label("Dividir em 3")] });
add("37-estornar-pagamento", "Estornar pagamento", { app: a(DONO, cm("mesa12"), ...more("Estornar pagamento")), d: [...CONTA, t("Receber R$"), async (f) => { await f.locator("[data-est]").first().click(); }], note: "Prototype: inline reason under 'Já recebido' in the Conta tab (a payment is received first)." });
add("38-renomear-comanda", "Renomear comanda", { app: a(DONO, cm("mesa1"), ...more("Renomear comanda")), d: [OPEN, label("Renomear comanda")], note: "Prototype: inline rename in the header." });
add("39-pessoas-observacao", "Pessoas e observação", { app: a(DONO, cm("mesa1"), ...more("Pessoas e observação")), note: "No prototype counterpart." });
add("40-trocar-garcom", "Trocar de garçom", { app: a(DONO, cm("mesa1"), ...more("Trocar de garçom")), note: "No prototype counterpart." });
add("41-historico", "Histórico da comanda", { app: a(DONO, cm("mesa1"), ...more("Histórico")), d: [OPEN, first("Histórico")] });
add("42-cancelar-comanda", "Cancelar comanda", { app: a(DONO, cm("mesa1"), ...more("Cancelar comanda")), d: [OPEN, first("Cancelar comanda")] });
add("43-vincular-cliente", "Cliente da comanda", { app: a(DONO, cm("helena"), text("Helena")), d: [OPEN, first("Cliente")], note: "Comanda has a linked customer (Helena) but the app screen shows no customer chip nor a '+ Cliente' control (linking is done from the client record, 89); prototype shows the '+ Cliente' picker." });
add("44-pre-conta", "Pré-conta", { app: a(DONO, cm("mesa1"), click("Ver pré-conta"), dialog, wait(700)), d: [OPEN, first("Pré-conta")], note: "Phone prototype has no pre-bill screen." });
add("45-fechar-conta", "Fechar conta", { app: a(DONO, cm("mesa1"), click("Fechar conta"), dialog, wait(600)), d: CONTA, p: [`${MD}&c=12&sheet=close`] });
add("46-fechar-conta-dinheiro", "Fechar conta: dinheiro", { app: a(DONO, cm("mesa1"), click("Fechar conta"), dialog, async (p) => { await p.getByRole("dialog").getByRole("button", { name: "Dinheiro", exact: true }).click(); await p.waitForTimeout(500); }), d: [...CONTA, first("Dinheiro")], p: [`${MD}&c=12&sheet=close`, first("Dinheiro")] });
add("47-fechar-conta-parcial", "Fechar conta com pagamento parcial", { app: a(DONO, cm("mesa12"), click("Fechar conta"), dialog, wait(600)), d: [...CONTA, t("Dividir"), t("Receber R$")], note: "Mesa 12 already has a Pix payment; prototype receives one share first." });
add("48-fila-offline", "Fila de ações sem conexão", { app: { ...a("garcom2", cm("mesa1"), async (p) => { await p.context().setOffline(true); await p.getByRole("button", { name: "Adicionar Chope Pilsen 500ml", exact: true }).click(); await p.getByRole("button", { name: "Enviar", exact: true }).click(); await p.getByRole("button", { name: "Enviar agora" }).click(); await p.waitForTimeout(1500); }), fresh: true }, p: [`${M}&c=12&sheet=queue&offline=1&pend=1`], note: "Web prototype has no offline queue." });
add("49-recibo", "Comanda fechada: recibo/comprovante", { app: a(DONO, cm("paga1"), wait(900)), d: [...CONTA, t("Receber R$"), async (f) => { await f.locator("button:visible", { hasText: "Fechar comanda" }).last().click(); }], note: "App: receipt shown when a closed comanda is opened by its address. Prototype: state right after 'Fechar comanda' (it has no on-screen receipt)." });

// ================= tables
add("50-mesas", "Mesas: mapa", { app: a(DONO, "/salao/mesas"), d: [`${W}&screen=mesas`], p: [`${M}&tab=more&sub=mesas`] });
add("51-mesa-ocupada", "Mesas: mesa ocupada", { app: a(DONO, "/salao/mesas", async (p) => { await p.getByRole("button", { name: /^Mesa 1, há/ }).click(); }, dialog), d: [`${W}&screen=mesas&mesa=12`], p: [`${M}&tab=more&sub=mesas`, async (f) => { await f.getByRole("button", { name: /^Mesa 3, Ocupada/ }).click(); }] });
add("52-mesa-trocar", "Mesas: mudar de mesa", { app: a(DONO, "/salao/mesas", async (p) => { await p.getByRole("button", { name: /^Mesa 1, há/ }).click(); }, async (p) => { await p.getByRole("button", { name: /^Trocar de mesa a comanda/ }).click(); await p.waitForTimeout(600); }), d: [`${W}&screen=mesas&mesa=12`, first("Mudar de mesa")] });
add("53-mesa-reservada", "Mesas: mesa reservada", { app: a(DONO, "/salao/mesas", async (p) => { await p.getByRole("button", { name: /^Mesa 10, reserva/ }).click(); }, dialog), d: [`${W}&screen=mesas&mesa=4`], p: [`${M}&tab=more&sub=mesas`, async (f) => { await f.getByRole("button", { name: /^Mesa 4, Reservada/ }).click(); }] });

// ================= cash register
add("60-caixa-aberto", "Caixa aberto (dono)", { dark: true, app: a(DONO, "/salao/caixa", text("Caixa aberto")), d: ["m=web&profile=caixa&screen=caixa"], p: ["m=web&profile=caixa&screen=caixa"], noteP: "The phone prototype has no cash screen: this is the web prototype at 390 px." });
add("61-caixa-operador", "Caixa aberto (perfil Caixa)", { app: a("caixa", "/salao/caixa", wait(600)), d: ["m=web&profile=caixa&screen=caixa"], p: ["m=web&profile=caixa&screen=caixa"], noteP: "Web prototype at 390 px." });
add("62-caixa-fechado", "Caixa fechado", { app: a(DONO_B, "/salao/caixa", text("Caixa fechado")), d: [`${W}&screen=caixa`], p: [`${W}&screen=caixa`], noteP: "Web prototype at 390 px." });
add("63-suprimento", "Caixa: suprimento", { app: a(DONO, "/salao/caixa", click("Suprimento"), dialog), d: ["m=web&profile=caixa&screen=caixa", first("Suprimento")], p: ["m=web&profile=caixa&screen=caixa", first("Suprimento")], noteP: "Web prototype at 390 px." });
add("64-sangria", "Caixa: sangria", { app: a(DONO, "/salao/caixa", click("Sangria"), dialog), d: ["m=web&profile=caixa&screen=caixa", first("Sangria")], p: ["m=web&profile=caixa&screen=caixa", first("Sangria")], noteP: "Web prototype at 390 px." });
add("65-fechar-caixa", "Caixa: fechar (dono, conferência aberta)", { app: a(DONO, "/salao/caixa", click("Fechar caixa"), dialog), d: ["m=web&profile=caixa&screen=caixa", first("Fechar caixa")], p: ["m=web&profile=caixa&screen=caixa", first("Fechar caixa")], noteP: "Web prototype at 390 px." });
add("66-fechar-caixa-cego", "Caixa: fechar (perfil Caixa, conferência cega)", { app: a("caixa", "/salao/caixa", click("Fechar caixa"), dialog), d: ["m=web&profile=caixa&screen=caixa", first("Fechar caixa")], p: ["m=web&profile=caixa&screen=caixa", first("Fechar caixa")], noteP: "Web prototype at 390 px." });
add("67-caixa-estornar-escolher", "Caixa: estornar (escolher comanda)", { app: a(DONO, "/salao/caixa", click("Estornar pagamento"), dialog), note: "No prototype counterpart." });
add("68-caixa-diferenca", "Caixa: diferença a aprovar", { app: a(DONO, "/salao/caixa", async (p) => { await p.getByRole("button", { name: /^Caixa de/ }).first().click(); }, dialog), d: [`${W}&screen=caixa&jtab=aprov`], p: [`${W}&screen=caixa&jtab=aprov`], noteP: "Web prototype at 390 px." });

// ================= menu
add("70-cardapio", "Cardápio: produtos", { app: a(DONO, "/salao/cardapio"), d: [`${W}&screen=cardapio&ctab=prod`], p: [`${W}&screen=cardapio&ctab=prod`], noteP: "Web prototype at 390 px." });
add("71-cardapio-preco", "Cardápio: preço do produto", { app: a(DONO, "/salao/cardapio", click("Preço de Porção de fritas"), dialog), d: [`${W}&screen=cardapio&ctab=prod&produto=12&ptab=preco`], p: [`${W}&screen=cardapio&ctab=prod&produto=12&ptab=preco`], noteP: "Web prototype at 390 px." });
add("72-cardapio-importar", "Cardápio: importar planilha", { app: a(DONO, "/salao/cardapio/importar", text("Importar cardápio")), note: "The prototype has no menu import screen." });
add("73-cardapio-importar-erros", "Cardápio: prévia da importação com erros", { app: a(DONO, "/salao/cardapio/importar", async (p) => { await p.getByLabel("Arquivo da planilha").setInputFiles({ name: "cardapio.csv", mimeType: "text/csv", buffer: Buffer.from("tipo;codigo;nome;preco;categoria;grupo;minimo;maximo\ncategoria;;Sucos;;;;;\nproduto;61;Suco de laranja;12,00;Sucos;;;\nproduto;63;;abc;Drinks;;;\nproduto;64;Água de coco;9,00;Categoria que não existe;;;\n") }); await p.getByText("cardapio.csv").first().waitFor(); await p.waitForTimeout(1500); }), note: "The prototype has no menu import screen." });
add("73b-cardapio-importar-previa", "Cardápio: prévia da importação válida", { app: a(DONO, "/salao/cardapio/importar", async (p) => { await p.getByLabel("Arquivo da planilha").setInputFiles({ name: "cardapio.csv", mimeType: "text/csv", buffer: Buffer.from("tipo;codigo;nome;preco;categoria;grupo;minimo;maximo\ncategoria;;Sucos;;;;;\nproduto;61;Suco de laranja;12,00;Sucos;;;\nproduto;62;Água de coco;9,00;Sucos;;;\nproduto;41;Porção de fritas;36,00;Porções;;;\n") }); await p.getByText("cardapio.csv").first().waitFor(); await p.waitForTimeout(1500); }), note: "The prototype has no menu import screen." });
add("74-cardapio-vazio", "Cardápio: vazio", { app: a(DONO_B, "/salao/cardapio", wait(600)), note: "Organization B still has no products. No prototype empty state." });

// ================= people / profiles
add("75-pessoas", "Pessoas (usuários)", { app: a(DONO, "/salao/pessoas"), d: [`${W}&screen=usuarios`], p: [`${W}&screen=usuarios`], noteP: "Web prototype at 390 px." });
add("76-pessoa-ficha", "Pessoas: ficha de uma pessoa", { app: a(DONO, "/salao/pessoas", async (p) => { await p.getByRole("button", { name: /^Garcom da Casa/ }).click(); }, dialog), d: [`${W}&screen=usuarios&user=u3`], p: [`${W}&screen=usuarios&user=u3`], noteP: "Web prototype at 390 px." });
add("77-perfis", "Perfis: por perfil (Garçom)", { app: a(DONO, "/gestao/perfis", click("Garçom"), wait()), d: [`${W}&screen=perfis&perfil=garcom`], p: [`${W}&screen=perfis&perfil=garcom`], noteP: "Web prototype at 390 px." });
add("78-perfis-matriz", "Perfis: matriz comparativa", { app: a(DONO, "/gestao/perfis?view=matriz", wait()), d: [`${W}&screen=perfis&view=matriz`], p: [`${W}&screen=perfis&view=matriz`], noteP: "Web prototype at 390 px." });

// ================= management
add("80-central", "Central de comandas (cartões)", { app: a(DONO, "/gestao/comandas", text("Central de comandas")), d: [W], p: [W], note: "Prototype counterpart is the web Comandas screen (the app splits it into /salao and /gestao/comandas).", noteP: "Web prototype at 390 px." });
add("81-central-tabela", "Central de comandas (tabela)", { app: a(DONO, "/gestao/comandas", click("Tabela"), wait()), d: [`${W}&view=table`], p: [`${W}&view=table`], noteP: "Web prototype at 390 px." });
add("82-central-vazio-filtro", "Central: filtro sem resultado", { app: a(DONO, "/gestao/comandas", async (p) => { await p.getByRole("textbox", { name: "Número" }).fill("99"); await p.keyboard.press("Enter"); await p.getByText("Nenhuma comanda aberta com estes filtros.").waitFor(); }), note: "No prototype hash for an empty filter result." });
add("83-central-estornar", "Central: estornar pagamento", { app: a(DONO, "/gestao/comandas", click("Estornar pagamento da comanda #5"), dialog), note: "No prototype counterpart." });
const AG = [`${W}&screen=configuracoes&unit=centro&ctab=cad`, async (f) => { await f.getByRole("button", { name: "Horário de funcionamento" }).or(f.getByRole("tab", { name: "Horário de funcionamento" })).or(f.locator("a", { hasText: "Horário de funcionamento" })).first().click(); }];
add("84-agenda", "Agenda de funcionamento", { app: a(DONO, "/gestao/agenda", text("Semana padrão")), d: AG, p: AG, note: "Prototype: Configurações > Unidade > Horário de funcionamento.", noteP: "Web prototype at 390 px." });
const CL = (h, ...s) => [`${W}&screen=clientes${h}`, ...s];
const both = (id, screen, app, proto, extra = {}) => add(id, screen, { app, d: proto, p: proto, noteP: "Web prototype at 390 px.", ...extra });
both("85-clientes", "Clientes: lista", a(DONO, "/gestao/clientes"), CL("&ltab=cli"));
both("86-clientes-fiado", "Clientes: fiado", a(DONO, "/gestao/clientes?ltab=fiado", wait()), CL("&ltab=fiado"));
both("87-cliente-novo", "Clientes: novo cliente", a(DONO, "/gestao/clientes", click("Novo cliente"), dialog), CL("&ltab=cli", first("Novo cliente")));
both("88-cliente-cadastro", "Cliente: cadastro", a(DONO, cli("maria"), dialog), CL("&cliente=c1&ktab=cad"));
both("89-cliente-comandas", "Cliente: comandas", a(DONO, cli("maria"), dialog, tab("Comandas")), CL("&cliente=c1&ktab=hist"), { note: "Prototype tab is 'Histórico'; its 'Resumo' tab has no app counterpart." });
both("90-cliente-fiado", "Cliente: fiado", a(DONO, cli("maria", "&ktab=fiado"), dialog, wait(600)), CL("&cliente=c1&ktab=fiado"));
add("91-cliente-vouchers", "Cliente: vouchers", { app: a(DONO, cli("helena"), dialog, tab("Vouchers")), note: "The prototype has no vouchers tab." });
both("92-cliente-privacidade", "Cliente: privacidade", a(DONO, cli("helena"), dialog, tab("Privacidade")), CL("&cliente=c1&ktab=priv"));
both("93-fiado-receber", "Fiado: receber pagamento", { ...a(DONO, "/gestao/clientes?ltab=fiado", click("Receber de Roberto Nogueira"), dialog), only: { p: cli("beto", "&ktab=fiado") }, stepsP: [dialog, click("Receber pagamento"), wait(700)] }, CL("&ltab=fiado", first("Receber")), { note: "On the phone the app list has no Receber button: it is reached through the customer record." });
both("94-fiado-limite", "Fiado: alterar limite", a(DONO, cli("maria", "&ktab=fiado"), dialog, click("Alterar limite"), wait(600)), CL("&cliente=c1&ktab=fiado", first("Alterar limite")));
add("95-clientes-vazio", "Clientes: vazio", { app: a(DONO_B, "/gestao/clientes", wait(600)), note: "No prototype empty state." });
const PR = (...s) => [`${W}&screen=promocoes`, ...s];
both("96-promocoes", "Promoções: lista", a(DONO, "/gestao/promocoes"), PR());
both("97-promocao-nova", "Promoções: nova promoção", a(DONO, "/gestao/promocoes", click("Nova promoção"), dialog), PR(first("Nova promoção")));
both("98-combo-novo", "Promoções: novo combo", a(DONO, "/gestao/promocoes", click("Novo combo"), dialog), PR(first("Novo combo")));
both("99-promocao-editar", "Promoções: editar", a(DONO, "/gestao/promocoes", click("Editar Happy hour do chope"), dialog), PR(first("Editar")));
add("100-promocoes-vazio", "Promoções: vazio", { app: a(DONO_B, "/gestao/promocoes", wait(600)), note: "No prototype empty state." });
add("101-reservas", "Reservas do dia", { app: a(DONO, "/gestao/reservas", text("Família Souza")), note: "The prototype has no reservations screen. Closest references: Comandas filter 'Reservas', reserved table in Mesas (53), Calendário." });
add("102-reserva-nova", "Reservas: nova reserva", { app: a(DONO, "/gestao/reservas", click("Nova reserva"), dialog), d: [W, label(/^Nova comanda/), async (f) => { await f.getByText("É uma reserva").click(); }], note: "Prototype creates a reservation inside 'Nova comanda' (checkbox 'É uma reserva')." });
add("103-reserva-cancelar", "Reservas: cancelar", { app: a(DONO, "/gestao/reservas", click("Cancelar reserva de Carlos Andrade"), dialog), note: "No prototype counterpart." });
add("104-reservas-vazio", "Reservas: vazio", { app: a(DONO_B, "/gestao/reservas", wait(600)), note: "No prototype counterpart." });

// ================= states that CHANGE data: keep them last (re-seed before a new run)
add("110-conta-fechada", "Após receber a conta: folha Conta fechada", { mutates: true, app: { user: DONO, path: cm("balcao"), only: { p: cm("beto") }, steps: [click("Fechar conta"), dialog, async (p) => { await p.getByRole("dialog").getByRole("button", { name: "Dinheiro", exact: true }).click(); await p.getByRole("dialog").getByRole("button", { name: "Receber", exact: true }).click(); await p.getByText("Conta fechada", { exact: true }).waitFor(); }], fresh: true, noSettle: true }, d: [...CONTA, t("Receber R$")], p: [`${MD}&c=12&sheet=close`, label(/^Pix$/)], note: "On the computer layout this sheet vanishes within about half a second (see 113). Prototype: state right after receiving the whole amount (on the phone it closes the comanda and returns to the list/home with a toast)." });
add("113-apos-fechar-conta", "Poucos segundos depois de receber a conta", { mutates: true, app: { user: DONO, path: cm("mesa4"), only: { p: cm("mesa9") }, steps: [click("Fechar conta"), dialog, async (p) => { await p.getByRole("dialog").getByRole("button", { name: "Dinheiro", exact: true }).click(); await p.getByRole("dialog").getByRole("button", { name: "Receber", exact: true }).click(); await p.waitForTimeout(3000); }], fresh: true }, d: [...CONTA, t("Receber R$")], note: "APP BUG on the computer layout (1440x900): the 'Conta fechada' sheet (Ver recibo / Concluir) is replaced by 'Esta comanda não está mais aberta ou não é sua' once the live list drops the comanda (ComandaPage.tsx, around line 747-787: early return while the close sheet is still flagged open). At 390x844 the sheet stayed on screen." });
add("111-mesa-livre-abrir", "Mesas: abrir mesa livre (comanda nova com 'última vez')", { mutates: true, app: { user: DONO, path: "/salao/mesas", only: { p: "/salao/mesas" }, steps: [async (p) => { await p.getByRole("button", { name: /^Mesa (3|5), .*livre/ }).first().click(); await p.waitForURL(/\/salao\/comanda\//); await p.waitForTimeout(1200); }] }, d: [`${W}&screen=mesas&mesa=6`], p: [`${M}&tab=more&sub=mesas`, async (f) => { await f.getByRole("button", { name: "Mesa 1, Livre" }).click(); }], note: "App opens the comanda at once; prototype shows the free-table panel/sheet." });
add("112-caixa-fechado-resultado", "Caixa: resultado do fechamento", { mutates: true, app: { user: DONO, path: "/salao/caixa", steps: [click("Fechar caixa"), dialog, async (p) => { const d = p.getByRole("dialog"); for (const i of await d.locator("input").all()) await i.fill("10000"); await d.getByRole("button", { name: "Fechar caixa", exact: true }).click(); await p.getByRole("button", { name: "Concluir" }).waitFor(); await p.waitForTimeout(600); }], res: ["d"] }, d: ["m=web&profile=caixa&screen=caixa", first("Fechar caixa"), async (f) => { await f.locator("[role=dialog] input:visible, dialog input:visible").first().fill("100"); await f.locator("button:visible", { hasText: "Fechar caixa" }).last().click(); }], res: ["d"] });

export default S;
export { SENHA, seed };
