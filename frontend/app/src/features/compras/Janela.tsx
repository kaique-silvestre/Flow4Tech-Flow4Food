import { BottomSheet, Button } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { type FormEvent, type ReactNode, useId, useState } from "react";

const MENSAGENS: Record<string, string> = {
  invalido: "Confira os campos (quantidade com até 3 casas, CNPJ válido).",
  "nome-em-uso": "Já existe um fornecedor com este nome.",
  "cnpj-em-uso": "Já existe um fornecedor com este CNPJ.",
  "versao-desatualizada": "Outra pessoa mudou este cadastro. Feche e abra de novo.",
  "fornecedor-inativo": "Este fornecedor está inativo.",
  "insumo-inativo": "Um dos insumos está inativo.",
  "situacao-nao-permite": "A compra mudou. Feche e abra de novo.",
  "ja-recebida": "Já houve recebimento: use o estorno.",
  "nota-ja-importada": "Esta nota já foi importada.",
  "fornecedor-nao-cadastrado": "O fornecedor desta nota não está cadastrado.",
  "item-fora-da-compra": "A nota traz um item que a compra agendada não tem. Ignore o item ou escolha nova compra.",
  "quantidade-nao-cabe": "A quantidade não cabe na medida da compra agendada (até 3 casas).",
};

/** A window with a form: one send at a time, the refusal of the server said inside it. */
export function Janela({
  titulo,
  acao,
  onFechar,
  enviar,
  children,
}: {
  titulo: string;
  acao: string;
  onFechar: () => void;
  /** Returns why it was not sent, or the answer of the server. */
  enviar: () => string | Promise<{ error?: unknown; response: Response }>;
  children: ReactNode;
}) {
  const id = useId();
  const cache = useQueryClient();
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);

  async function salvar(evento: FormEvent) {
    evento.preventDefault();
    const pedido = enviar();
    if (typeof pedido === "string") {
      setFalha(pedido);
      return;
    }

    setFalha(undefined);
    setEnviando(true);
    try {
      const { error, response } = await pedido;
      if (response.ok) {
        await cache.invalidateQueries({ queryKey: ["compras"] });
        await cache.invalidateQueries({ queryKey: ["estoque"] });
        onFechar();
        return;
      }

      const codigo = (error as { codigo?: string } | undefined)?.codigo;
      setFalha(
        response.status === 403
          ? "Você não tem permissão para isso."
          : ((codigo && MENSAGENS[codigo]) ?? "Não foi possível registrar. Tente de novo."),
      );
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setEnviando(false);
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title={titulo}
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} loading={enviando}>
            {acao}
          </Button>
        </>
      }
    >
      <form id={id} onSubmit={(e) => void salvar(e)} noValidate className="est-campos">
        {children}
      </form>
    </BottomSheet>
  );
}
