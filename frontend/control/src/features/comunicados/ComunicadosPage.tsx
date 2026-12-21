import {
  BottomSheet,
  Button,
  Checkbox,
  EmptyState,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  Tag,
  Textarea,
  TextField,
} from "@flow4tech/design-system";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useAdministrador } from "../../administrador";
import { CHAVE_DOS_COMUNICADOS, listar, listarOrganizacoes, obter, publicar, type Resumo } from "./api";
import "./comunicados.css";

const PERMISSAO = "comunicado:publicar";
const TIPOS = [
  { valor: "novidade", nome: "Novidade" },
  { valor: "aviso", nome: "Aviso" },
  { valor: "manutencao", nome: "Manutenção" },
] as const;
const VALIDADES = [
  { dias: 1, nome: "1 dia" },
  { dias: 7, nome: "7 dias" },
  { dias: 30, nome: "30 dias" },
] as const;

const nomeDoTipo = (tipo: string) => TIPOS.find((t) => t.valor === tipo)?.nome ?? tipo;
const quando = (iso: string) => new Date(iso).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" });

function Publicar({ aberto, onFechar }: { aberto: boolean; onFechar: () => void }) {
  const queryClient = useQueryClient();
  const [titulo, setTitulo] = useState("");
  const [corpo, setCorpo] = useState("");
  const [tipo, setTipo] = useState("aviso");
  const [alvo, setAlvo] = useState<"todas" | "escolhidas">("todas");
  const [escolhidas, setEscolhidas] = useState<string[]>([]);
  const [dias, setDias] = useState("7");
  const [recusa, setRecusa] = useState<string | undefined>();
  const organizacoes = useQuery({
    queryKey: ["control", "comunicados", "organizacoes"],
    queryFn: listarOrganizacoes,
    enabled: aberto,
  });
  const gravar = useMutation({
    mutationFn: () =>
      publicar({
        titulo: titulo.trim(),
        corpo: corpo.trim(),
        tipo,
        paraTodas: alvo === "todas",
        organizacoes: alvo === "todas" ? [] : escolhidas,
        expiraEm: new Date(Date.now() + Number(dias) * 86_400_000).toISOString(),
      }),
    onSuccess: async (r) => {
      if (r.tipo === "ok") {
        await queryClient.invalidateQueries({ queryKey: CHAVE_DOS_COMUNICADOS });
        setTitulo("");
        setCorpo("");
        setEscolhidas([]);
        setRecusa(undefined);
        onFechar();
        return;
      }

      setRecusa(
        r.tipo === "invalida"
          ? "Confira o título (3 a 120 caracteres), o texto e as organizações escolhidas."
          : r.tipo === "escopo"
            ? "Seu escopo não permite avisar todas as organizações."
            : r.tipo === "nao-encontrada"
              ? "Uma das organizações está fora do seu escopo."
              : r.tipo === "sem-permissao"
                ? "Seu perfil não publica comunicados."
                : "Não foi possível publicar. Tente de novo.",
      );
    },
    onError: () => setRecusa("Não foi possível publicar. Tente de novo."),
  });
  const completo = titulo.trim().length >= 3 && corpo.trim().length > 0 && (alvo === "todas" || escolhidas.length > 0);

  return (
    <BottomSheet
      open={aberto}
      onOpenChange={(a) => {
        if (!a) {
          setRecusa(undefined);
          onFechar();
        }
      }}
      title="Publicar comunicado"
      description="Aparece no app das organizações escolhidas até expirar; cada pessoa marca como lido."
      error={recusa}
      loading={gravar.isPending}
      janela
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button loading={gravar.isPending} disabled={!completo} onClick={() => gravar.mutate()}>
            Publicar
          </Button>
        </>
      }
    >
      <div className="cm-form">
        <TextField label="Título" value={titulo} maxLength={120} onChange={(e) => setTitulo(e.target.value)} />
        <Textarea label="Texto" rows={4} maxLength={2000} value={corpo} onChange={(e) => setCorpo(e.target.value)} />
        <Select label="Tipo" value={tipo} onChange={(e) => setTipo(e.target.value)}>
          {TIPOS.map((t) => (
            <option key={t.valor} value={t.valor}>
              {t.nome}
            </option>
          ))}
        </Select>
        <Select label="Para" value={alvo} onChange={(e) => setAlvo(e.target.value as "todas" | "escolhidas")}>
          <option value="todas">Todas as organizações</option>
          <option value="escolhidas">Organizações escolhidas</option>
        </Select>
        {alvo === "escolhidas" ? (
          <fieldset className="cm-orgs">
            <legend>Organizações</legend>
            {organizacoes.data?.map((o) => (
              <Checkbox
                key={o.id}
                label={o.nome}
                checked={escolhidas.includes(o.id)}
                onChange={(e) =>
                  setEscolhidas((atual) => (e.target.checked ? [...atual, o.id] : atual.filter((x) => x !== o.id)))
                }
              />
            ))}
          </fieldset>
        ) : null}
        <Select label="Expira em" value={dias} onChange={(e) => setDias(e.target.value)}>
          {VALIDADES.map((v) => (
            <option key={v.dias} value={v.dias}>
              {v.nome}
            </option>
          ))}
        </Select>
      </div>
    </BottomSheet>
  );
}

function Leitura({ id }: { id: string }) {
  const detalhe = useQuery({ queryKey: [...CHAVE_DOS_COMUNICADOS, id], queryFn: () => obter(id) });
  if (detalhe.isPending) {
    return <Skeleton rows={2} label="Carregando a leitura" />;
  }

  if (detalhe.isError) {
    return <Notice tone="error">Não foi possível carregar a leitura.</Notice>;
  }

  const { organizacoes, leituras } = detalhe.data;
  return (
    <div className="cm-leitura">
      <h3>Leitura por organização</h3>
      <ul>
        {organizacoes.map((o) => (
          <li key={o.organizacaoId}>
            {o.nome}: <b>{o.lidos}</b> de {o.usuarios} {o.usuarios === 1 ? "pessoa" : "pessoas"}
          </li>
        ))}
      </ul>
      <h3>Quem leu</h3>
      {leituras.length === 0 ? (
        <p className="ct-suave">Ninguém leu ainda.</p>
      ) : (
        <ul>
          {leituras.map((l) => (
            <li key={`${l.organizacaoId}-${l.usuarioId}`}>
              {l.nome} · {organizacoes.find((o) => o.organizacaoId === l.organizacaoId)?.nome} ·{" "}
              <time dateTime={l.lidoEm}>{quando(l.lidoEm)}</time>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

function Linha({ c, aberto, onAlternar }: { c: Resumo; aberto: boolean; onAlternar: () => void }) {
  return (
    <li>
      <div className="cm-linha">
        <span className="ct-duas">
          {c.titulo}
          <small>
            {c.autor} · publicado {quando(c.publicadoEm)} · expira {quando(c.expiraEm)}
          </small>
        </span>
        <Tag>{nomeDoTipo(c.tipo)}</Tag>
        <Tag>{c.estado === "vigente" ? "Vigente" : "Expirado"}</Tag>
        <span className="ct-suave">
          {c.paraTodas ? "Todas" : `${c.organizacoes} ${c.organizacoes === 1 ? "organização" : "organizações"}`} ·{" "}
          {c.lidos}/{c.usuarios} leram
        </span>
        <Button variant="secondary" aria-expanded={aberto} onClick={onAlternar}>
          {aberto ? "Fechar" : "Ver leitura"}
        </Button>
      </div>
      {aberto ? <Leitura id={c.id} /> : null}
    </li>
  );
}

export function ComunicadosPage() {
  const lista = useQuery({ queryKey: CHAVE_DOS_COMUNICADOS, queryFn: listar });
  const administrador = useAdministrador();
  const [publicando, setPublicando] = useState(false);
  const [aberto, setAberto] = useState<string | undefined>();
  const pode = administrador.data?.permissoes.includes(PERMISSAO) ?? false;

  if (lista.isPending) {
    return <Skeleton rows={4} label="Carregando os comunicados" />;
  }

  if (lista.isError) {
    return (
      <EmptyState
        title="Não foi possível carregar os comunicados"
        action={<Button onClick={() => void lista.refetch()}>Tentar novamente</Button>}
      >
        Tente de novo em instantes.
      </EmptyState>
    );
  }

  return (
    <div className="cm-coluna">
      <div className="cm-acoes">
        {pode ? (
          <Button onClick={() => setPublicando(true)}>Publicar comunicado</Button>
        ) : (
          <Notice tone="info">Seu perfil só acompanha os comunicados.</Notice>
        )}
      </div>
      <SectionCard title="Comunicados">
        {lista.data.length === 0 ? (
          <p className="ct-suave">Nenhum comunicado publicado.</p>
        ) : (
          <ul className="cm-lista">
            {lista.data.map((c) => (
              <Linha
                key={c.id}
                c={c}
                aberto={aberto === c.id}
                onAlternar={() => setAberto(aberto === c.id ? undefined : c.id)}
              />
            ))}
          </ul>
        )}
      </SectionCard>
      <Publicar aberto={publicando} onFechar={() => setPublicando(false)} />
    </div>
  );
}
