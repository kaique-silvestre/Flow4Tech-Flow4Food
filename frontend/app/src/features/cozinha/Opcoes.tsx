import {
  BottomSheet,
  Button,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  Switch,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { api } from "../sessao/sessao";
import { gravar, type Opcao } from "./dados";

type Camada = "unidade" | "organizacao";

interface Texto {
  nome: string;
  ajuda: string;
  /** The choices of a closed option, by the value the server keeps. */
  escolhas?: Record<string, string>;
  /** The unit of measure and the limits of a number. */
  numero?: { unidade: string; min: number; max: number };
}

const OPCOES: Record<string, Texto> = {
  "cozinha.fila-de-preparo": {
    nome: "Usar fila de preparo",
    ajuda: "Envia os itens para a cozinha e o bar.",
    escolhas: { true: "Sim", false: "Não" },
  },
  "cozinha.tempo-alvo-minutos": {
    nome: "Tempo-alvo de preparo",
    ajuda: "Passou disso, o pedido aparece em alerta.",
    numero: { unidade: "min", min: 1, max: 120 },
  },
  "cozinha.etapas": {
    nome: "Etapas do preparo",
    ajuda: "Na curta, o item vai direto de novo para pronto.",
    escolhas: { completa: "Completa: novo, em preparo, pronto, entregue", curta: "Curta: novo, pronto, entregue" },
  },
  "cozinha.impressao": {
    nome: "Imprimir pedido na praça",
    ajuda: "Precisa de uma impressora ligada à praça.",
    escolhas: { automatica: "Automático", manual: "Manual", nao: "Não imprime" },
  },
  "cozinha.confirmacao-impressao-segundos": {
    nome: "Espera pela impressora",
    ajuda: "Sem resposta depois disso, o pedido avisa que não saiu no papel.",
    numero: { unidade: "s", min: 15, max: 600 },
  },
};

const ORIGEM: Record<string, string> = {
  sistema: "Padrão do sistema",
  organizacao: "Definido na organização",
  unidade: "Definido nesta unidade",
};

const emPalavras = (texto: Texto, valor: string) =>
  texto.numero ? `${valor} ${texto.numero.unidade}` : (texto.escolhas?.[valor] ?? valor).split(":")[0];

/** How the kitchen works in this unit: layered settings, each with its lock and its history. */
export function Opcoes() {
  const [aberta, setAberta] = useState<string | null>(null);
  const consulta = useQuery({
    queryKey: ["cozinha", "opcoes"],
    queryFn: async () => {
      const { data } = await api.GET("/configuracoes");
      if (!data) {
        throw new Error("configuracoes");
      }

      return Object.keys(OPCOES).flatMap((chave) => data.filter((o) => o.chave === chave));
    },
  });
  const escolhida = consulta.data?.find((o) => o.chave === aberta);

  return (
    <SectionCard title="Opções" description="Como a cozinha e o bar trabalham nesta unidade.">
      {consulta.isPending ? (
        <Skeleton rows={5} label="Carregando as opções" />
      ) : consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as opções.
        </Notice>
      ) : (
        <ul className="coz-lista" aria-label="Opções da cozinha">
          {consulta.data.map((o) => {
            const texto = OPCOES[o.chave] as Texto;
            return (
              <li key={o.chave} className="coz-opcao">
                <div>
                  <strong>{texto.nome}</strong>
                  <small>{texto.ajuda}</small>
                </div>
                <div className="coz-valor">
                  <span>{emPalavras(texto, o.valor)}</span>
                  {o.travadaPelaOrganizacao ? (
                    <ToneBadge tone="neutral">Travado pela organização</ToneBadge>
                  ) : (
                    <small>{ORIGEM[o.origem]}</small>
                  )}
                </div>
                <Button
                  variant="secondary"
                  size="sm"
                  aria-label={`Alterar ${texto.nome}`}
                  onClick={() => setAberta(o.chave)}
                >
                  Alterar
                </Button>
              </li>
            );
          })}
        </ul>
      )}
      {escolhida ? (
        <JanelaDaOpcao
          opcao={escolhida}
          texto={OPCOES[escolhida.chave] as Texto}
          onFechar={() => setAberta(null)}
          onSalva={() => {
            setAberta(null);
            void consulta.refetch();
          }}
        />
      ) : null}
    </SectionCard>
  );
}

function JanelaDaOpcao({
  opcao,
  texto,
  onFechar,
  onSalva,
}: {
  opcao: Opcao;
  texto: Texto;
  onFechar: () => void;
  onSalva: () => void;
}) {
  const formulario = useId();
  const travada = opcao.travadaPelaOrganizacao;
  const [camada, setCamada] = useState<Camada>(travada ? "organizacao" : "unidade");
  const [digitado, setDigitado] = useState<string>();
  const [trava, setTrava] = useState(travada);
  const [falha, setFalha] = useState<string | null>(null);
  const [erro, setErro] = useState<string>();
  const [salvando, setSalvando] = useState(false);
  const definido = camada === "unidade" ? opcao.valorDaUnidade : opcao.valorDaOrganizacao;
  const valor = digitado ?? definido ?? (camada === "unidade" ? opcao.valor : opcao.padrao);
  const daUnidadeTravada = camada === "unidade" && travada;

  async function enviar(novo: string | null) {
    setFalha(null);
    setSalvando(true);
    const r = await gravar(() =>
      api.PUT("/configuracoes/{chave}", {
        params: { path: { chave: opcao.chave } },
        body: {
          camada,
          valor: novo,
          travado: camada === "organizacao" ? trava : null,
          vigenteAPartirDe: null,
          motivo: null,
        },
      }),
    );
    setSalvando(false);
    setFalha(r);
    if (r === null) {
      onSalva();
    }
  }

  function salvar(e: FormEvent) {
    e.preventDefault();
    const limites = texto.numero;
    const numero = Number(valor);
    if (limites && !(Number.isInteger(numero) && numero >= limites.min && numero <= limites.max)) {
      setErro(`Use de ${limites.min} a ${limites.max}.`);
      return;
    }

    setErro(undefined);
    void enviar(limites ? String(numero) : valor);
  }

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar()}
      title={texto.nome}
      description={texto.ajuda}
      dialogo
      error={falha ?? undefined}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={salvando}>
            Cancelar
          </Button>
          <Button type="submit" form={formulario} loading={salvando} disabled={daUnidadeTravada}>
            Salvar
          </Button>
        </>
      }
    >
      <form id={formulario} className="coz-form" onSubmit={salvar} noValidate>
        <Select
          label="Vale para"
          value={camada}
          onChange={(e) => {
            setCamada(e.target.value as Camada);
            setDigitado(undefined);
          }}
        >
          <option value="unidade">Só esta unidade</option>
          <option value="organizacao">Toda a organização</option>
        </Select>
        {texto.numero ? (
          <TextField
            label={`Valor (${texto.numero.unidade})`}
            inputMode="numeric"
            value={valor}
            onChange={(e) => setDigitado(e.target.value)}
            error={erro}
            disabled={daUnidadeTravada}
          />
        ) : (
          <Select label="Valor" value={valor} onChange={(e) => setDigitado(e.target.value)} disabled={daUnidadeTravada}>
            {Object.entries(texto.escolhas ?? {}).map(([chave, nome]) => (
              <option key={chave} value={chave}>
                {nome}
              </option>
            ))}
          </Select>
        )}
        {daUnidadeTravada ? <Notice tone="info">A organização travou esta opção para as unidades.</Notice> : null}
        {camada === "organizacao" ? (
          <Switch label="Travar para as unidades" checked={trava} onCheckedChange={setTrava} />
        ) : opcao.valorDaUnidade !== null && !travada ? (
          <Button variant="ghost" size="sm" disabled={salvando} onClick={() => void enviar(null)}>
            Voltar a seguir a organização
          </Button>
        ) : null}
        <Historico key={camada} chave={opcao.chave} camada={camada} texto={texto} onRestaurada={onSalva} />
      </form>
    </BottomSheet>
  );
}

/** Every value this layer had, newest first, each one a tap away from coming back. */
function Historico({
  chave,
  camada,
  texto,
  onRestaurada,
}: {
  chave: string;
  camada: Camada;
  texto: Texto;
  onRestaurada: () => void;
}) {
  const [falha, setFalha] = useState<string | null>(null);
  const [indo, setIndo] = useState<number | null>(null);
  const consulta = useQuery({
    queryKey: ["cozinha", "opcoes", chave, camada],
    gcTime: 0,
    queryFn: async () => {
      const { data } = await api.GET("/configuracoes/{chave}/historico", {
        params: { path: { chave }, query: { camada } },
      });
      if (!data) {
        throw new Error("historico");
      }

      return data;
    },
  });

  async function restaurar(versao: number) {
    setIndo(versao);
    const r = await gravar(() =>
      api.POST("/configuracoes/{chave}/restaurar", {
        params: { path: { chave } },
        body: { camada, versao, vigenteAPartirDe: null, motivo: null },
      }),
    );
    setIndo(null);
    setFalha(r);
    if (r === null) {
      onRestaurada();
    }
  }

  if (consulta.isError || falha) {
    return <Notice tone="error">{falha ?? "Não foi possível carregar o histórico."}</Notice>;
  }

  if (!consulta.data?.length) {
    return null;
  }

  return (
    <section>
      <h3 className="coz-historico">Histórico</h3>
      <LogList label="Histórico da opção">
        {consulta.data.map((v) => {
          const versao = Number(v.versao);
          const nome = v.valor === null ? "Sem valor próprio" : emPalavras(texto, v.valor);
          return (
            <LogItem
              key={versao}
              title={v.travado ? `${nome} (travado)` : nome}
              detail={new Date(v.vigenteAPartirDe).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" })}
              end={
                v.emVigor ? (
                  <ToneBadge tone="success">Em vigor</ToneBadge>
                ) : (
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label={`Restaurar ${nome}, versão ${versao}`}
                    loading={indo === versao}
                    disabled={indo !== null}
                    onClick={() => void restaurar(versao)}
                  >
                    Restaurar
                  </Button>
                )
              }
            />
          );
        })}
      </LogList>
    </section>
  );
}
