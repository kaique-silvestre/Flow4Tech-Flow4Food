import { SectionCard } from "@flow4tech/design-system";
import type { Parametros } from "./api";
import { CampoNumero, CampoTexto, type Erros } from "./campos";
import { CAMPOS_DE_RETENCAO } from "./rotulos";

type Geral = Parametros["plataforma"];

/** Support contact, default limits and the texts of the informative screens (suspended, blocked, ended). */
export function AbaPlataforma({
  valor,
  aoMudar,
  retencao,
  aoMudarRetencao,
  somenteLeitura,
  erros,
}: {
  valor: Geral;
  aoMudar: (novo: Geral) => void;
  retencao: Parametros["retencao"];
  aoMudarRetencao: (novo: Parametros["retencao"]) => void;
  somenteLeitura: boolean;
  erros: Erros;
}) {
  const campo = (nome: keyof Geral & string) => `plataforma.${nome}`;
  return (
    <>
      <SectionCard title="Contato e limites padrão">
        <div className="cf-grade">
          <CampoTexto
            campo={campo("contatoEmail")}
            rotulo="E-mail de suporte"
            dica="Aparece nas telas informativas de suspensa, bloqueada e encerrada."
            valor={valor.contatoEmail}
            aoMudar={(v) => aoMudar({ ...valor, contatoEmail: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("contatoEmail")]}
          />
          <CampoTexto
            campo={campo("contatoTelefone")}
            rotulo="Telefone de suporte"
            valor={valor.contatoTelefone}
            aoMudar={(v) => aoMudar({ ...valor, contatoTelefone: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("contatoTelefone")]}
          />
          <CampoNumero
            campo={campo("limiteUsuarios")}
            rotulo="Limite padrão de usuários"
            dica="Para organizações criadas sem plano."
            valor={valor.limiteUsuarios}
            aoMudar={(v) => aoMudar({ ...valor, limiteUsuarios: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("limiteUsuarios")]}
          />
          <CampoNumero
            campo={campo("limiteUnidades")}
            rotulo="Limite padrão de unidades"
            dica="O primeiro cliente começa com 1."
            valor={valor.limiteUnidades}
            aoMudar={(v) => aoMudar({ ...valor, limiteUnidades: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("limiteUnidades")]}
          />
        </div>
      </SectionCard>
      <SectionCard
        title="Retenção"
        description="Quanto tempo cada categoria fica guardada. O plano pode mudar só o prazo dos dados quentes. Nada é excluído definitivamente."
      >
        <div className="cf-grade">
          {CAMPOS_DE_RETENCAO.map(([nome, rotulo, unidade]) => (
            <CampoNumero
              key={nome}
              campo={`retencao.${nome}`}
              rotulo={rotulo}
              unidade={unidade}
              valor={retencao[nome]}
              aoMudar={(v) => aoMudarRetencao({ ...retencao, [nome]: v })}
              somenteLeitura={somenteLeitura}
              erro={erros[`retencao.${nome}`]}
            />
          ))}
        </div>
      </SectionCard>
      <SectionCard
        title="Textos das telas informativas"
        description="Mostrados ao dono e à equipe da organização quando o acesso não está normal."
      >
        <div className="cf-coluna">
          <CampoTexto
            longo
            campo={campo("textoSuspensa")}
            rotulo="Texto da tela de suspensa"
            valor={valor.textoSuspensa}
            aoMudar={(v) => aoMudar({ ...valor, textoSuspensa: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("textoSuspensa")]}
          />
          <CampoTexto
            longo
            campo={campo("textoBloqueada")}
            rotulo="Texto da tela de bloqueada"
            valor={valor.textoBloqueada}
            aoMudar={(v) => aoMudar({ ...valor, textoBloqueada: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("textoBloqueada")]}
          />
          <CampoTexto
            longo
            campo={campo("textoEncerrada")}
            rotulo="Texto da tela de encerrada"
            valor={valor.textoEncerrada}
            aoMudar={(v) => aoMudar({ ...valor, textoEncerrada: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("textoEncerrada")]}
          />
        </div>
      </SectionCard>
    </>
  );
}
