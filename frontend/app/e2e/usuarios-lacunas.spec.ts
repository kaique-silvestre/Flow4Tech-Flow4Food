import { mkdirSync } from "node:fs";
import { join } from "node:path";
import type { components } from "@flow4tech/api-client";
import { expect, type Page, test } from "@playwright/test";
import { semAnimacao, simularApi } from "./api-simulada";
import { axe, permitir, type Resposta, responder, semRolagemLateral } from "./capturas";

/**
 * F4-0232: the gaps of Usuários e perfis (state of a profile, permissions the model gained, last access, own-permission refusals).
 * Four sizes, light and dark; every state is shot twice (the viewport and the whole page), checked for sideways scroll, clipped words and numbers, and axe.
 * The API is answered inside the browser. Reference: .scratch/S-00-novo-sistema/prototipos/index.html (Usuários e perfis).
 * Locally: `PW_PORT=4182 pnpm --filter @flow4tech/app e2e usuarios-lacunas --project=phone-390x844`.
 */
test.use({ serviceWorkers: "block", isMobile: false, hasTouch: false, deviceScaleFactor: 1 });

type Coluna = components["schemas"]["ColunaDaMatrizDto"];
type Regra = components["schemas"]["RegraDto"];
type Conta = components["schemas"]["ContaDaListaDto"];

const pasta = join(import.meta.dirname, "..", "..", "..", ".scratch", "S-07-paridade-minima", "shots", "F4-0232");
const AGORA = new Date("2026-11-27T18:30:00-03:00");
const tamanhos = [
  { width: 1440, height: 900 },
  { width: 820, height: 1180 },
  { width: 390, height: 844 },
  { width: 360, height: 740 },
] as const;

const GERE = [
  "comanda:ver",
  "produto:ver",
  "cliente:ver",
  "perfil:ver",
  "perfil:gerir",
  "permissao:atribuir",
  "usuario:redefinir-acesso",
];
const CONSULTA = ["comanda:ver", "perfil:ver"];
const CATALOGO = [
  "comanda:ver",
  "comanda:abrir",
  "comanda:desconto",
  "caixa:sangria",
  "caixa:ver",
  "produto:ver",
  "conta-pagar:ver",
  "conta-pagar:pagar",
];

const regra = (permissao: string, extra: Partial<Regra> = {}): Regra => ({
  efeito: "allow",
  permissao,
  unidadeDaRegraId: null,
  maxPercentual: null,
  maxValorCentavos: null,
  tetoDiarioCentavos: null,
  ...extra,
});
const perfil = (id: string, nome: string, regras: Regra[], extra: Partial<Coluna> = {}): Coluna => ({
  chave: id,
  nome,
  id,
  editavel: true,
  modelo: null,
  acompanhaModelo: false,
  regras,
  ativo: true,
  bloqueado: false,
  ...extra,
});
const padrao = (chave: string, permissoes: string[]): Coluna => ({
  chave,
  nome: chave,
  id: null,
  editavel: false,
  modelo: null,
  acompanhaModelo: false,
  regras: permissoes.map((p) => regra(p)),
  ativo: true,
  bloqueado: false,
});

const CHROME = "Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 Chrome/120.0 Mobile Safari/537.36";
const SAFARI =
  "Mozilla/5.0 (iPhone; CPU iPhone OS 17_0 like Mac OS X) AppleWebKit/605.1.15 Version/17.0 Safari/605.1.15";
const conta = (id: string, nome: string, extra: Partial<Conta> = {}): Conta => ({
  id,
  nome,
  usuario: nome.split(" ")[0]?.toLowerCase() ?? null,
  dono: false,
  ativa: true,
  unidadeIds: ["u1"],
  perfilIds: [],
  ultimoAcessoEm: null,
  ultimoDispositivo: null,
  ultimoIp: null,
  ...extra,
});
const CONTAS: Conta[] = [
  conta("conta-9", "Marina Alves", {
    dono: true,
    usuario: null,
    ultimoAcessoEm: "2026-11-27T20:10:00Z",
    ultimoDispositivo: SAFARI,
    ultimoIp: "203.0.113.20",
  }),
  conta("conta-2", "Rafael Costa", {
    perfilIds: ["p0"],
    ultimoAcessoEm: "2026-11-26T14:02:00Z",
    ultimoDispositivo: CHROME,
    ultimoIp: "198.51.100.4",
  }),
  conta("conta-3", "Beatriz Nogueira de Albuquerque Siqueira", { perfilIds: ["p1"] }),
  conta("conta-4", "Caio Dias", {
    ativa: false,
    perfilIds: ["p0"],
    ultimoAcessoEm: "2026-10-02T12:00:00Z",
    ultimoDispositivo: CHROME,
  }),
];

const garcom = perfil("p0", "Garçom", [regra("comanda:ver"), regra("comanda:abrir"), regra("produto:ver")]);
const turno = perfil("p1", "Gerente de turno", [
  regra("comanda:ver"),
  regra("caixa:ver"),
  regra("comanda:desconto", { maxPercentual: 10 }),
]);
const financeiro = perfil("p2", "Financeiro", [regra("conta-pagar:ver")]);
const recepcao = perfil("p3", "Recepção", [regra("comanda:ver")]);
const PENDENTES = [
  { perfilId: "p1", nome: "Gerente de turno", modeloChave: "gerente", permissoes: ["caixa:sangria", "produto:ver"] },
  { perfilId: "p2", nome: "Financeiro", modeloChave: "financeiro", permissoes: ["conta-pagar:pagar"] },
];
const dono = padrao("dono", CATALOGO);

interface Opcoes {
  permissoes?: readonly string[];
  perfis?: Coluna[];
  contas?: Conta[];
  pendentes?: typeof PENDENTES;
  /** Replaces the answer of a route, by "METHOD /path". */
  respostas?: Record<string, Resposta>;
  /** The matrix, the people or the pending list never answer, fail or are refused. */
  leitura?: Resposta;
  contasResposta?: Resposta;
}

async function simular(page: Page, o: Opcoes = {}) {
  const perfis = o.perfis ?? [dono, turno, garcom, financeiro, recepcao];
  await permitir(page, o.permissoes ?? GERE);
  await page.route(
    (url) => url.pathname === "/contas",
    (route) => responder(route, o.contasResposta ?? { json: o.contas ?? CONTAS }),
  );
  await page.route(
    (url) => url.pathname === "/unidades",
    (route) => route.fulfill({ json: [{ id: "u1", nome: "Unidade Centro" }] }),
  );
  await page.route(
    (url) => url.pathname.startsWith("/perfis"),
    (route) => {
      const { pathname } = new URL(route.request().url());
      const chave = `${route.request().method()} ${pathname}`;
      const trocada = o.respostas?.[chave];
      if (trocada !== undefined) {
        return responder(route, trocada);
      }

      if (chave === "GET /perfis/matriz") {
        return responder(route, o.leitura ?? { json: { permissoes: CATALOGO, perfis } });
      }

      if (chave === "GET /perfis/permissoes-pendentes") {
        return responder(route, { json: o.pendentes ?? PENDENTES });
      }

      if (chave === "GET /perfis") {
        return responder(route, {
          json: perfis
            .filter((p) => p.id !== null)
            .map((p) => ({
              id: p.id,
              nome: p.nome,
              modelo: p.modelo,
              acompanhaModelo: p.acompanhaModelo,
              regras: p.regras,
              ativo: p.ativo,
              bloqueado: p.bloqueado,
              modeloChave: null,
            })),
        });
      }

      return responder(route, { status: 204 });
    },
  );
}

/** The words and numbers of these elements are never cut: a box that scrolls inside itself is a clipped value. */
async function semCortes(page: Page) {
  const cortados = await page.evaluate(() =>
    [
      ...document.querySelectorAll<HTMLElement>(
        ".f4-btn, .f4-badge, .f4-tag, .pessoa-acesso, .f4-chip, h2, h3, .f4-log-text > b",
      ),
    ]
      .filter(
        (e) =>
          e.getClientRects().length > 0 &&
          e.scrollWidth > e.clientWidth + 1 &&
          getComputedStyle(e).overflowX !== "visible",
      )
      .map(
        (e) =>
          `${e.className || e.tagName} "${e.textContent?.trim().slice(0, 30)}": ${e.scrollWidth} > ${e.clientWidth}`,
      ),
  );
  expect(cortados).toEqual([]);
  // The name of a profile in the list keeps a sane width, breaks only between words and the card keeps a normal height.
  const esmagados = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".perfis-cartao")]
      .filter((cartao) => cartao.getClientRects().length > 0)
      .flatMap((cartao) => {
        const nome = cartao.querySelector<HTMLElement>("b");
        if (!nome) {
          return [];
        }

        const maior = Math.max(
          ...(nome.textContent ?? "").split(/\s+/).map((palavra) => {
            const medida = document.createElement("span");
            medida.textContent = palavra;
            medida.style.cssText = "position:absolute;visibility:hidden;white-space:nowrap";
            nome.append(medida);
            const largura = medida.getBoundingClientRect().width;
            medida.remove();
            return largura;
          }),
        );
        const problemas: string[] = [];
        if (nome.getBoundingClientRect().width < Math.max(80, maior - 1)) {
          problemas.push(
            `name too narrow (${Math.round(nome.getBoundingClientRect().width)}px, longest word ${Math.round(maior)}px)`,
          );
        }

        if (cartao.getBoundingClientRect().height > 170) {
          problemas.push(`card too tall (${Math.round(cartao.getBoundingClientRect().height)}px)`);
        }

        return problemas.map((p) => `${nome.textContent}: ${p}`);
      }),
  );
  expect(esmagados).toEqual([]);
  // A button's label must not spill out of the button either.
  const vazados = await page.evaluate(() =>
    [...document.querySelectorAll<HTMLElement>(".f4-btn")]
      .filter((b) => b.getClientRects().length > 0 && b.scrollWidth > b.clientWidth + 1)
      .map((b) => `${b.textContent?.trim()}: ${b.scrollWidth} > ${b.clientWidth}`),
  );
  expect(vazados).toEqual([]);
}

for (const tamanho of tamanhos) {
  for (const tema of ["light", "dark"] as const) {
    test.describe(`usuarios-lacunas ${tamanho.width}, ${tema}`, () => {
      test.use({
        viewport: tamanho,
        locale: "pt-BR",
        timezoneId: "America/Sao_Paulo",
        ...(tamanho.width < 1000 ? { hasTouch: true } : { hasTouch: false, isMobile: false }),
      });

      test.beforeEach(async ({ page }) => {
        test.skip(test.info().project.name !== "phone-390x844", "sets its own viewports: one project is enough");
        await page.clock.setFixedTime(AGORA);
        await page.emulateMedia({ colorScheme: tema });
        await simularApi(page);
      });

      /** The viewport and the whole page, then the checks: the picture stays even when a check fails. */
      async function fotografar(page: Page, nome: string, verificar: { axe?: boolean } = {}) {
        await semAnimacao(page);
        mkdirSync(pasta, { recursive: true });
        const sufixo = `${tema}-${tamanho.width}x${tamanho.height}`;
        await page.screenshot({ path: join(pasta, `${nome}-viewport-${sufixo}.png`) });
        await page.screenshot({ path: join(pasta, `${nome}-pagina-${sufixo}.png`), fullPage: true });
        await semRolagemLateral(page);
        await semCortes(page);
        if (verificar.axe !== false) {
          await axe(page);
        }
      }

      const perfisEm = async (page: Page, o: Opcoes = {}, busca = "") => {
        await simular(page, o);
        await page.goto(`/gestao/perfis${busca}`);
      };
      const situacao = (page: Page) => page.getByRole("region", { name: "Situação do perfil" });
      const abrirGrupo = async (page: Page, nome: string) => {
        await page
          .locator("details.perfis-grupo")
          .filter({ has: page.locator("summary", { hasText: new RegExp(`^${nome}`) }) })
          .locator("summary")
          .click();
      };

      test("perfis: default with permissions the model gained", async ({ page }) => {
        await perfisEm(page, {}, "?perfil=p1");
        await expect(page.getByRole("heading", { name: "2 permissões novas do modelo" })).toBeVisible();
        await expect(situacao(page).getByRole("button", { name: "Excluir" })).toBeDisabled();
        await fotografar(page, "perfis-padrao");
      });

      test("perfis: ticking the permissions to hand over", async ({ page }) => {
        await perfisEm(page, {}, "?perfil=p1");
        const grupo = page.getByRole("group", { name: "Permissões novas" });
        await grupo.getByRole("checkbox").first().check();
        await expect(page.getByRole("button", { name: "Dar 1 permissão ao perfil" })).toBeEnabled();
        await fotografar(page, "perfis-distribuir-marcada");
        await page.getByRole("button", { name: "Dar 1 permissão ao perfil" }).click();
        await expect(page.getByText(/1 permissão dada ao perfil/)).toBeVisible();
        await fotografar(page, "perfis-distribuir-feito");
      });

      test("perfis: distribution refused by the server", async ({ page }) => {
        await perfisEm(page, { respostas: { "POST /perfis/p1/distribuir-permissoes": { status: 403 } } }, "?perfil=p1");
        await page.getByRole("group", { name: "Permissões novas" }).getByRole("checkbox").first().check();
        await page.getByRole("button", { name: "Dar 1 permissão ao perfil" }).click();
        await expect(page.getByText(/O servidor recusou. Você só dá permissões/)).toBeVisible();
        await fotografar(page, "perfis-distribuir-recusada");
      });

      test("perfis: in use, delete and deactivate held with the reason", async ({ page }) => {
        await perfisEm(page, {}, "?perfil=p0");
        await expect(situacao(page).getByRole("button", { name: "Excluir" })).toBeDisabled();
        await expect(situacao(page).getByRole("button", { name: "Desativar" })).toBeDisabled();
        await expect(situacao(page).getByText("Em uso por 2 pessoas.")).toBeVisible();
        await fotografar(page, "perfis-em-uso");
      });

      test("perfis: confirming the delete", async ({ page }) => {
        await perfisEm(page, {}, "?perfil=p3");
        await situacao(page).getByRole("button", { name: "Excluir" }).click();
        await expect(page.getByRole("dialog", { name: 'Excluir "Recepção"?' })).toBeVisible();
        await fotografar(page, "perfis-excluir-confirmar");
      });

      test("perfis: conflict of the server on delete (perfil-em-uso)", async ({ page }) => {
        await perfisEm(
          page,
          { respostas: { "DELETE /perfis/p3": { status: 409, json: { codigo: "perfil-em-uso" } } } },
          "?perfil=p3",
        );
        await situacao(page).getByRole("button", { name: "Excluir" }).click();
        const dialogo = page.getByRole("dialog", { name: 'Excluir "Recepção"?' });
        await dialogo.getByRole("button", { name: "Excluir" }).click();
        await expect(dialogo.getByText(/Este perfil está em uso/)).toBeVisible();
        await fotografar(page, "perfis-conflito-em-uso");
      });

      test("perfis: confirming the deactivation", async ({ page }) => {
        await perfisEm(page, {}, "?perfil=p3");
        await situacao(page).getByRole("button", { name: "Desativar" }).click();
        await expect(page.getByRole("dialog", { name: 'Desativar "Recepção"?' })).toBeVisible();
        await fotografar(page, "perfis-desativar-confirmar");
      });

      test("perfis: locked profile", async ({ page }) => {
        await perfisEm(
          page,
          {
            perfis: [
              dono,
              perfil("p1", "Gerente de turno", turno.regras, { bloqueado: true, editavel: false }),
              garcom,
            ],
          },
          "?perfil=p1",
        );
        await expect(page.getByText(/Perfil bloqueado: as regras não se editam/)).toBeVisible();
        await expect(situacao(page).getByRole("button", { name: "Desbloquear" })).toBeVisible();
        await fotografar(page, "perfis-bloqueado");
        await abrirGrupo(page, "Comandas");
        await fotografar(page, "perfis-bloqueado-regras");
      });

      test("perfis: inactive profile", async ({ page }) => {
        await perfisEm(
          page,
          { perfis: [dono, turno, garcom, perfil("p3", "Recepção", recepcao.regras, { ativo: false })], pendentes: [] },
          "?perfil=p3",
        );
        await expect(page.getByText(/Perfil inativo: não pode ser dado a ninguém/)).toBeVisible();
        await expect(situacao(page).getByRole("button", { name: "Ativar" })).toBeVisible();
        await fotografar(page, "perfis-inativo");
      });

      test("perfis: the profile of the signed-in person is not editable, said up front", async ({ page }) => {
        await perfisEm(page, { contas: [conta("conta-1", "Marina", { perfilIds: ["p1"] }), ...CONTAS] }, "?perfil=p1");
        await expect(page.getByText(/Você usa este perfil: não pode mudar as próprias permissões/)).toBeVisible();
        await expect(page.getByText("Dar ao perfil", { exact: false }).first()).toBeVisible();
        await fotografar(page, "perfis-proprio");
      });

      test("perfis: own change refused by the server (bare 403)", async ({ page }) => {
        await perfisEm(page, { respostas: { "PUT /perfis/p1/regras": { status: 403 } } }, "?perfil=p1");
        await abrirGrupo(page, "Caixa");
        await page.getByRole("checkbox", { name: /Ver o próprio caixa/ }).uncheck();
        await page
          .getByRole("region", { name: "Alterações pendentes" })
          .getByRole("button", { name: "Salvar" })
          .click();
        await expect(page.getByText(/O servidor recusou. Você não muda as permissões do perfil que usa/)).toBeVisible();
        // The row that was changed stays above the save bar, not under it.
        await page
          .getByRole("checkbox", { name: /Ver o próprio caixa/ })
          .evaluate((e) => e.scrollIntoView({ block: "start" }));
        await fotografar(page, "perfis-proprio-403");
      });

      test("perfis: read only, without the right to manage", async ({ page }) => {
        await perfisEm(page, { permissoes: CONSULTA }, "?perfil=p1");
        await expect(page.getByText("Você só consulta os perfis.")).toBeVisible();
        await expect(page.getByRole("heading", { name: "2 permissões novas do modelo" })).toBeVisible();
        await fotografar(page, "perfis-so-consulta");
      });

      test("perfis: comparison matrix with locked and inactive columns", async ({ page }) => {
        await perfisEm(
          page,
          {
            perfis: [
              dono,
              perfil("p1", "Gerente de turno", turno.regras, { bloqueado: true, editavel: false }),
              perfil("p3", "Recepção", recepcao.regras, { ativo: false }),
            ],
          },
          "?view=matriz",
        );
        await expect(page.getByRole("table", { name: "Permissões por perfil" })).toBeVisible();
        await fotografar(page, "perfis-matriz");
      });

      test("perfis: loading", async ({ page }) => {
        await perfisEm(page, { leitura: "pendente" });
        await expect(page.getByRole("status", { name: "Carregando os perfis" })).toBeVisible();
        await fotografar(page, "perfis-carregando");
      });

      test("perfis: error", async ({ page }) => {
        await perfisEm(page, { leitura: { status: 500, json: {} } });
        await expect(page.getByText("Não foi possível carregar os perfis.")).toBeVisible();
        await fotografar(page, "perfis-erro");
      });

      test("perfis: no permission", async ({ page }) => {
        await perfisEm(page, { permissoes: ["comanda:ver"] });
        await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
        await fotografar(page, "perfis-sem-permissao");
      });

      test("perfis: empty, only the built-in profiles", async ({ page }) => {
        await perfisEm(page, { perfis: [dono, padrao("conta", ["sessao:trocar-senha"])], pendentes: [] });
        await expect(page.getByText("Ainda não há perfis para editar")).toBeVisible();
        await fotografar(page, "perfis-vazio");
      });

      test("perfis: keyboard focus on a profile and on a button of the state", async ({ page }) => {
        await perfisEm(page, {}, "?perfil=p3");
        const botao = situacao(page).getByRole("button", { name: "Excluir" });
        await botao.scrollIntoViewIfNeeded();
        await page.keyboard.press("Tab");
        await botao.focus();
        await expect(botao).toBeFocused();
        const anel = await botao.evaluate((e) => {
          const s = getComputedStyle(e);
          return { largura: s.outlineWidth, estilo: s.outlineStyle, sombra: s.boxShadow };
        });
        expect(anel.estilo !== "none" || anel.sombra !== "none").toBe(true);
        await fotografar(page, "perfis-foco-teclado");
      });

      const pessoasEm = async (page: Page, o: Opcoes = {}) => {
        await simular(page, o);
        await page.goto("/salao/pessoas");
      };

      test("pessoas: last access and device, and who never signed in", async ({ page }) => {
        await pessoasEm(page);
        await expect(page.getByText("Nunca entrou").first()).toBeVisible();
        await expect(page.getByText(/Chrome no Android/).first()).toBeVisible();
        await fotografar(page, "pessoas-ultimo-acesso");
      });

      test("pessoas: detail with the last access", async ({ page }) => {
        await pessoasEm(page);
        await page.getByRole("button", { name: /Rafael Costa/ }).click();
        const ficha = page.getByRole("dialog", { name: "Rafael Costa" });
        await expect(ficha.getByRole("list", { name: "Último acesso" })).toContainText("198.51.100.4");
        await fotografar(page, "pessoas-ficha-ultimo-acesso");
      });

      test("pessoas: detail of a person who never signed in, with an inactive profile", async ({ page }) => {
        await pessoasEm(page, { perfis: [dono, turno, perfil("p0", "Garçom", garcom.regras, { ativo: false })] });
        await page.getByRole("button", { name: /Beatriz Nogueira/ }).click();
        const ficha = page.getByRole("dialog", { name: /Beatriz/ });
        await expect(ficha.getByText("Ainda não houve entrada")).toBeVisible();
        await expect(ficha.getByText(/Garçom \(inativo\)/)).toBeVisible();
        await fotografar(page, "pessoas-ficha-nunca-entrou-perfil-inativo");
      });

      test("pessoas: assigning refused by the server", async ({ page }) => {
        await pessoasEm(page, { respostas: { "PUT /contas/conta-3/perfis/p0": { status: 403 } } });
        await page.route(
          (url) => url.pathname.startsWith("/contas/conta-3/perfis/"),
          (route) => route.fulfill({ status: 403, body: "" }),
        );
        await page.getByRole("button", { name: /Beatriz Nogueira/ }).click();
        const ficha = page.getByRole("dialog", { name: /Beatriz/ });
        await ficha.getByRole("checkbox", { name: "Garçom" }).click();
        await expect(ficha.getByText(/O servidor recusou. Você só dá perfis/)).toBeVisible();
        await fotografar(page, "pessoas-atribuir-403");
      });

      test("pessoas: loading, error, no permission and empty", async ({ page }) => {
        await pessoasEm(page, { contasResposta: "pendente" });
        await expect(page.getByRole("status", { name: "Carregando as pessoas" })).toBeVisible();
        await fotografar(page, "pessoas-carregando");
        await page.unroute((url) => url.pathname === "/contas");
        await page.route(
          (url) => url.pathname === "/contas",
          (route) => route.fulfill({ status: 500, json: {} }),
        );
        await page.reload();
        await expect(page.getByText("Não foi possível carregar as pessoas.")).toBeVisible();
        await fotografar(page, "pessoas-erro");
        await page.unroute((url) => url.pathname === "/contas");
        await page.route(
          (url) => url.pathname === "/contas",
          (route) => route.fulfill({ status: 403, body: "" }),
        );
        await page.reload();
        await expect(page.getByText("Você não tem permissão para isso.")).toBeVisible();
        await fotografar(page, "pessoas-sem-permissao");
        await page.unroute((url) => url.pathname === "/contas");
        await page.route(
          (url) => url.pathname === "/contas",
          (route) => route.fulfill({ json: [] }),
        );
        await page.reload();
        await expect(page.getByText("Nenhuma pessoa cadastrada")).toBeVisible();
        await fotografar(page, "pessoas-vazio");
      });

      test("pessoas: keyboard focus on a row", async ({ page }) => {
        await pessoasEm(page);
        const alvo = page.getByRole("button", { name: /Rafael Costa/ });
        await expect(alvo).toBeVisible();
        let achou = false;
        for (let i = 0; i < 60 && !achou; i += 1) {
          await page.keyboard.press("Tab");
          achou = await alvo.evaluate((e) => e === document.activeElement);
        }
        expect(achou).toBe(true);
        const visivel = await alvo.evaluate((e) => {
          const s = getComputedStyle(e);
          const linha = e.closest("tr, li");
          const l = linha ? getComputedStyle(linha) : s;
          return (
            e.matches(":focus-visible") &&
            (s.outlineStyle !== "none" || s.boxShadow !== "none" || l.outlineStyle !== "none" || l.boxShadow !== "none")
          );
        });
        expect(visivel).toBe(true);
        await fotografar(page, "pessoas-foco-teclado");
      });
    });
  }
}
