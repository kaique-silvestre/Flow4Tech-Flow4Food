import type { components } from "@flow4tech/api-client";
import {
  BottomSheet,
  Button,
  EmptyState,
  formatBRL,
  Notice,
  Select,
  Skeleton,
  Switch,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { type FormEvent, useState } from "react";
import "../cardapio/cardapio.css";
import "./estoque.css";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { comSinal, contarComAberta, medidasDe, NIVEIS_DA_ABERTA, quantidade } from "./logica";

type Resumo = components["schemas"]["InventarioResumoDto"];
type Item = components["schemas"]["InventarioItemDto"];

const SEM_PERMISSAO = "Você não tem permissão para isso.";
const MENSAGENS: Record<string, string> = {
  invalido: "Confira a quantidade (até 3 casas) e o motivo.",
  "contagem-em-andamento": "Já existe uma contagem em andamento nesta unidade.",
  "contagem-vazia": "Conte ao menos um insumo antes de enviar.",
  "situacao-nao-permite": "A contagem mudou. Feche e abra de novo.",
  "autoaprovacao-nao-permitida": "Quem contou não aprova a própria contagem.",
};

/** What to say about a write that did not pass; nothing when it did. */
async function falhaDe(pedido: Promise<{ error?: unknown; response: Response }>): Promise<string | undefined> {
  try {
    const { error, response } = await pedido;
    if (response.ok) {
      return undefined;
    }

    const codigo = (error as { codigo?: string } | undefined)?.codigo;
    return response.status === 403
      ? "Acima do seu limite de ajuste, ou sem permissão."
      : ((codigo && MENSAGENS[codigo]) ?? "Não foi possível registrar. Tente de novo.");
  } catch {
    return "Sem conexão. Tente de novo.";
  }
}

const quando = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });

function Selo({ situacao }: { situacao: string }) {
  if (situacao === "aberta") {
    return <ToneBadge tone="neutral">Em contagem</ToneBadge>;
  }

  if (situacao === "enviada") {
    return <ToneBadge tone="neutral">Aguardando aprovação</ToneBadge>;
  }

  return situacao === "aprovada" ? (
    <ToneBadge tone="success">Aprovada</ToneBadge>
  ) : (
    <ToneBadge tone="neutral">Recusada</ToneBadge>
  );
}

function resumoEmTexto(c: Resumo): string {
  const itens = Number(c.itens) === 1 ? "1 item" : `${c.itens} itens`;
  const divergencias =
    c.divergencias === null ? null : Number(c.divergencias) === 1 ? "1 divergência" : `${c.divergencias} divergências`;
  const valor = c.valorCentavos === null ? null : formatBRL(Number(c.valorCentavos));
  return [c.abertaPor, itens, divergencias, valor].filter(Boolean).join(" · ");
}

/** One item of an open count. Nothing of the balance is here: the count is blind. */
function Linha({ contagemId, item, onSalvo }: { contagemId: string; item: Item; onSalvo: () => Promise<unknown> }) {
  const medidas = [...medidasDe(item.unidadeBase), ...item.embalagens.map((e) => e.nome)];
  const [texto, setTexto] = useState("");
  const [medida, setMedida] = useState(medidas[0] as string);
  const [comAberta, setComAberta] = useState(false);
  const [nivel, setNivel] = useState("2");
  const [ml, setMl] = useState("");
  const [falha, setFalha] = useState<string>();
  const [salvando, setSalvando] = useState(false);

  const temGarrafa = item.unidadeBase === "ml" && item.embalagens.length > 0;
  const garrafa = item.embalagens.find((e) => e.nome === medida);
  const contagem = comAberta && garrafa ? contarComAberta(Number(garrafa.quantidade), texto, nivel, ml) : null;

  function alternarAberta(ligada: boolean) {
    setComAberta(ligada);
    setFalha(undefined);
    if (ligada && !garrafa) {
      setMedida(item.embalagens[0]?.nome as string);
    }
  }

  async function salvar(evento: FormEvent) {
    evento.preventDefault();
    const limpo = texto.trim().replace(",", ".");
    // Zero is a count too.
    if (comAberta ? !contagem : !/^\d+(\.\d{1,3})?$/.test(limpo)) {
      setFalha(comAberta ? "Confira as fechadas (número inteiro) e os ml da aberta." : MENSAGENS["invalido"]);
      return;
    }

    setSalvando(true);
    const motivo = await falhaDe(
      api.PUT("/estoque/contagens/{id}/itens/{insumoId}", {
        params: { path: { id: contagemId, insumoId: item.insumoId } },
        body: contagem
          ? { quantidade: contagem.quantidade, medida, aberta: contagem.aberta }
          : { quantidade: Number(limpo), medida },
      }),
    );
    setFalha(motivo);
    if (!motivo) {
      await onSalvo();
      setTexto("");
      setMl("");
      setComAberta(false);
    }

    setSalvando(false);
  }

  return (
    <li className="cdp-linha">
      <strong>{item.nome}</strong>
      <small className="cdp-nota f4-num">
        {item.contado === null ? "Ainda não contado" : `Contado: ${quantidade(Number(item.contado), item.unidadeBase)}`}
      </small>
      <form className="est-embalagem" onSubmit={(e) => void salvar(e)} noValidate>
        <TextField
          label={comAberta ? "Fechadas" : "Quantidade"}
          aria-label={comAberta ? `Garrafas fechadas de ${item.nome}` : `Quantidade de ${item.nome}`}
          inputMode={comAberta ? "numeric" : "decimal"}
          autoComplete="off"
          value={texto}
          onChange={(e) => setTexto(e.target.value)}
        />
        <Select
          label="Medida"
          aria-label={`Medida de ${item.nome}`}
          value={medida}
          onChange={(e) => setMedida(e.target.value)}
        >
          {(comAberta ? item.embalagens.map((e) => e.nome) : medidas).map((m) => (
            <option key={m} value={m}>
              {m}
            </option>
          ))}
        </Select>
        {comAberta ? (
          <Select
            label="Aberta"
            aria-label={`Quanto tem na garrafa aberta de ${item.nome}`}
            value={nivel}
            onChange={(e) => setNivel(e.target.value)}
          >
            {NIVEIS_DA_ABERTA.map(([valor, nome]) => (
              <option key={valor} value={valor}>
                {nome}
              </option>
            ))}
            <option value="ml">Em ml</option>
          </Select>
        ) : null}
        {comAberta && nivel === "ml" ? (
          <TextField
            label="ml na aberta"
            aria-label={`ml na garrafa aberta de ${item.nome}`}
            inputMode="decimal"
            autoComplete="off"
            value={ml}
            onChange={(e) => setMl(e.target.value)}
          />
        ) : null}
        <Button type="submit" variant="secondary" loading={salvando} aria-label={`Salvar ${item.nome}`}>
          Salvar
        </Button>
      </form>
      {temGarrafa ? (
        <div>
          <Switch
            label="Tem garrafa aberta?"
            aria-label={`Tem garrafa aberta de ${item.nome}?`}
            checked={comAberta}
            onCheckedChange={alternarAberta}
          />
          <output className="f4-num">{contagem ? `Total: ${quantidade(contagem.totalMl, "ml")}` : null}</output>
        </div>
      ) : null}
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </li>
  );
}

function Diferencas({ itens }: { itens: readonly Item[] }) {
  return (
    <ul className="cdp-lista" aria-label="Itens contados">
      {itens.map((i) => (
        <li key={i.insumoId} className="cdp-linha">
          <strong>{i.nome}</strong>
          <small className="cdp-nota f4-num">
            {[
              `Contado ${quantidade(Number(i.contado), i.unidadeBase)}`,
              i.saldo === null ? null : `saldo ${comSinal(Number(i.saldo), i.unidadeBase)}`,
              i.diferenca === null ? null : `diferença ${comSinal(Number(i.diferenca), i.unidadeBase, true)}`,
              i.valorCentavos === null ? null : formatBRL(Number(i.valorCentavos)),
            ]
              .filter(Boolean)
              .join(" · ")}
          </small>
          {Number(i.reservado ?? 0) > 0 ? (
            <small className="cdp-nota">
              Havia {quantidade(Number(i.reservado), i.unidadeBase)} reservado em comandas abertas.
            </small>
          ) : null}
          {i.movimentadoDepois ? (
            <small className="cdp-nota">Este insumo mexeu depois da contagem; o ajuste mantém esse movimento.</small>
          ) : null}
        </li>
      ))}
    </ul>
  );
}

function Contagem({ resumo, aprova, onFechar }: { resumo: Resumo; aprova: boolean; onFechar: () => void }) {
  const cache = useQueryClient();
  const consulta = useQuery({
    queryKey: ["estoque", "contagens", resumo.id],
    queryFn: async () => {
      const { data } = await api.GET("/estoque/contagens/{id}", { params: { path: { id: resumo.id } } });
      if (!data) {
        throw new Error("contagem");
      }

      return data;
    },
  });
  const [motivo, setMotivo] = useState("");
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);
  const aberta = resumo.situacao === "aberta";
  const pendente = aberta || resumo.situacao === "enviada";

  async function decidir(pedido: () => Promise<{ error?: unknown; response: Response }>) {
    setEnviando(true);
    const erro = await falhaDe(pedido());
    setFalha(erro);
    if (erro) {
      setEnviando(false);
      return;
    }

    await cache.invalidateQueries({ queryKey: ["estoque"] });
    onFechar();
  }

  const comMotivo = (rota: "/estoque/contagens/{id}/aprovar" | "/estoque/contagens/{id}/recusar") => () => {
    if (motivo.trim().length < 3) {
      setFalha("Escreva o motivo (ao menos 3 letras).");
      return;
    }

    void decidir(() => api.POST(rota, { params: { path: { id: resumo.id } }, body: { motivo: motivo.trim() } }));
  };

  return (
    <BottomSheet
      open
      onOpenChange={(a) => !a && onFechar()}
      title={`Contagem de ${quando.format(new Date(resumo.abertaEm))}`}
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Fechar
          </Button>
          {pendente && aprova ? (
            <Button variant="secondary" onClick={comMotivo("/estoque/contagens/{id}/recusar")}>
              {aberta ? "Descartar" : "Recusar"}
            </Button>
          ) : null}
          {resumo.situacao === "enviada" && aprova ? (
            <Button loading={enviando} onClick={comMotivo("/estoque/contagens/{id}/aprovar")}>
              Aprovar e ajustar
            </Button>
          ) : null}
          {aberta ? (
            <Button
              loading={enviando}
              onClick={() =>
                void decidir(() => api.POST("/estoque/contagens/{id}/enviar", { params: { path: { id: resumo.id } } }))
              }
            >
              Enviar contagem
            </Button>
          ) : null}
        </>
      }
    >
      <div className="est-campos">
        {consulta.isPending ? <Skeleton rows={4} label="Carregando a contagem" /> : null}
        {consulta.isError ? <Notice tone="error">Não foi possível carregar a contagem.</Notice> : null}
        {consulta.data && aberta ? (
          <ul className="cdp-lista est-contagem" aria-label="Insumos a contar">
            {consulta.data.itens.map((i) => (
              <Linha key={i.insumoId} contagemId={resumo.id} item={i} onSalvo={() => consulta.refetch()} />
            ))}
          </ul>
        ) : null}
        {consulta.data && !aberta ? <Diferencas itens={consulta.data.itens} /> : null}
        {consulta.data && pendente && aprova ? (
          <TextField
            label="Motivo"
            placeholder="Ex.: conferido com o responsável"
            maxLength={170}
            value={motivo}
            onChange={(e) => setMotivo(e.target.value)}
          />
        ) : null}
      </div>
    </BottomSheet>
  );
}

/** The blind counts of the unit at /gestao/inventario (prototype #screen=estoque, tab Inventário). */
export function InventarioPage() {
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("estoque:inventario-contar");
  const consulta = useQuery({
    queryKey: ["estoque", "contagens"],
    enabled: pode,
    queryFn: async () => {
      const { data } = await api.GET("/estoque/contagens");
      if (!data) {
        throw new Error("contagens");
      }

      return data;
    },
  });
  const navegar = useNavigate();
  const [aberta, setAberta] = useState<string | null>(null);
  const [falha, setFalha] = useState<string>();

  if (!permissoes.carregado || (pode && consulta.isPending)) {
    return <Skeleton rows={6} label="Carregando o inventário" />;
  }

  if (!pode) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  if (!consulta.data) {
    return (
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar as contagens.
      </Notice>
    );
  }

  const emAndamento = consulta.data.some((c) => c.situacao === "aberta" || c.situacao === "enviada");
  const escolhida = consulta.data.find((c) => c.id === aberta);

  async function nova() {
    let criada: string | undefined;
    const erro = await falhaDe(
      api.POST("/estoque/contagens").then((r) => {
        criada = r.data?.id;
        return r;
      }),
    );
    setFalha(erro);
    await consulta.refetch();
    setAberta(criada ?? null);
  }

  return (
    <section className="cdp" aria-labelledby="inventario-titulo">
      <TituloDaTela
        reservaDeFoco
        titleId="inventario-titulo"
        title="Inventário"
        subtitle="Conte o que tem na prateleira. Se houver diferença, quem aprova gera o ajuste."
        actions={
          <>
            {permissoes.pode("estoque:ver") ? (
              <Button variant="secondary" onClick={() => void navegar({ to: "/gestao/estoque" })}>
                Insumos
              </Button>
            ) : null}
            {emAndamento ? null : <Button onClick={() => void nova()}>Nova contagem</Button>}
          </>
        }
      />
      {falha ? <Notice tone="error">{falha}</Notice> : null}
      {consulta.data.length === 0 ? (
        <EmptyState title="Nenhuma contagem ainda">Comece uma contagem para conferir o estoque.</EmptyState>
      ) : (
        <ul className="cdp-lista" aria-label="Contagens">
          {consulta.data.map((c) => (
            <li key={c.id} className="cdp-linha">
              <strong>{quando.format(new Date(c.abertaEm))}</strong>
              <small className="cdp-nota f4-num">{resumoEmTexto(c)}</small>
              {c.motivo ? <small className="cdp-nota">{`${c.decididaPor}: ${c.motivo}`}</small> : null}
              <div className="est-rodape">
                <Selo situacao={c.situacao} />
                <Button variant="secondary" onClick={() => setAberta(c.id)}>
                  {c.situacao === "aberta" ? "Contar" : "Ver"}
                </Button>
              </div>
            </li>
          ))}
        </ul>
      )}
      {escolhida ? (
        <Contagem
          key={`${escolhida.id}-${escolhida.situacao}`}
          resumo={escolhida}
          aprova={permissoes.pode("estoque:inventario-aprovar")}
          onFechar={() => setAberta(null)}
        />
      ) : null}
    </section>
  );
}
