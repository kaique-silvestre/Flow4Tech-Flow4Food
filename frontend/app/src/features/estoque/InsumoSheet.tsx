import {
  BottomSheet,
  Button,
  Notice,
  Select,
  SheetBody,
  Switch,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  TextField,
} from "@flow4tech/design-system";
import { type FormEvent, useId, useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { AlertaDoInsumo } from "./Alertas";
import { BaixaSheet, type TipoDeBaixa } from "./Baixas";
import { FornecedorPreferido } from "./FornecedorPreferido";
import {
  CATEGORIAS,
  type EmbalagemNoFormulario,
  embalagemNaTela,
  type Insumo,
  lerQuantidade,
  type Movimento,
  medidasDe,
  NOME_DA_UNIDADE,
} from "./logica";
import { EntradaSheet, EstornoSheet, Extrato, Resumo } from "./Movimentos";
import { TransferenciaSheet, useDestinos } from "./Transferencia";

const MENSAGENS: Record<string, string> = {
  invalido: "Confira os campos: nome, categoria, código de barras (8 a 14 números) e embalagens.",
  "nome-em-uso": "Já existe um insumo com este nome.",
  "codigo-de-barras-em-uso": "Este código de barras já está em outro insumo.",
  "versao-desatualizada": "Este insumo foi alterado em outro aparelho. Feche e abra de novo.",
};

const MAXIMO_DE_EMBALAGENS = 10;

function mensagemDe(status: number, erro: unknown): string {
  if (status === 403) {
    return "Você não tem permissão para isso.";
  }

  const codigo = (erro as { codigo?: string } | undefined)?.codigo;
  return (codigo && MENSAGENS[codigo]) || "Não foi possível salvar. Tente de novo.";
}

interface Props {
  /** Absent: a new item. */
  insumo?: Insumo | undefined;
  categorias: readonly string[];
  permissoes: Permissoes;
  onFechar: () => void;
  /** The list is stale: reload it. */
  onMudou: () => void;
}

/** One item: balance, statement and registration (only the registration for a new one). Mounted only while open, so the fields start from what was opened. The version is the one read then, moved only by this window's own writes. */
export function InsumoSheet({ insumo, categorias, permissoes, onFechar, onMudou }: Props) {
  const id = useId();
  const pode = insumo ? permissoes.pode("insumo:editar") : true;
  const [nome, setNome] = useState(insumo?.nome ?? "");
  const [categoria, setCategoria] = useState(insumo?.categoria ?? "");
  const [unidade, setUnidade] = useState(insumo?.unidadeBase ?? "un");
  const [codigo, setCodigo] = useState(insumo?.codigoDeBarras ?? "");
  const [controla, setControla] = useState(insumo?.controlaEstoque ?? true);
  const [embalagens, setEmbalagens] = useState<(EmbalagemNoFormulario & { chave: number })[]>(() =>
    (insumo?.embalagens ?? []).map((e, chave) => ({
      ...embalagemNaTela({ nome: e.nome, quantidade: Number(e.quantidade) }, insumo?.unidadeBase ?? "un"),
      chave,
    })),
  );
  const [proxima, setProxima] = useState(embalagens.length);
  const [versao, setVersao] = useState(insumo?.versao ?? 0);
  const [ativo, setAtivo] = useState(insumo?.ativo ?? true);
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);
  const [aba, setAba] = useState(insumo?.controlaEstoque ? "resumo" : "cadastro");
  const [entrando, setEntrando] = useState(false);
  const [estornando, setEstornando] = useState<Movimento>();
  const [transferindo, setTransferindo] = useState(false);
  const destinos = useDestinos(insumo !== undefined && permissoes.pode("estoque:transferir"));
  const [baixando, setBaixando] = useState<TipoDeBaixa>();

  const mudar = (chave: number, mudanca: Partial<EmbalagemNoFormulario>) =>
    setEmbalagens((atuais) => atuais.map((e) => (e.chave === chave ? { ...e, ...mudanca } : e)));

  async function chamar(fazer: () => Promise<void>) {
    setFalha(undefined);
    setEnviando(true);
    try {
      await fazer();
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setEnviando(false);
  }

  async function salvar(evento: FormEvent) {
    evento.preventDefault();
    const prontas = embalagens.map((e) => ({
      nome: e.nome.trim(),
      quantidade: lerQuantidade(e.quantidade),
      medida: e.medida,
    }));
    if (prontas.some((e) => e.nome === "" || e.quantidade === null)) {
      setFalha("Cada embalagem precisa de nome e de uma quantidade maior que zero, com até 3 casas.");
      return;
    }

    const corpo = {
      nome,
      categoria,
      codigoDeBarras: codigo.trim() || null,
      controlaEstoque: controla,
      embalagens: prontas.map((e) => ({ ...e, quantidade: e.quantidade as number })),
    };
    await chamar(async () => {
      const { data, error, response } = insumo
        ? await api.PUT("/estoque/insumos/{id}", { params: { path: { id: insumo.id } }, body: { ...corpo, versao } })
        : await api.POST("/estoque/insumos", { body: { ...corpo, unidadeBase: unidade } });
      if (data) {
        onMudou();
        onFechar();
        return;
      }

      setFalha(mensagemDe(response.status, error));
    });
  }

  async function ativar(valor: boolean) {
    await chamar(async () => {
      const { data, error, response } = await api.PUT("/estoque/insumos/{id}/ativo", {
        params: { path: { id: insumo?.id ?? "" } },
        body: { ativo: valor, versao },
      });
      if (data) {
        setAtivo(data.ativo);
        setVersao(Number(data.versao));
        onMudou();
        return;
      }

      setFalha(mensagemDe(response.status, error));
    });
  }

  const cadastro = (
    <>
      {pode ? null : <Notice tone="info">Você só consulta o cadastro.</Notice>}
      <form id={id} onSubmit={(e) => void salvar(e)} noValidate>
        <fieldset className="est-campos" disabled={!pode || enviando}>
          <div className="cdp-campos">
            <TextField label="Nome" value={nome} maxLength={80} onChange={(e) => setNome(e.target.value)} />
            <TextField
              label="Categoria"
              value={categoria}
              maxLength={60}
              list={`${id}-categorias`}
              onChange={(e) => setCategoria(e.target.value)}
            />
            <Select
              label="Unidade de medida"
              value={unidade}
              disabled={insumo !== undefined}
              onChange={(e) => {
                setUnidade(e.target.value);
                setEmbalagens((atuais) =>
                  atuais.map((x) => ({ ...x, medida: medidasDe(e.target.value)[0] as string })),
                );
              }}
            >
              {Object.entries(NOME_DA_UNIDADE).map(([chave, rotulo]) => (
                <option key={chave} value={chave}>
                  {rotulo}
                </option>
              ))}
            </Select>
            <TextField
              label="Código de barras (EAN)"
              hint="Opcional"
              inputMode="numeric"
              autoComplete="off"
              maxLength={14}
              value={codigo}
              onChange={(e) => setCodigo(e.target.value)}
            />
          </div>
          <datalist id={`${id}-categorias`}>
            {[...new Set([...CATEGORIAS, ...categorias])].map((c) => (
              <option key={c} value={c} />
            ))}
          </datalist>
          <Switch label="Controlar o estoque deste insumo" checked={controla} onCheckedChange={setControla} />
          <h3 className="est-titulo">Embalagens</h3>
          {embalagens.length === 0 ? (
            <p className="f4-field-hint">Cadastre como você compra: caixa com 12, saco de 5 kg.</p>
          ) : null}
          {embalagens.map((e, i) => (
            <div key={e.chave} className="est-embalagem">
              <TextField
                label={`Nome da embalagem ${i + 1}`}
                value={e.nome}
                maxLength={40}
                onChange={(evento) => mudar(e.chave, { nome: evento.target.value })}
              />
              <TextField
                label={`Quantidade da embalagem ${i + 1}`}
                inputMode="decimal"
                value={e.quantidade}
                onChange={(evento) => mudar(e.chave, { quantidade: evento.target.value })}
              />
              <Select
                label={`Medida da embalagem ${i + 1}`}
                value={e.medida}
                onChange={(evento) => mudar(e.chave, { medida: evento.target.value })}
              >
                {medidasDe(unidade).map((m) => (
                  <option key={m} value={m}>
                    {m}
                  </option>
                ))}
              </Select>
              {pode ? (
                <Button
                  variant="ghost"
                  size="sm"
                  aria-label={`Remover embalagem ${i + 1}`}
                  onClick={() => setEmbalagens((atuais) => atuais.filter((x) => x.chave !== e.chave))}
                >
                  Remover
                </Button>
              ) : null}
            </div>
          ))}
          {pode && embalagens.length < MAXIMO_DE_EMBALAGENS ? (
            <Button
              variant="secondary"
              size="sm"
              onClick={() => {
                setEmbalagens([
                  ...embalagens,
                  { nome: "", quantidade: "", medida: medidasDe(unidade)[0] as string, chave: proxima },
                ]);
                setProxima(proxima + 1);
              }}
            >
              Adicionar embalagem
            </Button>
          ) : null}
        </fieldset>
      </form>
      {insumo && permissoes.pode("fornecedor:ver") ? (
        <FornecedorPreferido insumoId={insumo.id} permissoes={permissoes} />
      ) : null}
      {insumo && permissoes.pode("insumo:desativar") ? (
        <div>
          <Switch label="Insumo ativo" checked={ativo} loading={enviando} onCheckedChange={(v) => void ativar(v)} />
          <p className="f4-field-hint">Inativo sai da lista. O histórico fica.</p>
        </div>
      ) : null}
    </>
  );
  const movimenta = insumo?.ativo === true && ativo && insumo.controlaEstoque;
  const podeTransferir = movimenta && destinos.length > 0;
  const acoes = movimenta
    ? [
        { nome: "Transferir", permitido: podeTransferir, abrir: () => setTransferindo(true) },
        { nome: "Entrada", permitido: permissoes.pode("estoque:entrada-manual"), abrir: () => setEntrando(true) },
        { nome: "Perda", permitido: permissoes.pode("estoque:registrar-perda"), abrir: () => setBaixando("perda") },
        { nome: "Consumo", permitido: permissoes.pode("estoque:consumo-interno"), abrir: () => setBaixando("consumo") },
      ].filter((a) => a.permitido)
    : [];
  const noCadastro = !insumo || aba === "cadastro";

  if (insumo && entrando) {
    return <EntradaSheet insumo={insumo} onFechar={() => setEntrando(false)} onMudou={onMudou} />;
  }

  if (insumo && transferindo) {
    return (
      <TransferenciaSheet
        insumo={insumo}
        destinos={destinos}
        onFechar={() => setTransferindo(false)}
        onMudou={onMudou}
      />
    );
  }

  if (insumo && baixando) {
    return <BaixaSheet insumo={insumo} tipos={[baixando]} onFechar={() => setBaixando(undefined)} onMudou={onMudou} />;
  }

  if (insumo && estornando) {
    return (
      <EstornoSheet
        insumo={insumo}
        movimento={estornando}
        onFechar={() => setEstornando(undefined)}
        onMudou={onMudou}
      />
    );
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      size={insumo ? "ficha" : "md"}
      title={insumo?.nome ?? "Novo insumo"}
      description={insumo ? insumo.categoria : "Nome, categoria e unidade de medida bastam para começar."}
      headerEnd={
        acoes.length > 0 ? (
          <span className="est-rodape">
            {acoes.map((a) => (
              <Button key={a.nome} size="sm" variant={a.nome === "Entrada" ? "primary" : "secondary"} onClick={a.abrir}>
                {a.nome}
              </Button>
            ))}
          </span>
        ) : undefined
      }
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            {pode && noCadastro ? "Cancelar" : "Fechar"}
          </Button>
          {pode && noCadastro ? (
            <Button type="submit" form={id} loading={enviando}>
              {insumo ? "Salvar" : "Criar insumo"}
            </Button>
          ) : null}
        </>
      }
    >
      {insumo ? (
        <Tabs className="f4-sheet-tabs" value={aba} onValueChange={setAba}>
          <TabList aria-label="Seções do insumo">
            <Tab value="resumo">Resumo</Tab>
            <Tab value="extrato">Extrato</Tab>
            {insumo.controlaEstoque ? <Tab value="alerta">Alerta</Tab> : null}
            <Tab value="cadastro">Cadastro</Tab>
          </TabList>
          <SheetBody>
            <TabPanel value="resumo">
              <Resumo insumo={insumo} />
            </TabPanel>
            <TabPanel value="extrato">
              <Extrato insumo={insumo} onEstornar={setEstornando} pode={permissoes.pode} />
            </TabPanel>
            <TabPanel value="alerta">
              <AlertaDoInsumo insumo={insumo} permissoes={permissoes} />
            </TabPanel>
            {/* Stays mounted while another tab is on screen: what was typed is not lost. */}
            <TabPanel value="cadastro" forceMount hidden={aba !== "cadastro"}>
              {cadastro}
            </TabPanel>
          </SheetBody>
        </Tabs>
      ) : (
        cadastro
      )}
    </BottomSheet>
  );
}
