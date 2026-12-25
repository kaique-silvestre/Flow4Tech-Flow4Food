import { Button, formatBRL, MoneyField, Notice, Select, Skeleton, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { uuidv7 } from "../comandas/uuid";
import { api } from "../sessao/sessao";
import { CHAVE_DO_FIADO, chaveDaConta, useMetodosParaQuitar } from "./consultasDoCredito";
import { erroDoLimite, erroDoRecebimento, mensagemDoFiado } from "./credito";
import { Dialogo, useEnvio } from "./DialogoDeCredito";
import { SEM_CONEXAO } from "./logica";

/** The settlement of part or all of a debt, into the operator's shift. The id of the settlement is kept while the window is open: sending again after a lost answer never takes the money twice. */
export function ReceberDialogo({
  clienteId,
  nome,
  dividaCentavos,
  onFechar,
  onRecebido,
}: {
  clienteId: string;
  nome: string;
  dividaCentavos: number;
  onFechar: () => void;
  onRecebido: (aviso: string) => void;
}) {
  const queryClient = useQueryClient();
  const metodos = useMetodosParaQuitar();
  const recebimentoId = useRef(uuidv7());
  const [digitos, setDigitos] = useState(String(dividaCentavos));
  const [escolhido, setEscolhido] = useState<string | null>(null);
  const envio = useEnvio(
    "Sem resposta do servidor. Toque em Registrar recebimento de novo: o mesmo recebimento não é gravado duas vezes.",
  );
  const erro = erroDoRecebimento(digitos, dividaCentavos);
  // A method deactivated while the window was open is no longer chosen.
  const metodo = metodos.data?.find((m) => m.id === escolhido);

  async function registrar(metodoId: string) {
    const valorCentavos = Number(digitos);
    const { data, error, response } = await api.POST("/clientes/{clienteId}/fiado/recebimentos", {
      params: { path: { clienteId } },
      body: { recebimentoId: recebimentoId.current, metodoId, valorCentavos },
    });
    if (!data) {
      if (error?.codigo === "id-em-uso") {
        recebimentoId.current = uuidv7();
      }

      // What was refused says the balance or the methods on screen are old.
      void queryClient.invalidateQueries({ queryKey: CHAVE_DO_FIADO });
      return mensagemDoFiado(response.status, error?.codigo);
    }

    queryClient.setQueryData(chaveDaConta(clienteId), data.conta);
    void queryClient.invalidateQueries({ queryKey: CHAVE_DO_FIADO });
    void queryClient.invalidateQueries({ queryKey: ["caixa"] });
    const resta = Number(data.conta.dividaCentavos);
    onRecebido(
      `Recebido ${formatBRL(valorCentavos)} de ${nome}. ${resta === 0 ? "Fiado quitado." : `Restam ${formatBRL(resta)}.`}`,
    );
    return undefined;
  }

  return (
    <Dialogo
      titulo={`Receber fiado · ${nome}`}
      descricao={`Em aberto: ${formatBRL(dividaCentavos)}. Com o caixa aberto, o valor entra no seu turno.`}
      envio={envio}
      confirmar="Registrar recebimento"
      bloqueado={erro !== null || !metodo}
      onFechar={onFechar}
      onEnviar={() => metodo && void envio.enviar(() => registrar(metodo.id))}
    >
      <MoneyField
        label="Valor recebido"
        digits={digitos}
        onDigitsChange={setDigitos}
        error={erro ?? undefined}
        disabled={envio.enviando}
      />
      {metodos.isPending ? <Skeleton rows={1} label="Carregando as formas de pagamento" /> : null}
      {metodos.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void metodos.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as formas de pagamento.
        </Notice>
      ) : null}
      {metodos.data?.length === 0 ? <Notice tone="warning">Nenhuma forma de pagamento ativa.</Notice> : null}
      {metodos.data && metodos.data.length > 0 ? (
        <Select
          label="Forma de pagamento"
          hint={metodo ? undefined : "Escolha a forma de pagamento."}
          value={metodo?.id ?? ""}
          disabled={envio.enviando}
          onChange={(e) => setEscolhido(e.target.value)}
        >
          <option value="" disabled>
            Selecione
          </option>
          {metodos.data.map((m) => (
            <option key={m.id} value={m.id}>
              {m.nome}
            </option>
          ))}
        </Select>
      ) : null}
    </Dialogo>
  );
}

/** The credit limit of a customer. Lowering it is always accepted (even below the debt, which stays); raising it needs a consent in force, and the server says so. */
export function LimiteDialogo({
  clienteId,
  nome,
  limiteCentavos,
  dividaCentavos,
  liberando,
  onFechar,
  onSalvo,
}: {
  clienteId: string;
  nome: string;
  limiteCentavos: number;
  dividaCentavos: number;
  /** The first limit of a customer who pays on the spot. */
  liberando: boolean;
  onFechar: () => void;
  onSalvo: (aviso: string) => void;
}) {
  const queryClient = useQueryClient();
  const [digitos, setDigitos] = useState(liberando ? "" : String(limiteCentavos));
  const [tentou, setTentou] = useState(false);
  const envio = useEnvio(SEM_CONEXAO);
  const erro = erroDoLimite(digitos, liberando);

  async function salvar() {
    const { data, error, response } = await api.PUT("/clientes/{clienteId}/fiado/limite", {
      params: { path: { clienteId } },
      body: { limiteCentavos: Number(digitos) },
    });
    if (!data) {
      // The customer may have lost the consent while the record was open.
      void queryClient.invalidateQueries({ queryKey: ["clientes"] });
      return mensagemDoFiado(response.status, error?.codigo);
    }

    queryClient.setQueryData(chaveDaConta(clienteId), data);
    void queryClient.invalidateQueries({ queryKey: CHAVE_DO_FIADO });
    onSalvo(`Limite do fiado: ${formatBRL(Number(data.limiteCentavos))}.`);
    return undefined;
  }

  return (
    <Dialogo
      titulo={`${liberando ? "Liberar fiado" : "Alterar limite"} · ${nome}`}
      descricao={
        liberando
          ? "O limite vale em todas as unidades. A venda fiada nunca deixa a dívida passar dele."
          : `Em aberto: ${formatBRL(dividaCentavos)}. Com o limite abaixo disso, novas vendas fiadas ficam bloqueadas.`
      }
      envio={envio}
      confirmar={liberando ? "Liberar fiado" : "Salvar limite"}
      onFechar={onFechar}
      onEnviar={() => {
        setTentou(true);
        if (erro === null) {
          void envio.enviar(salvar);
        }
      }}
    >
      <MoneyField
        label={liberando ? "Limite" : "Novo limite"}
        hint={liberando ? undefined : "Zero bloqueia novas vendas fiadas."}
        digits={digitos}
        onDigitsChange={setDigitos}
        error={tentou || digitos !== "" ? (erro ?? undefined) : undefined}
        disabled={envio.enviando}
      />
    </Dialogo>
  );
}

/** The payment term (days) of one customer; empty goes back to the organization's default. Only later sales take it. */
export function PrazoDialogo({
  clienteId,
  nome,
  prazoDias,
  onFechar,
  onSalvo,
}: {
  clienteId: string;
  nome: string;
  prazoDias: number | null;
  onFechar: () => void;
  onSalvo: (aviso: string) => void;
}) {
  const queryClient = useQueryClient();
  const [texto, setTexto] = useState(prazoDias === null ? "" : String(prazoDias));
  const envio = useEnvio(SEM_CONEXAO);
  const dias = texto.trim() === "" ? null : Number(texto);
  const invalido = dias !== null && !(Number.isInteger(dias) && dias >= 1 && dias <= 365);

  async function salvar() {
    const { data, error, response } = await api.PUT("/clientes/{clienteId}/fiado/prazo", {
      params: { path: { clienteId } },
      body: { prazoDias: dias },
    });
    if (!data) {
      return mensagemDoFiado(response.status, error?.codigo);
    }

    queryClient.setQueryData(chaveDaConta(clienteId), data);
    void queryClient.invalidateQueries({ queryKey: CHAVE_DO_FIADO });
    onSalvo(dias === null ? "Prazo do fiado: o padrão da organização." : `Prazo do fiado: ${dias} dias.`);
    return undefined;
  }

  return (
    <Dialogo
      titulo={`Prazo do fiado · ${nome}`}
      descricao="Vale só para as próximas vendas fiadas. As que já existem mantêm o vencimento."
      envio={envio}
      confirmar="Salvar prazo"
      onFechar={onFechar}
      onEnviar={() => {
        if (!invalido) {
          void envio.enviar(salvar);
        }
      }}
    >
      <TextField
        label="Prazo em dias"
        type="number"
        inputMode="numeric"
        hint="Vazio usa o padrão da organização."
        value={texto}
        onChange={(e) => setTexto(e.target.value)}
        error={invalido ? "Informe de 1 a 365 dias." : undefined}
        disabled={envio.enviando}
      />
    </Dialogo>
  );
}
