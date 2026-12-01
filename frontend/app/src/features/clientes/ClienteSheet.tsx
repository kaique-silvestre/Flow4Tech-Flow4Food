import {
  BottomSheet,
  Button,
  KeyValue,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  SheetBody,
  Skeleton,
  Switch,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  ToneBadge,
  useFaixa,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { ComandasDoCliente } from "./ComandasDoCliente";
import { AvatarDoCliente } from "./comum";
import { type Cliente, chaveDoCliente, useCliente } from "./consultas";
import { FiadoDoCliente } from "./FiadoDoCliente";
import { AvisoDeDuplicidade, CamposDoCadastro, useFormularioDoCliente } from "./FormularioDoCliente";
import {
  type CamposDoCliente,
  DESCRICAO_DO_ATENDIMENTO,
  desde,
  formatarContato,
  mensagemDeErro,
  SEM_CONEXAO,
  situacaoDoCliente,
} from "./logica";
import { VouchersDoCliente } from "./VouchersDoCliente";

const paraCampos = (c: Cliente): CamposDoCliente => ({
  nome: c.nome,
  telefone: formatarContato("telefone", c.telefone) ?? "",
  email: c.email ?? "",
  documento: formatarContato("documento", c.documento) ?? "",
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
      className="cli-pilha"
      onSubmit={(e) => {
        setSalvo(false);
        void formulario.enviar(e);
      }}
      noValidate
    >
      <AvisoDeDuplicidade candidatos={formulario.candidatos} onAbrir={onAbrir} />
      <div className="f4-section">
        <CamposDoCadastro formulario={formulario} naFicha />
        <div className="cli-acoes">
          <Button type="submit" size="sm" loading={formulario.enviando}>
            {formulario.candidatos ? "Salvar mesmo assim" : "Salvar cadastro"}
          </Button>
        </div>
      </div>
      {formulario.falha ? <Notice tone="error">{formulario.falha}</Notice> : null}
      {salvo ? <Notice tone="info">Cadastro salvo.</Notice> : null}
    </form>
  );
}

function Leitura({ cliente }: { cliente: Cliente }) {
  return (
    <div className="f4-section">
      <KeyValue
        items={(
          [
            ["Telefone", formatarContato("telefone", cliente.telefone)],
            ["E-mail", cliente.email],
            ["CPF ou CNPJ", formatarContato("documento", cliente.documento)],
          ] as const
        ).map(([label, valor]) => ({ label, value: valor ?? "Não informado" }))}
      />
    </div>
  );
}

const RISCOS = {
  "revogar-consentimento": {
    titulo: "Retirar o consentimento de",
    confirmar: "Confirmar retirada",
    texto: "O cadastro continua, mas não muda mais nem entra em comanda nova. Não há como registrar de novo por aqui.",
    variante: "primary",
  },
  anonimizar: {
    titulo: "Anonimizar",
    confirmar: "Confirmar anonimização",
    texto:
      "Nome, telefone, e-mail e documento são apagados e não voltam. Comandas e pagamentos antigos continuam, sem identificar a pessoa.",
    variante: "danger",
  },
} as const;

type Risco = keyof typeof RISCOS;

/** A small window over the record that names who is affected. "Cancelar" comes first, so it takes the focus: Enter right after asking does not erase anything. */
function Confirmacao({
  risco,
  nome,
  enviando,
  onVoltar,
  onConfirmar,
}: {
  risco: Risco;
  nome: string;
  enviando: boolean;
  onVoltar: () => void;
  onConfirmar: () => void;
}) {
  const { titulo, texto, confirmar, variante } = RISCOS[risco];
  return (
    <BottomSheet
      open
      dialogo
      onOpenChange={(aberta) => !aberta && !enviando && onVoltar()}
      title={`${titulo} ${nome}`}
      description={texto}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" disabled={enviando} onClick={onVoltar}>
            Cancelar
          </Button>
          <Button variant={variante} loading={enviando} onClick={onConfirmar}>
            {confirmar}
          </Button>
        </>
      }
    />
  );
}

/** Consent and the rights of the person (LGPD). Both actions are one way, so each asks first: turning the consent off asks, and it cannot be turned on again here. */
function Privacidade({ cliente, permissoes }: { cliente: Cliente; permissoes: Permissoes }) {
  const queryClient = useQueryClient();
  const guardar = useGuardar();
  const [pedindo, setPedindo] = useState<Risco | null>(null);
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  const { consentimento } = cliente;
  const { vigente } = situacaoDoCliente(cliente);
  const retira = permissoes.pode("cliente:editar") && vigente;
  const anonimiza = permissoes.pode("cliente:anonimizar") && cliente.estado === "ativo";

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
      setPedindo(null);
      setFalha(SEM_CONEXAO);
    } finally {
      setEnviando(false);
    }
  }

  return (
    <div className="cli-pilha">
      <SectionCard title="Consentimento (LGPD)" description="Retirar o consentimento vale na hora e fica registrado.">
        <LogList>
          <LogItem
            title="Atendimento"
            detail={
              <>
                {DESCRICAO_DO_ATENDIMENTO}
                <br />
                <span>
                  {consentimento.revogadoEm
                    ? `Consentimento retirado em ${desde(consentimento.revogadoEm)}.`
                    : consentimento.concedido
                      ? `Consentiu em ${desde(consentimento.quando)} · ${consentimento.finalidade}, texto versão ${consentimento.versaoDoTexto}.`
                      : "Sem consentimento registrado."}
                </span>
              </>
            }
            end={
              <Switch
                label=""
                aria-label="Atendimento"
                checked={vigente}
                disabled={!retira || enviando}
                onCheckedChange={() => setPedindo("revogar-consentimento")}
              />
            }
          />
        </LogList>
      </SectionCard>
      {anonimiza ? (
        <SectionCard
          title="Direitos do titular"
          description="O cliente pode pedir que os dados sejam apagados. Anonimizar mantém comandas e pagamentos antigos, sem identificar a pessoa."
        >
          <div className="cli-acoes">
            <Button variant="danger" size="sm" disabled={enviando} onClick={() => setPedindo("anonimizar")}>
              Anonimizar cliente
            </Button>
          </div>
        </SectionCard>
      ) : null}
      {pedindo ? (
        <Confirmacao
          risco={pedindo}
          nome={cliente.nome}
          enviando={enviando}
          onVoltar={() => setPedindo(null)}
          onConfirmar={() => void confirmar(pedindo)}
        />
      ) : null}
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </div>
  );
}

/** The tabs of the record and, in its scrolling body, the one on screen. */
function Ficha({
  cliente,
  permissoes,
  abaInicial,
  onAbrir,
}: {
  cliente: Cliente;
  permissoes: Permissoes;
  abaInicial: "fiado" | undefined;
  onAbrir: (id: string) => void;
}) {
  const verFiado = permissoes.pode("fiado:ver");
  const verVouchers = permissoes.pode("voucher:ver");
  const [aba, setAba] = useState<string>(abaInicial === "fiado" && verFiado ? abaInicial : "cadastro");
  const situacao = situacaoDoCliente(cliente);
  const podeEditar = permissoes.pode("cliente:editar") && situacao.vigente;
  // Saving replaces every contact: with masked values on the screen it would destroy what the person cannot see.
  const editavel = podeEditar && !cliente.dadosMascarados;
  const anonimizado = cliente.estado !== "ativo";
  const vincula = permissoes.pode("cliente:vincular") && permissoes.pode("comanda:ver");
  return (
    <Tabs className="f4-sheet-tabs cli-ficha" value={aba} onValueChange={setAba}>
      <TabList aria-label="Seções do cadastro">
        {vincula ? <Tab value="comandas">Comandas</Tab> : null}
        {verFiado ? <Tab value="fiado">Fiado</Tab> : null}
        {verVouchers ? <Tab value="vouchers">Vouchers</Tab> : null}
        <Tab value="cadastro">Cadastro</Tab>
        <Tab value="privacidade">Privacidade</Tab>
      </TabList>
      <SheetBody>
        {anonimizado ? <Notice tone="info">Cadastro anonimizado: não se edita.</Notice> : null}
        {/* Stays mounted while another tab is on screen: what was typed is not lost. */}
        <TabPanel value="cadastro" forceMount hidden={aba !== "cadastro"}>
          <div className="cli-pilha">
            {editavel ? <Editar cliente={cliente} onAbrir={onAbrir} /> : <Leitura cliente={cliente} />}
            {cliente.dadosMascarados && !anonimizado ? (
              <p className="f4-field-hint">
                {podeEditar
                  ? "Dados pessoais mascarados para o seu perfil: o cadastro não pode ser alterado por quem vê os dados mascarados."
                  : "Dados pessoais mascarados para o seu perfil."}
              </p>
            ) : null}
          </div>
        </TabPanel>
        {vincula ? (
          <TabPanel value="comandas">
            <ComandasDoCliente cliente={cliente} vigente={situacao.vigente} />
          </TabPanel>
        ) : null}
        {verFiado ? (
          <TabPanel value="fiado">
            <FiadoDoCliente cliente={cliente} vigente={situacao.vigente} permissoes={permissoes} />
          </TabPanel>
        ) : null}
        {verVouchers ? (
          <TabPanel value="vouchers">
            <VouchersDoCliente cliente={cliente} vigente={situacao.vigente} permissoes={permissoes} />
          </TabPanel>
        ) : null}
        <TabPanel value="privacidade">
          <Privacidade cliente={cliente} permissoes={permissoes} />
        </TabPanel>
      </SheetBody>
    </Tabs>
  );
}

/** The record of one customer: the 820x760 window from 500px, the bottom sheet on the phone, where "Fechar" stays at its foot. */
export function ClienteSheet({
  id,
  permissoes,
  abaInicial,
  onFechar,
  onAbrir,
}: {
  id: string;
  permissoes: Permissoes;
  abaInicial: "fiado" | undefined;
  onFechar: () => void;
  onAbrir: (id: string) => void;
}) {
  const consulta = useCliente(id);
  const cliente = consulta.data;
  const celular = useFaixa() === "celular";
  const situacao = cliente ? situacaoDoCliente(cliente) : undefined;
  return (
    <BottomSheet
      open
      size="ficha"
      onOpenChange={(aberta) => !aberta && onFechar()}
      title={cliente?.nome ?? "Cliente"}
      description={
        cliente
          ? [formatarContato("telefone", cliente.telefone), `Cliente desde ${desde(cliente.criadoEm)}`]
              .filter(Boolean)
              .join(" · ")
          : undefined
      }
      headerStart={cliente ? <AvatarDoCliente nome={cliente.nome} grande /> : undefined}
      headerEnd={
        situacao && !situacao.vigente ? <ToneBadge tone={situacao.tom}>{situacao.texto}</ToneBadge> : undefined
      }
      closeButton={!celular}
      footer={
        celular ? (
          <Button variant="secondary" onClick={onFechar}>
            Fechar
          </Button>
        ) : undefined
      }
    >
      {cliente ? (
        <Ficha key={cliente.id} cliente={cliente} permissoes={permissoes} abaInicial={abaInicial} onAbrir={onAbrir} />
      ) : (
        <SheetBody>
          {consulta.isPending ? (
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
        </SheetBody>
      )}
    </BottomSheet>
  );
}
