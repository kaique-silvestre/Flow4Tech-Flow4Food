import { Notice, SectionCard, Select } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { gravar } from "../cozinha/dados";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

const OPCAO = "assistente.retencao-dias";
const CHAVE = ["configuracoes", OPCAO] as const;
const PRAZOS = [7, 30, 90, 180, 365];

/** For how long the conversations with the assistant are kept. It is an option of the house: only who sets those sees it. */
export function RetencaoDasConversas() {
  const pode = usePermissoes().pode("organizacao:configurar");
  const cliente = useQueryClient();
  const [falha, setFalha] = useState<string | null>(null);
  const [salvando, setSalvando] = useState(false);
  const { data: opcao } = useQuery({
    queryKey: CHAVE,
    enabled: pode,
    queryFn: async () => {
      const achada = (await api.GET("/configuracoes")).data?.find((o) => o.chave === OPCAO);
      if (!achada) {
        throw new Error("configuracoes");
      }

      return achada;
    },
  });
  if (!opcao) {
    return null;
  }

  // The value lives in the organization, unless this unit already has one of its own.
  const soDaUnidade = opcao.valorDaUnidade !== null && !opcao.travadaPelaOrganizacao;
  const atual = Number(opcao.valor);

  async function salvar(dias: string) {
    setSalvando(true);
    const erro = await gravar(() =>
      api.PUT("/configuracoes/{chave}", {
        params: { path: { chave: OPCAO } },
        body: {
          camada: soDaUnidade ? "unidade" : "organizacao",
          valor: dias,
          travado: soDaUnidade ? null : (opcao?.travadaPelaOrganizacao ?? false),
          vigenteAPartirDe: null,
          motivo: null,
        },
      }),
    );
    await cliente.invalidateQueries({ queryKey: CHAVE });
    setFalha(erro);
    setSalvando(false);
  }

  return (
    <SectionCard title="Conversas" description="Cada pessoa vê só as próprias. Ninguém lê as dos outros, nem o dono.">
      <Select
        label="Guardar por"
        hint="Depois desse tempo sem uso, a conversa é apagada."
        value={String(atual)}
        disabled={salvando}
        onChange={(e) => void salvar(e.target.value)}
      >
        {[...new Set([...PRAZOS, atual])]
          .sort((a, b) => a - b)
          .map((dias) => (
            <option key={dias} value={dias}>
              {dias === 1 ? "1 dia" : `${dias} dias`}
            </option>
          ))}
      </Select>
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </SectionCard>
  );
}
