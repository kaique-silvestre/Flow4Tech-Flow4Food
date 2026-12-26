import {
  BottomSheet,
  Button,
  Checkbox,
  EmptyState,
  Notice,
  RadioCard,
  SectionCard,
  Skeleton,
  Switch,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { type FormEvent, useId, useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { CHAVE_DA_IMPRESSAO, gravar, type Impressora, useImpressao, useImpressoras } from "./dados";
import { VER_FILA } from "./fila";

interface PracaDaLista {
  id: string;
  nome: string;
}

const PALAVRAS = {
  "em-uso": "Já existe uma impressora com este nome.",
  "nao-encontrada": "As praças ou a impressora mudaram em outro aparelho. Feche, abra e tente de novo.",
};

const quando = (instante: string) =>
  new Intl.DateTimeFormat("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" }).format(
    new Date(instante),
  );

const nomesDas = (impressora: Impressora, pracas: readonly PracaDaLista[]) =>
  impressora.pracaIds.length === 0
    ? "Todas as praças"
    : pracas
        .filter((p) => impressora.pracaIds.includes(p.id))
        .map((p) => p.nome)
        .join(", ");

/** The printers of this unit: which stations each one prints and whether somebody is listening for it now. */
export function Impressoras() {
  const consulta = useImpressoras();
  const permissoes = usePermissoes();
  const queryClient = useQueryClient();
  const semImpressora = useImpressao().data;
  /** The window on screen: a printer, or "nova". */
  const [aberta, setAberta] = useState<Impressora | "nova" | null>(null);
  const impressoras = consulta.data?.impressoras ?? [];
  const pracas = consulta.data?.pracas ?? [];
  const orfas = semImpressora && semImpressora.modo !== "nao" ? semImpressora.pracasSemImpressora : [];

  return (
    <SectionCard
      title="Impressoras"
      description="O papel do pedido sai na impressora da praça. Um aparelho ligado a ela fica com a estação de impressão aberta."
      actions={
        <Button size="sm" onClick={() => setAberta("nova")}>
          Nova impressora
        </Button>
      }
    >
      {impressoras.length > 0 && orfas.length > 0 ? (
        <Notice tone="warning">{`Sem impressora: ${orfas.join(", ")}. Os pedidos daí não saem no papel.`}</Notice>
      ) : null}
      {consulta.isPending ? (
        <Skeleton rows={2} label="Carregando as impressoras" />
      ) : consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as impressoras.
        </Notice>
      ) : impressoras.length === 0 ? (
        <EmptyState title="Nenhuma impressora ainda">
          Cadastre a primeira e abra a estação de impressão no aparelho ligado a ela.
        </EmptyState>
      ) : (
        <ul className="coz-lista" aria-label="Impressoras">
          {impressoras.map((i) => (
            <li key={i.id} className="coz-praca">
              <div>
                <strong>{i.nome}</strong>
                <small>{`Papel de ${i.largura} mm · ${nomesDas(i, pracas)}`}</small>
                {i.ultimaImpressaoEm ? <small>{`Último papel: ${quando(i.ultimaImpressaoEm)}`}</small> : null}
              </div>
              {i.ativa ? (
                <ToneBadge tone={i.conectada ? "success" : "warning"}>
                  {i.conectada ? "Conectada" : "Sem estação aberta"}
                </ToneBadge>
              ) : (
                <ToneBadge tone="neutral">Desligada</ToneBadge>
              )}
              <Button variant="ghost" size="sm" aria-label={`Editar ${i.nome}`} onClick={() => setAberta(i)}>
                Editar
              </Button>
            </li>
          ))}
        </ul>
      )}
      {permissoes.pode(VER_FILA) && impressoras.some((i) => i.ativa) ? (
        <p className="coz-acoes">
          <Link to="/gestao/cozinha/estacao" className="f4-btn" data-variant="secondary" data-size="sm">
            Abrir a estação de impressão
          </Link>
        </p>
      ) : null}
      {aberta ? (
        <JanelaDaImpressora
          impressora={aberta === "nova" ? null : aberta}
          pracas={pracas}
          onFechar={() => setAberta(null)}
          onSalva={() => {
            setAberta(null);
            void consulta.refetch();
            void queryClient.invalidateQueries({ queryKey: CHAVE_DA_IMPRESSAO });
          }}
        />
      ) : null}
    </SectionCard>
  );
}

function JanelaDaImpressora({
  impressora,
  pracas,
  onFechar,
  onSalva,
}: {
  impressora: Impressora | null;
  pracas: readonly PracaDaLista[];
  onFechar: () => void;
  onSalva: () => void;
}) {
  const formulario = useId();
  const [nome, setNome] = useState(impressora?.nome ?? "");
  const [largura, setLargura] = useState(Number(impressora?.largura ?? 80));
  const [escolhidas, setEscolhidas] = useState<readonly string[]>(impressora?.pracaIds ?? []);
  const [todas, setTodas] = useState((impressora?.pracaIds.length ?? 0) === 0);
  const [ativa, setAtiva] = useState(impressora?.ativa ?? true);
  const [erros, setErros] = useState<{ nome?: string; pracas?: string }>({});
  const [falha, setFalha] = useState<string | null>(null);
  const [salvando, setSalvando] = useState(false);

  async function salvar(e: FormEvent) {
    e.preventDefault();
    const achados = {
      ...(nome.trim() ? {} : { nome: "Dê um nome à impressora." }),
      ...(todas || escolhidas.length > 0 ? {} : { pracas: "Escolha ao menos uma praça, ou deixe em todas." }),
    };
    setErros(achados);
    if (Object.keys(achados).length > 0) {
      return;
    }

    setSalvando(true);
    const body = { nome, largura, pracaIds: todas ? [] : [...escolhidas], ativa };
    const erro = await gravar(
      () =>
        impressora
          ? api.PUT("/cozinha/impressoras/{impressoraId}", {
              params: { path: { impressoraId: impressora.id } },
              body,
            })
          : api.POST("/cozinha/impressoras", { body }),
      PALAVRAS,
    );
    setSalvando(false);
    setFalha(erro);
    if (erro === null) {
      onSalva();
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar()}
      title={impressora ? `Editar ${impressora.nome}` : "Nova impressora"}
      description="Vale só para esta unidade."
      dialogo
      error={falha ?? undefined}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={salvando}>
            Cancelar
          </Button>
          <Button type="submit" form={formulario} loading={salvando}>
            {impressora ? "Salvar" : "Criar"}
          </Button>
        </>
      }
    >
      <form id={formulario} className="coz-form" onSubmit={(e) => void salvar(e)} noValidate>
        <TextField
          label="Nome"
          hint="Como a equipe chama, por exemplo Impressora do bar."
          autoComplete="off"
          maxLength={40}
          value={nome}
          onChange={(e) => setNome(e.target.value)}
          error={erros.nome}
        />
        <fieldset className="coz-grupo">
          <legend>Largura do papel</legend>
          <div className="coz-acoes">
            {[80, 58].map((mm) => (
              <RadioCard
                key={mm}
                name="largura"
                label={`${mm} mm`}
                description={mm === 80 ? "A bobina larga" : "A bobina estreita"}
                checked={largura === mm}
                onChange={() => setLargura(mm)}
              />
            ))}
          </div>
        </fieldset>
        <fieldset className="coz-grupo" aria-describedby={erros.pracas ? `${formulario}-pracas` : undefined}>
          <legend>O que ela imprime</legend>
          <Switch label="Todas as praças" checked={todas} onCheckedChange={setTodas} />
          {todas
            ? null
            : pracas.map((p) => (
                <Checkbox
                  key={p.id}
                  label={p.nome}
                  checked={escolhidas.includes(p.id)}
                  onChange={(e) =>
                    setEscolhidas(e.target.checked ? [...escolhidas, p.id] : escolhidas.filter((id) => id !== p.id))
                  }
                />
              ))}
          {erros.pracas ? (
            <p id={`${formulario}-pracas`} role="alert" className="f4-field-error">
              {erros.pracas}
            </p>
          ) : null}
        </fieldset>
        {impressora ? (
          <>
            <Switch label="Ligada" checked={ativa} onCheckedChange={setAtiva} />
            {ativa ? null : <Notice tone="info">Os próximos pedidos não saem mais nesta impressora.</Notice>}
          </>
        ) : null}
      </form>
    </BottomSheet>
  );
}
