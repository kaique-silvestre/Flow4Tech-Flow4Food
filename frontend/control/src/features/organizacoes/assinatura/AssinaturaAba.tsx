import { Button, LogItem, LogList, Notice, SectionCard, Select, Skeleton, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { AtoSheet } from "../AtoSheet";
import { CHAVE_DAS_ORGANIZACOES } from "../consultas";
import { dataHora, nomeDaAcao, SITUACOES } from "../texto";
import { type Assinatura, type Ato, agir, cancelarAgendamento, ESTADOS, type Estado, type Modo } from "./api";
import { useAssinatura } from "./consultas";
import { acesso, descricaoDoEstado } from "./texto";

type Qual =
  | "iniciar-teste"
  | "prorrogar-teste"
  | "converter"
  | "cortesia"
  | "excecao"
  | "suspender"
  | "bloquear"
  | "reativar"
  | "cancelar"
  | "desfazer-cancelamento"
  | "agendar"
  | "encerrar";

const TITULOS: Record<Qual, { titulo: string; descricao: string; confirmar: string; perigo?: boolean }> = {
  "iniciar-teste": {
    titulo: "Iniciar um teste",
    descricao: "Só para quem nunca pagou. No fim do teste vale a política da plataforma.",
    confirmar: "Iniciar teste",
  },
  "prorrogar-teste": {
    titulo: "Prorrogar o teste",
    descricao: "Soma dias ao fim do teste, dentro do seu limite.",
    confirmar: "Prorrogar",
  },
  converter: {
    titulo: "Converter em assinatura",
    descricao: "O teste vira assinatura ativa. O vencimento nasce com o primeiro pagamento.",
    confirmar: "Converter",
  },
  cortesia: {
    titulo: "Conceder cortesia",
    descricao: "Estende o período pago sem cobrança, dentro do seu limite.",
    confirmar: "Conceder",
  },
  excecao: {
    titulo: "Exceção manual",
    descricao: "Adia a suspensão por atraso até a data escolhida, dentro do seu limite.",
    confirmar: "Conceder exceção",
  },
  suspender: {
    titulo: "Suspender a assinatura",
    descricao: "A organização continua entrando, mas só como o modo escolhido permite. Nada é apagado.",
    confirmar: "Suspender",
    perigo: true,
  },
  bloquear: {
    titulo: "Bloquear a organização",
    descricao: "Ninguém entra e a tela mostra um aviso neutro. Só o super admin libera depois.",
    confirmar: "Bloquear",
    perigo: true,
  },
  reativar: {
    titulo: "Reativar a assinatura",
    descricao: "O acesso volta pelo modo escolhido.",
    confirmar: "Reativar",
  },
  cancelar: {
    titulo: "Cancelar a assinatura",
    descricao: "Termina no fim do período já pago, sem corte antes disso.",
    confirmar: "Cancelar assinatura",
    perigo: true,
  },
  "desfazer-cancelamento": {
    titulo: "Desfazer o cancelamento",
    descricao: "A assinatura segue depois do fim do período pago.",
    confirmar: "Desfazer cancelamento",
  },
  agendar: {
    titulo: "Agendar uma mudança",
    descricao: "A rotina aplica na hora marcada, com a mesma tabela de estados.",
    confirmar: "Agendar",
  },
  encerrar: {
    titulo: "Encerrar agora",
    descricao:
      "Fim de contrato: o app fica só para leitura e exportação pela janela de retenção, depois sem acesso. Não volta.",
    confirmar: "Encerrar agora",
    perigo: true,
  },
};

/** "2026-12-24T10:00" typed in the local zone becomes the instant the server stores. */
const instante = (local: string) => (local === "" ? "" : new Date(local).toISOString());

interface Props {
  organizacao: string;
  permissoes: readonly string[];
}

/** The Assinatura tab of the card (F4-0286): the five states with the current one marked, the acts the state and the profile allow, the schedules and the history. */
export function AssinaturaAba({ organizacao, permissoes }: Props) {
  const queryClient = useQueryClient();
  const consulta = useAssinatura(organizacao);
  const [qual, setQual] = useState<Qual>();
  const [aviso, setAviso] = useState<string | undefined>();
  const [dias, setDias] = useState("");
  const [modo, setModo] = useState<Modo>("leitura");
  const [para, setPara] = useState<"ativa" | "suspensa">("ativa");
  const [destino, setDestino] = useState<"suspensa" | "bloqueada" | "encerrada">("suspensa");
  const [quando, setQuando] = useState("");
  const [ate, setAte] = useState("");
  const [confirmacao, setConfirmacao] = useState("");

  if (consulta.isError) {
    return (
      <Notice tone="error" title="Não foi possível carregar a assinatura">
        Tente de novo em instantes.
      </Notice>
    );
  }

  if (consulta.data === undefined) {
    return <Skeleton rows={4} label="Carregando a assinatura" />;
  }

  const a = consulta.data;
  const pode = (p: string) => permissoes.includes(`assinatura:${p}`);
  const cancelamentoPendente = a.agendamentos.some((g) => g.origem === "cancelamento");
  const alcanca = (e: Estado) => a.alcancaveis.includes(e);
  const abrir = (q: Qual) => {
    setDias("");
    setQuando("");
    setAte("");
    setConfirmacao("");
    setModo("leitura");
    setPara("ativa");
    setDestino("suspensa");
    setQual(q);
  };
  const concluir = (texto: string) => {
    setQual(undefined);
    setAviso(texto);
    void queryClient.invalidateQueries({ queryKey: CHAVE_DAS_ORGANIZACOES });
  };
  const numero = Number(dias);
  const diasValidos = Number.isInteger(numero) && numero >= 1;

  const ato = (): Ato | undefined => {
    switch (qual) {
      case "iniciar-teste":
        return { ato: "iniciar-teste", dias: numero };
      case "prorrogar-teste":
        return { ato: "prorrogar-teste", dias: numero };
      case "cortesia":
        return { ato: "cortesia", dias: numero };
      case "excecao":
        return { ato: "excecao", ate: instante(ate) };
      case "suspender":
        return { ato: "suspender", modo };
      case "reativar":
        return para === "suspensa" ? { ato: "reativar", para, modo } : { ato: "reativar", para };
      case "agendar":
        return destino === "suspensa"
          ? { ato: "agendar", para: destino, modo, quando: instante(quando) }
          : { ato: "agendar", para: destino, quando: instante(quando) };
      case "encerrar":
        return { ato: "encerrar", confirmacao: confirmacao.trim() };
      case "converter":
      case "bloquear":
      case "cancelar":
      case "desfazer-cancelamento":
        return { ato: qual };
      default:
        return undefined;
    }
  };

  const valido = (): boolean => {
    switch (qual) {
      case "iniciar-teste":
      case "prorrogar-teste":
      case "cortesia":
        return diasValidos;
      case "excecao":
        return ate !== "";
      case "agendar":
        return quando !== "";
      case "encerrar":
        return confirmacao.trim() === a.nome;
      default:
        return true;
    }
  };

  const limite = (campo: "prorrogarTesteDias" | "cortesiaDias" | "excecaoDias") => a.limites[campo];
  const dicaDoLimite = (campo: "prorrogarTesteDias" | "cortesiaDias" | "excecaoDias") =>
    limite(campo) === null ? "Seu perfil não tem limite." : `Seu limite: até ${limite(campo)} dias por vez.`;

  const modos = (
    <Select label="Acesso enquanto durar" value={modo} onChange={(e) => setModo(e.target.value as Modo)}>
      <option value="leitura">Somente leitura</option>
      <option value="nenhum">Nenhum acesso</option>
    </Select>
  );

  const campos = (): React.ReactNode => {
    switch (qual) {
      case "iniciar-teste":
        return (
          <TextField
            label="Dias de teste"
            type="number"
            min={1}
            value={dias}
            onChange={(e) => setDias(e.target.value)}
          />
        );
      case "prorrogar-teste":
        return (
          <TextField
            label="Dias a somar"
            type="number"
            min={1}
            hint={dicaDoLimite("prorrogarTesteDias")}
            value={dias}
            onChange={(e) => setDias(e.target.value)}
          />
        );
      case "cortesia":
        return (
          <TextField
            label="Dias de cortesia"
            type="number"
            min={1}
            hint={dicaDoLimite("cortesiaDias")}
            value={dias}
            onChange={(e) => setDias(e.target.value)}
          />
        );
      case "excecao":
        return (
          <TextField
            label="Adiar a suspensão até"
            type="datetime-local"
            hint={dicaDoLimite("excecaoDias")}
            value={ate}
            onChange={(e) => setAte(e.target.value)}
          />
        );
      case "suspender":
        return modos;
      case "reativar":
        return (
          <>
            <Select label="Voltar para" value={para} onChange={(e) => setPara(e.target.value as "ativa" | "suspensa")}>
              <option value="ativa">Ativa</option>
              {a.estado === "bloqueada" ? <option value="suspensa">Suspensa</option> : null}
            </Select>
            {para === "suspensa" ? modos : null}
          </>
        );
      case "agendar":
        return (
          <>
            <Select
              label="Mudar para"
              value={destino}
              onChange={(e) => setDestino(e.target.value as "suspensa" | "bloqueada" | "encerrada")}
            >
              {alcanca("suspensa") ? <option value="suspensa">Suspensa</option> : null}
              {alcanca("bloqueada") ? <option value="bloqueada">Bloqueada</option> : null}
              {alcanca("encerrada") ? <option value="encerrada">Encerrada</option> : null}
            </Select>
            {destino === "suspensa" ? modos : null}
            <TextField
              label="Quando"
              type="datetime-local"
              value={quando}
              onChange={(e) => setQuando(e.target.value)}
            />
          </>
        );
      case "encerrar":
        return (
          <TextField
            label="Digite o nome da organização para confirmar"
            placeholder={a.nome}
            value={confirmacao}
            onChange={(e) => setConfirmacao(e.target.value)}
          />
        );
      default:
        return null;
    }
  };

  const atual = qual ? TITULOS[qual] : undefined;
  const encerrada = a.estado === "encerrada";

  return (
    <>
      {aviso ? (
        <Notice
          tone="info"
          action={
            <Button size="sm" variant="ghost" onClick={() => setAviso(undefined)}>
              Dispensar
            </Button>
          }
        >
          {aviso}
        </Notice>
      ) : null}
      {a.travaDeEmergencia ? (
        <Notice tone="warning" title="Trava de emergência">
          A organização foi suspensa pelo console ou pela rota de emergência: a sessão cai e o login é recusado. Reative
          pela ação de emergência da página.
        </Notice>
      ) : null}
      <SectionCard title="Estado da assinatura" description={descricaoDoEstado(a)}>
        <ol className="ct-faixa-estados" aria-label="Estados da assinatura">
          {ESTADOS.map((e) => (
            <li
              key={e}
              className={`ct-faixa-estado${e === a.estado ? " ct-faixa-estado--atual" : ""}${alcanca(e) ? " ct-faixa-estado--alcanca" : ""}`}
              aria-current={e === a.estado ? "step" : undefined}
            >
              <b>{SITUACOES[e].nome}</b>
              <small>{e === a.estado ? "Estado atual" : alcanca(e) ? "Pode ir para cá" : "Sem caminho direto"}</small>
            </li>
          ))}
        </ol>
        <dl className="ct-fatos">
          <dt>Acesso do app</dt>
          <dd>{acesso(a.acesso)}</dd>
          {a.testeFim ? (
            <>
              <dt>Fim do teste</dt>
              <dd>{dataHora(a.testeFim)}</dd>
            </>
          ) : null}
          <dt>Período pago até</dt>
          <dd>{a.periodoPagoAte ? dataHora(a.periodoPagoAte) : "Sem pagamento registrado"}</dd>
          {a.emAtraso ? (
            <>
              <dt>Em atraso</dt>
              <dd>Tolerância até {dataHora(a.fimDaTolerancia)}</dd>
            </>
          ) : null}
          {a.leituraAte ? (
            <>
              <dt>Leitura até</dt>
              <dd>{dataHora(a.leituraAte)}</dd>
            </>
          ) : null}
        </dl>
      </SectionCard>
      {encerrada ? null : (
        <SectionCard title="Ações" description="Cada ato pede um motivo e fica no histórico.">
          <div className="ct-acoes-linha">
            {a.estado === "ativa" && pode("iniciar_teste") && a.periodoPagoAte === null ? (
              <Button variant="secondary" onClick={() => abrir("iniciar-teste")}>
                Iniciar teste
              </Button>
            ) : null}
            {a.estado === "em_teste" && pode("prorrogar_teste") ? (
              <Button variant="secondary" onClick={() => abrir("prorrogar-teste")}>
                Prorrogar teste
              </Button>
            ) : null}
            {a.estado === "em_teste" && pode("converter") ? (
              <Button onClick={() => abrir("converter")}>Converter em assinatura</Button>
            ) : null}
            {a.estado === "ativa" && pode("conceder_cortesia") ? (
              <Button variant="secondary" onClick={() => abrir("cortesia")}>
                Conceder cortesia
              </Button>
            ) : null}
            {a.estado === "ativa" && pode("excecao_manual") ? (
              <Button variant="secondary" onClick={() => abrir("excecao")}>
                Exceção manual
              </Button>
            ) : null}
            {alcanca("suspensa") && pode("suspender") ? (
              <Button variant="secondary" onClick={() => abrir("suspender")}>
                Suspender assinatura
              </Button>
            ) : null}
            {alcanca("bloqueada") && pode("bloquear") ? (
              <Button variant="secondary" onClick={() => abrir("bloquear")}>
                Bloquear
              </Button>
            ) : null}
            {(a.estado === "suspensa" || a.estado === "bloqueada") &&
            pode("reativar") &&
            (a.estado !== "bloqueada" || a.podeLiberarBloqueada) ? (
              <Button onClick={() => abrir("reativar")}>Reativar assinatura</Button>
            ) : null}
            {a.estado === "ativa" && !cancelamentoPendente && pode("cancelar") ? (
              <Button variant="secondary" onClick={() => abrir("cancelar")}>
                Cancelar assinatura
              </Button>
            ) : null}
            {cancelamentoPendente && pode("cancelar") ? (
              <Button variant="secondary" onClick={() => abrir("desfazer-cancelamento")}>
                Desfazer cancelamento
              </Button>
            ) : null}
            {pode("agendar_mudanca") ? (
              <Button variant="secondary" onClick={() => abrir("agendar")}>
                Agendar mudança
              </Button>
            ) : null}
            {permissoes.includes("organizacao:excluir") ? (
              <Button variant="danger" onClick={() => abrir("encerrar")}>
                Encerrar agora
              </Button>
            ) : null}
          </div>
          {a.estado === "bloqueada" && !a.podeLiberarBloqueada ? (
            <p className="ct-sub">Só o super admin libera uma organização bloqueada.</p>
          ) : null}
        </SectionCard>
      )}
      <SectionCard title="Agendado" description="A rotina aplica na hora marcada.">
        {a.agendamentos.length === 0 ? (
          <p className="ct-sub">Nada agendado.</p>
        ) : (
          <LogList label="Mudanças agendadas">
            {a.agendamentos.map((g) => (
              <LogItem
                key={g.id}
                title={`${g.origem === "cancelamento" ? "Cancelamento" : "Mudança"} para ${SITUACOES[g.para].nome.toLowerCase()} em ${dataHora(g.quando)}`}
                detail={g.motivo}
                end={
                  pode("agendar_mudanca") ? (
                    <Button
                      size="sm"
                      variant="ghost"
                      onClick={() => {
                        void cancelarAgendamento(a.organizacaoId, g.id, "Agendamento cancelado").then((r) => {
                          if (r.tipo === "ok") {
                            concluir("Agendamento cancelado.");
                          }
                        });
                      }}
                    >
                      Cancelar agendamento
                    </Button>
                  ) : undefined
                }
              />
            ))}
          </LogList>
        )}
      </SectionCard>
      <SectionCard
        title="Histórico da assinatura"
        description="Cada linha tem autor, horário, o antes e o depois e o motivo."
      >
        {a.historico.length === 0 ? (
          <p className="ct-sub">Nenhuma mudança registrada.</p>
        ) : (
          <LogList label="Histórico da assinatura">
            {a.historico.map((e) => (
              <LogItem
                key={`${e.em}-${e.acao}`}
                title={nomeDaAcao(e.acao)}
                detail={[e.de && e.para ? `${e.de} → ${e.para}` : undefined, e.por, dataHora(e.em), e.motivo]
                  .filter(Boolean)
                  .join(" · ")}
              />
            ))}
          </LogList>
        )}
      </SectionCard>
      {atual && qual ? (
        <AtoSheet
          aberta
          aoFechar={() => setQual(undefined)}
          titulo={atual.titulo}
          descricao={atual.descricao}
          confirmar={atual.confirmar}
          perigo={atual.perigo ?? false}
          valido={valido()}
          campos={campos()}
          enviar={(motivo) => {
            const corpo = ato();
            return corpo ? agir(a.organizacaoId, corpo, motivo) : Promise.resolve({ tipo: "invalida" as const });
          }}
          aoConcluir={() => concluir(`${atual.confirmar}: feito.`)}
        />
      ) : null}
    </>
  );
}
