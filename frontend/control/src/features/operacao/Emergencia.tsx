import { BottomSheet, Button, Notice, Select, Textarea, TextField } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useState } from "react";
import { listar, obter } from "../organizacoes/api";
import {
  definirImpersonacao,
  type Painel,
  type Resposta,
  type ResultadoDaEmergencia,
  revogarAdministradores,
  revogarOrganizacao,
  revogarTodas,
  revogarUsuario,
  rotacionarSegredos,
  suspenderOrganizacao,
} from "./api";

const PALAVRA = "CONFIRMAR";

type Botao = "organizacao" | "usuario" | "todas" | "administradores" | "suspender" | "impersonacao" | "segredos";

interface Entrada {
  motivo: string;
  confirmacao: string;
  organizacao: string;
  conta: string;
}

interface Definicao {
  titulo: string;
  descricao: string;
  acao: string;
  precisaOrganizacao: boolean;
  precisaConta: boolean;
  enviar: (e: Entrada, painel: Painel) => Promise<Resposta<unknown>>;
  /** What the person reads after it worked. */
  resumo: (valor: unknown) => string;
}

const sessoes = (v: unknown) => {
  const r = v as ResultadoDaEmergencia;
  return `${r.sessoes} sessão(ões) revogada(s)${r.falhas > 0 ? `; ${r.falhas} organização(ões) falharam, repita` : ""}.`;
};

const DEFINICOES: Record<Botao, Definicao> = {
  organizacao: {
    titulo: "Revogar sessões de uma organização",
    descricao: "Todas as pessoas da organização precisam entrar de novo.",
    acao: "Revogar sessões da organização",
    precisaOrganizacao: true,
    precisaConta: false,
    enviar: (e) => revogarOrganizacao({ organizacao: e.organizacao, motivo: e.motivo, confirmacao: e.confirmacao }),
    resumo: sessoes,
  },
  usuario: {
    titulo: "Revogar sessões de um usuário",
    descricao: "Só essa pessoa precisa entrar de novo.",
    acao: "Revogar sessões do usuário",
    precisaOrganizacao: true,
    precisaConta: true,
    enviar: (e) =>
      revogarUsuario({ organizacao: e.organizacao, conta: e.conta, motivo: e.motivo, confirmacao: e.confirmacao }),
    resumo: sessoes,
  },
  todas: {
    titulo: "Revogar as sessões de todos",
    descricao: "Todas as pessoas de todas as organizações saem agora.",
    acao: "Revogar sessões de todos",
    precisaOrganizacao: false,
    precisaConta: false,
    enviar: (e) => revogarTodas({ motivo: e.motivo, confirmacao: e.confirmacao }),
    resumo: sessoes,
  },
  administradores: {
    titulo: "Revogar sessões dos administradores",
    descricao: "Os outros administradores saem agora. A sua sessão continua, para você terminar o trabalho.",
    acao: "Revogar sessões dos administradores",
    precisaOrganizacao: false,
    precisaConta: false,
    enviar: (e) => revogarAdministradores({ motivo: e.motivo, confirmacao: e.confirmacao }),
    resumo: sessoes,
  },
  suspender: {
    titulo: "Suspender uma organização agora",
    descricao: "A organização é recusada na próxima chamada. Nenhum dado é apagado; reativar é pela ficha dela.",
    acao: "Suspender agora",
    precisaOrganizacao: true,
    precisaConta: false,
    enviar: (e) => suspenderOrganizacao({ organizacao: e.organizacao, motivo: e.motivo, confirmacao: e.confirmacao }),
    resumo: () => "Organização suspensa.",
  },
  impersonacao: {
    titulo: "Desligar toda impersonação",
    descricao: "Liga a chave global que impede novas sessões de suporte em qualquer organização.",
    acao: "Desligar impersonação",
    precisaOrganizacao: false,
    precisaConta: false,
    enviar: (e, p) =>
      definirImpersonacao({ desligada: !p.impersonacao.desligada, motivo: e.motivo, confirmacao: e.confirmacao }),
    resumo: (v) =>
      (v as Painel["impersonacao"]).desligada ? "Impersonação desligada." : "Impersonação liberada de novo.",
  },
  segredos: {
    titulo: "Rotacionar segredos",
    descricao:
      "Revoga todas as sessões (de todos os clientes e dos outros administradores) e mostra o roteiro do runbook. Quem tem o host troca os segredos.",
    acao: "Revogar sessões e ver o roteiro",
    precisaOrganizacao: false,
    precisaConta: false,
    enviar: (e) => rotacionarSegredos({ motivo: e.motivo, confirmacao: e.confirmacao }),
    resumo: sessoes,
  },
};

function Organizacoes({ valor, aoMudar }: { valor: string; aoMudar: (id: string) => void }) {
  const lista = useQuery({
    queryKey: ["control", "emergencia", "organizacoes"],
    queryFn: () => listar({ busca: "", situacao: "todas", pagina: 1 }),
    retry: false,
  });
  return (
    <Select label="Organização" value={valor} onChange={(e) => aoMudar(e.target.value)}>
      <option value="">Escolha a organização</option>
      {(lista.data?.itens ?? []).map((o) => (
        <option key={o.id} value={o.id}>
          {o.nome}
        </option>
      ))}
    </Select>
  );
}

function Usuarios({
  organizacao,
  valor,
  aoMudar,
}: {
  organizacao: string;
  valor: string;
  aoMudar: (id: string) => void;
}) {
  const ficha = useQuery({
    queryKey: ["control", "emergencia", "usuarios", organizacao],
    queryFn: () => obter(organizacao),
    enabled: organizacao !== "",
    retry: false,
  });
  return (
    <Select label="Usuário" value={valor} onChange={(e) => aoMudar(e.target.value)} disabled={organizacao === ""}>
      <option value="">Escolha o usuário</option>
      {(ficha.data?.usuarios ?? []).map((u) => (
        <option key={u.id} value={u.id}>
          {u.nome}
          {u.email ? ` (${u.email})` : ""}
        </option>
      ))}
    </Select>
  );
}

function Janela({ botao, painel, aoFechar }: { botao: Botao; painel: Painel; aoFechar: () => void }) {
  const d = DEFINICOES[botao];
  const religar = botao === "impersonacao" && painel.impersonacao.desligada;
  const [e, setE] = useState<Entrada>({ motivo: "", confirmacao: "", organizacao: "", conta: "" });
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | undefined>();
  const [feito, setFeito] = useState<{ texto: string; roteiro: string[] | null } | undefined>();
  const pronto =
    e.confirmacao === PALAVRA &&
    e.motivo.trim().length >= 5 &&
    (!d.precisaOrganizacao || e.organizacao !== "") &&
    (!d.precisaConta || e.conta !== "");

  async function submeter(evento: FormEvent) {
    evento.preventDefault();
    if (!pronto) {
      setErro(`Digite ${PALAVRA} e diga o motivo (pelo menos 5 letras).`);
      return;
    }

    setEnviando(true);
    setErro(undefined);
    const r = await d.enviar({ ...e, motivo: e.motivo.trim() }, painel);
    setEnviando(false);
    if (r.tipo === "ok") {
      setFeito({ texto: d.resumo(r.valor), roteiro: (r.valor as ResultadoDaEmergencia).roteiro ?? null });
    } else {
      setErro(
        r.tipo === "nao-encontrada"
          ? "Não encontrado: confira a organização e o usuário."
          : r.tipo === "invalida"
            ? "Confira CONFIRMAR e o motivo."
            : "Não foi possível concluir. Tente de novo.",
      );
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberto) => {
        if (!aberto) {
          aoFechar();
        }
      }}
      title={religar ? "Liberar a impersonação de novo" : d.titulo}
      description={d.descricao}
      janela
      loading={enviando}
      error={erro}
      footer={
        feito ? (
          <Button onClick={aoFechar}>Fechar</Button>
        ) : (
          <>
            <Button variant="secondary" onClick={aoFechar}>
              Cancelar
            </Button>
            <Button type="submit" form="emergencia" variant="danger" loading={enviando}>
              {religar ? "Liberar impersonação" : d.acao}
            </Button>
          </>
        )
      }
    >
      {feito ? (
        <>
          <Notice tone="info" icon="check" title="Feito.">
            {feito.texto}
          </Notice>
          {feito.roteiro ? (
            <ol className="ct-roteiro" aria-label="Roteiro de rotação de segredos">
              {feito.roteiro.map((passo) => (
                <li key={passo}>{passo}</li>
              ))}
            </ol>
          ) : null}
        </>
      ) : (
        <form id="emergencia" onSubmit={(ev) => void submeter(ev)} className="ct-formulario">
          {d.precisaOrganizacao ? (
            <Organizacoes valor={e.organizacao} aoMudar={(organizacao) => setE({ ...e, organizacao, conta: "" })} />
          ) : null}
          {d.precisaConta ? (
            <Usuarios organizacao={e.organizacao} valor={e.conta} aoMudar={(conta) => setE({ ...e, conta })} />
          ) : null}
          <Textarea
            label="Motivo"
            hint="Fica na auditoria da plataforma."
            value={e.motivo}
            onChange={(ev) => setE({ ...e, motivo: ev.target.value })}
            maxLength={500}
            rows={3}
          />
          <TextField
            label={`Digite ${PALAVRA} para continuar`}
            value={e.confirmacao}
            onChange={(ev) => setE({ ...e, confirmacao: ev.target.value })}
            autoComplete="off"
          />
        </form>
      )}
    </BottomSheet>
  );
}

/** The emergency zone: only for who holds `seguranca:emergencia` (the screen decides; the server decides again on every button). */
export function ZonaDeEmergencia({ painel }: { painel: Painel }) {
  const [aberto, setAberto] = useState<Botao | undefined>();
  const botoes: Botao[] = [
    "organizacao",
    "usuario",
    "todas",
    "administradores",
    "suspender",
    "impersonacao",
    "segredos",
  ];
  return (
    <section className="ct-cartao" aria-labelledby="op-emergencia">
      <h2 id="op-emergencia" className="ct-titulo-cartao">
        Emergência
      </h2>
      <p className="ct-suave">
        Cada botão pede o motivo e a palavra {PALAVRA}, e fica na auditoria. Impersonação:{" "}
        <b>{painel.impersonacao.desligada ? "desligada" : "liberada"}</b>.
      </p>
      <div className="ct-botoes-emergencia">
        {botoes.map((b) => (
          <Button key={b} variant="secondary" onClick={() => setAberto(b)}>
            {b === "impersonacao" && painel.impersonacao.desligada ? "Liberar impersonação" : DEFINICOES[b].acao}
          </Button>
        ))}
      </div>
      {aberto ? <Janela key={aberto} botao={aberto} painel={painel} aoFechar={() => setAberto(undefined)} /> : null}
    </section>
  );
}
