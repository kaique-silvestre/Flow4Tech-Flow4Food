import { BottomSheet, Button, formatBRL, Notice, Select, Skeleton, TextField } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { gravar } from "../cozinha/dados";
import { CHAVE_DAS_FICHAS } from "../estoque/fichas";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { OpcoesDeCategoria } from "./comum";
import {
  CHAVE_DO_LUCRO,
  type LucroDoProduto,
  lerPercentual,
  origemDoAlvo,
  type PainelDoLucro,
  porcento,
} from "./lucro";

const CASA = "casa";
const CHAVE_DA_CASA = "estoque.margem-minima";
const PALAVRAS = {
  "nao-encontrado": "Isto não existe mais no cardápio. Feche, abra e tente de novo.",
  travada: "A organização travou este valor para as unidades.",
};

interface Props {
  painel: PainelDoLucro;
  /** The target of this product; null = the general ones (the house and the categories). */
  produto: LucroDoProduto | null;
  onFechar: () => void;
}

/** How much should be left of each sale: of one product, of a category or of the house. One number at a time. */
export function JanelaDoAlvo({ painel, produto, onFechar }: Props) {
  const formulario = useId();
  const cliente = useQueryClient();
  const daCasa = usePermissoes().pode("organizacao:configurar");
  const [escolhida, setEscolhida] = useState(daCasa ? CASA : "");
  const [digitado, setDigitado] = useState<string>();
  const [erro, setErro] = useState<string>();
  const [falha, setFalha] = useState<string | null>(null);
  const [salvando, setSalvando] = useState(false);

  const naCasa = produto === null && escolhida === CASA;
  const categoria = produto === null ? painel.categorias.find((c) => c.id === escolhida) : undefined;
  const alvo = produto ?? categoria;
  const proprio = produto
    ? produto.alvo.origem === "produto"
    : categoria !== undefined && categoria.alvo.categoriaId === categoria.id;
  const opcao = useQuery({
    queryKey: [...CHAVE_DO_LUCRO, "casa"],
    enabled: naCasa,
    gcTime: 0,
    queryFn: async () => {
      const achada = (await api.GET("/configuracoes")).data?.find((o) => o.chave === CHAVE_DA_CASA);
      if (!achada) {
        throw new Error("configuracoes");
      }

      return achada;
    },
  });
  // The value lives in the organization, unless this unit already has one of its own: then that is the one in force here.
  const soDaUnidade =
    opcao.data !== undefined && opcao.data.valorDaUnidade !== null && !opcao.data.travadaPelaOrganizacao;
  const atual = naCasa ? painel.alvoDaCasa : alvo?.alvo.percentual;
  const valor = digitado ?? (atual === undefined ? "" : String(atual));
  const percentual = lerPercentual(valor);

  async function enviar(novo: number | null) {
    setFalha(null);
    setSalvando(true);
    const naoSalvou = await gravar(() => {
      if (naCasa) {
        return api.PUT("/configuracoes/{chave}", {
          params: { path: { chave: CHAVE_DA_CASA } },
          body: {
            camada: soDaUnidade ? "unidade" : "organizacao",
            valor: String(novo),
            travado: soDaUnidade ? null : (opcao.data?.travadaPelaOrganizacao ?? false),
            vigenteAPartirDe: null,
            motivo: null,
          },
        });
      }

      const pedido = { params: { path: { id: alvo?.id ?? "" } }, body: { percentual: novo } };
      return produto
        ? api.PUT("/cardapio/margem/alvos/produtos/{id}", pedido)
        : api.PUT("/cardapio/margem/alvos/categorias/{id}", pedido);
    }, PALAVRAS);
    setSalvando(false);
    setFalha(naoSalvou);
    if (naoSalvou === null) {
      // The recipes carry the "margem baixa" of the products table, measured against the same target.
      void cliente.invalidateQueries({ queryKey: CHAVE_DO_LUCRO });
      void cliente.invalidateQueries({ queryKey: CHAVE_DAS_FICHAS });
      onFechar();
    }
  }

  function salvar(e: FormEvent) {
    e.preventDefault();
    if (percentual === null) {
      setErro("Use um número inteiro de 0 a 99.");
      return;
    }

    setErro(undefined);
    void enviar(percentual);
  }

  const pronto = naCasa ? opcao.data !== undefined : alvo !== undefined;
  const exemplo = produto && produto.precoCentavos > 0 ? produto.precoCentavos : 10_000;
  const sobra =
    percentual === null
      ? "Quanto do preço deve sobrar depois de pagar os insumos."
      : `De cada venda de ${formatBRL(exemplo)}, devem sobrar pelo menos ${formatBRL(Math.ceil((exemplo * percentual) / 100))}.`;

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar()}
      title={produto ? `Lucro esperado de ${produto.nome}` : "Lucro esperado"}
      description={
        produto
          ? `Hoje: ${porcento(produto.alvo.percentual)}, ${origemDoAlvo(produto.alvo, painel.categorias)}.`
          : "O alvo do produto vale antes do da categoria, e o da categoria antes do da casa."
      }
      dialogo
      error={falha ?? undefined}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={salvando}>
            Cancelar
          </Button>
          <Button type="submit" form={formulario} loading={salvando} disabled={!pronto}>
            Salvar
          </Button>
        </>
      }
    >
      <form id={formulario} className="cdp-alvo" onSubmit={salvar} noValidate>
        {produto ? null : (
          <Select
            label="Vale para"
            value={escolhida}
            onChange={(e) => {
              setEscolhida(e.target.value);
              setDigitado(undefined);
              setErro(undefined);
              setFalha(null);
            }}
          >
            {daCasa ? <option value={CASA}>A casa toda</option> : <option value="">Escolha a categoria</option>}
            <OpcoesDeCategoria categorias={painel.categorias} tudo />
          </Select>
        )}
        {naCasa && opcao.isPending ? <Skeleton rows={1} label="Carregando o alvo da casa" /> : null}
        {naCasa && opcao.isError ? (
          <Notice
            tone="error"
            action={
              <Button variant="secondary" onClick={() => void opcao.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            Não foi possível carregar o alvo da casa.
          </Notice>
        ) : null}
        {pronto ? (
          <TextField
            label={naCasa ? "Margem-alvo da casa (%)" : "Margem-alvo (%)"}
            inputMode="numeric"
            maxLength={2}
            autoComplete="off"
            value={valor}
            onChange={(e) => setDigitado(e.target.value)}
            hint={sobra}
            error={erro}
          />
        ) : null}
        {naCasa && soDaUnidade ? <Notice tone="info">Este valor é só desta unidade.</Notice> : null}
        {alvo && proprio ? (
          <Button variant="ghost" size="sm" disabled={salvando} onClick={() => void enviar(null)}>
            {`Voltar a seguir o alvo ${origemDoAlvo(alvo.herdado, painel.categorias)} (${porcento(alvo.herdado.percentual)})`}
          </Button>
        ) : null}
      </form>
    </BottomSheet>
  );
}
