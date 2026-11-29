import { Button, formatBRL, MoneyField, Notice, Skeleton, TextField, ToneBadge } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { uuidv7 } from "../comandas/uuid";
import type { Permissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { type Cliente, Recusado } from "./consultas";
import { chaveDosVouchers, useVouchers, type Voucher } from "./consultasDoCredito";
import { diaDoVoucher, erroDoVoucher, mensagemDoVoucher, saldoParaUsar, situacaoDoVoucher } from "./credito";
import { Dialogo, FalhaDoCredito, useEnvio } from "./DialogoDeCredito";
import { desde } from "./logica";

/** A voucher is a credit the house gives: no money moves. The id is kept while the window is open, so sending again after a lost answer never issues a second one. */
function EmitirDialogo({
  cliente,
  onFechar,
  onEmitido,
}: {
  cliente: Cliente;
  onFechar: () => void;
  onEmitido: (aviso: string) => void;
}) {
  const queryClient = useQueryClient();
  const voucherId = useRef(uuidv7());
  const data = useRef<HTMLInputElement>(null);
  const [digitos, setDigitos] = useState("");
  const [validade, setValidade] = useState("");
  const [motivo, setMotivo] = useState("");
  const [tentou, setTentou] = useState(false);
  const [dataIncompleta, setDataIncompleta] = useState(false);
  const envio = useEnvio(
    "Sem resposta do servidor. Toque em Emitir voucher de novo: o mesmo envio não emite um segundo voucher.",
  );
  const erros = erroDoVoucher(digitos, motivo);

  async function emitir() {
    const valorCentavos = Number(digitos);
    const {
      data: emitido,
      error,
      response,
    } = await api.POST("/clientes/{clienteId}/vouchers", {
      params: { path: { clienteId: cliente.id } },
      body: { voucherId: voucherId.current, valorCentavos, motivo: motivo.trim(), validade: validade || null },
    });
    if (!emitido) {
      if (error?.codigo === "id-em-uso") {
        voucherId.current = uuidv7();
      }

      void queryClient.invalidateQueries({ queryKey: ["clientes"] });
      return mensagemDoVoucher(response.status, error?.codigo);
    }

    void queryClient.invalidateQueries({ queryKey: chaveDosVouchers(cliente.id) });
    onEmitido(`Voucher de ${formatBRL(valorCentavos)} emitido.`);
    return undefined;
  }

  return (
    <Dialogo
      titulo={`Emitir voucher · ${cliente.nome}`}
      descricao="É um crédito dado pela casa: não movimenta o caixa. Pode ser usado em partes."
      envio={envio}
      confirmar="Emitir voucher"
      onFechar={onFechar}
      onEnviar={() => {
        // A half typed date reads as empty, which would issue a voucher that never expires.
        const incompleta = data.current?.validity.badInput ?? false;
        setDataIncompleta(incompleta);
        setTentou(true);
        if (!incompleta && Object.keys(erros).length === 0) {
          void envio.enviar(emitir);
        }
      }}
    >
      <MoneyField
        label="Valor"
        digits={digitos}
        onDigitsChange={setDigitos}
        error={tentou ? erros.valor : undefined}
        disabled={envio.enviando}
      />
      <TextField
        ref={data}
        label="Validade (opcional)"
        type="date"
        hint="Último dia de uso. Em branco, não vence."
        value={validade}
        onChange={(e) => {
          setValidade(e.target.value);
          setDataIncompleta(false);
        }}
        error={dataIncompleta ? "Complete a data ou deixe em branco." : undefined}
        disabled={envio.enviando}
      />
      <TextField
        label="Motivo"
        maxLength={200}
        autoComplete="off"
        value={motivo}
        onChange={(e) => setMotivo(e.target.value)}
        error={tentou ? erros.motivo : undefined}
        disabled={envio.enviando}
      />
    </Dialogo>
  );
}

function Lista({ vouchers }: { vouchers: Voucher[] }) {
  return (
    <>
      <div role="group" aria-label="Resumo dos vouchers">
        <dl className="caixa-valores">
          <div>
            <dt>Saldo para usar</dt>
            <dd className="f4-num">{formatBRL(saldoParaUsar(vouchers))}</dd>
          </div>
        </dl>
      </div>
      <ul className="agenda-lista" aria-label="Vouchers">
        {/* The server answers oldest first; the newest is what the person looks for. */}
        {[...vouchers].reverse().map((v) => {
          const { tom, texto } = situacaoDoVoucher(v);
          return (
            <li key={v.id} className="agenda-excecao">
              <b className="f4-num">{formatBRL(Number(v.saldoCentavos))}</b>
              <span className="agenda-nota f4-num">de {formatBRL(Number(v.emitidoCentavos))}</span>
              <ToneBadge tone={tom}>{texto}</ToneBadge>
              <span className="clientes-detalhe f4-num">
                {v.validade ? `Válido até ${diaDoVoucher(v.validade)}` : diaDoVoucher(null)}
              </span>
              <span className="agenda-nota clientes-detalhe">
                {v.motivo} · emitido em {desde(v.emitidoEm)}
              </span>
            </li>
          );
        })}
      </ul>
    </>
  );
}

/** The vouchers of one customer, with what is left of each. Spending one happens when a bill is received, not here. */
export function VouchersDoCliente({
  cliente,
  vigente,
  permissoes,
}: {
  cliente: Cliente;
  vigente: boolean;
  permissoes: Permissoes;
}) {
  const consulta = useVouchers(cliente.id);
  const [emitindo, setEmitindo] = useState(false);
  const [aviso, setAviso] = useState<string | null>(null);
  const recusado = consulta.error instanceof Recusado;
  const vouchers = recusado ? undefined : consulta.data;
  return (
    <div className="agenda-form">
      {vigente ? null : <p className="agenda-nota">Sem consentimento vigente, o cliente não recebe voucher.</p>}
      {vigente && !recusado && permissoes.pode("voucher:emitir") ? (
        <div className="agenda-acoes">
          <Button
            onClick={() => {
              setAviso(null);
              setEmitindo(true);
            }}
          >
            Emitir voucher
          </Button>
        </div>
      ) : null}
      {aviso ? <Notice tone="info">{aviso}</Notice> : null}
      {consulta.error ? (
        <FalhaDoCredito
          erro={consulta.error}
          texto="Não foi possível carregar os vouchers."
          onTentar={() => void consulta.refetch()}
        />
      ) : null}
      {consulta.isPending ? <Skeleton rows={2} label="Carregando os vouchers" /> : null}
      {vouchers?.length === 0 ? <p className="agenda-nota">Nenhum voucher para este cliente.</p> : null}
      {vouchers && vouchers.length > 0 ? <Lista vouchers={vouchers} /> : null}
      {emitindo ? (
        <EmitirDialogo
          cliente={cliente}
          onFechar={() => setEmitindo(false)}
          onEmitido={(texto) => {
            setAviso(texto);
            setEmitindo(false);
          }}
        />
      ) : null}
    </div>
  );
}
