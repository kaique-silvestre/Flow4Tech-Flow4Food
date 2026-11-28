import { BottomSheet, Button, Notice, Skeleton, ToneBadge } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useEffect, useId, useRef, useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { ComandasDoCliente } from "./ComandasDoCliente";
import { type Cliente, chaveDoCliente, useCliente } from "./consultas";
import { AvisoDeDuplicidade, CamposDoCadastro, useFormularioDoCliente } from "./FormularioDoCliente";
import { type CamposDoCliente, desde, mensagemDeErro, SEM_CONEXAO, situacaoDoCliente } from "./logica";

const paraCampos = (c: Cliente): CamposDoCliente => ({
  nome: c.nome,
  telefone: c.telefone ?? "",
  email: c.email ?? "",
  documento: c.documento ?? "",
});

/** Keeps the record on screen and in the list equal to what the server just answered. */
function useGuardar() {
  const queryClient = useQueryClient();
  return (cliente: Cliente) => {
    queryClient.setQueryData(chaveDoCliente(cliente.id), cliente);
    return queryClient.invalidateQueries({ queryKey: ["clientes"] });
  };
}

function Editar({ cliente, onAbrir }: { cliente: Cliente; onAbrir: (id: string) => void }) {
  const guardar = useGuardar();
  const [salvo, setSalvo] = useState(false);
  const formulario = useFormularioDoCliente(
    paraCampos(cliente),
    (dados, confirmarDuplicidade) =>
      api.PUT("/clientes/{clienteId}", {
        params: { path: { clienteId: cliente.id } },
        body: { ...dados, confirmarDuplicidade },
      }),
    (novo) => {
      formulario.setCampos(paraCampos(novo));
      setSalvo(true);
      void guardar(novo);
    },
  );
  return (
    <form
      className="agenda-form"
      onSubmit={(e) => {
        setSalvo(false);
        void formulario.enviar(e);
      }}
      noValidate
    >
      <CamposDoCadastro formulario={formulario} />
      <AvisoDeDuplicidade candidatos={formulario.candidatos} onAbrir={onAbrir} />
      <div className="agenda-acoes">
        <Button type="submit" loading={formulario.enviando}>
          {formulario.candidatos ? "Salvar mesmo assim" : "Salvar cadastro"}
        </Button>
      </div>
      {formulario.falha ? <Notice tone="error">{formulario.falha}</Notice> : null}
      {salvo ? <Notice tone="info">Cadastro salvo.</Notice> : null}
    </form>
  );
}

function Leitura({ cliente }: { cliente: Cliente }) {
  return (
    <dl className="caixa-valores clientes-dados">
      {(
        [
          ["Telefone", cliente.telefone],
          ["E-mail", cliente.email],
          ["CPF ou CNPJ", cliente.documento],
        ] as const
      ).map(([rotulo, valor]) => (
        <div key={rotulo}>
          <dt>{rotulo}</dt>
          <dd className="f4-num">{valor ?? "Não informado"}</dd>
        </div>
      ))}
    </dl>
  );
}

const RISCOS = {
  "revogar-consentimento": {
    botao: "Retirar consentimento",
    confirmar: "Confirmar retirada",
    texto: "O cadastro continua, mas não muda mais nem entra em comanda nova. Não há como registrar de novo por aqui.",
    falhou: "consentimento",
  },
  anonimizar: {
    botao: "Anonimizar cliente",
    confirmar: "Confirmar anonimização",
    texto:
      "Nome, telefone, e-mail e documento são apagados e não voltam. Comandas e pagamentos antigos continuam, sem identificar a pessoa.",
    falhou: "anonimização",
  },
} as const;

type Risco = keyof typeof RISCOS;

function Confirmacao({
  risco,
  enviando,
  onVoltar,
  onConfirmar,
}: {
  risco: Risco;
  enviando: boolean;
  onVoltar: () => void;
  onConfirmar: () => void;
}) {
  const grupo = useRef<HTMLDivElement>(null);
  // The safe answer takes the focus: Enter right after asking does not erase anything.
  useEffect(() => {
    grupo.current?.querySelector("button")?.focus();
  }, []);
  return (
    <div ref={grupo} className="agenda-form">
      <Notice tone="warning">{RISCOS[risco].texto}</Notice>
      <div className="agenda-acoes">
        <Button variant="secondary" disabled={enviando} onClick={onVoltar}>
          Voltar
        </Button>
        <Button loading={enviando} onClick={onConfirmar}>
          {RISCOS[risco].confirmar}
        </Button>
      </div>
    </div>
  );
}

/** Consent and the rights of the person (LGPD). Both actions are one way, so each asks first. */
function Privacidade({ cliente, permissoes }: { cliente: Cliente; permissoes: Permissoes }) {
  const titulo = useId();
  const queryClient = useQueryClient();
  const guardar = useGuardar();
  const botoes = useRef<HTMLDivElement>(null);
  const [pedindo, setPedindo] = useState<Risco | null>(null);
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  const { consentimento } = cliente;
  const disponiveis: Risco[] = [
    ...(permissoes.pode("cliente:editar") && situacaoDoCliente(cliente).vigente
      ? (["revogar-consentimento"] as const)
      : []),
    ...(permissoes.pode("cliente:anonimizar") && cliente.estado === "ativo" ? (["anonimizar"] as const) : []),
  ];

  async function confirmar(risco: Risco) {
    setEnviando(true);
    setFalha(null);
    try {
      const { data, error, response } = await api.POST(`/clientes/{clienteId}/${risco}`, {
        params: { path: { clienteId: cliente.id } },
      });
      setPedindo(null);
      if (data) {
        await guardar(data);
      } else {
        setFalha(mensagemDeErro(response.status, error?.codigo));
        await queryClient.invalidateQueries({ queryKey: ["clientes"] });
      }
    } catch {
      setFalha(SEM_CONEXAO);
    } finally {
      setEnviando(false);
    }
  }

  return (
    <section className="agenda-secao" aria-labelledby={titulo}>
      <h3 id={titulo} className="agenda-subtitulo">
        Privacidade (LGPD)
      </h3>
      <p className="agenda-nota">
        {consentimento.revogadoEm
          ? `Consentimento retirado em ${desde(consentimento.revogadoEm)}.`
          : consentimento.concedido
            ? `Consentiu em ${desde(consentimento.quando)} · ${consentimento.finalidade}, texto versão ${consentimento.versaoDoTexto}.`
            : "Sem consentimento registrado."}
      </p>
      {disponiveis.length > 0 ? (
        <div ref={botoes} className="agenda-acoes">
          {disponiveis.map((risco) => (
            <Button
              key={risco}
              variant="secondary"
              data-risco={risco}
              aria-expanded={pedindo === risco}
              disabled={enviando}
              onClick={() => setPedindo(risco)}
            >
              {RISCOS[risco].botao}
            </Button>
          ))}
        </div>
      ) : null}
      {pedindo ? (
        <Confirmacao
          key={pedindo}
          risco={pedindo}
          enviando={enviando}
          onVoltar={() => {
            botoes.current?.querySelector<HTMLButtonElement>(`[data-risco="${pedindo}"]`)?.focus();
            setPedindo(null);
          }}
          onConfirmar={() => void confirmar(pedindo)}
        />
      ) : null}
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </section>
  );
}

function Ficha({
  cliente,
  permissoes,
  onAbrir,
}: {
  cliente: Cliente;
  permissoes: Permissoes;
  onAbrir: (id: string) => void;
}) {
  const titulo = useId();
  const situacao = situacaoDoCliente(cliente);
  const podeEditar = permissoes.pode("cliente:editar") && situacao.vigente;
  // Saving replaces every contact: with masked values on the screen it would destroy what the person cannot see.
  const editavel = podeEditar && !cliente.dadosMascarados;
  const anonimizado = cliente.estado !== "ativo";
  return (
    <>
      <p>
        <ToneBadge tone={situacao.tom}>{situacao.texto}</ToneBadge>
      </p>
      {anonimizado ? <Notice tone="info">Cadastro anonimizado: não se edita.</Notice> : null}
      <section className="agenda-secao" aria-labelledby={titulo}>
        <h3 id={titulo} className="agenda-subtitulo">
          Cadastro
        </h3>
        {editavel ? <Editar cliente={cliente} onAbrir={onAbrir} /> : <Leitura cliente={cliente} />}
        {cliente.dadosMascarados && !anonimizado ? (
          <p className="agenda-nota">
            {podeEditar
              ? "Dados pessoais mascarados para o seu perfil: o cadastro não pode ser alterado por quem vê os dados mascarados."
              : "Dados pessoais mascarados para o seu perfil."}
          </p>
        ) : null}
      </section>
      {permissoes.pode("cliente:vincular") && permissoes.pode("comanda:ver") ? (
        <ComandasDoCliente cliente={cliente} vigente={situacao.vigente} />
      ) : null}
      <Privacidade cliente={cliente} permissoes={permissoes} />
    </>
  );
}

/** The record of one customer: the side panel on tablet and computer, the bottom sheet on the phone. */
export function ClienteSheet({
  id,
  permissoes,
  onFechar,
  onAbrir,
}: {
  id: string;
  permissoes: Permissoes;
  onFechar: () => void;
  onAbrir: (id: string) => void;
}) {
  const consulta = useCliente(id);
  const cliente = consulta.data;
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title={cliente?.nome ?? "Cliente"}
      description={cliente ? `Cliente desde ${desde(cliente.criadoEm)}` : undefined}
      footer={
        <Button variant="secondary" onClick={onFechar}>
          Fechar
        </Button>
      }
    >
      {cliente ? (
        <Ficha key={cliente.id} cliente={cliente} permissoes={permissoes} onAbrir={onAbrir} />
      ) : consulta.isPending ? (
        <Skeleton label="Carregando o cadastro" />
      ) : consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar o cadastro.
        </Notice>
      ) : (
        <Notice tone="info">Cliente não encontrado.</Notice>
      )}
    </BottomSheet>
  );
}
