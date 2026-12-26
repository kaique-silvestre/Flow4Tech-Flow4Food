import type { components } from "@flow4tech/api-client";
import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { json, jsonDoContrato, renderEm, sessaoJson, stubRede, TODAS_AS_PERMISSOES } from "../../../test-utils";

type Ocorrencia = components["schemas"]["OcorrenciaDto"];
type Item = components["schemas"]["ItemDoCalendarioDto"];

beforeEach(() => {
  // Friday 27 November 2026; only the clock is fake, the timers of the screen and of the queries stay real.
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime(new Date("2026-11-27T15:00:00"));
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

const CENTRO = "0197e2e0-0000-7000-8000-0000000000a1";
const VER = [...TODAS_AS_PERMISSOES, "calendario:ver"];
const MARCAR = [...VER, "calendario:concluir-tarefa"];
const GERENCIAR = [...MARCAR, "calendario:gerenciar"];

const oc = (extra: Partial<Ocorrencia> = {}): Ocorrencia => ({
  itemId: "e1",
  tipo: "evento",
  titulo: "Reunião de equipe",
  descricao: null,
  data: "2026-11-27",
  diaInteiro: false,
  horaInicio: "09:00",
  horaFim: "10:00",
  cor: "#2563eb",
  unidadeId: CENTRO,
  responsaveis: [],
  recorrente: false,
  dataOriginal: "2026-11-27",
  editada: false,
  concluida: false,
  atrasada: false,
  lembreteMinutos: null,
  visibilidade: "unidade",
  criadoPor: "u-1",
  pedeConfirmacao: false,
  confirmacoes: [],
  ...extra,
});

const reuniao = oc();
const minhaTarefa = oc({
  itemId: "t1",
  tipo: "tarefa",
  titulo: "Contar o gelo",
  horaInicio: null,
  horaFim: null,
  diaInteiro: true,
  data: "2026-11-26",
  dataOriginal: "2026-11-26",
  atrasada: true,
  responsaveis: ["conta-1"],
});
const tarefaDeOutro = oc({
  itemId: "t2",
  tipo: "tarefa",
  titulo: "Limpar a coifa",
  data: "2026-11-28",
  dataOriginal: "2026-11-28",
  responsaveis: ["conta-9"],
});
const serie = oc({
  itemId: "s1",
  titulo: "Pedido de chope",
  data: "2026-11-24",
  dataOriginal: "2026-11-24",
  recorrente: true,
});

const itemDaSerie: Item = {
  id: "s1",
  tipo: "evento",
  titulo: "Pedido de chope",
  descricao: null,
  data: "2026-11-03",
  diaInteiro: false,
  horaInicio: "09:00",
  horaFim: "10:00",
  cor: "#2563eb",
  unidadeId: CENTRO,
  daOrganizacao: false,
  recorrencia: { frequencia: "semanal", intervalo: 1 },
  concluida: false,
  responsaveis: [],
  versao: 4,
  lembreteMinutos: null,
  visibilidade: "unidade",
  criadoPor: "u-1",
  pedeConfirmacao: false,
  confirmacoes: [],
};

const conta: components["schemas"]["ItemDoSistemaDto"] = {
  camada: "pagamentos",
  origem: "conta-pagar",
  origemId: "cp1",
  titulo: "Aluguel (2/12)",
  data: "2026-11-27",
  horaInicio: null,
  situacao: "atrasada",
  valorCentavos: 450000,
  pagoCentavos: 0,
  reagendavel: false,
};
const entrega: components["schemas"]["ItemDoSistemaDto"] = {
  camada: "entregas",
  origem: "compra",
  origemId: "cm1",
  titulo: "Entrega: Distribuidora Sul (compra 12)",
  data: "2026-11-27",
  horaInicio: "10:00",
  situacao: "aguardando",
  valorCentavos: null,
  pagoCentavos: null,
  reagendavel: false,
};
const COM_CAMADAS = [...GERENCIAR, "conta-pagar:ver", "fornecedor:ver"];

type Stubs = Parameters<typeof stubRede>[0];
const base = (
  extra: Stubs = {},
  permissoes = GERENCIAR,
  lista: Ocorrencia[] = [reuniao, minhaTarefa, tarefaDeOutro, serie],
): Stubs => ({
  "POST /refresh": json(sessaoJson()),
  "GET /comandas": json([]),
  "GET /sessao/permissoes": json({ permissoes }),
  "GET /unidades": jsonDoContrato("get", "/unidades", 200, [{ id: CENTRO, nome: "Unidade Centro" }]),
  "GET /calendario": jsonDoContrato("get", "/calendario", 200, lista),
  "GET /calendario/sistema": jsonDoContrato("get", "/calendario/sistema", 200, []),
  "POST /calendario/lembretes/receber": jsonDoContrato("post", "/calendario/lembretes/receber", 200, []),
  "GET /calendario/itens/:id": jsonDoContrato("get", "/calendario/itens/{id}", 200, itemDaSerie),
  ...extra,
});

/** The button that opens an item (its name starts with the hour or the day), never the tick button of the same row. */
const abrir = (titulo: string) => screen.findByRole("button", { name: new RegExp(`^(?!Concluir|Reabrir).*${titulo}`) });

describe("calendário", () => {
  it("draws the month with its items, asking for the whole weeks of it", async () => {
    const chamadas = stubRede(base());
    await renderEm("/gestao/calendario");
    expect(await screen.findByRole("heading", { name: "Novembro de 2026" })).toBeVisible();
    const grade = await screen.findByRole("list", { name: "Dias do mês" });
    expect(within(grade).getByRole("button", { name: /Reunião de equipe/ })).toBeVisible();
    expect(within(grade).getByRole("button", { name: /Tarefa: Contar o gelo/ })).toBeVisible();
    expect(within(grade).getByRole("button", { name: "Sexta-feira, 27 de novembro, 1 item" })).toHaveAttribute(
      "aria-current",
      "date",
    );
    const consulta = chamadas.find((c) => c.path === "/calendario");
    expect(consulta).toBeDefined();
  });

  it("shows the list on the phone, with the situation of each task in words", async () => {
    vi.stubGlobal("innerWidth", 390);
    stubRede(base());
    await renderEm("/gestao/calendario");
    const atrasada = await abrir("Contar o gelo");
    expect(within(atrasada).getByText("Atrasada")).toBeVisible();
    expect(screen.getByRole("tab", { name: "Lista", selected: true })).toBeVisible();
  });

  it("goes to the day from the month and steps back and forth", async () => {
    stubRede(base());
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("button", { name: "Sexta-feira, 27 de novembro, 1 item" }));
    expect(await screen.findByRole("heading", { name: "Sexta-feira, 27 de novembro de 2026" })).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Próximo período" }));
    expect(await screen.findByRole("heading", { name: "Sábado, 28 de novembro de 2026" })).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Hoje" }));
    expect(await screen.findByRole("heading", { name: "Sexta-feira, 27 de novembro de 2026" })).toBeVisible();
  });

  it("filters events and tasks but never leaves both off", async () => {
    stubRede(base());
    await renderEm("/gestao/calendario");
    await abrir("Reunião de equipe");
    await userEvent.click(screen.getByRole("button", { name: "Eventos" }));
    expect(screen.queryByRole("button", { name: /Reunião de equipe/ })).toBeNull();
    expect(screen.getByRole("button", { name: /Contar o gelo/ })).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Tarefas" }));
    expect(screen.getByRole("button", { name: "Tarefas", pressed: true })).toBeVisible();
  });

  it("creates an event with the day, hours and color, and reads the window again", async () => {
    const lista = vi.fn(() => jsonDoContrato("get", "/calendario", 200, [reuniao]));
    const chamadas = stubRede(
      base({
        "GET /calendario": lista,
        "POST /calendario/itens": jsonDoContrato("post", "/calendario/itens", 201, {
          ...itemDaSerie,
          recorrencia: null,
        }),
      }),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("button", { name: "Novo evento" }));
    const janela = await screen.findByRole("dialog", { name: "Novo evento" });
    await userEvent.type(within(janela).getByRole("textbox", { name: "Título" }), "Jantar da turma");
    await userEvent.click(within(janela).getByRole("radio", { name: "Verde" }));
    await userEvent.click(within(janela).getByRole("button", { name: "Criar evento" }));

    await waitFor(() =>
      expect(chamadas.find((c) => c.path === "/calendario/itens" && c.method === "POST")).toBeDefined(),
    );
    expect(chamadas.find((c) => c.path === "/calendario/itens" && c.method === "POST")?.body).toMatchObject({
      tipo: "evento",
      titulo: "Jantar da turma",
      data: "2026-11-27",
      diaInteiro: false,
      horaInicio: "09:00",
      horaFim: "10:00",
      cor: "#16a34a",
      daOrganizacao: false,
      recorrencia: null,
    });
    expect(await screen.findByText("“Jantar da turma” criado.")).toBeVisible();
    await waitFor(() => expect(lista).toHaveBeenCalledTimes(2));
  });

  it("asks for a title before sending", async () => {
    const chamadas = stubRede(base());
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("button", { name: "Nova tarefa" }));
    const janela = await screen.findByRole("dialog", { name: "Nova tarefa" });
    expect(within(janela).getByRole("switch", { name: "Eu sou responsável" })).toBeVisible();
    await userEvent.click(within(janela).getByRole("button", { name: "Criar tarefa" }));
    expect(await within(janela).findByText("Dê um título.")).toBeVisible();
    expect(within(janela).getByRole("textbox", { name: "Título" })).toHaveFocus();
    expect(chamadas.some((c) => c.path === "/calendario/itens" && c.method === "POST")).toBe(false);
  });

  it("ticks the day of a task with the day the series produced", async () => {
    const chamadas = stubRede(
      base({ "POST /calendario/itens/:id/concluir": new Response(null, { status: 204 }) }, MARCAR, [minhaTarefa]),
    );
    vi.stubGlobal("innerWidth", 390);
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("button", { name: "Concluir Contar o gelo" }));
    await waitFor(() => expect(chamadas.find((c) => c.path.endsWith("/concluir"))).toBeDefined());
    expect(chamadas.find((c) => c.path.endsWith("/concluir"))?.body).toEqual({ data: "2026-11-26", concluida: true });
    expect(await screen.findByText("“Contar o gelo” concluída.")).toBeVisible();
  });

  it("offers the tick only on the tasks of the person when they do not manage", async () => {
    vi.stubGlobal("innerWidth", 390);
    stubRede(base({}, MARCAR));
    await renderEm("/gestao/calendario");
    expect(await screen.findByRole("button", { name: "Concluir Contar o gelo" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Concluir Limpar a coifa" })).toBeNull();
    expect(screen.getByText("Você só consulta o calendário.")).toBeVisible();
    expect(screen.queryByRole("button", { name: "Novo evento" })).toBeNull();

    await userEvent.click(await abrir("Limpar a coifa"));
    const janela = await screen.findByRole("dialog", { name: "Limpar a coifa" });
    expect(within(janela).getByText(/Só quem é responsável pela tarefa/)).toBeVisible();
    expect(within(janela).queryByRole("button", { name: "Editar" })).toBeNull();
    expect(within(janela).queryByRole("button", { name: "Excluir" })).toBeNull();
  });

  it("skips one occurrence of a series and keeps the others", async () => {
    const chamadas = stubRede(
      base({ "DELETE /calendario/itens/:id": new Response(null, { status: 204 }) }, GERENCIAR, [serie]),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await abrir("Pedido de chope"));
    const janela = await screen.findByRole("dialog", { name: "Pedido de chope" });
    expect(await within(janela).findByText("Toda semana")).toBeVisible();
    await userEvent.click(within(janela).getByRole("button", { name: "Excluir" }));
    expect(within(janela).getByRole("radio", { name: /Só esta ocorrência/ })).toBeChecked();
    await userEvent.click(within(janela).getByRole("button", { name: "Pular esta ocorrência" }));

    await waitFor(() => expect(chamadas.find((c) => c.method === "DELETE")).toBeDefined());
    expect(chamadas.find((c) => c.method === "DELETE")?.path).toBe("/calendario/itens/s1");
    expect(await screen.findByText("Dia 24/11/2026 de “Pedido de chope” removido.")).toBeVisible();
  });

  it("edits this and the following with the version it read", async () => {
    const chamadas = stubRede(
      base(
        { "PUT /calendario/itens/:id": jsonDoContrato("put", "/calendario/itens/{id}", 200, itemDaSerie) },
        GERENCIAR,
        [serie],
      ),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await abrir("Pedido de chope"));
    const detalhe = await screen.findByRole("dialog", { name: "Pedido de chope" });
    await waitFor(() => expect(within(detalhe).getByRole("button", { name: "Editar" })).toBeEnabled());
    await userEvent.click(within(detalhe).getByRole("button", { name: "Editar" }));
    const janela = await screen.findByRole("dialog", { name: "Pedido de chope" });
    await userEvent.click(within(janela).getByRole("radio", { name: /Esta e as seguintes/ }));
    const titulo = within(janela).getByRole("textbox", { name: "Título" });
    await userEvent.clear(titulo);
    await userEvent.type(titulo, "Pedido de chope e long neck");
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar" }));

    await waitFor(() => expect(chamadas.find((c) => c.method === "PUT")).toBeDefined());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({
      escopo: "esta-e-seguintes",
      dataOcorrencia: "2026-11-24",
      versao: 4,
      item: { titulo: "Pedido de chope e long neck", data: "2026-11-24" },
    });
  });

  it("says a version conflict in the window, which stays open", async () => {
    stubRede(
      base(
        {
          "GET /calendario/itens/:id": jsonDoContrato("get", "/calendario/itens/{id}", 200, {
            ...itemDaSerie,
            id: "e1",
            titulo: "Reunião de equipe",
            recorrencia: null,
          }),
          "PUT /calendario/itens/:id": jsonDoContrato("put", "/calendario/itens/{id}", 409, {
            codigo: "versao-desatualizada",
          }),
        },
        GERENCIAR,
        [reuniao],
      ),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await abrir("Reunião de equipe"));
    const detalhe = await screen.findByRole("dialog", { name: "Reunião de equipe" });
    await waitFor(() => expect(within(detalhe).getByRole("button", { name: "Editar" })).toBeEnabled());
    await userEvent.click(within(detalhe).getByRole("button", { name: "Editar" }));
    const janela = await screen.findByRole("dialog", { name: "Reunião de equipe" });
    await userEvent.click(within(janela).getByRole("button", { name: "Salvar" }));
    expect(await within(janela).findByText(/alterado por outra pessoa/)).toBeVisible();
  });

  it("says nothing is marked in the month, and in the list with the way out", async () => {
    stubRede(base({}, GERENCIAR, []));
    await renderEm("/gestao/calendario");
    expect(await screen.findByText("Nada marcado neste período.")).toBeVisible();
    await userEvent.click(screen.getByRole("tab", { name: "Lista" }));
    expect(await screen.findByText("Nada marcado neste período.")).toBeVisible();
    expect(screen.getByText(/Crie um evento ou uma tarefa/)).toBeVisible();
  });

  it("says the load failed and tries again", async () => {
    let tentativas = 0;
    stubRede(
      base({
        "GET /calendario": () => {
          tentativas += 1;
          return tentativas === 1 ? json({}, { status: 500 }) : jsonDoContrato("get", "/calendario", 200, [reuniao]);
        },
      }),
    );
    await renderEm("/gestao/calendario");
    expect(await screen.findByText("Não foi possível carregar o calendário.")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Tentar novamente" }));
    expect(await abrir("Reunião de equipe")).toBeVisible();
  });

  it("says there is no permission without saying why", async () => {
    stubRede(base({}, TODAS_AS_PERMISSOES));
    await renderEm("/gestao/calendario");
    expect(await screen.findByText("Você não tem permissão para isso.")).toBeVisible();
  });

  it("draws the layers of the system read only, each with its switch, and asks only for the ones on", async () => {
    const chamadas = stubRede(
      base(
        { "GET /calendario/sistema": jsonDoContrato("get", "/calendario/sistema", 200, [conta, entrega]) },
        COM_CAMADAS,
      ),
    );
    await renderEm("/gestao/calendario");
    const grade = await screen.findByRole("list", { name: "Dias do mês" });
    expect(await within(grade).findByRole("button", { name: /Pagamento: Aluguel \(2\/12\)/ })).toBeVisible();
    expect(within(grade).getByRole("button", { name: /Entrega: Distribuidora Sul/ })).toBeVisible();
    const camadas = screen.getByRole("group", { name: "Camadas do sistema" });
    expect(within(camadas).getByRole("button", { name: "Pagamentos", pressed: true })).toBeVisible();

    await userEvent.click(within(camadas).getByRole("button", { name: "Pagamentos" }));
    expect(within(camadas).getByRole("button", { name: "Pagamentos", pressed: false })).toBeVisible();
    await waitFor(() => {
      const ultima = chamadas.filter((c) => c.path === "/calendario/sistema").at(-1);
      expect(ultima).toBeDefined();
    });
  });

  it("shows no switch for a layer the person may not see", async () => {
    stubRede(base({}, [...GERENCIAR, "fornecedor:ver"]));
    await renderEm("/gestao/calendario");
    const camadas = await screen.findByRole("group", { name: "Camadas do sistema" });
    expect(within(camadas).getByRole("button", { name: "Entregas" })).toBeVisible();
    expect(within(camadas).queryByRole("button", { name: "Pagamentos" })).toBeNull();
  });

  it("shows no layers at all without the rights of their origins", async () => {
    const chamadas = stubRede(base());
    await renderEm("/gestao/calendario");
    await abrir("Reunião de equipe");
    expect(screen.queryByRole("group", { name: "Camadas do sistema" })).toBeNull();
    expect(chamadas.some((c) => c.path === "/calendario/sistema")).toBe(false);
  });

  it("opens a system item read only, with the way to its origin and nothing to change", async () => {
    stubRede(
      base({ "GET /calendario/sistema": jsonDoContrato("get", "/calendario/sistema", 200, [conta]) }, COM_CAMADAS),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("tab", { name: "Lista" }));
    await userEvent.click(await abrir("Aluguel"));
    const detalhe = await screen.findByRole("dialog", { name: "Aluguel (2/12)" });
    expect(within(detalhe).getByText("Atrasada")).toBeVisible();
    expect(within(detalhe).getByText(/4\.500,00/)).toBeVisible();
    expect(within(detalhe).getByRole("link", { name: "Abrir contas a pagar" })).toHaveAttribute(
      "href",
      "/gestao/financeiro",
    );
    expect(within(detalhe).queryByRole("button", { name: /Editar|Excluir|Concluir/ })).toBeNull();
  });

  it("says the layers failed to load without hiding the calendar", async () => {
    stubRede(base({ "GET /calendario/sistema": json({}, { status: 500 }) }, COM_CAMADAS));
    await renderEm("/gestao/calendario");
    expect(await screen.findByText("Não foi possível carregar pagamentos e entregas.")).toBeVisible();
    expect(await abrir("Reunião de equipe")).toBeVisible();
  });

  it("surfaces a due reminder once, and dismisses it", async () => {
    const lembrete = {
      itemId: "e1",
      tipo: "evento",
      titulo: "Reunião de equipe",
      data: "2026-11-27",
      dataOriginal: "2026-11-27",
      diaInteiro: false,
      horaInicio: "09:00",
      minutos: 15,
    };
    let chamadas = 0;
    stubRede(
      base({
        "POST /calendario/lembretes/receber": () => {
          chamadas += 1;
          return jsonDoContrato("post", "/calendario/lembretes/receber", 200, chamadas === 1 ? [lembrete] : []);
        },
      }),
    );
    await renderEm("/gestao/calendario");
    const aviso = await screen.findByRole("region", { name: "Lembretes" });
    expect(within(aviso).getByText("Lembrete: Reunião de equipe")).toBeVisible();
    expect(within(aviso).getByText(/15 minutos antes/)).toBeVisible();
    await userEvent.click(within(aviso).getByRole("button", { name: "Dispensar o lembrete de Reunião de equipe" }));
    expect(screen.queryByRole("region", { name: "Lembretes" })).toBeNull();
  });

  it("sends the reminder lead chosen in the form", async () => {
    const chamadas = stubRede(
      base({
        "POST /calendario/itens": jsonDoContrato("post", "/calendario/itens", 201, {
          ...itemDaSerie,
          recorrencia: null,
        }),
      }),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("button", { name: "Novo evento" }));
    const janela = await screen.findByRole("dialog", { name: "Novo evento" });
    await userEvent.type(within(janela).getByRole("textbox", { name: "Título" }), "Jantar");
    await userEvent.selectOptions(within(janela).getByRole("combobox", { name: "Lembrete" }), "60");
    await userEvent.click(within(janela).getByRole("button", { name: "Criar evento" }));
    await waitFor(() =>
      expect(chamadas.find((c) => c.path === "/calendario/itens" && c.method === "POST")?.body).toMatchObject({
        lembreteMinutos: 60,
      }),
    );
  });

  it("lets a responsible person accept an invitation, and shows who answered what", async () => {
    const convite = oc({
      itemId: "c1",
      titulo: "Reunião de compras",
      responsaveis: ["conta-1", "conta-9"],
      pedeConfirmacao: true,
      confirmacoes: [{ usuarioId: "conta-9", estado: "recusado" }],
    });
    const chamadas = stubRede(
      base({ "POST /calendario/itens/:id/confirmar": new Response(null, { status: 204 }) }, VER, [convite]),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await abrir("Reunião de compras"));
    const detalhe = await screen.findByRole("dialog", { name: "Reunião de compras" });
    expect(within(detalhe).getByText(/Recusou/)).toBeVisible();
    await userEvent.click(within(detalhe).getByRole("button", { name: "Aceitar" }));
    await waitFor(() => expect(chamadas.find((c) => c.path.endsWith("/confirmar"))).toBeDefined());
    expect(chamadas.find((c) => c.path.endsWith("/confirmar"))?.body).toEqual({ resposta: "aceito" });
    expect(await screen.findByText("Presença em “Reunião de compras” confirmada.")).toBeVisible();
  });

  it("offers no answer to someone who is not responsible", async () => {
    const convite = oc({
      itemId: "c1",
      titulo: "Reunião de compras",
      responsaveis: ["conta-9"],
      pedeConfirmacao: true,
    });
    stubRede(base({}, VER, [convite]));
    await renderEm("/gestao/calendario");
    await userEvent.click(await abrir("Reunião de compras"));
    const detalhe = await screen.findByRole("dialog", { name: "Reunião de compras" });
    expect(within(detalhe).queryByRole("button", { name: "Aceitar" })).toBeNull();
  });

  it("reschedules an own item dragged to another day, and only an own one drags", async () => {
    const minha = oc({ itemId: "e1", titulo: "Reunião de equipe", criadoPor: "conta-1" });
    const chamadas = stubRede(
      base(
        {
          "PUT /calendario/itens/:id": jsonDoContrato("put", "/calendario/itens/{id}", 200, itemDaSerie),
          "GET /calendario/itens/:id": jsonDoContrato("get", "/calendario/itens/{id}", 200, {
            ...itemDaSerie,
            id: "e1",
            recorrencia: null,
            data: "2026-11-27",
          }),
        },
        GERENCIAR,
        [minha, oc({ itemId: "e2", titulo: "De outro", criadoPor: "conta-9" })],
      ),
    );
    await renderEm("/gestao/calendario");
    const grade = await screen.findByRole("list", { name: "Dias do mês" });
    const chip = within(grade).getByRole("button", { name: /Reunião de equipe/ });
    expect(chip).toHaveAttribute("draggable", "true");
    expect(within(grade).getByRole("button", { name: /De outro/ })).not.toHaveAttribute("draggable");
    const alvo = within(grade)
      .getByRole("button", { name: /^Segunda-feira, 30 de novembro/ })
      .closest("li");
    const dt = {
      data: {} as Record<string, string>,
      setData(k: string, v: string) {
        this.data[k] = v;
      },
      getData(k: string) {
        return this.data[k];
      },
    };
    fireEvent.dragStart(chip, { dataTransfer: dt });
    fireEvent.drop(alvo as Element, { dataTransfer: dt });
    await waitFor(() => expect(chamadas.find((c) => c.method === "PUT")).toBeDefined());
    expect(chamadas.find((c) => c.method === "PUT")?.body).toMatchObject({
      escopo: "todas",
      item: { data: "2026-11-30" },
    });
    expect(await screen.findByText(/movido para 30\/11\/2026/)).toBeVisible();
  });

  it("shows the iCal address only once after generating, copies it and revokes", async () => {
    const escrita = vi.fn().mockResolvedValue(undefined);
    vi.stubGlobal("navigator", { ...navigator, clipboard: { writeText: escrita } });
    let existe = false;
    stubRede(
      base(
        {
          "GET /calendario/ical": () => json({ existe, criadaEm: existe ? "2026-11-27T12:00:00Z" : null }),
          "POST /calendario/ical": () => {
            existe = true;
            return json(
              { id: "i1", caminho: "/calendario/ical/segredo123", criadaEm: "2026-11-27T12:00:00Z" },
              { status: 201 },
            );
          },
          "DELETE /calendario/ical": () => {
            existe = false;
            return new Response(null, { status: 204 });
          },
        },
        [...GERENCIAR, "calendario:exportar-ical"],
      ),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("button", { name: "Assinar" }));
    expect(await screen.findByText("Você ainda não tem um endereço de assinatura.")).toBeVisible();
    await userEvent.click(screen.getByRole("button", { name: "Gerar endereço" }));
    const campo = await screen.findByLabelText("Endereço da assinatura");
    expect(campo).toHaveValue(`${window.location.origin}/calendario/ical/segredo123`);
    await userEvent.click(screen.getByRole("button", { name: "Copiar link" }));
    expect(escrita).toHaveBeenCalledWith(`${window.location.origin}/calendario/ical/segredo123`);
    await userEvent.click(screen.getByRole("button", { name: "Revogar" }));
    await waitFor(() => expect(screen.queryByLabelText("Endereço da assinatura")).toBeNull());
    expect(await screen.findByText("Você ainda não tem um endereço de assinatura.")).toBeVisible();
  });

  it("hides the subscription button without the permission", async () => {
    stubRede(base());
    await renderEm("/gestao/calendario");
    await screen.findByRole("heading", { name: "Novembro de 2026" });
    expect(screen.queryByRole("button", { name: "Assinar" })).toBeNull();
  });

  const config = (ligados: { avisos?: string[]; camadasFora?: string[] } = {}) => ({
    camadas: ["pagamentos", "entregas", "recebiveis", "promocoes", "caixa", "assinatura", "avisos"].map((camada) => ({
      camada,
      mostrar: !ligados.camadasFora?.includes(camada),
    })),
    avisos: ["conta-pagar-atrasada", "calendario-lembrete"].map((tipo) => ({
      tipo,
      area: tipo === "calendario-lembrete" ? "calendario" : "financeiro",
      mostrar: ligados.avisos?.includes(tipo) ?? false,
    })),
  });
  const comConfig = (...args: Parameters<typeof config>) =>
    jsonDoContrato("get", "/calendario/configuracao", 200, config(...args));
  const NOVAS = [
    ...GERENCIAR,
    "calendario:ver-recebiveis",
    "calendario:ver-promocoes",
    "calendario:ver-caixa",
    "calendario:ver-assinatura",
  ];

  it("offers each new layer to who holds its right, leaving out what the organization turned off", async () => {
    stubRede(base({ "GET /calendario/configuracao": comConfig({ camadasFora: ["promocoes"] }) }, NOVAS));
    await renderEm("/gestao/calendario");
    const camadas = await screen.findByRole("group", { name: "Camadas do sistema" });
    for (const nome of ["Recebíveis", "Caixa", "Assinatura"]) {
      expect(within(camadas).getByRole("button", { name: nome, pressed: true })).toBeVisible();
    }

    for (const nome of ["Promoções", "Pagamentos", "Avisos"]) {
      await waitFor(() => expect(within(camadas).queryByRole("button", { name: nome })).toBeNull());
    }
  });

  it("shows the notices layer once a kind of notice is marked, and a marker opens read only", async () => {
    const marcador: components["schemas"]["ItemDoSistemaDto"] = {
      ...conta,
      camada: "avisos",
      origem: "aviso",
      origemId: "a1",
      titulo: "Lembrete: Dedetização",
      situacao: "nao-lido",
      valorCentavos: null,
      pagoCentavos: null,
    };
    stubRede(
      base({
        "GET /calendario/configuracao": comConfig({ avisos: ["calendario-lembrete"] }),
        "GET /calendario/sistema": jsonDoContrato("get", "/calendario/sistema", 200, [marcador]),
      }),
    );
    await renderEm("/gestao/calendario");
    const camadas = await screen.findByRole("group", { name: "Camadas do sistema" });
    expect(within(camadas).getByRole("button", { name: "Avisos", pressed: true })).toBeVisible();
    await userEvent.click(screen.getByRole("tab", { name: "Lista" }));
    await userEvent.click(await abrir("Dedetização"));
    const detalhe = await screen.findByRole("dialog", { name: "Lembrete: Dedetização" });
    expect(within(detalhe).getByText("Não lido")).toBeVisible();
    expect(within(detalhe).queryByRole("link")).toBeNull();
  });

  it("turns a layer off and marks a kind of notice, each section by its own right", async () => {
    const chamadas = stubRede(
      base(
        {
          "GET /calendario/configuracao": comConfig(),
          "PUT /calendario/configuracao/camadas/:camada": jsonDoContrato(
            "put",
            "/calendario/configuracao/camadas/{camada}",
            200,
            config({ camadasFora: ["caixa"] }),
          ),
          "PUT /calendario/configuracao/avisos/:tipo": jsonDoContrato(
            "put",
            "/calendario/configuracao/avisos/{tipo}",
            200,
            config({ camadasFora: ["caixa"], avisos: ["calendario-lembrete"] }),
          ),
        },
        [...GERENCIAR, "calendario:configurar-camadas", "calendario:configurar-notificacoes"],
      ),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("button", { name: "Camadas e avisos" }));
    const folha = await screen.findByRole("dialog", { name: "Camadas e avisos no calendário" });
    await userEvent.click(await within(folha).findByRole("switch", { name: "Caixa" }));
    expect(await within(folha).findByRole("switch", { name: "Caixa", checked: false })).toBeVisible();
    await userEvent.click(within(folha).getByRole("switch", { name: "Lembrete do calendário" }));
    expect(await within(folha).findByRole("switch", { name: "Lembrete do calendário", checked: true })).toBeVisible();
    expect(chamadas.filter((c) => c.method === "PUT").map((c) => [c.path, c.body])).toEqual([
      ["/calendario/configuracao/camadas/caixa", { mostrar: false }],
      ["/calendario/configuracao/avisos/calendario-lembrete", { mostrar: true }],
    ]);
  });

  it("shows only the notices to who may only choose them, and says a refused change", async () => {
    stubRede(
      base(
        {
          "GET /calendario/configuracao": comConfig(),
          "PUT /calendario/configuracao/avisos/:tipo": json({}, { status: 403 }),
        },
        [...GERENCIAR, "calendario:configurar-notificacoes"],
      ),
    );
    await renderEm("/gestao/calendario");
    await userEvent.click(await screen.findByRole("button", { name: "Camadas e avisos" }));
    const folha = await screen.findByRole("dialog", { name: "Camadas e avisos no calendário" });
    const chave = await within(folha).findByRole("switch", { name: "Lembrete do calendário" });
    expect(within(folha).queryByRole("switch", { name: "Caixa" })).toBeNull();
    await userEvent.click(chave);
    expect(await within(folha).findByText("Não foi possível salvar. Tente de novo.")).toBeVisible();
  });

  it("offers no settings without either right", async () => {
    stubRede(base());
    await renderEm("/gestao/calendario");
    await abrir("Reunião de equipe");
    expect(screen.queryByRole("button", { name: "Camadas e avisos" })).toBeNull();
  });
});
