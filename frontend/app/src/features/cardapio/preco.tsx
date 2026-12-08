import { formatBRL, MoneyField, Notice, TextField } from "@flow4tech/design-system";
import { useState } from "react";
import {
  deInputLocal,
  type ErrosDePreco,
  lerDataHoraBR,
  type Mudanca,
  mascararDataHora,
  type ProdutoGestao,
  paraInputLocal,
  paraTextoBR,
  validarPreco,
} from "./logica";

export const AVISO_DO_PRECO = "O preço novo vale para os próximos lançamentos. O que já foi lançado não muda.";

function inicial(produto: ProdutoGestao | null) {
  const promocao = produto?.promocao;
  return {
    base: produto ? String(produto.precoCentavos) : "",
    promo: promocao ? String(promocao.precoCentavos) : "",
    inicio: promocao ? paraTextoBR(paraInputLocal(promocao.inicio)) : "",
    fim: promocao ? paraTextoBR(paraInputLocal(promocao.fim)) : "",
  };
}

/** The price and promotion fields of a product (null = a new one). `ler` validates and answers only what was edited, so saving a name never counts as a price change. */
export function usePreco(produto: ProdutoGestao | null, parado: boolean) {
  const [de] = useState(() => inicial(produto));
  const [valor, setValor] = useState(de);
  const [erros, setErros] = useState<ErrosDePreco>({});
  const mudar = (campo: keyof typeof de) => (texto: string) => setValor((atual) => ({ ...atual, [campo]: texto }));

  function ler(): Mudanca | null {
    const { base, promo } = valor;
    const inicio = lerDataHoraBR(valor.inicio);
    const fim = lerDataHoraBR(valor.fim);
    const achados = validarPreco({ base, promo, inicio: inicio ?? "", fim: fim ?? "" });
    const comPromocao = Number(promo) > 0;
    const formato = "Use dia/mês/ano e hora, assim: 10/11/2026 18:00.";
    if (comPromocao && inicio === null) {
      achados.inicio = formato;
    }

    if (comPromocao && fim === null) {
      achados.fim = formato;
    }

    setErros(achados);
    if (Object.keys(achados).length > 0) {
      return null;
    }

    const mudanca: Mudanca = {};
    if (base !== de.base) {
      mudanca.precoCentavos = Number(base);
    }

    if (promo !== de.promo || valor.inicio !== de.inicio || valor.fim !== de.fim) {
      mudanca.promocao = comPromocao
        ? { precoCentavos: Number(promo), inicio: deInputLocal(inicio ?? ""), fim: deInputLocal(fim ?? "") }
        : null;
    }

    return mudanca;
  }

  const dinheiro = (label: string, campo: "base" | "promo", hint?: string) => (
    <MoneyField
      label={label}
      hint={hint}
      digits={valor[campo]}
      onDigitsChange={mudar(campo)}
      error={erros[campo]}
      disabled={parado}
    />
  );
  const data = (label: string, campo: "inicio" | "fim") => (
    <TextField
      label={label}
      inputMode="numeric"
      autoComplete="off"
      placeholder="dd/mm/aaaa hh:mm"
      value={valor[campo]}
      onChange={(e) => mudar(campo)(mascararDataHora(e.target.value))}
      error={erros[campo]}
      disabled={parado}
    />
  );
  const campos = (
    <>
      {dinheiro("Preço normal", "base")}
      {dinheiro("Preço promocional", "promo", "Deixe em branco para não ter promoção.")}
      {data("Promoção começa", "inicio")}
      {data("Promoção termina", "fim")}
    </>
  );
  return { campos, ler };
}

export function AvisoDaUnidade({ produto }: { produto: ProdutoGestao }) {
  return produto.precoDaUnidadeCentavos !== null ? (
    <Notice tone="info">
      {`Esta unidade tem preço próprio de ${formatBRL(produto.precoDaUnidadeCentavos)}. Ele vale no lugar do preço normal e da promoção.`}
    </Notice>
  ) : null;
}
