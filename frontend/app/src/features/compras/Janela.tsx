import { BottomSheet, Button } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { type FormEvent, type ReactNode, useId, useState } from "react";

const MENSAGENS: Record<string, string> = {
  invalido: "Confira os campos (quantidade com até 3 casas, CNPJ válido).",
  "nome-em-uso": "Já existe um fornecedor com este nome.",
  "cnpj-em-uso": "Já existe um fornecedor com este CNPJ.",
  "versao-desatualizada": "Outra pessoa mudou isto. Feche e abra de novo.",
  "fornecedor-inativo": "Este fornecedor está inativo.",
  "insumo-inativo": "Um dos insumos está inativo.",
  "situacao-nao-permite": "A compra mudou. Feche e abra de novo.",
  "valor-nao-informado": "Informe o valor cobrado dos itens sem preço.",
  "ja-recebida": "Já houve recebimento: use o estorno.",
  "nota-ja-importada": "Esta nota já foi importada.",
  "fornecedor-nao-cadastrado": "O fornecedor desta nota não está cadastrado.",
  "item-fora-da-compra": "A nota traz um item que a compra agendada não tem. Ignore o item ou escolha nova compra.",
  "quantidade-nao-cabe": "A quantidade não cabe na medida da compra agendada (até 3 casas).",
};

interface Resposta<T> {
  data?: T | undefined;
  error?: unknown;
  response: Response;
}

/** One send at a time, with the refusal of the server in words. */
export function useEnvio<T>(onFeito: (feito: T) => void) {
  const cache = useQueryClient();
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);

  async function mandar(pedido: string | Promise<Resposta<T>>) {
    if (typeof pedido === "string") {
      setFalha(pedido);
      return;
    }

    setFalha(undefined);
    setEnviando(true);
    try {
      const { data, error, response } = await pedido;
      // Refused because it changed: opened again, it must show what it is now.
      if (response.ok || response.status === 409) {
        await cache.invalidateQueries({ queryKey: ["compras"] });
      }

      if (response.ok) {
        await cache.invalidateQueries({ queryKey: ["estoque"] });
        setEnviando(false);
        onFeito(data as T);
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

  return { falha, enviando, mandar };
}

/** A window with a form: one send at a time, the refusal of the server said inside it. */
export function Janela<T>({
  titulo,
  acao,
  onFechar,
  onFeito = onFechar,
  enviar,
  children,
}: {
  titulo: string;
  acao: string;
  onFechar: () => void;
  /** With the answer of the server; without it, the window closes. */
  onFeito?: (feito: T) => void;
  /** Returns why it was not sent, or the answer of the server. */
  enviar: () => string | Promise<Resposta<T>>;
  children: ReactNode;
}) {
  const id = useId();
  const { falha, enviando, mandar } = useEnvio(onFeito);

  function salvar(evento: FormEvent) {
    evento.preventDefault();
    void mandar(enviar());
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
      <form id={id} onSubmit={salvar} noValidate className="est-campos">
        {children}
      </form>
    </BottomSheet>
  );
}
