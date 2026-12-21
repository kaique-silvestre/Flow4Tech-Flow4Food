import { BottomSheet, Button, KeyValue, Notice, Select, Textarea } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useState } from "react";
import { listarUsuarios } from "../organizacoes/usuarios/api";
import { type Modo, type Pedida, pedirImpersonacao, type Situacao } from "./api";
import { DURACOES, mensagemDaRecusa, NOME_DO_MODO } from "./texto";

interface Props {
  organizacao: string;
  nomeDaOrganizacao: string;
  situacao: Situacao;
  aoFechar: () => void;
}

const SEM_LIMITE = "sem-limite";

/** The durations the policy of the person allows; the free administrator also gets "no limit". The server decides again. */
function duracoes(teto: number | null | undefined): string[] {
  const dentro = DURACOES.filter((d) => teto == null || d <= teto).map(String);
  return teto == null ? [...dentro, SEM_LIMITE] : dentro.length > 0 ? dentro : [String(teto)];
}

/** Opens the app in the person's place. The one-time code travels in the FRAGMENT of the address (no server receives it, no log keeps it) and dies in 90 seconds. */
function abrirNoApp(pedida: Pedida) {
  if (pedida.urlDoApp) {
    window.open(pedida.urlDoApp, "_blank", "noopener");
  }
}

export function ImpersonarSheet({ organizacao, nomeDaOrganizacao, situacao, aoFechar }: Props) {
  const usuarios = useQuery({
    queryKey: ["control", "impersonacao", "usuarios", organizacao],
    queryFn: () => listarUsuarios(organizacao),
  });
  const pessoas = (usuarios.data?.usuarios ?? []).filter((u) => u.ativo);
  const teto = situacao.minutosMaximos == null ? null : Number(situacao.minutosMaximos);
  const opcoes = duracoes(teto);
  const [pessoa, setPessoa] = useState("");
  const [modo, setModo] = useState<Modo>("leitura");
  const [duracao, setDuracao] = useState(opcoes.includes("15") ? "15" : (opcoes[0] ?? "15"));
  const [motivo, setMotivo] = useState("");
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string>();
  const [pedida, setPedida] = useState<Pedida>();
  const escolhida = pessoa || pessoas[0]?.id || "";

  async function submeter(evento: FormEvent) {
    evento.preventDefault();
    if (escolhida === "") {
      setErro("Escolha a pessoa.");
      return;
    }

    if (situacao.motivoObrigatorio && motivo.trim() === "") {
      setErro(mensagemDaRecusa["motivo-obrigatorio"]);
      return;
    }

    setEnviando(true);
    setErro(undefined);
    const r = await pedirImpersonacao(organizacao, {
      contaId: escolhida,
      modo,
      minutos: duracao === SEM_LIMITE ? null : Number(duracao),
      motivo: motivo.trim(),
    });
    setEnviando(false);
    if (r.ok) {
      setPedida(r.valor);
      abrirNoApp(r.valor);
    } else {
      setErro(mensagemDaRecusa[r.recusa]);
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberto) => !aberto && aoFechar()}
      title={`Impersonar em ${nomeDaOrganizacao}`}
      description="Você opera como a pessoa escolhida. A organização é informada, todo ato fica atribuído a você e segredos nunca aparecem."
      janela
      loading={enviando}
      error={erro}
      footer={
        pedida ? (
          <Button onClick={aoFechar}>Fechar</Button>
        ) : (
          <>
            <Button variant="secondary" onClick={aoFechar}>
              Cancelar
            </Button>
            <Button type="submit" form="impersonar" loading={enviando} disabled={pessoas.length === 0}>
              Iniciar sessão
            </Button>
          </>
        )
      }
    >
      {pedida ? (
        <div className="ct-formulario">
          <Notice tone="info" title="Pronto: o app abriu em outra aba">
            {pedida.urlDoApp
              ? `Você entra como ${pedida.usuarioNome}. O link vale 90 segundos e funciona uma vez. Se o navegador bloqueou a aba, abra de novo abaixo.`
              : `Entre no app dentro de 90 segundos: o endereço do app não está configurado neste ambiente, então a Control Tower não consegue abrir a aba sozinha.`}
          </Notice>
          <KeyValue
            items={[
              { label: "Entrando como", value: pedida.usuarioNome },
              { label: "Modo", value: NOME_DO_MODO[pedida.modo as Modo] },
              { label: "Duração", value: pedida.minutos == null ? "Sem limite" : `${pedida.minutos} minutos` },
            ]}
          />
          {pedida.urlDoApp ? (
            <Button variant="secondary" onClick={() => abrirNoApp(pedida)}>
              Abrir o app do cliente
            </Button>
          ) : null}
        </div>
      ) : (
        <form id="impersonar" onSubmit={(e) => void submeter(e)} className="ct-formulario">
          {situacao.desligada ? (
            <Notice tone="error" title="Impersonação desligada">
              {mensagemDaRecusa["impersonacao-desligada"]}
            </Notice>
          ) : null}
          <Select
            label="Entrar como"
            value={escolhida}
            onChange={(e) => setPessoa(e.target.value)}
            disabled={pessoas.length === 0}
          >
            {pessoas.map((u) => (
              <option key={u.id} value={u.id}>
                {u.nome}
                {u.dono ? " · Dono" : ""}
              </option>
            ))}
          </Select>
          <Select
            label="Modo"
            value={modo}
            onChange={(e) => setModo(e.target.value as Modo)}
            hint={situacao.permiteEscrita ? undefined : "Sua política libera só leitura."}
          >
            <option value="leitura">{NOME_DO_MODO.leitura}</option>
            <option value="escrita" disabled={!situacao.permiteEscrita}>
              {NOME_DO_MODO.escrita}
            </option>
          </Select>
          <Select
            label="Duração"
            value={duracao}
            onChange={(e) => setDuracao(e.target.value)}
            hint={teto === null ? undefined : `Sua política limita a ${teto} minutos.`}
          >
            {opcoes.map((d) => (
              <option key={d} value={d}>
                {d === SEM_LIMITE ? "Sem limite de tempo" : `${d} minutos`}
              </option>
            ))}
          </Select>
          <Textarea
            label={situacao.motivoObrigatorio ? "Motivo ou chamado" : "Motivo ou chamado (opcional para você)"}
            hint="Fica na auditoria da plataforma e na da organização."
            value={motivo}
            onChange={(e) => setMotivo(e.target.value)}
            maxLength={500}
            rows={3}
          />
        </form>
      )}
    </BottomSheet>
  );
}
