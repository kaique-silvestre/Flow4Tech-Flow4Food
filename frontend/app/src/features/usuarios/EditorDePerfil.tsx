import {
  Button,
  Checkbox,
  Chip,
  MoneyField,
  Notice,
  Tag,
  TextField,
  ToneBadge,
  Toolbar,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { type ReactNode, useId, useState } from "react";
import { api } from "../sessao/sessao";
import { EstadoDoPerfil } from "./EstadoDoPerfil";
import { textoDePessoas } from "./ListaDePerfis";
import { perfilBloqueado, perfilInativo } from "./logica";
import {
  agruparPermissoes,
  alterar,
  aplicar,
  type Coluna,
  camposDeLimite,
  type Edicao,
  edicaoDe,
  erroDoPercentual,
  type LinhaDaMatriz,
  type Matriz,
  modeloSeguido,
  nomeDoPerfil,
  permitida,
  type Rascunho,
  situacaoNoPerfil,
  textoDosLimites,
} from "./matriz";
import { PermissoesNovas } from "./PermissoesNovas";
import type { Uso } from "./uso";

export const CHAVE_DA_MATRIZ = ["perfis-matriz"];

const RECUSAS: Readonly<Record<number, string>> = {
  400: "O servidor recusou estas regras. Confira os limites.",
  403: "O servidor recusou. Você não muda as permissões do perfil que usa nem dá mais do que tem.",
  404: "Este perfil não existe mais. Atualize a tela.",
  409: "Perfil padrão ou bloqueado: as regras não se editam. Atualize a tela.",
};

interface LinhaProps {
  linha: LinhaDaMatriz;
  matriz: Matriz;
  coluna: Coluna;
  rascunho: Rascunho;
  editavel: boolean;
  ocupada: boolean;
  onMudar: (mudanca: Partial<Edicao>) => void;
}

/** One permission of the profile: the box, what changes its meaning (inherited, blocked, one unit only) and the limits, typed by who edits and in words for who reads. */
function Linha({ linha, matriz, coluna, rascunho, editavel, ocupada, onMudar }: LinhaProps) {
  const { chave, rotulo } = linha;
  const ajuda = useId();
  const { estado, herdadaDe } = situacaoNoPerfil(coluna, matriz.perfis, chave);
  const efetivas = [...coluna.regras, ...(herdadaDe?.regras ?? [])].filter((r) => r.permissao === chave);
  const atual = rascunho[chave] ?? edicaoDe(efetivas, chave);
  const marcada = herdadaDe ? permitida(estado) : atual.conceder;
  const travada = !editavel || herdadaDe !== null;
  const bloqueada = efetivas.some((r) => r.efeito === "deny" && r.unidadeDaRegraId === null) && !marcada;
  const campos = camposDeLimite(chave);
  // A limit typed on a right of one unit only would hand it to every unit: the fields need an organization-wide allow, saved or just ticked.
  const geral = chave in rascunho || efetivas.some((r) => r.efeito === "allow" && r.unidadeDaRegraId === null);
  const comCampos = marcada && !travada && geral && campos.length > 0;
  const emPalavras = marcada && !comCampos ? textoDosLimites(atual) : "";

  return (
    <li className="pessoa-marcas perfis-item">
      <Checkbox
        label={
          <>
            {rotulo}
            <code>{chave}</code>
          </>
        }
        checked={marcada}
        disabled={travada || ocupada}
        onChange={(e) => onMudar({ conceder: e.target.checked })}
      />
      <div className="pessoa-marcas">
        {herdadaDe ? <Tag>{`Vem do perfil ${nomeDoPerfil(herdadaDe)}`}</Tag> : null}
        {bloqueada ? <ToneBadge tone="alert">Bloqueada</ToneBadge> : null}
        {efetivas.some((r) => r.unidadeDaRegraId !== null) ? <Tag tone="warning">Tem regra por unidade</Tag> : null}
        {emPalavras ? <span className="pessoa-meta">{emPalavras}</span> : null}
      </div>
      {comCampos ? (
        <div className="pessoa-marcas perfis-limites" role="group" aria-label={`Limites de ${rotulo}`}>
          {campos.map((campo) =>
            campo === "percentual" ? (
              <TextField
                key={campo}
                label="Percentual máximo"
                inputMode="decimal"
                autoComplete="off"
                placeholder="sem limite"
                aria-describedby={ajuda}
                disabled={ocupada}
                value={atual.percentual}
                error={erroDoPercentual(atual.percentual)}
                onChange={(e) => onMudar({ percentual: e.target.value.trim() })}
              />
            ) : (
              <MoneyField
                key={campo}
                label={campo === "valor" ? "Valor máximo por vez" : "Teto por dia"}
                aria-describedby={ajuda}
                disabled={ocupada}
                digits={atual[campo]}
                onDigitsChange={(digitos) => onMudar({ [campo]: digitos })}
              />
            ),
          )}
          <p id={ajuda} className="f4-field-hint">
            Vazio: sem limite.
          </p>
        </div>
      ) : null}
    </li>
  );
}

export interface EditorProps {
  matriz: Matriz;
  coluna: Coluna;
  /** How many people hold this profile; left out while not known. */
  pessoas: number | undefined;
  /** The search of the permissions, held by the screen (the matrix shares it) and shown inside the detail. */
  campoDeBusca: ReactNode;
  busca: string;
  rascunho: Rascunho;
  onRascunho: (rascunho: Rascunho) => void;
  podeGerir: boolean;
  /** The signed-in person holds this profile: the server refuses a change of one's own rights (403, no reason), so the screen says it first. */
  ehMeu: boolean;
  uso: Uso;
  /** The permissions the model of this profile gained and the profile lacks. */
  pendentes: readonly string[];
  /** Something changed on the server (state, distribution): read the profiles, the people and the pending permissions again. */
  onMudou: () => void;
  /** A save of this profile is in flight. Held by the screen: it outlives the editor when the person looks elsewhere. */
  salvando: boolean;
  onSalvando: (salvando: boolean) => void;
}

/** The permissions of one profile (prototype "Por perfil"): areas that open, a box per permission, and a bar that saves the changes together. The server decides every save. */
export function EditorDePerfil(props: EditorProps) {
  const {
    matriz,
    coluna,
    pessoas,
    campoDeBusca,
    busca,
    rascunho,
    onRascunho,
    podeGerir,
    ehMeu,
    uso,
    pendentes,
    onMudou,
    salvando,
    onSalvando,
  } = props;
  const queryClient = useQueryClient();
  const [soConcedidas, setSoConcedidas] = useState(false);
  const [erro, setErro] = useState<string | undefined>();
  const [aviso, setAviso] = useState<string | null>(null);

  const bloqueado = perfilBloqueado(coluna);
  const inativo = perfilInativo(coluna);
  const personalizado = coluna.id !== null;
  const editavel = coluna.editavel && podeGerir && !ehMeu && !bloqueado;
  const modelo = modeloSeguido(coluna, matriz.perfis);
  const concede = (chave: string) => permitida(situacaoNoPerfil(coluna, matriz.perfis, chave).estado);
  const marcada = (chave: string) =>
    situacaoNoPerfil(coluna, matriz.perfis, chave).herdadaDe
      ? concede(chave)
      : (rascunho[chave] ?? edicaoDe(coluna.regras, chave)).conceder;
  const total = agruparPermissoes(matriz.permissoes, "");
  const grupos = agruparPermissoes(matriz.permissoes, busca)
    .map((g) => ({ ...g, linhas: g.linhas.filter((l) => !soConcedidas || concede(l.chave)) }))
    .filter((g) => g.linhas.length > 0);
  const alteracoes = Object.keys(rascunho).length;
  const invalido = Object.entries(rascunho).some(
    ([chave, e]) =>
      e.conceder && camposDeLimite(chave).includes("percentual") && erroDoPercentual(e.percentual) !== undefined,
  );

  async function salvar(id: string) {
    setErro(undefined);
    onSalvando(true);
    const regras = aplicar(coluna.regras, rascunho, matriz.permissoes);
    try {
      const { response } = await api.PUT("/perfis/{perfil}/regras", {
        params: { path: { perfil: id } },
        body: { regras },
      });
      if (response.ok) {
        // A 204 means the profile now holds exactly these rules: show them at once, then read the server again.
        queryClient.setQueryData<Matriz>(
          CHAVE_DA_MATRIZ,
          (m) => m && { ...m, perfis: m.perfis.map((p) => (p.id === id ? { ...p, regras } : p)) },
        );
        onRascunho({});
        setAviso("Perfil salvo. Quem usa este perfil precisa entrar de novo.");
        void queryClient.invalidateQueries({ queryKey: CHAVE_DA_MATRIZ });
      } else {
        setErro(RECUSAS[response.status] ?? "Não foi possível salvar. Tente de novo.");
      }
    } catch {
      setErro("Sem conexão. Tente de novo.");
    } finally {
      onSalvando(false);
    }
  }

  return (
    <section aria-labelledby="perfis-nome" className="f4-section perfis-detalhe">
      <div>
        <div className="pessoa-marcas">
          <h2 id="perfis-nome" className="f4-sheet-title">
            {nomeDoPerfil(coluna)}
          </h2>
          <Tag>{personalizado ? "Personalizado" : "Padrão"}</Tag>
          {bloqueado ? <ToneBadge tone="warning">Bloqueado</ToneBadge> : null}
          {inativo ? <ToneBadge tone="neutral">Inativo</ToneBadge> : null}
        </div>
        <p className="pessoa-meta">
          <b>{matriz.permissoes.filter(marcada).length}</b>
          {` de ${matriz.permissoes.length} permissões`}
          {pessoas === undefined ? "" : ` · ${textoDePessoas(pessoas)} ${pessoas === 1 ? "usa" : "usam"} este perfil`}
        </p>
      </div>
      {!personalizado ? (
        <Notice tone="info" icon="menu-perfis">
          Perfil padrão: não é editável.
        </Notice>
      ) : !podeGerir ? (
        <Notice tone="info" icon="menu-perfis">
          Você só consulta os perfis.
        </Notice>
      ) : ehMeu ? (
        <Notice tone="info" icon="menu-perfis">
          Você usa este perfil: não pode mudar as próprias permissões. Peça a outra pessoa com acesso.
        </Notice>
      ) : bloqueado ? (
        <Notice tone="warning" icon="menu-perfis">
          Perfil bloqueado: as regras não se editam. Para mudar, desbloqueie em “Situação do perfil”, no fim da tela.
        </Notice>
      ) : modelo ? (
        <Notice
          tone="info"
          icon="menu-perfis"
        >{`Acompanha o perfil ${nomeDoPerfil(modelo)}: o que vem dele muda junto e não se edita aqui.`}</Notice>
      ) : null}
      {inativo ? (
        <Notice tone="warning" icon="menu-perfis">
          Perfil inativo: não pode ser dado a ninguém. Ative em “Situação do perfil” para voltar a usar.
        </Notice>
      ) : null}
      {coluna.id !== null && pendentes.length > 0 && !inativo ? (
        <PermissoesNovas
          perfilId={coluna.id}
          nomeDoPerfil={nomeDoPerfil(coluna)}
          pendentes={pendentes}
          podeGerir={podeGerir}
          motivo={
            ehMeu
              ? "Você usa este perfil: não pode dar permissões a ele."
              : bloqueado
                ? "Perfil bloqueado: desbloqueie as regras para dar permissões."
                : alteracoes > 0
                  ? "Salve ou descarte as alterações pendentes antes de dar permissões."
                  : undefined
          }
          onEntregue={(quantas) => {
            setAviso(
              `${quantas === 1 ? "1 permissão dada" : `${quantas} permissões dadas`} ao perfil. Quem usa este perfil precisa entrar de novo.`,
            );
            onMudou();
          }}
        />
      ) : null}
      <Toolbar>
        {campoDeBusca}
        <Chip selected={soConcedidas} onClick={() => setSoConcedidas(!soConcedidas)}>
          Só as concedidas
        </Chip>
      </Toolbar>

      {grupos.length === 0 ? (
        <p className="pessoa-meta">
          {busca ? `Nenhuma permissão com “${busca}”.` : "Este perfil não concede nenhuma permissão."}
        </p>
      ) : (
        <div className="f4-options">
          {grupos.map((g) => {
            const todas = total.find((t) => t.grupo === g.grupo)?.linhas ?? [];
            return (
              <details
                key={g.grupo}
                className="f4-table-card perfis-grupo"
                open={busca !== "" || soConcedidas || undefined}
              >
                <summary>
                  <span>{g.grupo}</span>
                  <span className="f4-visually-hidden"> · </span>
                  <span className="pessoa-meta">{`${todas.filter((l) => marcada(l.chave)).length} de ${todas.length}`}</span>
                </summary>
                <ul className="f4-log">
                  {g.linhas.map((linha) => (
                    <Linha
                      key={linha.chave}
                      linha={linha}
                      matriz={matriz}
                      coluna={coluna}
                      rascunho={rascunho}
                      editavel={editavel}
                      ocupada={salvando}
                      onMudar={(mudanca) => {
                        setErro(undefined);
                        setAviso(null);
                        onRascunho(alterar(rascunho, coluna.regras, linha.chave, mudanca));
                      }}
                    />
                  ))}
                </ul>
              </details>
            );
          })}
        </div>
      )}

      {podeGerir && coluna.id !== null ? (
        <EstadoDoPerfil coluna={{ ...coluna, id: coluna.id }} uso={uso} onMudou={onMudou} />
      ) : null}

      {/* The confirmation takes the place of the save bar: pinned to the bottom, where the person pressed Salvar. */}
      {aviso ? (
        <div className="perfis-pe">
          <Notice tone="info">{aviso}</Notice>
        </div>
      ) : null}
      {editavel && coluna.id !== null && alteracoes > 0 ? (
        <section className="f4-section pessoa-marcas perfis-pe perfis-salvar" aria-label="Alterações pendentes">
          <p>
            <strong>{alteracoes === 1 ? "1 alteração" : `${alteracoes} alterações`}</strong>
            <small className="pessoa-meta">
              {invalido ? "Corrija o limite em destaque." : "Quem usa este perfil precisa entrar de novo."}
            </small>
          </p>
          <Button
            loading={salvando}
            disabled={invalido}
            error={erro}
            onClick={() => coluna.id !== null && void salvar(coluna.id)}
          >
            Salvar
          </Button>
          <Button
            variant="secondary"
            disabled={salvando}
            onClick={() => {
              setErro(undefined);
              onRascunho({});
            }}
          >
            Descartar
          </Button>
        </section>
      ) : null}
    </section>
  );
}
