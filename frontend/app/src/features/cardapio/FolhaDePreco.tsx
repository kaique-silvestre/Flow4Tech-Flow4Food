import {
  Avatar,
  BottomSheet,
  Button,
  formatBRL,
  MoneyField,
  Notice,
  SectionCard,
  SheetBody,
  Switch,
  TextField,
} from "@flow4tech/design-system";
import { useState } from "react";
import type { Resultado } from "./dados";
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

const AVISO_DO_PRECO = "O preço novo vale para os próximos lançamentos. O que já foi lançado não muda.";

/** What the window (from 500px) adds to the price sheet: the product's identity line and its "Ativo" switch. The phone keeps the switch on the row. */
interface Janela {
  meta: string;
  emCurso: "acabou" | "ativo" | null;
  erro: string | undefined;
  onAtivo: (ativo: boolean) => void;
}

interface Props {
  produto: ProdutoGestao | null;
  janela?: Janela | undefined;
  onFechar: () => void;
  onSalvar: (produto: ProdutoGestao, mudanca: Mudanca) => Promise<Resultado>;
}

/** Opens for one product: the price sheet on the phone, the product window from 500px. The key makes the form start fresh from that product's values every time. */
export function FolhaDePreco({ produto, janela, onFechar, onSalvar }: Props) {
  return (
    <BottomSheet
      open={produto !== null}
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      {...(janela && produto
        ? {
            title: produto.nome,
            description: janela.meta,
            size: "ficha" as const,
            headerStart: <Avatar name={produto.nome} size="lg" square />,
            closeButton: true,
          }
        : { title: produto ? `Preço de ${produto.nome}` : "Preço", description: AVISO_DO_PRECO })}
    >
      {produto ? (
        <Formulario key={produto.id} produto={produto} janela={janela} onFechar={onFechar} onSalvar={onSalvar} />
      ) : null}
    </BottomSheet>
  );
}

function Formulario({ produto, janela, onFechar, onSalvar }: Props & { produto: ProdutoGestao }) {
  const [base, setBase] = useState(String(produto.precoCentavos));
  const [promo, setPromo] = useState(produto.promocao ? String(produto.promocao.precoCentavos) : "");
  const [inicio, setInicio] = useState(produto.promocao ? paraTextoBR(paraInputLocal(produto.promocao.inicio)) : "");
  const [fim, setFim] = useState(produto.promocao ? paraTextoBR(paraInputLocal(produto.promocao.fim)) : "");
  const [erros, setErros] = useState<ErrosDePreco>({});
  const [salvando, setSalvando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);

  async function salvar() {
    setFalha(null);
    const inicioLido = lerDataHoraBR(inicio);
    const fimLido = lerDataHoraBR(fim);
    const achados = validarPreco({ base, promo, inicio: inicioLido ?? "", fim: fimLido ?? "" });
    const formato = "Use dia/mês/ano e hora, assim: 10/11/2026 18:00.";
    if (promo !== "" && Number(promo) > 0) {
      if (inicioLido === null) {
        achados.inicio = formato;
      }

      if (fimLido === null) {
        achados.fim = formato;
      }
    }

    setErros(achados);
    if (Object.keys(achados).length > 0) {
      return;
    }

    const comPromocao = promo !== "" && Number(promo) > 0;
    const novaPromocao = comPromocao
      ? { precoCentavos: Number(promo), inicio: deInputLocal(inicioLido ?? ""), fim: deInputLocal(fimLido ?? "") }
      : null;
    setSalvando(true);
    const r = await onSalvar(produto, { precoCentavos: Number(base), promocao: novaPromocao });
    setSalvando(false);
    if (r.ok) {
      onFechar();
    } else {
      setFalha(r.mensagem);
    }
  }

  const avisoDaUnidade =
    produto.precoDaUnidadeCentavos !== null ? (
      <Notice tone="info">
        {`Esta unidade tem preço próprio de ${formatBRL(produto.precoDaUnidadeCentavos)}. Ele vale no lugar do preço normal e da promoção.`}
      </Notice>
    ) : null;
  const campos = (
    <>
      <MoneyField label="Preço normal" digits={base} onDigitsChange={setBase} error={erros.base} disabled={salvando} />
      <MoneyField
        label="Preço promocional"
        hint="Deixe em branco para não ter promoção."
        digits={promo}
        onDigitsChange={setPromo}
        error={erros.promo}
        disabled={salvando}
      />
      <TextField
        label="Promoção começa"
        inputMode="numeric"
        autoComplete="off"
        placeholder="dd/mm/aaaa hh:mm"
        value={inicio}
        onChange={(e) => setInicio(mascararDataHora(e.target.value))}
        error={erros.inicio}
        disabled={salvando}
      />
      <TextField
        label="Promoção termina"
        inputMode="numeric"
        autoComplete="off"
        placeholder="dd/mm/aaaa hh:mm"
        value={fim}
        onChange={(e) => setFim(mascararDataHora(e.target.value))}
        error={erros.fim}
        disabled={salvando}
      />
    </>
  );
  const recusa = falha ? (
    <p role="alert" className="f4-field-error">
      {falha}
    </p>
  ) : null;
  const rodape = (
    <div className="f4-sheet-footer">
      <Button variant="secondary" onClick={onFechar} disabled={salvando}>
        Cancelar
      </Button>
      {/* The "Ativo" switch writes the same product: one write at a time, or the second is refused as outdated. */}
      <Button loading={salvando} disabled={Boolean(janela?.emCurso)} onClick={() => void salvar()}>
        Salvar preço
      </Button>
    </div>
  );

  if (!janela) {
    return (
      <>
        {avisoDaUnidade}
        {campos}
        {recusa}
        {rodape}
      </>
    );
  }

  return (
    <>
      <SheetBody>
        <SectionCard title="Preço" description={AVISO_DO_PRECO}>
          {avisoDaUnidade}
          <div className="cdp-campos">{campos}</div>
          {recusa}
        </SectionCard>
        <SectionCard
          title="Produto ativo"
          description="Inativo sai do lançamento de comandas. O que já foi lançado não muda."
        >
          <Switch
            label="Ativo"
            aria-label={`Ativo: ${produto.nome}`}
            checked={produto.ativo}
            loading={janela.emCurso === "ativo"}
            disabled={salvando || janela.emCurso !== null}
            error={janela.erro !== undefined}
            onCheckedChange={janela.onAtivo}
          />
          {janela.erro ? (
            <p role="alert" className="f4-field-error">
              {janela.erro}
            </p>
          ) : null}
        </SectionCard>
      </SheetBody>
      {rodape}
    </>
  );
}
