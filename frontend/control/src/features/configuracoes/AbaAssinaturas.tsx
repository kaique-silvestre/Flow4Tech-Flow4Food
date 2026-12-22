import { SectionCard, Select } from "@flow4tech/design-system";
import type { Parametros } from "./api";
import { CampoNumero, type Erros, mensagem } from "./campos";
import { OPCAO } from "./rotulos";

type Assinaturas = Parametros["assinaturas"];

/** Defaults of the subscription (decision 2 of the spec) and the limits [L] of the profiles that are not the super admin. */
export function AbaAssinaturas({
  valor,
  aoMudar,
  somenteLeitura,
  erros,
}: {
  valor: Assinaturas;
  aoMudar: (novo: Assinaturas) => void;
  somenteLeitura: boolean;
  erros: Erros;
}) {
  const campo = (nome: keyof Assinaturas & string) => `assinaturas.${nome}`;
  const limite = (nome: keyof Assinaturas["limites"] & string) => `assinaturas.limites.${nome}`;
  const mudaLimite = (nome: keyof Assinaturas["limites"], v: number) =>
    aoMudar({ ...valor, limites: { ...valor.limites, [nome]: v } });
  return (
    <>
      <SectionCard
        title="Padrões da assinatura"
        description="Cada organização pode ter outro prazo ao iniciar o teste; estes valem quando nada foi escolhido."
      >
        <div className="cf-grade">
          <CampoNumero
            campo={campo("testeDias")}
            rotulo="Duração padrão do teste"
            unidade="dias"
            dica="De 1 a 365."
            valor={valor.testeDias}
            aoMudar={(v) => aoMudar({ ...valor, testeDias: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("testeDias")]}
          />
          <CampoNumero
            campo={campo("toleranciaDias")}
            rotulo="Tolerância de atraso"
            unidade="dias"
            dica="Vencida dentro da tolerância continua ativa, com avisos ao dono."
            valor={valor.toleranciaDias}
            aoMudar={(v) => aoMudar({ ...valor, toleranciaDias: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("toleranciaDias")]}
          />
          <Select
            label="Ao fim do teste"
            hint="O que acontece se ninguém converter nem prorrogar."
            value={valor.fimDoTeste}
            disabled={somenteLeitura}
            error={mensagem(erros[campo("fimDoTeste")])}
            onChange={(e) => aoMudar({ ...valor, fimDoTeste: e.target.value })}
          >
            {["suspensa", "ativa-com-tolerancia"].map((o) => (
              <option key={o} value={o}>
                {OPCAO(o)}
              </option>
            ))}
          </Select>
          <Select
            label="Acesso da organização suspensa"
            hint="Leitura deixa ver e exportar; nenhum bloqueia tudo."
            value={valor.acessoDaSuspensa}
            disabled={somenteLeitura}
            error={mensagem(erros[campo("acessoDaSuspensa")])}
            onChange={(e) => aoMudar({ ...valor, acessoDaSuspensa: e.target.value })}
          >
            {["somente-leitura", "nenhum"].map((o) => (
              <option key={o} value={o}>
                {OPCAO(o)}
              </option>
            ))}
          </Select>
          <CampoNumero
            campo={campo("janelaDeLeituraDias")}
            rotulo="Janela de leitura após encerrar"
            unidade="dias"
            dica="Só leitura e exportação, depois nenhum acesso."
            valor={valor.janelaDeLeituraDias}
            aoMudar={(v) => aoMudar({ ...valor, janelaDeLeituraDias: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("janelaDeLeituraDias")]}
          />
          <CampoNumero
            campo={campo("retencaoMeses")}
            rotulo="Retenção dos dados após encerrar"
            unidade="meses"
            dica="Depois disso os dados são eliminados ou anonimizados."
            valor={valor.retencaoMeses}
            aoMudar={(v) => aoMudar({ ...valor, retencaoMeses: v })}
            somenteLeitura={somenteLeitura}
            erro={erros[campo("retencaoMeses")]}
          />
        </div>
      </SectionCard>
      <SectionCard
        title="Limites por perfil"
        description="Até onde cada perfil vai sozinho. O super admin não tem limite."
      >
        <div className="cf-grade">
          <CampoNumero
            campo={limite("prorrogarTesteFinanceiroDias")}
            rotulo="Prorrogar teste: Financeiro"
            unidade="dias"
            valor={valor.limites.prorrogarTesteFinanceiroDias}
            aoMudar={(v) => mudaLimite("prorrogarTesteFinanceiroDias", v)}
            somenteLeitura={somenteLeitura}
            erro={erros[limite("prorrogarTesteFinanceiroDias")]}
          />
          <CampoNumero
            campo={limite("prorrogarTesteOperacoesDias")}
            rotulo="Prorrogar teste: Operações"
            unidade="dias"
            valor={valor.limites.prorrogarTesteOperacoesDias}
            aoMudar={(v) => mudaLimite("prorrogarTesteOperacoesDias", v)}
            somenteLeitura={somenteLeitura}
            erro={erros[limite("prorrogarTesteOperacoesDias")]}
          />
          <CampoNumero
            campo={limite("cortesiaDias")}
            rotulo="Cortesia: limite"
            unidade="dias"
            valor={valor.limites.cortesiaDias}
            aoMudar={(v) => mudaLimite("cortesiaDias", v)}
            somenteLeitura={somenteLeitura}
            erro={erros[limite("cortesiaDias")]}
          />
          <CampoNumero
            campo={limite("excecaoDias")}
            rotulo="Exceção manual: limite"
            unidade="dias"
            valor={valor.limites.excecaoDias}
            aoMudar={(v) => mudaLimite("excecaoDias", v)}
            somenteLeitura={somenteLeitura}
            erro={erros[limite("excecaoDias")]}
          />
          <CampoNumero
            campo={limite("ajustePercentual")}
            rotulo="Ajuste de cobrança: limite"
            unidade="%"
            valor={valor.limites.ajustePercentual}
            aoMudar={(v) => mudaLimite("ajustePercentual", v)}
            somenteLeitura={somenteLeitura}
            erro={erros[limite("ajustePercentual")]}
          />
        </div>
      </SectionCard>
    </>
  );
}
