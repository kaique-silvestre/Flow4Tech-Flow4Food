import {
  Avatar,
  BottomSheet,
  Button,
  Notice,
  SectionCard,
  Select,
  SheetBody,
  Switch,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  TextField,
} from "@flow4tech/design-system";
import { useState } from "react";
import { useDestinoDePreparo } from "../cozinha/destino";
import { FichaDoProduto } from "../estoque/FichaDoProduto";
import { OpcoesDeCategoria } from "./comum";
import type { Resultado } from "./dados";
import { HistoricoDePrecos } from "./HistoricoDePrecos";
import type { CategoriaGestao, Mudanca, ProdutoGestao } from "./logica";
import { OpcoesDoProduto } from "./OpcoesDoProduto";
import { type GravarNaUnidade, PrecoDaUnidade } from "./PrecoDaUnidade";
import { AVISO_DO_PRECO, AvisoDaUnidade, usePreco } from "./preco";

export type NovoProduto = Required<Omit<Mudanca, "indisponivel">>;

interface Props {
  /** null = a new product. */
  produto: ProdutoGestao | null;
  categorias: readonly CategoriaGestao[];
  /** The identity line under the name. */
  meta: string;
  emCurso: "acabou" | "ativo" | null;
  erro: string | undefined;
  /** The caller may read the menu (what the options tab needs). */
  comOpcoes: boolean;
  /** The caller may see recipe sheets. */
  comFicha: boolean;
  /** The caller may change the price of an existing product (a new one always takes its price). */
  podePreco: boolean;
  onFechar: () => void;
  onAtivo: (ativo: boolean) => void;
  onSalvar: (produto: ProdutoGestao, mudanca: Mudanca) => Promise<Resultado>;
  onCriar: (novo: NovoProduto) => Promise<Resultado>;
  onGravarNaUnidade: GravarNaUnidade;
}

/** The product window (prototype .acc-d): data and price in one form with its save bar, and the option groups in a second tab. */
export function JanelaDoProduto({ aberta, ...props }: Props & { aberta: boolean }) {
  const { produto, meta, onFechar } = props;
  return (
    <BottomSheet
      open={aberta}
      onOpenChange={(continua) => {
        if (!continua) {
          onFechar();
        }
      }}
      title={produto?.nome ?? "Novo produto"}
      description={produto ? meta : "Preencha os dados e salve."}
      size="ficha"
      headerStart={<Avatar name={produto?.nome ?? "+"} size="lg" square />}
      closeButton
    >
      {aberta ? <Conteudo key={produto?.id ?? "novo"} {...props} /> : null}
    </BottomSheet>
  );
}

function Conteudo({
  produto,
  categorias,
  emCurso,
  erro,
  comOpcoes,
  comFicha,
  podePreco,
  onFechar,
  onAtivo,
  onSalvar,
  onCriar,
  onGravarNaUnidade,
}: Props) {
  const [aba, setAba] = useState("dados");
  const [viuOpcoes, setViuOpcoes] = useState(false);
  const [de] = useState({
    nome: produto?.nome ?? "",
    codigo: produto?.codigo ?? "",
    categoriaId: produto?.categoriaId ?? "",
  });
  const [campos, setCampos] = useState(de);
  const [ativo, setAtivo] = useState(true);
  const [erros, setErros] = useState<Partial<typeof de>>({});
  const [salvando, setSalvando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  /** The product was created and only its station is missing: saving again must not create another. */
  const [criadoId, setCriadoId] = useState<string | null>(null);
  const destino = useDestinoDePreparo("produto", produto?.id ?? null, salvando);
  const preco = usePreco(produto, salvando || criadoId !== null);
  const comPreco = produto === null || podePreco;
  const mudar = (campo: keyof typeof de) => (e: { target: { value: string } }) =>
    setCampos({ ...campos, [campo]: e.target.value });

  async function salvarDestino(id: string) {
    setSalvando(true);
    const naoSalvou = await destino.salvar(id);
    setSalvando(false);
    if (naoSalvou === null) {
      onFechar();
    } else {
      setFalha(`O produto foi salvo, mas a praça não. ${naoSalvou}`);
    }
  }

  async function salvar() {
    setFalha(null);
    if (criadoId !== null) {
      await salvarDestino(criadoId);
      return;
    }

    const achados: Partial<typeof de> = {};
    if (!campos.nome.trim()) {
      achados.nome = "Informe o nome do produto.";
    }

    if (!/^[a-z0-9][a-z0-9-]*$/i.test(campos.codigo.trim())) {
      achados.codigo = "Use letras, números ou hífen.";
    }

    if (!campos.categoriaId) {
      achados.categoriaId = "Escolha a categoria.";
    }

    setErros(achados);
    // Hidden fields are not validated: nothing of the price is sent as a change.
    const mudanca: Mudanca | null = comPreco ? preco.ler() : {};
    if (!mudanca || Object.keys(achados).length > 0) {
      return;
    }

    // Only what was edited: after a conflict the untouched fields come from the reloaded product.
    for (const campo of ["nome", "codigo", "categoriaId"] as const) {
      if (campos[campo] !== de[campo]) {
        mudanca[campo] = campos[campo];
      }
    }

    setSalvando(true);
    const r = produto
      ? await onSalvar(produto, mudanca)
      : await onCriar({
          ...campos,
          ativo,
          precoCentavos: mudanca.precoCentavos ?? 0,
          promocao: mudanca.promocao ?? null,
        });
    setSalvando(false);
    if (r.ok) {
      setCriadoId(produto ? null : r.id);
      await salvarDestino(r.id);
    } else if (r.codigo === "em-uso") {
      setErros({ codigo: r.mensagem });
    } else {
      setFalha(r.mensagem);
    }
  }

  const texto = (label: string, campo: "nome" | "codigo", maximo: number) => (
    <TextField
      label={label}
      autoComplete="off"
      maxLength={maximo}
      value={campos[campo]}
      onChange={mudar(campo)}
      error={erros[campo]}
      disabled={salvando || criadoId !== null}
    />
  );

  return (
    <>
      <Tabs
        className="f4-sheet-tabs"
        value={aba}
        onValueChange={(nova) => {
          setAba(nova);
          setViuOpcoes((viu) => viu || nova === "opcoes");
        }}
      >
        <TabList aria-label="Seções do produto">
          <Tab value="dados">Produto</Tab>
          {produto && comOpcoes ? <Tab value="opcoes">Opções</Tab> : null}
          {produto && comFicha ? <Tab value="ficha">Ficha técnica</Tab> : null}
        </TabList>
        <SheetBody>
          {/* Stays mounted while the other tab is on screen: what was typed is not lost. */}
          <TabPanel value="dados" forceMount hidden={aba !== "dados"} className="cdp">
            <SectionCard title="Dados">
              {categorias.length === 0 ? (
                <Notice tone="info">Crie uma categoria na aba Categorias antes de cadastrar produtos.</Notice>
              ) : null}
              <div className="cdp-campos">
                {texto("Nome", "nome", 120)}
                {texto("Código curto", "codigo", 20)}
                <Select
                  label="Categoria"
                  value={campos.categoriaId}
                  onChange={mudar("categoriaId")}
                  error={erros.categoriaId}
                  disabled={salvando || criadoId !== null}
                >
                  <option value="">Escolha</option>
                  <OpcoesDeCategoria categorias={categorias} />
                </Select>
                {destino.campo}
              </div>
            </SectionCard>
            {comPreco ? (
              <SectionCard title="Preço" description={AVISO_DO_PRECO}>
                {produto ? <AvisoDaUnidade produto={produto} /> : null}
                <div className="cdp-campos">{preco.campos}</div>
              </SectionCard>
            ) : null}
            {produto && podePreco ? <PrecoDaUnidade produto={produto} onGravar={onGravarNaUnidade} /> : null}
            {produto ? <HistoricoDePrecos produtoId={produto.id} /> : null}
            <SectionCard
              title="Produto ativo"
              description="Inativo sai do lançamento de comandas. O que já foi lançado não muda."
            >
              <Switch
                label="Ativo"
                aria-label={`Ativo: ${produto?.nome ?? "produto novo"}`}
                checked={produto?.ativo ?? ativo}
                loading={emCurso === "ativo"}
                disabled={salvando || emCurso !== null}
                error={erro !== undefined}
                onCheckedChange={produto ? onAtivo : setAtivo}
              />
              {erro ? (
                <p role="alert" className="f4-field-error">
                  {erro}
                </p>
              ) : null}
            </SectionCard>
          </TabPanel>
          {/* Read on the first visit, then kept: what was ticked and not saved is not lost. */}
          {produto && comOpcoes ? (
            <TabPanel value="opcoes" forceMount hidden={aba !== "opcoes"} className="cdp">
              {viuOpcoes ? <OpcoesDoProduto produtoId={produto.id} /> : null}
            </TabPanel>
          ) : null}
          {produto && comFicha ? (
            <TabPanel value="ficha" className="cdp">
              <FichaDoProduto produtoId={produto.id} />
            </TabPanel>
          ) : null}
        </SheetBody>
      </Tabs>
      {aba === "dados" ? (
        <div className="f4-sheet-footer">
          {falha ? (
            <p role="alert" className="f4-field-error">
              {falha}
            </p>
          ) : null}
          <Button variant="secondary" onClick={onFechar} disabled={salvando}>
            Cancelar
          </Button>
          {/* The "Ativo" switch writes the same product: one write at a time, or the second is refused as outdated. */}
          <Button loading={salvando} disabled={emCurso !== null} onClick={() => void salvar()}>
            {produto ? "Salvar" : "Criar produto"}
          </Button>
        </div>
      ) : null}
    </>
  );
}
